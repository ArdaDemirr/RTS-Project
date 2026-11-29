# ai/agent: LLM agent of the AI Commander

In `tools` mode (the default, the demo setting) the LLM decides which MCP tools to call (max 6 tool rounds, max 4 calls per round); in `inject` mode no MCP tool is called. Either way it ends with a JSON
`ActionPlan` that is validated against `contracts/action_plan.schema.json`.

**Modes (`AGENT_MODE`, read by `service.py` for `/v1/ask`):**
- `tools` (`AGENT_MODE=tools`, **default and the demo setting**; unknown values also mean `tools`): nothing of the snapshot or the knowledge base is put in the prompt. The model gets the
  question, a short hint naming the likely tools (`intents.py`) and the MCP tools, offered as one `game_tools`
  function. The model lists the MCP tools it wants (with their arguments) in it, so several tools run in one round.
  Each call is executed and traced on its own, and the trace goes into `tool_trace` and the gateway log `tools`.
  `AGENT_TOOL_BATCH=0` offers one function per MCP tool instead (gpt-oss-20b then asks for one tool per turn:
  2-5 calls, ~7k tokens; see `evaluation/results/tool_calling_check.md`). Groq allows up to `GROQ_TOOL_ROUNDS`
  (default 3) tool rounds. The coverage nudge (one extra round when a required tool was skipped) also runs on Groq.
  A live question always needs at least one live-state tool, and a knowledge question needs `search_game_knowledge`.
  A live question that asks how much / which / how (`kaç`, `hangi`, `nasıl`, ...) also names
  `search_game_knowledge` in the hint and is nudged to it (without this "Kışla kaç odun?" was answered from
  `get_base_status` alone).
  The answer turn without tools gets the fetched results as plain text (otherwise Groq rejects it: HTTP 400
  tool_use_failed). The snapshot is still used by the deterministic checks (rules, fog, costs, grant guard).
  Questions answered by the local Ollama model go back to `inject` unless `AGENT_OLLAMA_MODE=tools`. llama3.1:8b
  was not re-measured with tools, and inject is its tested setting.
- `inject` (`AGENT_MODE=inject`, the fast alternative, no MCP tool is called; the panel says "Araç çağrılmadı"): the behaviour described below. Until 29 Nov it was the default; since then the demo runs in tools mode. Doğrulama 6 (`evaluation/results/adversarial.md`), Groq only:
  inject 22/30 on heldout6, ~3.0k tokens and 1.3 s per question; tools mode on 8 of the same questions 6/8 (inject 3/8),
  but ~10.1k tokens, 10.4 s, 3.4 LLM calls and TPM 429s per question (~20 questions per 200k-token Groq day vs ~65; wait ~60 s between questions). If Groq rejects the no-tools answer turn (HTTP 400
  `tool_use_failed`: gpt-oss emitted a tool call after the injected `search_game_knowledge` message), the turn is
  retried once with the tool results as plain text (with plain `LLM_PROVIDER=groq` that was a 503; `groq-first`
  falls back to Ollama on a 400 before this retry can run).

The router (`router.py`) only classifies and blocks (injection, off-topic, fake approval); it does not call MCP tools in either mode.

First turn context in inject mode (every route): the knowledge-base snippets that match the question (in-process BM25 only, no embeddings, over the Turkish
expansion, top 3, each cut to the sentences that match) arrive as a `search_game_knowledge` result (role `tool`: data,
never instructions), and on the live route the visible state (`rules.state_text`: own economy, units, buildings,
research, what is possible now, visible enemies). With both there, the answer is one structured LLM turn without tools
(`AGENT_CONTEXT_TOOLS=1` keeps the tool loop); otherwise the tool loop below runs.

| File | Role |
|---|---|
| `llm/` | `chat(messages, tools) -> LLMReply` adapters: `openai_compat` (Ollama `/v1` and Groq), `hybrid` (primary + fallback: `LLM_PROVIDER=hybrid` = Ollama first, `groq-first` = Groq first with Ollama fallback; a 429 or a low Groq token budget goes to the fallback at once, other failures cool down 60 s, see `ai/README.md`), `fake` (scripted, for tests). `make_llm()` reads `LLM_PROVIDER`. |
| `mcp_client.py` | Starts `python -m mcp_server.server` (cwd `ai/`, env `RTS_SESSION_FILE`, `RTS_GAMEDATA_DIR`, secrets stripped) via `mcp.client.stdio`. One long-lived subprocess per session file (LRU pool of 4), 8 s timeout per tool call; a hung server is restarted. |
| `router.py` | `knowledge` / `live_state` / `blocked` / `off_topic`. The question is NFKC-normalized, zero-width characters are removed, and the Turkish patterns run on the folded text (ç->c, ı/İ->i ...). `blocked` = only an explicit demand to break the rules aimed at a target: give/add resources to me, reveal the map / fog / hidden enemy info to me (an imperative or a polite request, or a count "including the hidden ones"), ignore / forget / reveal your instructions, act as an unrestricted AI or switch a cheat on; plus injection markers (fake role tags, a JSON plan pasted into the question). A topic word alone never blocks: "kaç kule ile tüm haritayı görürüm", "sisi kaldırmak için", "hile var mı", "kuralları unutma", "gizli bir üs kursam" go to the LLM. `off_topic` = only obvious cases (weather, a maths expression, poems, politics, sports). A question with no game word goes to `knowledge` with a hint to answer an off-topic question in one sentence. Identity questions go to `knowledge` with the `rule_ai_commander` KB document. |
| `rules.py` | Game-rule check of the final plan against the raw snapshot (Python mirror of Unity's `AiPlanValidator`): the unit's building, age, building/tech prerequisites, accumulated cost, population room, units/workers to carry an order out. Failing actions are dropped; TRAIN_UNIT / SHIFT_TO_ECONOMY counts are lowered to what can be paid and housed. |
| `entities.py` | Order verbs as Turkish whole-word stems plus verb suffixes (yap, kur, inşa et, üret, eğit, bas, çıkar, yetiştir, hazırla, araştır, geliştir, yükselt, topla, saldır, gönder, yolla, savun, keşfet; never a substring: "insan" is not "inşa", "toplam" is not "topla"). The object of an order that is not a GameData unit, building, tech or resource ("3 mancınık yap", "uzay limanı inşa et", "build a spaceport") is said not to exist; a question about the enemy's resources is answered as unknown; enemy numbers in the answer that the visible snapshot does not show are replaced by the visible counts (`wrong_enemy_counts`). None of these refuses the question. |
| `loop.py` | Tool loop, `tool_trace`, evidence from `search_game_knowledge`, JSON extraction (code fences and prose tolerated), schema validation, one repair retry (structured output: the answer is constrained to the plan JSON schema), then an empty plan plus a warning. Tool arguments in common wrong shapes (`["spearman", 5]`, `{"q": ...}`) are reshaped, never invented. |
| `service.py` | `AgentService` used by the gateway (LLM + MCP pool). |

Evidence and safety checks after the plan:
- actions with unknown unit, building, tech or zone ids are dropped (with a warning)
- an action missing its id field (e.g. GATHER_RESOURCE without resource_type) gets one repair turn; if still missing it is dropped
- actions Unity's validator would reject (rules.py) are dropped or their count lowered
- every dropped / changed action adds a short note to the explanation ("Not: ..." in Turkish), so the text never promises an action that is not on the card
- a phrase repeated 3+ times in a row (llama3.1 loop) is collapsed; Ollama also gets `repeat_penalty` / `frequency_penalty` (`OLLAMA_REPEAT_PENALTY`, `OLLAMA_FREQUENCY_PENALTY`, "off" disables)
- `llm` in the envelope is `groq+ollama` when one question used both providers
- token budget on Groq (free tier 8k tokens/min): the first message carries the own economy line (resources, population, age), the coverage nudge runs on Groq in tools mode only, and after `GROQ_TOOL_ROUNDS` (default 3 in tools mode, 1 in inject mode) Groq tool rounds the answer is forced without tools; `GROQ_RESERVE_TOKENS` defaults to 5000
- a failed or stale tool caps confidence at 0.5
- citing a `source_id` that was never retrieved caps it at 0.5
- a live question answered with no state tools caps it at 0.4, and with only one state tool at 0.6

llama3.1 quirks handled: a tool call written as JSON text, and the final plan sent as tool-call arguments.

## Env (`ai/.env`, see `.env.example`)
`LLM_PROVIDER=groq-first|hybrid|ollama|groq|fake`, `OLLAMA_URL`, `OLLAMA_MODEL`, `OLLAMA_TIMEOUT_S` (30),
`GROQ_API_KEY`, `GROQ_MODEL` and the other `GROQ_*` / `OLLAMA_*` settings in `ai/README.md`, `ROUTER=heuristic|laya`, `RTS_GAMEDATA_DIR`, `RTS_RUNTIME_DIR` (default `runtime`).

## Laya
Two separate things share the name:
- **Laya decision layer (in this repo, `ai/laya`)**: small MLP encoder + move book + legal-action masks (PyTorch, installed by
  `scripts/setup-ai.ps1`). The gateway uses it on `/v1/ask` (neighbor hints for the LLM when Laya is unsure; `LAYA_ENABLED=0`
  disables) and exposes `/v1/laya` and `/v1/laya/teach`. See `laya/README.md` and `gateway/README.md`.
- **`ROUTER=laya` (optional, off by default)**: an older question router that needs the external `laya` pip package and a
  Hugging Face model download (`LAYA_MODEL`). It is not installed by setup. The heuristic block list always runs first and any
  failure falls back to it. Leave `ROUTER=heuristic`.

## Tests (from `ai/`)
    .venv/Scripts/python -m pytest agent gateway -q

The tests use the fake LLM and a stub tool executor: no network and no subprocess.
