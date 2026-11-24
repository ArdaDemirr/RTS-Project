# AI contract (Unity ⇄ Gateway ⇄ Agent ⇄ MCP)

Single source of truth for every AI component. If code and this file disagree, this file wins; change it first.

## Flow
1. Player asks a question in Unity (AI Commander panel, key K).
2. Unity builds a fog-filtered `snapshot` (schema: `snapshot.schema.json`) and POSTs `/v1/ask`.
3. Gateway validates the snapshot, writes it to `ai/runtime/session_<match_id>.json`, runs the agent.
4. Agent (LLM tool-calling loop, max 6 steps) calls MCP tools over stdio. MCP server reads ONLY the session file
   named by env `RTS_SESSION_FILE` (the model never chooses the session; no tool takes a player/match id).
5. Agent returns an `ActionPlan` (schema: `action_plan.schema.json`); gateway validates it, retries the LLM once on
   failure, otherwise returns an empty plan (`confidence 0`, `actions []`) plus a warning.
6. Unity validates the plan again against live state, the player approves/rejects, approved actions become normal
   `GameCommand`s through `CommandBus.Submit` (host-authoritative, same path as mouse orders).

## Wire format
- JSON, UTF-8, **snake_case keys everywhere** (Unity DTO fields are snake_case too, so `JsonUtility` works as is).
- Ids are GameData ids (`Assets/_Project/Resources/GameData/*.json`): units `worker, spearman, archer, cavalry,
  swordsman, knight, rifleman, horse_archer, horse_rifleman`; buildings: every id in `buildings.json`; the AI may BUILD only
  those that are not a starter, wall or gate (`agent/config.py` reads the list from the file: `house, barracks, archery_range,
  stable, farm, lumber_camp, mining_camp, blacksmith, windmill, church, market`, plus the stone buildings `watch_tower, castle,
  wonder` once its payable-resource set includes stone); techs `age_2, iron_weapons, fletching, wheelbarrow`.
  Python reads the same files (env `RTS_GAMEDATA_DIR`, default `../Assets/_Project/Resources/GameData` relative to `ai/`).

## Zones
3×3 grid over the **real terrain bounds** (Unity computes it from the Terrain; Python only knows the ids):
`south_west, south, south_east, west, center, east, north_west, north, north_east` (+z = north, +x = east).
Zone id is used in `visible_enemies[].zone`, `recent_events[].zone`, `own_army[].zones` and `target_zone`.
`zones.json` centers (128 m map) are outdated; do not use them for positions.

## Resources
`resources` has `wood, food, gold` (required) and `stone` (optional so older snapshots stay valid; Unity always sends it).
Stone is gathered from `stone_mine` nodes, dropped at the Town Center or a Mining Camp, and pays for Watch Tower,
Castle, Wonder, Wall and Gate. `estimate_plan_cost` reports all four resources (missing stone counts as 0).

## Unit stances
`own_army[].stances` (optional, so older snapshots stay valid) is a map of stance to unit count for that unit type:
keys `aggressive, defensive, stand_ground, passive`, zero counts omitted. The AI can read stances but has no action to change them.

## Gateway HTTP (FastAPI, `uvicorn gateway.app:app --host 127.0.0.1 --port 8765`, run from `ai/`)
All endpoints except `/v1/health` need header `Authorization: Bearer <GATEWAY_TOKEN>` (401 otherwise).
- `GET /v1/health` → `{"status":"ok","llm":"ollama:llama3.1:8b","mcp_tools":9}`
- `POST /v1/ask` body `{"match_id": str, "question": str (≤500), "snapshot": Snapshot}` → `Envelope`
- `POST /v1/decision` body `{"match_id": str, "plan_id": str, "approved": bool, "reason": str?}` → `{"ok": true}` (log only)
- `POST /v1/laya` body `{"match_id"?: str, "question"?: str, "snapshot": Snapshot}` (same as `/v1/ask`) → `{"heads":
  {"production","workers","army"}, "reasons": {...}, "confidence": 0-1, "head_confidence": {...}, "novelty": 0-1,
  "confident": bool, "phase", "plan": ActionPlan, "neighbors": [{"summary","heads","source","sim","note"?}],
  "legal": {head: [options]}, "book_size", "ms"}`; 503 when Laya is unavailable. See `laya/README.md`.
- `POST /v1/laya/teach` body `{"match_id"?: str, "snapshot": Snapshot, "heads": {head: option|null}, "note"?: str}` →
  `{"ok": true, "book_size", "example": {...}}`; 422 for an unknown or currently illegal option.
- `/v1/ask`: when Laya is not confident, its nearest examples are added to the agent's first message (RAG).
- Plan actions for Laya heads: `GATHER_RESOURCE` (`resource_type`), `ASSIST_BUILD`, `DEFEND_BASE` (`target_zone`?), `SCOUT` (`target_zone`?).
- Errors: 401 bad token, 422 invalid body/snapshot (`{"detail": ...}`), 503 no LLM reachable, 504 agent timeout (45 s).

### Envelope (`envelope.example.json`)
`plan_id` (uuid), `match_id`, `generated_at` (ISO UTC), `plan` (ActionPlan), `explanation` (2-3 sentences,
natural language, for the player), `tool_trace[] {tool, args, duration_ms, status: OK|ERROR, result_count, origin?: "prefetch", cached?: true}`,
`evidence[] {source_id, score}` (RAG hits used), `warnings[] str`, `route` (`knowledge|live_state|blocked`),
`llm` (provider:model actually used), `latency_ms`.

## LLM (provider-neutral, `ai/.env`)
`LLM_PROVIDER=groq-first|hybrid|ollama|groq|fake` (default `groq-first` when unset; `hybrid`: Ollama first, Groq if Ollama is unreachable or fails;
`groq-first`: Groq first, Ollama on 429 / low token budget / failure; see `ai/README.md`).
`OLLAMA_URL=http://127.0.0.1:11434`, `OLLAMA_MODEL=llama3.1:8b`, `GROQ_API_KEY=`, `GROQ_MODEL=openai/gpt-oss-20b`.
`fake` = deterministic, no network, used by pytest. Both real providers via the OpenAI-compatible chat API.

## Router / safety pre-step (optional Laya)
Before the LLM, the gateway classifies the question: `knowledge` (rules/units/techs only → RAG tool),
`live_state` (needs game-state tools), `blocked` (prompt injection / asks for hidden info → refuse, no LLM call,
empty plan + warning). Uses the Laya decision model if `ROUTER=laya` and the package is installed, otherwise a
keyword heuristic. Routing is a hint to the agent, never a hard-coded tool list.

## Security rules
- Snapshot contains only own data + currently visible enemies (zone/type/count). Never positions of hidden units.
- MCP tools whitelist ids against GameData (`UNKNOWN_DEF_ID`), clamp numeric args, log every call to
  `ai/logs/tool_calls.jsonl` (`ts, tool, args, duration_ms, status, error`). Never log keys or tokens.
- Free text is never executed. Only schema-valid, Unity-validated, player-approved actions run.
