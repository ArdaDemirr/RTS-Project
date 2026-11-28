# Laya: fast decision layer in front of the LLM

Three layers, fastest first:

1. **Legal action mask** (rules, instant): `agent/semantic.py` (phase, legal actions, phase soft mask) + `laya/heads.py`
   (per-head preconditions and sanity rules, e.g. no military production when the enemy army strength is 0 in
   ENEMY_ARMY_DESTROYED / ARMY_ADVANTAGE).
2. **Laya** (~1 ms): small encoder + taught move memory + kNN vote over 3 factorized heads.
3. **LLM** (seconds): offline teacher, and the online fallback/advisor (`/v1/ask`, asynchronous, never on the critical path).

Setup: `scripts/setup-ai.ps1` / `setup-ai.sh` install the CPU build of PyTorch automatically (manual: `pip install torch --index-url https://download.pytorch.org/whl/cpu`). Without torch the gateway logs one warning and `/v1/laya` returns 503.

## Pieces

| File | What |
|---|---|
| `encoder.py` | MLP 34 -> 128 -> 128 -> 32 (25k params, `laya.pt` ~100 KB). LeJEPA style, no labels: two augmented views (noise + feature dropout), a predictor between their embeddings, SIGReg (random 1-D projections pushed to N(0,1), Epps-Pulley test) against collapse. It learns only which states are similar. |
| `laya_train.py` | Generates 20,000 states, trains, writes `laya.pt` (~26-32 s on CPU). Retrain only when `semantic.FEATURE_NAMES` changes (the file stores a hash and refuses a mismatch). |
| `states.py` | Deterministic generator of schema-valid snapshots covering all 5 phases (scenario templates + random variation). |
| `heads.py` | Heads, legal mask, head -> plan converter, state summary. |
| `rules.py`, `build_book.py` | Rule teacher and bootstrap book: 1000 examples with `source: "rule"`, so Laya works before any LLM teaching. |
| `runtime.py` | `Laya.decide(snapshot)`, `Laya.teach(...)`, neighbor hint text for the LLM. |
| `teach_offline.py` | LLM teacher (Ollama, temperature 0, JSON), validation, resumable, `--pilot`. |
| `move_book.json` | `[{features, state_summary, heads:{production,workers,army}, reasons:{...}, source: rule|llm|human, ts, note?}]`, one example per line. |

Heads (the game picks concrete targets):

| Head | Options -> plan action |
|---|---|
| production | TRAIN_VILLAGER -> TRAIN_UNIT worker; TRAIN_ARCHER -> TRAIN_UNIT archer; TRAIN_SOLDIER -> TRAIN_UNIT spearman if enemy cavalry is visible, else swordsman; BUILD_HOUSE -> BUILD house; BUILD_TOWER -> BUILD watch_tower; NONE |
| workers | GATHER_FOOD/WOOD/GOLD/STONE -> GATHER_RESOURCE resource_type; BUILD -> ASSIST_BUILD; FLEE_TO_BASE -> GARRISON workers in town_center |
| army | ATTACK -> RAID_ENEMY_VILLAGERS if enemy villagers are visible, else ATTACK_TOWN_CENTER if the enemy TC is known, else SCOUT; DEFEND_BASE -> DEFEND_BASE; RETREAT -> MOVE_GROUP to the own base zone; SCOUT -> SCOUT; HOLD |

## How a decision is made

**Threat rule** (`heads.threat_choice`): when `semantic` sees enemy military inside a base zone, or >= 4 in a zone next
to it (phase UNDER_ATTACK, `sem["threat"]`), each head takes a rule option with head confidence 1.0: production = the
affordable, age-unlocked unit that best counters the visible enemy (units.json strengths/weaknesses + combat.json
multipliers; `TRAIN_SOLDIER` then trains from the barracks or the stable, the count fits resources and pop), else any
defender, else a tower, else NONE; workers = shelter in the town center when the enemy is inside the base and not
clearly weaker, else gather what the counter unit lacks; army = DEFEND_BASE. A full-weight human teach of the very
same state (sim >= 0.98) still overrides it. Reasons are Turkish ("4 okçuya karşı 2 süvari üret ...").

`features = semantic.features(snapshot)` (34 numbers) -> embedding -> cosine similarity to every move-book example ->
k = 7 nearest. Per head, neighbors whose label is illegal right now are skipped (the mask comes first), the others vote
with weight `source_weight * exp((sim - 1) / 0.05)` (human 5, llm 2, rule 1). Choice = largest weight; head
confidence = winning share; `confidence` = the lowest head confidence; `novelty` = 1 - best similarity (raised when a
feature is outside the range seen in training, since cosine cannot see "same state, 20x bigger").

`confident = confidence >= LAYA_CONF (0.6) and novelty < LAYA_NOVELTY (0.25)`: the game uses Laya's answer at once.
Otherwise `/v1/ask` adds Laya's nearest examples (summary + heads + note) to the LLM's first message: retrieval by
Laya, reasoning by the LLM.

Teaching never changes weights: `teach()` appends the example and its embedding, so the very next `decide()` sees it.

## Run

From `ai/` (`.venv\Scripts\python` on Windows):

    python -m laya.laya_train                      # encoder -> laya/laya.pt (~30 s CPU)
    python -m laya.build_book --n 1000             # rule bootstrap book (keeps llm/human examples)
    python -m laya.teach_offline --pilot           # 30 states, llama3.1:8b vs qwen2.5:7b -> laya/pilot_report.json
    python -m laya.teach_offline --n 1000          # full LLM teaching (llama3.1:8b), resumable
    python -m laya.teach_offline --n 5 --dry-run   # smoke, writes nothing
    python ../evaluation/laya_eval.py              # metrics below (from the repo root: ai/.venv/Scripts/python evaluation/laya_eval.py)
    python -m pytest laya gateway -q

Gateway (`contracts/README.md`): `POST /v1/laya` (same body as `/v1/ask`) and `POST /v1/laya/teach`
`{snapshot, heads, note}` (the in-game T key). Env: `LAYA_ENABLED` (1), `LAYA_CONF`, `LAYA_NOVELTY`, `LAYA_K`,
`LAYA_MODEL`, `LAYA_BOOK`.

Offline teaching: each state goes to the LLM with its situation line, the legal options per head and the strategy
principles; temperature 0, JSON mode. Accepted only if every option exists, is legal now and passes the sanity rules;
rejects go to `teach_rejects.jsonl`, progress to `teach_progress.jsonl` (rerun the same command to continue).
Smoke (5 states, llama3.1:8b, 2026-11-24): 5/5 valid, ~2.3 s per state warm (11 s cold) -> 1000 states take ~40 min.

## Default book and metrics

Only `llm` and `human` examples vote by default (`LAYA_SOURCES=llm,human`). The 1000 `rule` examples stay in
`move_book.json` as a bootstrap and are used only when no LLM or human example exists. The book holds 1000 rule
and 1000 llm examples (llama3.1:8b, 1000/1000 valid).

Results from 5-fold CV over the LLM examples (`python ../evaluation/laya_eval.py --md`; full write-up in
`evaluation/results/laya.md`). Accuracy is measured against the LLM teacher:

| Book | prod. / workers / army | all 3 | gated share | all-3 accuracy, gated / not gated |
|---|---|---|---|---|
| rule-only | 0.32 / 0.20 / 0.64 | 0.06 | 0.53 | 0.06 / 0.06 |
| **llm-only (default)** | 0.86 / 0.68 / 0.87 | 0.53 | 0.72 | 0.61 / 0.33 |
| rule + llm | 0.73 / 0.57 / 0.80 | 0.38 | 0.42 | 0.50 / 0.29 |
| rule (w 0.2) + llm | 0.81 / 0.66 / 0.85 | 0.48 | 0.67 | 0.57 / 0.31 |

- `decide()` takes 0.4 ms median (max under 1 ms), against 2.5 s for local llama and ~4 s for Groq.
- Out-of-distribution states get novelty 1.0.
- No military production in 189 ENEMY_ARMY_DESTROYED states, by either the teacher or Laya.
- A kNN on raw normalized features scores 0.61 all-heads accuracy, higher than the encoder. Retraining with other
  augmentations did not help.