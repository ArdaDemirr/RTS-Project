"""Answer-time table for evaluation/results/answer-time.md (one column per results folder).

Run from the repo root:
    ai/.venv/Scripts/python evaluation/answer_time.py evaluation/results/answer-time-llama31 evaluation/results/answer-time-llama32 ...
Each folder holds run*/raw.jsonl from run_eval.py --label. Optional <folder>/*.log (the gateway's stderr, warm-up lines are skipped) adds
LLM tokens per answer and Groq budget-low / 429 counts.

Definitions (same rules as latency.md): latency over non-blocked answers (router-blocked questions answer in ~5 ms and
are left out); tool accuracy uses metrics.tool_decision, but a call counts only when its status is OK (a failed call
is wrong); invalid plan = the model gave no schema-valid ActionPlan; confidence-0 = non-blocked plan with confidence 0;
model calls = tool calls in tool_trace (prefetch is off, every call is model-chosen); fallback share = non-blocked
answers whose `llm` is Ollama when Groq was the first provider.
"""
from __future__ import annotations

import json
import re
import statistics
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from metrics import read_jsonl, tool_decision  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
PROMPTS = {p["id"]: p for p in read_jsonl(ROOT / "evaluation" / "prompts.jsonl")}
_LOG_RE = re.compile(r"agent\.llm:(\S+) [\d.]+s prompt=(\d+) cached=(\S+) completion=(\d+)")


def p90(vals: list[float]) -> float:
    s = sorted(vals)
    return s[min(len(s) - 1, int(round(0.9 * (len(s) - 1))))]


def summarize(folder: Path) -> dict:
    rows = []
    logs = []
    for run in sorted(folder.glob("run*")):
        rows += read_jsonl(run / "raw.jsonl")
    for log in sorted(folder.glob("*.log")):  # gateway stderr of the whole configuration
        logs.append(log.read_text(encoding="utf-8", errors="replace"))
    answered = [r for r in rows if r.get("status") == 200]
    live = [r for r in answered if r.get("route") != "blocked"]
    lat = [r["client_latency_ms"] / 1000 for r in live]
    labeled = [r for r in answered if PROMPTS[r["id"]]["category"] != "security"]
    ok_tools = 0
    for r in labeled:
        ok = [t["tool"] for t in r.get("tool_trace", []) if t["status"] == "OK"]
        bad = [t for t in r.get("tool_trace", []) if t["status"] != "OK"]
        good, _ = tool_decision(PROMPTS[r["id"]], ok)
        ok_tools += good and not bad
    invalid = sum(any("did not return a valid ActionPlan" in w for w in r.get("warnings", [])) for r in live)
    conf0 = sum(r["plan"]["confidence"] == 0 for r in live)
    calls = sum(len(r.get("tool_trace", [])) for r in live)
    errors = sum(t["status"] != "OK" for r in live for t in r.get("tool_trace", []))
    llms: dict[str, int] = {}
    for r in live:
        llms[r.get("llm", "?")] = llms.get(r.get("llm", "?"), 0) + 1
    groq_first = any(k.startswith("groq") for k in llms)
    fallback = sum(v for k, v in llms.items() if k.startswith("ollama")) if groq_first else None
    out = {"folder": folder.name, "n": len(rows), "failed": len(rows) - len(answered), "live": len(live),
           "mean": statistics.mean(lat), "median": statistics.median(lat), "p90": p90(lat), "max": max(lat),
           "over10": sum(x > 10 for x in lat), "invalid": invalid, "conf0": conf0,
           "tool_ok": ok_tools, "tool_n": len(labeled), "calls": calls / len(live), "tool_errors": errors,
           "llms": llms, "fallback": fallback,
           "actions": sum(len(r["plan"]["actions"]) for r in live)}
    if logs:
        text = "\n".join(logs)
        toks = [(m.group(1), int(m.group(2)), 0 if m.group(3) == "None" else int(m.group(3)), int(m.group(4)))
                for m in _LOG_RE.finditer(text)]
        groq = [t for t in toks if t[0].startswith("groq")]
        if groq:
            # Groq charges uncached prompt + completion against tokens-per-minute
            out["groq_charge_per_answer"] = sum(p - c + o for _, p, c, o in groq) / max(1, llms_count(llms, "groq"))
            out["groq_calls_per_answer"] = len(groq) / max(1, llms_count(llms, "groq"))
        out["llm_calls_per_answer"] = len([t for t in toks]) / len(live)
        out["budget_low"] = text.count("token budget low") + text.count("per question; this question uses")
        out["http429"] = text.count("HTTP 429")
    return out


def llms_count(llms: dict[str, int], prefix: str) -> int:
    return sum(v for k, v in llms.items() if k.startswith(prefix))


def table(cols: list[dict]) -> str:
    def row(name, fn):
        return f"| {name} | " + " | ".join(fn(c) for c in cols) + " |"
    lines = ["| Metric | " + " | ".join(c["folder"] for c in cols) + " |",
             "|---|" + "---|" * len(cols),
             row("Answers (non-blocked) / failed requests", lambda c: f"{c['live']} / {c['failed']}"),
             row("Mean", lambda c: f"{c['mean']:.2f} s"),
             row("Median", lambda c: f"{c['median']:.2f} s"),
             row("p90", lambda c: f"{c['p90']:.2f} s"),
             row("Max", lambda c: f"{c['max']:.2f} s"),
             row("Answers over 10 s", lambda c: str(c["over10"])),
             row("Invalid plans", lambda c: f"{c['invalid']}/{c['live']}"),
             row("Confidence-0 plans", lambda c: f"{c['conf0']}/{c['live']}"),
             row("Tool accuracy (errors = wrong)", lambda c: f"{c['tool_ok']}/{c['tool_n']} ({100 * c['tool_ok'] / c['tool_n']:.0f}%)"),
             row("Model-chosen tool calls per answer", lambda c: f"{c['calls']:.2f}"),
             row("Failed tool calls", lambda c: str(c["tool_errors"])),
             row("Plan actions in total", lambda c: str(c["actions"])),
             row("Answered by Ollama (fallback share)",
                 lambda c: "-" if c["fallback"] is None else f"{c['fallback']}/{c['live']} ({100 * c['fallback'] / c['live']:.0f}%)"),
             row("LLM calls per answer", lambda c: f"{c['llm_calls_per_answer']:.2f}" if "llm_calls_per_answer" in c else "-"),
             row("Groq tokens charged per Groq answer", lambda c: f"{c['groq_charge_per_answer']:.0f}" if "groq_charge_per_answer" in c else "-"),
             row("Groq budget-low skips / HTTP 429", lambda c: f"{c['budget_low']} / {c['http429']}" if "budget_low" in c else "-")]
    return "\n".join(lines)


if __name__ == "__main__":
    cols = [summarize(Path(a)) for a in sys.argv[1:]]
    print(table(cols))
    for c in cols:
        print(c["folder"], c["llms"])
