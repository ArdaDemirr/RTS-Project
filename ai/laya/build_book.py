"""Bootstrap move book: N generated states labelled by the rule teacher (source "rule").

Run from ai/:  .venv/Scripts/python -m laya.build_book [--n 1000] [--seed 101]
Keeps every non-rule example (llm / human) already in the book; only the rule examples are regenerated.
"""
from __future__ import annotations

import argparse
from pathlib import Path

from . import rules, states
from .heads import Ctx
from .runtime import DEFAULT_BOOK, load_book, make_example, save_book


def build(n: int = 1000, seed: int = 101, path: Path = DEFAULT_BOOK) -> list[dict]:
    kept = [e for e in load_book(path) if e.get("source") != "rule"]
    rule_ex = []
    for s in states.generate(n, seed=seed):
        ctx = Ctx(s)
        heads, reasons = rules.decide(ctx)
        rule_ex.append(make_example(s, heads, reasons, "rule", ctx=ctx))
    book = rule_ex + kept
    save_book(path, book)
    return book


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--n", type=int, default=1000)
    ap.add_argument("--seed", type=int, default=101)
    ap.add_argument("--out", type=Path, default=DEFAULT_BOOK)
    a = ap.parse_args()
    book = build(a.n, a.seed, a.out)
    by: dict[str, int] = {}
    for e in book:
        by[e.get("source", "?")] = by.get(e.get("source", "?"), 0) + 1
    print(f"wrote {len(book)} examples to {a.out}: {by}")


if __name__ == "__main__":
    main()
