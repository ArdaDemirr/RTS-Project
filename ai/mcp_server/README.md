# Emberfront MCP server

Nine narrow, read-mostly tools over the fog-filtered session snapshot (`ai/contracts/`). stdio transport, FastMCP.

| Tool | Purpose |
|---|---|
| `get_player_resources` | `own_resources` (wood/food/gold/stone) + `own_population`; `enemy_resources` is always "unknown" (fog of war) |
| `get_army_status` | own military by unit type (HP %, zones, stance counts) |
| `get_visible_enemies` | currently visible enemies only (fog of war) |
| `get_technology_status` | age, researched, researching, `available_next` |
| `get_base_status` | own buildings + population |
| `get_recent_events(seconds)` | events within the last 1..120 s |
| `get_strategic_situation` | derived state from `agent/semantic.py`: phase, army ratio, enemy villagers / town center, resource surplus, free zones, event texts, legal + soft-masked actions |
| `estimate_plan_cost(items)` | cost vs. resources, shortage; `UNKNOWN_DEF_ID` for bad ids |
| `search_game_knowledge(query, top_k)` | RAG over rules (`rag.search.search`); `RAG_UNAVAILABLE` if missing |

No tool takes a session/player/match id. The snapshot is read fresh on every call from `RTS_SESSION_FILE`
(validated against `snapshot.schema.json`). GameData comes from `RTS_GAMEDATA_DIR`
(default `../Assets/_Project/Resources/GameData`). Errors are `{"error": CODE, "message": ...}`
(`NO_SESSION`, `INVALID_SESSION`, `UNKNOWN_DEF_ID`, `INVALID_ARGUMENT`). Every call is appended to
`ai/logs/tool_calls.jsonl` (`ts, tool, args, duration_ms, status, error`).

## Run (from `ai/`)

    RTS_SESSION_FILE=fixtures/cavalry_north.json .venv/Scripts/python -m mcp_server.server

## MCP Inspector

    npx @modelcontextprotocol/inspector

Command `ai/.venv/Scripts/python`, args `-m mcp_server.server`, cwd `ai/`, env `RTS_SESSION_FILE=fixtures/cavalry_north.json`.

## Tests (from `ai/`)

    .venv/Scripts/python -m pytest mcp_server -q

Fixtures in `ai/fixtures/`: `cavalry_north`, `poor_economy`, `stale_snapshot`, `knowledge_only`.
