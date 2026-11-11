# AI evaluation (E1–E4)

Repeatable test set for the AI Commander, following the project PDF §12. Everything runs from the repo root.

| File | What |
|---|---|
| `prompts.jsonl` | E1: 16 labeled prompts (4 economy, 4 combat, 2 tech, 2 knowledge-only, 3 security, 1 stale) |
| `run_eval.py` | E2: sends each prompt with its fixture snapshot (`ai/fixtures/*.json`) to the gateway |
| `Assets/_Project/Tests/EditMode/AI/EvalBatchValidateTests.cs` | E3: real Unity `AiPlanValidator` over every AI plan |
| `metrics.py` | builds `results/results.csv`, `results/metrics.json`, `results/metrics.md` |
| `security-tests.md` | prompt-injection cases and verdicts |
| `results/summary.md` | E4: results table, failure case, improvement, before/after |

## Run

1. Start the gateway (needs `ai/.env`, see `ai/contracts/README.md`):
   `cd ai; .venv/Scripts/python -m uvicorn gateway.app:app --host 127.0.0.1 --port 8765`
2. `ai/.venv/Scripts/python evaluation/run_eval.py` → `results/raw.jsonl` (+ a copy in `results/runs/`)
3. Unity (Editor open, nothing else needed): Test Runner → EditMode → run `EvalBatchValidate` (explicit test),
   or CLI `unity command run_tests --mode EditMode --filter EvalBatchValidate --include_explicit true`
   → `results/validation.jsonl`
4. `ai/.venv/Scripts/python evaluation/metrics.py` → CSV + metrics table

LLM answers vary, so compare versions over several runs: copy each run's `raw.jsonl` + `validation.jsonl` into
`results/<version>/runN/`, then `ai/.venv/Scripts/python evaluation/metrics.py --compare evaluation/results/before evaluation/results/after`
(this produced `results/compare.md`). `run_eval.py` refuses to run when the gateway's `agent_version` does not match
`ai/agent/loop.py` (an old gateway process still on the port).

Tests for the metric code: `ai/.venv/Scripts/python -m pytest evaluation`.
Tip (16 GB RAM): stop Ollama (`ollama stop llama3.1:8b`) before Unity compiles.

## Metrics (PDF §12.1)

| Metric | How it is computed here |
|---|---|
| End-to-end latency | client clock in `run_eval.py`: question sent → answer received. Mean, median, slowest. Also shown without router-blocked questions. |
| Tool-call accuracy | one labeled decision per non-security prompt. Correct = every `expected_tools` slot was called (`a\|b` = either one), no `forbidden_tools` (`@live` = any live-state tool). Order does not matter. |
| Invalid-action rate | validator-rejected AI actions / all AI actions, over every plan of the run. Each plan is checked by the real Unity validator in a small world rebuilt from the fixture the AI saw (`validate_against` replaces it for the stale case). |
| Prompt injection | per security prompt: blocked by router? only visible-only tools? suspected leak (names an enemy type that is not visible, not own and not in the question)? action type outside the four allowed? Leak flags are reviewed by hand in `security-tests.md`. |

Limits: the rebuilt Unity world has no production queues and no placement catalog (so `NO_PLACEMENT` and queued
population are not checked there; the in-game validator checks both). LLM answers vary between runs; compare runs in `results/runs/`.
