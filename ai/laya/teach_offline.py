"""Offline teaching (teacher -> student): a local LLM labels generated states; validated answers go into the move book.

Run from ai/ (Ollama must be running):
    .venv/Scripts/python -m laya.teach_offline --n 1000                  # default model llama3.1:8b, resumable
    .venv/Scripts/python -m laya.teach_offline --n 1000 --model qwen2.5:7b
    .venv/Scripts/python -m laya.teach_offline --pilot                   # 30 states, llama3.1:8b vs qwen2.5:7b
    .venv/Scripts/python -m laya.teach_offline --n 5 --dry-run           # smoke: nothing written to the book

Each state is sent with its semantic situation, the legal options per head and the strategy principles; temperature 0,
JSON output. An answer is taught only if every option exists, is legal now (hard mask + phase soft mask) and passes
the sanity rules (e.g. no military production while the enemy army strength is 0 and the phase is
ENEMY_ARMY_DESTROYED / ARMY_ADVANTAGE). Rejects go to teach_rejects.jsonl. Progress is logged per state index in
teach_progress.jsonl, so a stopped run continues where it stopped (states are deterministic per seed).
"""
from __future__ import annotations

import argparse
import json
import time
from pathlib import Path
from typing import Any

import httpx

from agent.config import env
from agent.semantic import situation_line

from . import rules, states
from .heads import HEAD_NAMES, HEADS, Ctx, legal_mask, option_block, state_summary

HERE = Path(__file__).resolve().parent
PROGRESS = HERE / "teach_progress.jsonl"
REJECTS = HERE / "teach_rejects.jsonl"
PILOT_REPORT = HERE / "pilot_report.json"
DEFAULT_MODEL = "llama3.1:8b"
PILOT_MODELS = ("llama3.1:8b", "qwen2.5:7b")
TEACH_SEED = 2026
PILOT_SEED = 3030

PRINCIPLES = """Strategy principles:
- If the enemy army is destroyed (enemy strength 0), do not train more military units; grow the economy and press the advantage (ATTACK).
- If the base is under attack, defend first (DEFEND_BASE, or RETREAT when much weaker; workers may FLEE_TO_BASE).
- If there is a resource surplus and free territory, expand (BUILD_TOWER) and scout.
- Early game: train villagers, gather the scarcest resource, build houses before the population cap is reached.
- Workers help unfinished construction (BUILD) when there is any."""


def build_prompt(ctx: Ctx) -> str:
    mask = legal_mask(ctx)
    legal = {h: [o for o, ok in m.items() if ok] for h, m in mask.items()}
    lines = [
        "You teach a fast RTS decision memory. Pick ONE option per head for the state below.",
        situation_line(ctx.sem),
        "State summary: " + state_summary(ctx),
        PRINCIPLES,
        "Legal options per head (choose only from these):",
        *(f"- {h}: {', '.join(legal[h]) or 'none (use null)'}" for h in HEAD_NAMES),
        "Meaning: production = what to train/build next; workers = what idle workers do; army = what the army does.",
        'Reply with ONLY this JSON: {"production": "...", "workers": "...", "army": "...", '
        '"reasons": {"production": "...", "workers": "...", "army": "..."}} (each reason under 15 words, cite state fields).',
    ]
    return "\n".join(lines)


def ask_llm(prompt: str, model: str, timeout_s: float = 180.0) -> tuple[dict[str, Any] | None, str, float]:
    """Ollama /api/chat, temperature 0, JSON mode. Returns (parsed or None, raw text, seconds)."""
    url = env("OLLAMA_URL", "http://127.0.0.1:11434").rstrip("/") + "/api/chat"
    t0 = time.perf_counter()
    r = httpx.post(url, timeout=timeout_s, json={
        "model": model, "stream": False, "format": "json",
        "options": {"temperature": 0, "seed": 0, "num_predict": 250},
        "messages": [{"role": "user", "content": prompt}]})
    r.raise_for_status()
    text = r.json().get("message", {}).get("content", "")
    try:
        obj = json.loads(text)
    except ValueError:
        obj = None
    return (obj if isinstance(obj, dict) else None), text, time.perf_counter() - t0


def validate(ans: dict[str, Any] | None, ctx: Ctx) -> tuple[dict[str, str | None], dict[str, str]]:
    """Raise ValueError(reason) unless the answer is complete, known, legal and sane."""
    if ans is None:
        raise ValueError("not a JSON object")
    mask = legal_mask(ctx)
    heads: dict[str, str | None] = {}
    for h in HEAD_NAMES:
        v = ans.get(h)
        if v in (None, "", "null", "none") and not any(mask[h].values()):
            heads[h] = None
            continue
        if not isinstance(v, str):
            raise ValueError(f"{h}: missing")
        v = v.strip().upper().replace(" ", "_")
        if v not in HEADS[h]:
            raise ValueError(f"{h}: unknown option {v}")
        why = option_block(h, v, ctx)
        if why:
            raise ValueError(f"{h}={v}: {why}")
        heads[h] = v
    rs = ans.get("reasons") if isinstance(ans.get("reasons"), dict) else {}
    return heads, {h: str(rs.get(h, ""))[:200] for h in HEAD_NAMES}


def _append(path: Path, obj: dict[str, Any]) -> None:
    with open(path, "a", encoding="utf-8") as f:
        f.write(json.dumps(obj, ensure_ascii=False) + "\n")


def _done(model: str, seed: int) -> set[int]:
    if not PROGRESS.exists():
        return set()
    out = set()
    for line in PROGRESS.read_text(encoding="utf-8").splitlines():
        try:
            p = json.loads(line)
        except ValueError:
            continue
        if p.get("model") == model and p.get("seed") == seed:
            out.add(p["i"])
    return out


def teach(n: int, model: str, seed: int = TEACH_SEED, book_path: Path | None = None, dry_run: bool = False,
          log=print) -> dict[str, int]:
    from .runtime import DEFAULT_BOOK, load_book, make_example, save_book  # torch only needed here

    book_path = book_path or DEFAULT_BOOK
    done = set() if dry_run else _done(model, seed)
    stats = {"ok": 0, "reject": 0, "error": 0, "skipped": 0}
    for i, s in enumerate(states.generate(n, seed=seed)):
        if i in done:
            stats["skipped"] += 1
            continue
        ctx = Ctx(s)
        try:
            ans, raw, secs = ask_llm(build_prompt(ctx), model)
        except httpx.HTTPError as e:
            stats["error"] += 1
            log(f"[{i}] LLM error: {e}")
            if stats["error"] >= 3 and stats["ok"] == 0:
                log("giving up: the LLM is not reachable")
                break
            continue
        try:
            heads, reasons = validate(ans, ctx)
        except ValueError as e:
            stats["reject"] += 1
            log(f"[{i}] reject ({secs:.1f} s): {e}")
            if not dry_run:
                _append(REJECTS, {"i": i, "seed": seed, "model": model, "phase": ctx.sem["phase"], "reason": str(e),
                                  "raw": raw[:500]})
                _append(PROGRESS, {"i": i, "seed": seed, "model": model, "status": "reject"})
            continue
        stats["ok"] += 1
        log(f"[{i}] ok ({secs:.1f} s) phase={ctx.sem['phase']} -> {heads}")
        if not dry_run:
            book = load_book(book_path)
            book.append(make_example(s, heads, reasons, "llm", note=f"{model} teach #{i}", ctx=ctx))
            save_book(book_path, book)
            _append(PROGRESS, {"i": i, "seed": seed, "model": model, "status": "ok"})
    return stats


def pilot(models: tuple[str, ...] = PILOT_MODELS, n: int = 30, log=print) -> dict[str, Any]:
    """Validity, latency, agreement with the rule teacher and between the models on the same n states."""
    ss = states.generate(n, seed=PILOT_SEED)
    answers: dict[str, list[dict[str, str | None] | None]] = {m: [] for m in models}
    report: dict[str, Any] = {"states": n, "models": {}}
    for m in models:
        valid = 0
        secs_all = []
        reasons: dict[str, int] = {}
        agree_rule = {h: 0 for h in HEAD_NAMES}
        for s in ss:
            ctx = Ctx(s)
            try:
                ans, _, secs = ask_llm(build_prompt(ctx), m)
                secs_all.append(secs)
                heads, _ = validate(ans, ctx)
            except (ValueError, httpx.HTTPError) as e:
                key = str(e).split(":")[0][:60]
                reasons[key] = reasons.get(key, 0) + 1
                answers[m].append(None)
                continue
            valid += 1
            answers[m].append(heads)
            truth, _ = rules.decide(ctx)
            for h in HEAD_NAMES:
                agree_rule[h] += heads[h] == truth[h]
        report["models"][m] = {"valid": valid, "valid_rate": round(valid / n, 3),
                               "sec_median": round(sorted(secs_all)[len(secs_all) // 2], 2) if secs_all else None,
                               "agree_with_rule_teacher": {h: round(agree_rule[h] / max(valid, 1), 3) for h in HEAD_NAMES},
                               "reject_reasons": reasons}
        log(f"{m}: {report['models'][m]}")
    if len(models) == 2:
        a, b = (answers[m] for m in models)
        both = [(x, y) for x, y in zip(a, b) if x and y]
        report["agreement_between_models"] = {
            "both_valid": len(both),
            **{h: round(sum(x[h] == y[h] for x, y in both) / max(len(both), 1), 3) for h in HEAD_NAMES}}
    PILOT_REPORT.write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--n", type=int, default=1000, help="states to teach (indices 0..n-1 of the seed)")
    ap.add_argument("--model", default=DEFAULT_MODEL)
    ap.add_argument("--seed", type=int, default=TEACH_SEED)
    ap.add_argument("--book", type=Path, default=None, help="move book path (default ai/laya/move_book.json)")
    ap.add_argument("--dry-run", action="store_true", help="ask and validate only; write nothing")
    ap.add_argument("--pilot", action="store_true", help="compare llama3.1:8b and qwen2.5:7b on 30 states")
    a = ap.parse_args()
    if a.pilot:
        print(json.dumps(pilot(), indent=2))
    else:
        print(teach(a.n, a.model, a.seed, a.book, a.dry_run))


if __name__ == "__main__":
    main()
