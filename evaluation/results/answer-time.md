# AI Commander answer time: Groq first, smaller local model, compact output (branch perf/ai-answer-time)

Goal (teacher): an answer must not take ~15 s in the demo. Before this batch: `llama3.1:8b` mean 9.4 s, p90 14.7 s,
max 20.4 s (`latency-final/`, see `latency.md`).

Same eval as before: 16 prompts (`evaluation/prompts.jsonl`) x 3 runs, gateway on this machine (RTX 4060 Laptop 8 GB),
prefetch OFF (the LLM chooses and calls every tool itself). Protocol: `ollama stop` for all models, fresh gateway, the
eval starts once the gateway warm-up has loaded the local model (warm model = the demo situation with
`OLLAMA_KEEP_ALIVE=30m`). Note: `latency-final` was measured cold (first question raced the model load), so its first
question per run is slower; its warm-only mean was 8.98 s.
Table: `ai/.venv/Scripts/python evaluation/answer_time.py <folders>`. Latency over the 14 non-blocked prompts per run
(the 2 router-blocked ones answer in ~5 ms). Tool accuracy: `metrics.py` rule, a failed tool call counts as wrong.
Model calls = tool calls the model chose (no prefetch). Unity `EvalBatchValidate` was not run (no Unity in this task).

## Results

| Metric | before: llama3.1:8b (`latency-final`) | **llama3.1:8b, new code** | **llama3.2:3b** | **Groq first (gpt-oss-20b), fallback llama3.2:3b, one question every ~23 s** | Groq first, burst (questions back to back) |
|---|---|---|---|---|---|
| Answers (non-blocked) / failed requests | 42 / 0 | 42 / 0 | 42 / 0 | 42 / 0 | 28 / 0 (2 runs) |
| Mean | 9.40 s | 7.37 s | 3.58 s | **3.36 s** | 3.00 s |
| Median | 9.10 s | 6.55 s | 2.91 s | 3.31 s | 3.00 s |
| p90 | 14.66 s | 11.54 s | 5.02 s | 4.81 s | 3.76 s |
| Max | 20.41 s | 13.57 s | 8.33 s | 10.54 s (Groq connect timeout, see below) | 5.84 s |
| Answers over 10 s | 18 | 9 | 0 | 1 | 0 |
| Invalid plans | 3/42 | 0/42 | 0/42 | 0/42 | 0/28 |
| Confidence-0 plans | 3/42 | 0/42 | 0/42 | 0/42 | 0/28 |
| Tool accuracy (errors = wrong) | 38/39 (97%) | 39/39 (100%) | 38/39 (97%) | 37/39 (95%) | 24/26 (92%) |
| Model-chosen tool calls per answer | 2.33 | 2.81 | 2.71 | 2.55 | 2.50 |
| Failed tool calls | 0 | 0 | 3 | 0 | 2 |
| LLM calls per answer | ~2.8 | 3.33 | 2.76 | 3.52 | 2.75 |
| Answered by Ollama (fallback share) | - | - | - | 7/42 (17%) | 19/28 (68%) |
| Groq tokens charged per Groq answer | - | - | - | ~2.9k | ~1.9k |
| Groq: budget-low skips / HTTP 429 (no retry, no wait) | - | - | - | 2 / 4 | 19 / 0 |
| Errors (non-200, incl. 503) | 0 | 0 | 0 | 0 | 0 |
| Plans with no action (verifier finding; 9 of 42 are empty by design: knowledge K01/K02, stale X01) | 27/42 | 23/42 | **32/42** | 24/42 | 22/28 |

Raw files: `answer-time-llama31-8b/`, `answer-time-llama32-3b/`, `answer-time-groq-first-spaced/`,
`answer-time-groq-first-burst/` (each `run*/raw.jsonl` + `gateway.log` = the gateway's `agent.llm` lines; no secrets).

Which provider answered, per question (G = Groq, o = Ollama fallback, - = blocked by the router):

| Run | sequence |
|---|---|
| spaced run 1 | `GGGGGooGGooG-G-G` (2x 429, 2x budget-low) |
| spaced run 2 | `GoooGGGGGGGG-G-G` (one Groq ConnectTimeout -> Groq skipped for 60 s; 1x 400 `tool_use_failed`) |
| spaced run 3 | `GGGGGGGGGGGG-G-G` |
| burst run 1 | `GGGGGooooooo-o-G` |
| burst run 2 | `oGoooGoooooo-o-G` (started right after run 1, budget still empty) |

## Groq model choice and rate limit

Free tier (official rate-limit page and the `x-ratelimit-*` headers of this key): `openai/gpt-oss-20b`,
`openai/gpt-oss-120b` and `qwen/qwen3.8-27b` all have 8,000 tokens/min and 1,000 requests/day. `llama-3.1-8b-instant`
and `llama-3.3-70b-versatile` return 404 for this key; `meta-models/muse-spark-open` needs terms acceptance (not done).
Groq does **not** count cached prompt tokens against the limit, and does **not** reserve `max_tokens` (measured: same
prompt with max_tokens 1 / 600 / 1500 cost the same; a repeated prompt cost ~290 instead of ~780 when 512 tokens were
cached).

One pass each, one question every ~23 s, fallback llama3.2:3b (`answer-time-pick-*/`, first prompt version):

| Groq model | mean | p90 | tool acc. | tokens charged / answer | answered by Groq | 429s |
|---|---|---|---|---|---|---|
| **openai/gpt-oss-20b** | **3.63 s** | 4.96 s | 12/13 | **~2.7k** | **14/14** | 0 |
| qwen/qwen3.8-27b | 5.09 s | 8.41 s | 12/13 | ~9.7k (verbose template, 4.6 tool calls) | 5/14 | 18 |
| openai/gpt-oss-120b | 6.95 s | 12.32 s | 10/13 | ~8.4k (more reasoning) | 4/14 | 12 |

Chosen: `openai/gpt-oss-20b` (`GROQ_MODEL` default) with `reasoning_effort=low`. It calls one tool per turn (no
parallel calls), but each turn takes ~0.6-1 s.

**Sustainable rate:** ~2.9k tokens per question against 8k tokens/min = about **2.5-2.8 questions per minute** on
Groq. At one question every ~23 s (2.6/min) Groq answered 35/42 (83%); one run was 100% Groq. Back to back (~20/min)
Groq answers the first ~5 questions, then the budget guard sends questions to Ollama until the budget refills
(~133 tokens/s). The daily cap (1,000 requests, ~3.5 requests per question) allows ~280 questions per day.
Nothing ever waited for Groq or answered 503: every 429 went to Ollama in the same call.

## What changed (A-C)

**A. Shorter, cleaner output (both providers)**
- System prompt: the tested rules are kept (a shorter v1 wording cost llama3.1 tool accuracy: 79%, see below). The
  output part now asks for one summary sentence, at most 3 actions (schema still allows 8; validation unchanged),
  reasons under 15 words, explanation at most 2 sentences, plus "you may request several tools in one turn".
- Tool schemas sent compact (`ai/agent/mcp_client.py`): pydantic titles, `$ref`/`$defs`, `anyOf [X, null]` and
  `default: null` removed, flat `estimate_plan_cost` form and `search_game_knowledge.top_k` hidden (still accepted),
  `items` marked required; tool docstrings shortened. Tool schema text 3,058 -> 2,199 characters.
- **Prompt tokens, first turn** (same live question; `prompt_tokens` reported by the provider):
  llama3.1:8b 1,203 -> 1,089 (-9%); gpt-oss-20b on Groq 982 -> 936 (-5%); llama3.2:3b 1,086 (new).
  (The v1 prompt reached 1,035 / 893 but lost accuracy.) The bigger savings are in the output and in the turns:
  mean completion per LLM call now 63-71 tokens (before: final plans 100-250 tokens, `latency.md`).
- Structured output on turns without tools (repair turn, forced answer): `response_format` json_schema = the plan
  contract + `explanation` (Ollama: grammar-constrained; Groq: best-effort). Tool turns cannot use it (Groq refuses
  tools + structured output; on Ollama it would forbid tool calls). Invalid plans: 3/42 -> 0/42 in every config.
- `OLLAMA_MAX_TOKENS` 1024 -> 300: llama3.1:8b sometimes rambled until the cap (seen twice in a check run at 512:
  13 s each). `GROQ_MAX_TOKENS` 600 (reasoning included), `GROQ_TIMEOUT_S` 10.
- Tool arguments in common wrong shapes are reshaped, never invented (`["spearman", 5]`, `[["tech","age_2"]]`,
  `{"id": "archer"}` without kind, one item without the list, `{"q": ...}` / `{"ids": [...]}` for search). Unknown
  ids still fail in the tool. This mainly helps llama3.2:3b (failed tool calls 10 -> 3 per 42 answers).
- The confidence example in the prompt is `0.7`, not `0.0-1.0`: llama3.2:3b copied `0.0` (9/42 confidence-0 plans in
  `answer-time-v2-llama32-3b`, 0/42 after).

**B. Groq first** (`LLM_PROVIDER=groq-first`, now the default when unset; `hybrid` = old Ollama-first order).
Groq 429 -> fallback at once (no retry, no wait), Groq skipped until Retry-After; before each Groq call the remaining
budget from the headers (refilled linearly) is compared with the estimated cost of the call (only the prompt part not
cached by the previous turn); a question starts on Groq only if >= `GROQ_RESERVE_TOKENS` (3,000) are left, so it is
not switched half-way. 400 = fallback for that call only; timeouts/5xx/401 = Groq skipped 60 s. The gateway warm-up
loads only the Ollama model. Docs: `ai/README.md`.

**C. Smaller local model:** `ollama pull llama3.2:3b` (2.0 GB on disk, 2.6 GB loaded, 100% GPU). `OLLAMA_MODEL`
already selected the model; now documented.

## Earlier iterations (kept for honesty)

| Folder | What | mean | tool acc. | why replaced |
|---|---|---|---|---|
| `answer-time-v1-llama31-8b` | shortened rules + placeholder `"reason": "max 15 words"` | 6.93 s | 31/39 (79%) | model skipped visible enemies / tech status; copied the placeholder text into reasons |
| `answer-time-v1-llama32-3b` | same | 3.82 s | 29/39 (74%) | 10 failed tool calls |
| `answer-time-v2-llama31-8b` | original rules, cap 300 | 7.28 s | 37/39 (95%) | - (superseded by the confidence fix) |
| `answer-time-v2-llama32-3b` | same | 3.57 s | 35/39 (90%) | 9/42 confidence 0 (copied `0.0`) |

## Plan quality (verifier review)

Schema validity and tool accuracy do not show everything. The verifier counted plans without any action: llama3.2:3b 32/42, llama3.1:8b 23/42, Groq-first 24/42 (before: 27/42). 9 of 42 are empty by design (knowledge questions and the stale snapshot). So the 3B model more often answers with words only, and once reported the own army wrongly. llama3.1:8b and Groq give actionable plans about equally often.

## Recommendation for the demo

**`LLM_PROVIDER=groq-first`, `GROQ_MODEL=openai/gpt-oss-20b`** (set in `ai/.env`; the gateway reads it at start).
Mean ~3.4 s, p90 ~4.8 s, no invalid plans, tool accuracy 95%, no 503s. The local fallback is the user's choice
(`OLLAMA_MODEL`, default stays `llama3.1:8b`): `llama3.2:3b` answers in ~3-4 s when Groq is out of budget or
unreachable but gives more plans without actions; `llama3.1:8b` gives better plans but a fallback answer takes ~7 s
(p90 11.5 s). If Groq is unreachable, the first question loses at most ~4 s (`GROQ_DEADLINE_S`), then Groq is skipped
for 60 s. Ask questions at most every ~25 s to stay on Groq. If the network is not trusted,
`LLM_PROVIDER=ollama` with `llama3.2:3b` alone gives mean 3.6 s / max 8.3 s (weaker plans, see above). `llama3.1:8b` is now 7.4 s mean but still
has 9/42 answers over 10 s; keep it only if answer quality matters more than speed.
Before the demo: `ollama pull llama3.2:3b`, restart the gateway; `ollama stop llama3.2:3b` before heavy Unity work
(2.6 GB VRAM).

Not measured: answer quality by a human (only schema validity, tool accuracy, confidence), Unity `EvalBatchValidate`
on these runs, and the network in the classroom (in the spaced run a Groq connect timeout cost 10.5 s once; since then
a total deadline of 4 s per Groq call caps that loss, measured 2.3-4.0 s for unreachable / refused / silent Groq).
