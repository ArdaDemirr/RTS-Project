# ai/agent: LLM agent of the AI Commander

The LLM decides which MCP tools to call (max 6 tool rounds, max 4 calls per round) and ends with a JSON
`ActionPlan` that is validated against `contracts/action_plan.schema.json`.

| File | Role |
|---|---|
| `llm/` | `chat(messages, tools) -> LLMReply` adapters: `openai_compat` (Ollama `/v1` and Groq), `hybrid` (primary + fallback: `LLM_PROVIDER=hybrid` = Ollama first, `groq-first` = Groq first with Ollama fallback; a 429 or a low Groq token budget goes to the fallback at once, other failures cool down 60 s, see `ai/README.md`), `fake` (scripted, for tests). `make_llm()` reads `LLM_PROVIDER`. |
| `mcp_client.py` | Starts `python -m mcp_server.server` (cwd `ai/`, env `RTS_SESSION_FILE`, `RTS_GAMEDATA_DIR`, secrets stripped) via `mcp.client.stdio`. One long-lived subprocess per session file (LRU pool of 4), 8 s timeout per tool call; a hung server is restarted. |
| `router.py` | `knowledge` / `live_state` / `blocked`. Blocked (prompt injection, hidden enemy info) means no LLM call. The other routes are only a hint in the prompt; tools are never hard-coded. |
| `loop.py` | Tool loop, `tool_trace`, evidence from `search_game_knowledge`, JSON extraction (code fences and prose tolerated), schema validation, one repair retry (structured output: the answer is constrained to the plan JSON schema), then an empty plan plus a warning. Tool arguments in common wrong shapes (`["spearman", 5]`, `{"q": ...}`) are reshaped, never invented. |
| `service.py` | `AgentService` used by the gateway (LLM + MCP pool). |

Evidence and safety checks after the plan:
- actions with unknown unit, building, tech or zone ids are dropped (with a warning)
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
