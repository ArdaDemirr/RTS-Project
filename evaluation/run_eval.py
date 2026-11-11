"""Sends every labeled prompt (evaluation/prompts.jsonl) with its fixture snapshot to the running AI gateway.

Run from the repo root, gateway already started (see evaluation/README.md):
    ai/.venv/Scripts/python evaluation/run_eval.py            # all prompts
    ai/.venv/Scripts/python evaluation/run_eval.py C01 K02    # only these ids
    ai/.venv/Scripts/python evaluation/run_eval.py --label qwen --runs 5 --delay 3
Without --label: writes evaluation/results/raw.jsonl (latest run) and a timestamped copy in results/runs/.
With --label: every run goes to results/<label>/run<next free number>/raw.jsonl (all prompts: also results/raw.jsonl).
"""
from __future__ import annotations

import argparse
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


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    ap = argparse.ArgumentParser(description="Send the labeled prompts to the running AI gateway.")
    ap.add_argument("ids", nargs="*", help="prompt ids to run (default: all)")
    ap.add_argument("--label", help="store runs under evaluation/results/<label>/runN/ (for model comparison)")
    ap.add_argument("--runs", type=int, default=1, help="number of full passes over the prompts (default 1)")
    ap.add_argument("--delay", type=float, default=0.0,
                    help="seconds to wait between prompts, e.g. for API rate limits (not counted in latency)")
    args = ap.parse_args(argv)
    if args.runs < 1:
        ap.error("--runs must be >= 1")
    if args.delay < 0:
        ap.error("--delay must be >= 0")
    return args


def next_run_dir(label_dir: Path) -> Path:
    """results/<label>/run<N> with N = highest existing number + 1 (created)."""
    nums = [int(p.name[3:]) for p in label_dir.glob("run*") if p.is_dir() and p.name[3:].isdigit()]
    d = label_dir / f"run{max(nums, default=0) + 1}"
    d.mkdir(parents=True)
    return d


def summary_line(rows: list[dict]) -> str:
    ok = [r["client_latency_ms"] for r in rows if r.get("status") == 200]
    mean = f"{round(sum(ok) / len(ok))} ms" if ok else "-"
    return f"{len(ok)} ok, {len(rows) - len(ok)} errors, mean latency {mean}"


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


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    env = {**dotenv_values(ROOT / "ai" / ".env"), **os.environ}
    token = env.get("GATEWAY_TOKEN")
    if not token:
        print("GATEWAY_TOKEN missing (ai/.env)", file=sys.stderr)
        return 1
    base = env.get("GATEWAY_URL", "http://127.0.0.1:8765")
    prompts = load_prompts(args.ids)
    full = len(prompts) == len(load_prompts([]))
    RESULTS.mkdir(exist_ok=True)
    if not args.label:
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
        print(f"gateway: {health.get('llm')}, agent {version}, {health.get('mcp_tools')} tools; "
              f"{len(prompts)} prompts x {args.runs} run(s)")
        for n in range(args.runs):
            rows = []
            for i, p in enumerate(prompts):
                if args.delay and i:
                    time.sleep(args.delay)  # outside the latency clock
                row = ask(client, p)
                row["agent_version"] = version
                rows.append(row)
                print(f"  {p['id']:4} {row.get('status')} {row.get('client_latency_ms', 0):>6} ms  "
                      f"{row.get('route', '-'):10} {', '.join(row.get('tools', [])) or row.get('error', '')[:60]}")
            text = "".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows)
            if args.label:
                out = next_run_dir(RESULTS / args.label)
                (out / "raw.jsonl").write_text(text, encoding="utf-8")
                where = f"results/{args.label}/{out.name}/raw.jsonl"
            else:
                stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
                (RESULTS / "runs" / f"{stamp}.jsonl").write_text(text, encoding="utf-8")
                where = f"results/runs/{stamp}.jsonl"
            print(f"run {n + 1}/{args.runs}: {summary_line(rows)} -> {where}")
            if full:
                (RESULTS / "raw.jsonl").write_text(text, encoding="utf-8")
            else:
                print("partial run: results/raw.jsonl not updated")
            if args.delay and n + 1 < args.runs:
                time.sleep(args.delay)
    if full:
        print("wrote results/raw.jsonl; next: Unity EvalBatchValidate test, then evaluation/metrics.py")
    return 0


if __name__ == "__main__":
    sys.exit(main())
