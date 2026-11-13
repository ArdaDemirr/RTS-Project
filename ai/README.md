# Emberfront AI layer

## Setup (one command)

Windows (PowerShell, from the repo root):

    powershell -ExecutionPolicy Bypass -File scripts\setup-ai.ps1      # add -DryRun to only preview

macOS/Linux: `scripts/setup-ai.sh`. The script is safe to re-run. It creates `ai/.venv` (Python 3.12), installs the
dependencies from `ai/pyproject.toml`, pulls `llama3.1:8b` if Ollama is installed (otherwise put `GROQ_API_KEY` in
`ai/.env`), creates `ai/.env` from `.env.example` with a random `GATEWAY_TOKEN` (an existing `.env` is never touched)
and runs the tests. Requires the repo's `Assets/` folder (GameData JSON) next to `ai/`.

Start the gateway (`http://127.0.0.1:8765`, token in `ai/.env`):

    powershell -ExecutionPolicy Bypass -File scripts\run-gateway.ps1

Tests: `cd ai; .venv\Scripts\python -m pytest -q` (or `pytest ai evaluation -q` from the repo root).
API and wire format: `contracts/README.md`.

## Latency settings (env, all optional)

| Variable | Default | What |
|---|---|---|
| `OLLAMA_KEEP_ALIVE` | `30m` | sent with every Ollama request; the model stays loaded this long after the last question (Ollama's own default is 5 min, after which the next question pays a ~5-15 s reload). `-1` = never unload, `0` = unload at once. Costs ~5.3 GB (VRAM, or RAM if no GPU) while loaded; run `ollama stop llama3.1:8b` before heavy Unity work. |
| `OLLAMA_MAX_TOKENS` | `1024` | cap per Ollama answer (a final plan uses ~150-300 tokens); stops a runaway answer. |
| `GATEWAY_WARMUP` | `1` | on gateway start, a background request loads the model (with the real system prompt) so the first question is not a cold start. Startup is not delayed. |
| `AGENT_PREFETCH` | `0` | off by default (the rubric wants the LLM to choose and call its tools itself). `1` = opt-in: the argument-free state tools named in the question hint (`get_visible_enemies`, `get_army_status`, `get_player_resources`, ...) run before the first LLM turn (serially, MCP lock; ~5-10 ms each) and their results are put into the question message (Ollama's llama3.1 template shows tool schemas only when a user message is last). Tool arguments sent as JSON or Python-literal strings are parsed back; `estimate_plan_cost` also takes one flat item (`unit_type`/`building_type`/`tech_id` + `count`). Tools that need model-chosen arguments (`search_game_knowledge`, `estimate_plan_cost`) and any further checks stay LLM tool calls. Prefetched calls carry `"origin": "prefetch"` in `tool_trace`; a repeated argument-free call in the same request is answered from cache (`"cached": true`). |

Each Ollama call logs `ollama:<model> <seconds> prompt=<tokens> completion=<tokens>` (logger `agent.llm`).
Before/after numbers: `evaluation/results/latency.md`.
