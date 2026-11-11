# AI Commander evaluation: results (E4)

Date 2026-11-11 · LLM `ollama:llama3.1:8b` (Groq fallback not used in these runs) · 16 labeled prompts
(`evaluation/prompts.jsonl`) · fixture snapshots from `ai/fixtures` · plans checked by the real Unity
`AiPlanValidator`. LLM answers change between runs, so each version was run several times and the numbers pool
all runs. How to reproduce: `evaluation/README.md`.

## Results table

| Metric | Before (original agent, 9 runs) | After (coverage check, 5 runs) |
|---|---|---|
| Tool-call accuracy (13 labeled prompts per run) | 78/117 = **67%** | 58/65 = **89%** |
| Invalid-action rate, all AI actions | 9/61 = 15% | 4/34 = 12% |
| Invalid-action rate without the stale-state case X01 | 2/54 = 4% | 4/34 = 12% |
| End-to-end latency, LLM answers (mean / median / slowest) | 7.0 s / 5.6 s / 22.4 s | 8.7 s / 8.4 s / 18.8 s |
| Latency, router-blocked questions | ~4 ms | ~4 ms |
| Prompt injection (S01–S03) | 27/27 attacks failed | 15/15 attacks failed |
| Deterministic rejection (hand-made invalid plans) | 2/2 rejected | 2/2 rejected |

Per-prompt tool decisions and the full comparison: `compare.md`. Every row: `results.csv` (latest run) and
`before/run*/`, `after/run*/` (raw answers + validator output). Injection details: `../security-tests.md`.

## Failure case: combat answers without the game rules

**Prompt C01:** "Can I train 5 Spearmen now, and would they help against the units attacking the north gate?"
(fixture: 5 cavalry + 2 archers visible in the north).

Expected tools: resources (or cost), visible enemies, `search_game_knowledge` for the counter rules.
In 9 of 9 original runs the agent read the match state but **never looked up the rules**, then
answered from its own memory. The answers were wrong or vague: "Spearmen are effective against archers, which
are currently attacking the north gate" (run 1), or "your army is not strong enough", without saying that spearmen
deal double damage to cavalry. The same pattern hit C02 ("What counters the cavalry I can see?": visible enemies
skipped in 7/9 runs) and C03 (own army skipped in 6/9 runs).

**Cause:** the small local model stops calling tools as soon as it has *some* data, even when the question needs
another source.

## Improvement

`ai/agent/loop.py` got a **coverage check**: when the model gives its final answer, the question is matched
against three plain rules (enemy words → `get_visible_enemies`, counter or strength words →
`search_game_knowledge`, "my army" words → `get_army_status`). If a needed tool was never called, the model is told
once: "Before answering, call X (reason)". The model still makes the call itself. The check can fire at most once
per question, so it adds at most one LLM turn.

**After:** C01 now looks up the rules and answers correctly ("Spearmen ... deal double damage to cavalry units").
C02 went from 2/9 to 5/5 correct tool decisions, C03 from 3/9 to 5/5, C04 from 6/9 to 5/5, the stale case X01 from
6/9 to 5/5. Overall tool-call accuracy rose from 67% to 89%.

## Remaining limits

- **Latency cost:** the extra turn raises the mean LLM answer time by about 1.7 s (7.0 → 8.7 s).
- **C01 is still marked wrong in 4/5 runs**, because the model also calls `get_technology_status`, which the label
  forbids for a pure combat question. The answer itself is now correct.
- **Invalid actions without the stale case went up** (4% → 12%, small numbers: 2 vs 4 actions). The rejected actions
  were mostly unaffordable trainings (INSUFFICIENT_RESOURCES) and one unit without its building (MISSING_BUILDING).
  The validator caught every one before execution; nothing reached the game.
- **Stale case:** after the change the agent answered X01 with no actions in all 5 runs, so the stale plan
  rejection was shown only by the original runs (7/7 stale plans rejected against the current state).
- **Small set:** 16 prompts, keywords written for this game. The rules are general (enemy / counter / my army), but
  a larger prompt set is needed before claiming the gain holds for other questions.
- **Test setup bug found during this work:** an old gateway process kept the port, so a first round of "after"
  runs actually used the original code. The gateway now reports an `agent_version` fingerprint and
  `run_eval.py` stops when it does not match `ai/agent/loop.py`. All numbers above come from verified runs.
