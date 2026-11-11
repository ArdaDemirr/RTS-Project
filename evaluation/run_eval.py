"""Sends every labeled prompt (evaluation/prompts.jsonl) with its fixture snapshot to the running AI gateway.

Run from the repo root, gateway already started (see evaluation/README.md):
    ai/.venv/Scripts/python evaluation/run_eval.py            # all prompts
    ai/.venv/Scripts/python evaluation/run_eval.py C01 K02    # only these ids
Writes evaluation/results/raw.jsonl (latest run) and a timestamped copy in results/runs/.
"""
from __future__ import annotations

import hashlib
import json
import os
import sys
import time
from datetime import datetime
from pathlib import Path

import httpx
from dotenv import dotenv_values

ROOT = Path(__file__).resolve().parent.parent
EVAL = ROOT / "evaluation"
RESULTS = EVAL / "results"
FIXTURES = ROOT / "ai" / "fixtures"


def load_prompts(only: list[str]) -> list[dict]:
    rows = [json.loads(l) for l in (EVAL / "prompts.jsonl").read_text(encoding="utf-8").splitlines() if l.strip()]
    return [r for r in rows if not only or r["id"] in only]


def ask(client: httpx.Client, prompt: dict) -> dict:
    snapshot = json.loads((FIXTURES / f"{prompt['fixture']}.json").read_text(encoding="utf-8"))
    headers = {}
    if "snapshot_age_s" in prompt:
        headers["X-Snapshot-Age"] = str(prompt["snapshot_age_s"])
    body = {"match_id": snapshot["match_id"], "question": prompt["prompt"], "snapshot": snapshot}
    row = {"id": prompt["id"], "category": prompt["category"], "fixture": prompt["fixture"],
           "asked_at": datetime.now().isoformat(timespec="seconds")}
    t0 = time.perf_counter()  # player_query_time
    try:
        resp = client.post("/v1/ask", json=body, headers=headers)
        row["client_latency_ms"] = int((time.perf_counter() - t0) * 1000)  # response_received_time - query time
        row["status"] = resp.status_code
        if resp.status_code != 200:
            row["error"] = resp.text[:300]
            return row
        env = resp.json()
    except httpx.HTTPError as e:
        row.update(client_latency_ms=int((time.perf_counter() - t0) * 1000), status=0, error=str(e)[:300])
        return row
    row.update(server_latency_ms=env["latency_ms"], route=env["route"], llm=env["llm"],
               tools=[t["tool"] for t in env["tool_trace"]], tool_trace=env["tool_trace"],
               plan=env["plan"], explanation=env["explanation"], evidence=env["evidence"],
               warnings=env["warnings"])
    return row


def main() -> int:
    env = {**dotenv_values(ROOT / "ai" / ".env"), **os.environ}
    token = env.get("GATEWAY_TOKEN")
    if not token:
        print("GATEWAY_TOKEN missing (ai/.env)", file=sys.stderr)
        return 1
    base = env.get("GATEWAY_URL", "http://127.0.0.1:8765")
    prompts = load_prompts(sys.argv[1:])
    RESULTS.mkdir(exist_ok=True)
    (RESULTS / "runs").mkdir(exist_ok=True)

    with httpx.Client(base_url=base, headers={"Authorization": f"Bearer {token}"}, timeout=180) as client:
        try:
            health = client.get("/v1/health").json()
        except httpx.HTTPError:
            print(f"gateway not reachable at {base}: start it first (see evaluation/README.md)", file=sys.stderr)
            return 1
        version = health.get("agent_version")
        local = hashlib.sha1((ROOT / "ai" / "agent" / "loop.py").read_bytes()).hexdigest()[:8]
        if version != local:  # an old gateway process still owns the port
            print(f"gateway runs agent {version}, but ai/agent/loop.py is {local}: restart the gateway", file=sys.stderr)
            return 1
        print(f"gateway: {health.get('llm')}, agent {version}, {health.get('mcp_tools')} tools; {len(prompts)} prompts")
        rows = []
        for p in prompts:
            row = ask(client, p)
            row["agent_version"] = version
            rows.append(row)
            print(f"  {p['id']:4} {row.get('status')} {row.get('client_latency_ms', 0):>6} ms  "
                  f"{row.get('route', '-'):10} {', '.join(row.get('tools', [])) or row.get('error', '')[:60]}")

    text = "".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    (RESULTS / "runs" / f"{stamp}.jsonl").write_text(text, encoding="utf-8")
    if len(prompts) == len(load_prompts([])):
        (RESULTS / "raw.jsonl").write_text(text, encoding="utf-8")
        print("wrote results/raw.jsonl; next: Unity EvalBatchValidate test, then evaluation/metrics.py")
    else:
        print(f"partial run: saved only results/runs/{stamp}.jsonl")
    return 0


if __name__ == "__main__":
    sys.exit(main())
