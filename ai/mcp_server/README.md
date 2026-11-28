# Emberfront MCP server

Nine narrow tools over the fog-filtered session snapshot (`ai/contracts/snapshot.schema.json`).
Transport: stdio, official MCP Python SDK (`FastMCP("emberfront")`). Code: `server.py` (tools + logging),
`session.py` (snapshot loading and validation), `gamedata.py` (id whitelists and costs from the GameData JSON).

All tools are **read-only**. None changes game state; none executes anything. "Proposal" tools do not exist in
the server: ActionPlans are produced by the agent (`ai/agent/`), validated by Unity and approved by the player.
`estimate_plan_cost` only *prices* a plan, it does not create or send one.

## Tools

Common output rule: on failure every tool returns `{"error": CODE, "message": "..."}` instead of raising.

| Tool | Purpose | Inputs (type, default, limit) | Output fields | Kind | Fog of war |
|---|---|---|---|---|---|
| `get_player_resources` | Own resources and population | none | `own_resources` {wood, food, gold, stone}, `own_population`, `enemy_resources` (constant text "unknown ...") | read-only | Only own data; enemy resources are never returned |
| `get_army_status` | Own military per unit type (workers excluded) | none | `units[]` {unit_id, count, avg_hp_pct, zones, stances}, `total_military` | read-only | Own units only |
| `get_visible_enemies` | Enemies visible right now | none | `enemies[]` {kind, def_id, count, zone}, `note` | read-only | Echoes the snapshot's `visible_enemies`, which Unity already filtered; hidden enemies and positions are not in the data |
| `get_technology_status` | Age, researched and in-progress techs, techs available next | none | `age`, `researched`, `researching`, `available_next` (computed from GameData `requires_age` / `requires` and own buildings) | read-only | Own data |
| `get_base_status` | Own buildings and population | none | `buildings[]` {def_id, count, hp_pct, under_construction, training}, `population` | read-only | Own data |
| `get_recent_events` | Recent events (attacks, losses, completions) | `seconds`: int, default 30, clamped to 1..120 | `events[]` {type, zone, def_id, seconds_ago}, `window_seconds` | read-only | Only events Unity put in the snapshot |
| `get_strategic_situation` | Derived state from `agent/semantic.py` | none | `phase`, `my_army_strength`, `enemy_army_strength`, `army_ratio`, `enemy_army_note`, `enemy_villagers_visible`, `enemy_villager_zones`, `enemy_town_center_health`, `enemy_town_center_zone`, `resource_surplus`, `free_territory`, `free_zones`, `base_zones`, `recent_events_text`, `threat` (null, or units/count/zones/at_base while UNDER_ATTACK), `legal_actions`, `soft_masked_actions` | read-only | Enemy numbers are computed from visible enemies only (lower bound, stated in `enemy_army_note`). Error `SEMANTIC_UNAVAILABLE` if the module is missing |
| `estimate_plan_cost` | Price planned items against current resources | `items`: list of {`kind`: unit/building/tech (optional, inferred from id), `id`: str (max 64 chars), `count`: int default 1, clamped 1..20}, max 10 items. Flat alternative for one item: `unit_type` or `building_type` or `tech_id` (exactly one) + `count` | `total`, `available`, `affordable` (bool), `shortage` | read-only (pricing only) | Uses own resources and public GameData; reveals nothing about the enemy |
| `search_game_knowledge` | RAG over the rules knowledge base (`rag.search.search`) | `query`: str, required, non-empty, max 300 chars; `top_k`: int, default 3, clamped 1..5 | `results[]` {source_id, score, text}; `{"results": [], "error": "RAG_UNAVAILABLE"}` if RAG fails | read-only | KB holds only public rules built from GameData; no live state |

Error codes: `NO_SESSION`, `INVALID_SESSION`, `INVALID_ARGUMENT`, `UNKNOWN_DEF_ID`, `SEMANTIC_UNAVAILABLE`,
`RAG_UNAVAILABLE`, `INTERNAL_ERROR` (unexpected exception, only the exception type name is returned).

## Authorization and session

- **No tool takes a player, session or match id.** The server reads exactly one file, named by the process env
  `RTS_SESSION_FILE` (relative paths are tried as given, then relative to `ai/`). The model cannot choose or change it.
- The file is re-read and validated against `snapshot.schema.json` on **every call** (no cache), so a tool always
  sees the latest snapshot. Missing file -> `NO_SESSION`; unreadable or schema-invalid -> `INVALID_SESSION`.
- Identity is set by the code that starts the server: `agent/mcp_client.py` spawns one server subprocess per session
  file (`python -m mcp_server.server`, cwd `ai/`), passing `RTS_SESSION_FILE` and `RTS_GAMEDATA_DIR`, and removes
  `GROQ_API_KEY`, `GATEWAY_TOKEN`, `OPENAI_API_KEY` from the child environment. The gateway writes the file from the
  snapshot Unity sent (`write_session`, name derived from the request `match_id`, sanitized).
- The snapshot is the fog-of-war filtered state built in Unity before it leaves the game; the server cannot add
  information that is not in it.
- GameData directory: env `RTS_GAMEDATA_DIR` (a relative value is relative to `ai/`), default
  `Assets/_Project/Resources/GameData`.
- The agent shows the model its own parameter schema for `estimate_plan_cost`, `search_game_knowledge` and
  `get_recent_events` (`MODEL_PARAMS` in `agent/mcp_client.py`); the server accepts a superset of it.

## Logging

- **Server side:** every call is appended to `ai/logs/tool_calls.jsonl` (gitignored), one JSON object per line:
  `ts` (UTC ISO), `tool`, `args` (keyword arguments of the call), `duration_ms`, `status` (`OK` / `ERROR`),
  `error` (error code or null). Logging failures are swallowed so they never break a tool.
- **Agent side:** each `/v1/ask` response carries `tool_trace[]` with `tool, args, duration_ms, status,
  result_count` (optional `origin: "prefetch"`, `cached: true`) and the gateway writes a line per request to
  `ai/logs/gateway.jsonl` (env `GATEWAY_LOG_FILE` overrides), including the tool names and tool error count.

## Run (from `ai/`)

    RTS_SESSION_FILE=fixtures/cavalry_north.json .venv/Scripts/python -m mcp_server.server

PowerShell: `$env:RTS_SESSION_FILE="fixtures/cavalry_north.json"; .venv\Scripts\python -m mcp_server.server`.
The process then waits for MCP messages on stdin (it prints nothing by itself).

## MCP Inspector (list and call tools)

Command and arguments are taken from `agent/mcp_client.py` and `tests/test_stdio.py`. Running the Inspector
itself (`npx`, Node.js needed) was **doğrulanmadı** (not verified in this repo).

    cd ai
    $env:RTS_SESSION_FILE="fixtures/cavalry_north.json"
    npx @modelcontextprotocol/inspector .venv/Scripts/python -m mcp_server.server

Or in the Inspector UI: transport `STDIO`, command `ai/.venv/Scripts/python`, arguments `-m mcp_server.server`,
working directory `ai/`, env `RTS_SESSION_FILE=fixtures/cavalry_north.json`. Then "Tools" -> "List Tools" shows
the nine tools; select one and "Run Tool". Try `get_visible_enemies`, `estimate_plan_cost` with
`{"items":[{"id":"archer","count":3}]}`, `search_game_knowledge` with `{"query":"..."}`.
Other fixtures in `ai/fixtures/`: `cavalry_north`, `poor_economy`, `stale_snapshot`, `knowledge_only`.

## Tests

From `ai/`: `.venv/Scripts/python -m pytest mcp_server -q`

- `mcp_server/tests/test_stdio.py`: starts the real server over stdio, lists the 9 tools (names and descriptions),
  calls `get_visible_enemies`, and `estimate_plan_cost` in list form, flat form and with garbage arguments.
- `mcp_server/tests/test_tools.py`: each tool on fixtures (resources, army without workers, enemies incl. none,
  technology available/missing building, base, events filter/clamp/stale, estimate affordable/shortage/stone/count
  clamp/unknown id/limits/flat item, search with fake RAG, RAG unavailable, input validation, strategic situation),
  session errors (missing, invalid), fresh read on each call, `test_no_hidden_info` (no hidden-info keys in outputs),
  `test_logging` (log line fields and statuses).
- Agent-side use of the tools: `ai/agent/tests/` (`test_loop.py`, `test_intents_validation.py`, `test_semantic.py`,
  `test_kb_poisoning.py`, ...) and `ai/gateway/tests/test_app.py`. Security tests: `evaluation/security-tests.md`.
