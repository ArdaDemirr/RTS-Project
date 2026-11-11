# ai/gateway: HTTP gateway (FastAPI)

Implements `contracts/README.md`: `GET /v1/health`, `POST /v1/ask`, `POST /v1/decision`.

## Run (from `ai/`)
    .venv/Scripts/python -m uvicorn gateway.app:app --host 127.0.0.1 --port 8765

At startup it sends one tiny request to warm the local model (`GATEWAY_WARMUP=0` turns this off).
A cold llama3.1 load can take more than 30 s.

## Env
| Var | Meaning |
|---|---|
| `GATEWAY_TOKEN` | Bearer token for `/v1/ask` and `/v1/decision`. If it is unset, every request is refused (401). |
| `LLM_PROVIDER`, `OLLAMA_*`, `GROQ_*`, `ROUTER` | see `agent/README.md` |
| `AGENT_TIMEOUT_S` | default 45, then 504 |
| `RTS_RUNTIME_DIR` | where `session_<match_id>.json` is written (default `runtime`) |
| `GATEWAY_LOG_FILE` | JSON-lines log (default `logs/gateway.jsonl`). It holds the question, route, tools, latency, plan validity and warnings, never tokens or the snapshot. |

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
