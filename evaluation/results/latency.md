# AI Commander latency: keep-alive, warm-up, tool prefetch (branch feat/ai-latency)

Model: `llama3.1:8b` via Ollama (RTX 4060 Laptop, 8 GB VRAM, 100% GPU, context 4096), `LLM_PROVIDER=ollama`.
Unity Editor was open during all runs. The set is the same 16 prompts (`evaluation/prompts.jsonl`), 3 runs each.
Every run is cold: `ollama stop llama3.1:8b`, a fresh gateway, and the eval starts as soon as `/v1/health` answers,
so the first question races the gateway warm-up while the model loads.

- `latency-before/`: agent `098ef07d` (main before this work).
- `latency-after-v1/`: first prefetch attempt (prefetched results sent as tool messages). It regressed; see below.
- `latency-after/`: prefetch ON (`AGENT_PREFETCH=1`), prefetched results inside the user message.
- `latency-final/`: **shipped defaults, prefetch OFF.** Uses `OLLAMA_KEEP_ALIVE=30m`, `OLLAMA_MAX_TOKENS=1024`, warm-up
  with the real system prompt, string tool arguments parsed back into lists, and a flat single item accepted by
  `estimate_plan_cost`.

Tool accuracy follows the `metrics.py` rule (every expected slot hit, no forbidden tool), but **a call counts only
when its status is OK**. "Model-chosen" leaves out prefetched calls (`"origin": "prefetch"` in `tool_trace`).
Confidence-0 plans leave out the router-blocked questions. "Warm" latency leaves out the first question of each run.

| Metric (48 answers each) | before | prefetch on (after) | **final (prefetch off)** |
|---|---|---|---|
| Mean latency (non-blocked) | 8.78 s | 7.77 s | 9.40 s |
| Median | 8.57 s | 7.29 s | 9.10 s |
| p90 | 14.19 s | 14.09 s | 14.66 s |
| Warm only: mean / median | 8.51 / 8.41 s | 7.73 / 7.00 s | 8.98 / 8.79 s |
| First question after start (T01, per run) | 13.3 / 13.5 / 9.6 (12.2 s) | 8.8 / 7.6 / 8.6 (8.3 s) | 11.4 / 12.9 / 20.4 (14.9 s) |
| Question after 6 min idle (T02; warm T02 ~6 s) | 12.6 s (keep_alive 5m, model reloaded) | 5.5 s (keep_alive 30m) | 4.6 s (keep_alive 30m, model still loaded) |
| Tool accuracy, OK calls incl. prefetch | 35/39 (90%) | 36/39 (92%) | 38/39 (97%) |
| Tool accuracy, OK model-chosen calls only | 35/39 (90%) | 21/39 (54%) | 38/39 (97%) |
| `estimate_plan_cost` calls OK | 10/16 | 19/21 | 14/14 |
| Invalid plans | 2/48 | 1/48 | 3/48 |
| Confidence-0 plans | 5/48 | 1/48 | 3/48 |
| Plan actions in total | 19 | 30 | 16 |
| Tool calls per answer: model-chosen / prefetched | 1.92 / 0 | 1.75 / 0.69 | 2.04 / 0 |
| Errors (non-200) | 0 | 0 | 0 |

(after-v1, which regressed: mean 6.77 s, `estimate_plan_cost` 0/17 OK, confidence-0 18/48, model-chosen accuracy 44%.)
Unity `EvalBatchValidate` (invalid-action rate) was not run for these folders (no Unity in this task).

## Which gain comes from what (honest reading)

- **Warm model (keep_alive 30m): the real gain, and the one that is kept.** A question asked after a pause no longer
  pays a reload. With the old 5 min default, a question after 6 min idle took 12.6 s, and 5.5 s with 30m. In a match
  the player usually asks after more than 5 minutes, so this is the "first question ~17 s" case from the demo.
- **Warm-up at gateway start:** loads the model in the background. In this cold protocol the first question arrives
  while the model is still loading, so it shows load-time noise, not a gain. The model load itself took 5-24 s
  between runs (run 3 of final: warm-up call 24.1 s with Unity open and ~3 GB RAM free).
- **Prefetch: the only thing that cut warm latency** (warm mean 8.5 → 7.7 s, median 8.4 → 7.0 s), because it
  saves LLM turns. It is OFF by default because the rubric wants the LLM to choose its tools; with it off, warm
  latency is about the same as before (8.98 vs 8.51 s mean, within run-to-run noise). `AGENT_PREFETCH=1` turns it on.
- **Quality fixes (string args, flat estimate item, schema placement):** `estimate_plan_cost` now succeeds every
  time (14/14, before 10/16), and model-chosen tool accuracy goes from 90% to 97%. They do not change speed.

## The after-v1 regression and its fix

Ollama's llama3.1 chat template shows the tool schemas only when a **user** message is the last message
(`ollama show llama3.1:8b --template`). after-v1 put the prefetched results as tool messages after the question,
so the model never saw the `estimate_plan_cost` schema. It guessed plan-style arguments (`{"unit_type": "archer",
"count": 3}`), every call failed, and confidence dropped to 0. The fix:
1. Prefetched results now go inside the user message.
2. Tool arguments sent as strings are parsed back into lists. This covers JSON and Python-literal strings like
   `"[{'kind': 'unit', ...}]"`, handled with `json`/`ast.literal_eval`, which never executes anything.
3. `estimate_plan_cost` also accepts one flat item (`unit_type` / `building_type` / `tech_id` + `count`). Garbage
   still fails: unknown ids, two kinds at once, or no item.

The template also hides the schemas after the first tool turn when prefetch is off; that was already the case before.

## Where the time goes (per LLM call, gateway log `agent.llm`)

A tool-call turn costs about 0.6-2 s and the final JSON answer 2-6 s (~40 tokens/s, 100-250 tokens). The prompt is
~1-2k tokens and mostly comes from Ollama's prompt cache. MCP server start for a new match costs ~2.1 s, once per
match. One tool call takes 5-10 ms. With prefetch on, the prefetched tools run **one after another**: `gather` is
used, but the MCP connection holds a lock. At 5-10 ms each, that costs nothing noticeable.
