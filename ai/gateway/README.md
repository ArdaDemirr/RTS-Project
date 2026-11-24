# ai/gateway: HTTP gateway (FastAPI)

Implements `contracts/README.md`: `GET /v1/health`, `POST /v1/ask`, `POST /v1/decision`, `POST /v1/laya`, `POST /v1/laya/teach`.

## Run (from `ai/`)
    .venv/Scripts/python -m uvicorn gateway.app:app --host 127.0.0.1 --port 8765

At startup it sends one tiny request to warm the local model (`GATEWAY_WARMUP=0` turns this off).
A cold llama3.1 load can take more than 30 s.

## Env
| Var | Meaning |
|---|---|
| `GATEWAY_TOKEN` | Bearer token for `/v1/ask`, `/v1/decision`, `/v1/laya` and `/v1/laya/teach`. If it is unset, every request is refused (401). |
| `LLM_PROVIDER`, `OLLAMA_*`, `GROQ_*`, `ROUTER` | see `agent/README.md` |
| `AGENT_TIMEOUT_S` | default 45, then 504 |
| `RTS_RUNTIME_DIR` | where `session_<match_id>.json` is written (default `runtime`) |
| `GATEWAY_LOG_FILE` | JSON-lines log (default `logs/gateway.jsonl`). It holds the question, route, tools, latency, plan validity and warnings, never tokens or the snapshot. |

## Laya endpoints (token required)
- `POST /v1/laya` body `{"match_id"?: str, "question"?: str (accepted, unused), "snapshot": Snapshot}` returns
  `{heads, reasons, confidence, head_confidence, novelty, confident, phase, plan, neighbors, legal, book_size, ms}`.
- `POST /v1/laya/teach` body `{"match_id"?: str, "snapshot": Snapshot, "heads": {head: option|null}, "note"?: str (max 300)}`
  returns `{ok, book_size, example}`; 422 for an unknown or currently illegal option.
- Both return 503 (`laya unavailable: ...`) when torch or `laya/laya.pt` is missing; install torch with `scripts\setup-ai.ps1`.
  `LAYA_ENABLED=0` also turns off the neighbor hint that `/v1/ask` adds. Details: `laya/README.md`.

## Behaviour
- 401 bad or missing token; 422 invalid body or snapshot (validated against `snapshot.schema.json`); 503 no
  LLM reachable; 504 agent timeout.
- The `match_id` is sanitised (`[A-Za-z0-9_-]`, 64 chars) before it names the session file, which is written atomically.
- Header `X-Snapshot-Age: <seconds>` above 10 adds the warning "Snapshot is N s old" and halves the confidence.
- A blocked route answers immediately with an empty plan and a refusal warning. No LLM call, no tools.

## curl example (Git Bash, from `ai/`)
    python -c "import json;print(json.dumps({'match_id':'RoomA-P1','question':'Enemy cavalry is in the east. Can I defend without delaying my Age II research?','snapshot':json.load(open('contracts/snapshot.example.json'))}))" > /tmp/ask.json
    curl -s -X POST http://127.0.0.1:8765/v1/ask -H "Authorization: Bearer $GATEWAY_TOKEN" \
         -H "Content-Type: application/json" --data @/tmp/ask.json
    curl -s http://127.0.0.1:8765/v1/health
