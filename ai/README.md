# Emberfront AI layer

## Setup (one command)

Windows (PowerShell, from the repo root):

    powershell -ExecutionPolicy Bypass -File scripts\setup-ai.ps1      # add -DryRun to only preview

macOS/Linux: `scripts/setup-ai.sh`. The script is safe to re-run. It creates `ai/.venv` (Python 3.12), installs the
dependencies from `ai/pyproject.toml`, pulls `llama3.1:8b` if Ollama is installed (otherwise put `GROQ_API_KEY` in
`ai/.env`), creates `ai/.env` from `.env.example` with a random `GATEWAY_TOKEN` (an existing `.env` is never touched)
installs PyTorch (CPU build, skipped if present) for the Laya layer, and runs the tests. If the torch download fails the
rest of setup still completes; the gateway then answers `/v1/laya` with 503 and Unity falls back to `/v1/ask`. Requires the repo's `Assets/` folder (GameData JSON) next to `ai/`.

Start the gateway (`http://127.0.0.1:8765`, token in `ai/.env`):

    powershell -ExecutionPolicy Bypass -File scripts\run-gateway.ps1

Tests: `cd ai; .venv\Scripts\python -m pytest -q` (or `pytest ai evaluation -q` from the repo root).
API and wire format: `contracts/README.md`. Fast decision layer in front of the LLM (Laya): `laya/README.md`.

## Provider order and models (env in `ai/.env`; real process env vars win)

| Variable | Default | What |
|---|---|---|
| `LLM_PROVIDER` | `groq-first` | `groq-first`: Groq answers, the local Ollama model is the fallback (demo setting). `hybrid` (= `ollama-first`): the old order, Ollama first and Groq as fallback. `ollama` / `groq`: one provider only. `fake`: tests. `groq-first` without `GROQ_API_KEY` runs Ollama only. |
| `AGENT_MODE` | `tools` | `tools` (default, the demo setting; an unknown value also means `tools`): nothing is injected; the model chooses and calls the MCP tools itself through one batched `game_tools` function, and the AI panel shows the tool trace. `inject`: Unity's fog-filtered match state and the BM25-selected KB rules are put in the prompt, one answer turn, **no MCP tool is called** (panel: "Araç çağrılmadı"); the fast alternative. The router never calls tools in either mode (it only classifies and blocks). Questions answered by the Ollama fallback use inject unless `AGENT_OLLAMA_MODE=tools`. Measured 29 Nov, Groq only (`evaluation/results/adversarial.md`, Doğrulama 6; `tool_calling_check.md`): inject ~3.0k tokens, 1.3 s per question, 22/30 on heldout6; tools ~10.1k tokens, 10.4 s, 6/8 on 8 of those questions (inject 3/8 on the same 8); the 8k tokens/min limit allows about one tools question per minute and the 200k-token day about 20 (inject ~65), so wait ~60 s between questions in the demo. See `agent/README.md`. |
| `LLM_TEMPERATURE` | `0` | Sampling temperature for Groq and Ollama. 0 = the same state gets the same advice (deterministic answers). |
| `OLLAMA_MODEL` | `llama3.1:8b` | the local model (the only one with `ollama`, the fallback with `groq-first`). Two tested options (`evaluation/results/answer-time.md`): `llama3.1:8b` = better plans, ~7.4 s mean, ~5.3 GB loaded; `llama3.2:3b` = ~3.6 s mean, ~2.6 GB loaded (`ollama pull llama3.2:3b`), but weaker plans: more answers without any action (32/42 vs 23/42) and one wrong army report seen. The gateway warm-up loads the configured model and `OLLAMA_KEEP_ALIVE` keeps it loaded. |
| `GROQ_MODEL` | `openai/gpt-oss-20b` | chosen in `evaluation/results/answer-time.md` (fastest, fewest tokens per question; `qwen/qwen3.8-27b` and `openai/gpt-oss-120b` were also measured). |
| `GROQ_REASONING_EFFORT` | `low` for gpt-oss, unset otherwise | sent as `reasoning_effort`; `off` sends nothing. |
| `GROQ_MAX_TOKENS` | `600` | cap per Groq answer (reasoning tokens included). Groq does not reserve it against the token budget. |
| `GROQ_TIMEOUT_S` | `10` | httpx read timeout per Groq request (connect timeout 3 s). |
| `GROQ_DEADLINE_S` | `4` | groq-first only: the whole Groq call must finish within this time (normal calls take 0.5-1 s, slowest seen ~4 s). Groq unreachable or silent costs one question at most ~4 s, then Ollama answers and Groq is skipped for 60 s. Measured: unreachable address 3.4 s, connection refused 2.3 s, no DNS 0.3 s, connected but silent 4.0 s (was 10.3 s). |
| `GROQ_RESERVE_TOKENS` | `5000` | groq-first only (covers a whole question: at most `GROQ_TOOL_ROUNDS` Groq tool rounds (default 3 in tools mode, 1 in inject mode), then a forced answer without tools, ~2k tokens per call; the coverage nudge runs on Groq in tools mode only; tools mode needs ~10k tokens per question, so a second question within a minute may start on Ollama): a question starts on Groq only if the per-minute token budget left (from the `x-ratelimit-*` headers, refilled linearly) is at least this; otherwise the whole question goes to Ollama, so a question is not switched half-way. |

Rate limit handling in `groq-first` (free tier: 8k tokens/min, 1k requests/day for the gpt-oss and qwen models):
every Groq answer's `x-ratelimit-remaining-tokens` / `-limit-tokens` headers are remembered. Before each Groq call
the agent estimates its cost (only the part of the prompt that is new since the previous turn: Groq does not count
cached prompt tokens) and goes straight to Ollama if the budget is too low. A 429 is never retried or waited for:
that call goes to Ollama at once and Groq is skipped until `Retry-After`. A 400 (bad tool arguments) falls back for
that call only; connection errors / timeouts / 5xx skip Groq for 60 s. Only if both providers fail does the gateway
answer 503. The gateway warm-up loads only the Ollama model (also as fallback), never spending Groq tokens.

Answer format: the system prompt asks for a one-sentence summary, at most 3 actions with reasons under 15 words and
an explanation of at most 2 sentences (the schema still allows 8 actions; validation is unchanged). Turns without tools
(the repair turn and the forced answer) use structured output (`response_format` json_schema: grammar-constrained on
Ollama, best-effort on Groq). Tools that take arguments have explicit per-tool schemas (`MODEL_PARAMS` in `agent/mcp_client.py`; plan ids are
enums from GameData; the model fills only what it must choose, and the server applies the defaults). Other tools
get the server schema, compacted. `agent/intents.py` maps question words to the tools they need (hint, one nudge if
skipped, prefetch only with `AGENT_PREFETCH=1`). `agent/validation.py` maps near-miss arguments and ids onto that
shape before a call (never inventing values; unknown ids still fail at the tool). Several tool calls in one turn are
allowed (max 4).

## Latency settings (env, all optional)

| Variable | Default | What |
|---|---|---|
| `OLLAMA_KEEP_ALIVE` | `30m` | sent with every Ollama request; the model stays loaded this long after the last question (Ollama's own default is 5 min, after which the next question pays a ~5-15 s reload). `-1` = never unload, `0` = unload at once. Costs ~5.3 GB (VRAM, or RAM if no GPU) while loaded; run `ollama stop llama3.1:8b` before heavy Unity work. |
| `OLLAMA_MAX_TOKENS` | `300` | cap per Ollama answer (a compact plan uses ~60-150 tokens). Stops a runaway answer: llama3.1:8b sometimes rambles until the cap, which cost ~13 s at 512 tokens and ~26 s at the old 1024. |
| `GATEWAY_WARMUP` | `1` | on gateway start, a background request loads the model (with the real system prompt) so the first question is not a cold start. Startup is not delayed. |
| `AGENT_PREFETCH` | `0` | off by default (the rubric wants the LLM to choose and call its tools itself). `1` = opt-in: the argument-free state tools named in the question hint (`get_visible_enemies`, `get_army_status`, `get_player_resources`, ...) run before the first LLM turn (serially, MCP lock; ~5-10 ms each) and their results are put into the question message (Ollama's llama3.1 template shows tool schemas only when a user message is last). Tool arguments sent as JSON or Python-literal strings are parsed back; `estimate_plan_cost` also takes one flat item (`unit_type`/`building_type`/`tech_id` + `count`). Tools that need model-chosen arguments (`search_game_knowledge`, `estimate_plan_cost`) and any further checks stay LLM tool calls. Prefetched calls carry `"origin": "prefetch"` in `tool_trace`; a repeated argument-free call in the same request is answered from cache (`"cached": true`). |

Each LLM call logs `<provider>:<model> <seconds> prompt=<tokens> cached=<tokens> completion=<tokens>` (logger `agent.llm`; Groq also logs its remaining rate-limit budget).
Before/after numbers: `evaluation/results/latency.md`, answer time per provider/model: `evaluation/results/answer-time.md`.

RAG retrieval: `RAG_MODE=auto|hybrid|bm25` (default `auto`) fuses BM25 with dense embeddings (`RAG_EMBED_MODEL`, default `nomic-embed-text`, needs `ollama pull nomic-embed-text`, ~274 MB) when Ollama serves it, otherwise BM25 only. See `rag/README.md`. Tuned on a 36-question labelled set (`rag/tests/data/retrieval_set.json`, `python -m rag.eval_retrieval [--sweep]`): RRF k=10, dense weight 2, cosine floor 0.4 lifts hit@3 from 21/36 (BM25) to 25/36; the embedder is English-centric, so Turkish paraphrases still fall back on BM25 luck. Results: `evaluation/results/rag-hybrid.md`.
