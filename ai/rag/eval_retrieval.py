"""Retrieval evaluation over tests/data/retrieval_set.json. Run from ai/:  python -m rag.eval_retrieval [--sweep]"""
from __future__ import annotations

import json
import statistics
import sys
import time
from pathlib import Path

from rag import dense, search as S

DATA = Path(__file__).resolve().parent / "tests" / "data" / "retrieval_set.json"


def load() -> list[dict]:
    return json.loads(DATA.read_text(encoding="utf-8"))


def evaluate(rows=None, top_k: int = 3) -> dict:
    """hit@1 / hit@3 (all, keyword, paraphrase, tr, en subsets) with the current settings and RAG_MODE."""
    rows = rows or load()
    hits = {"all": [0, 0, 0], "keyword": [0, 0, 0], "paraphrase": [0, 0, 0], "tr": [0, 0, 0], "en": [0, 0, 0]}
    miss = []
    for r in rows:
        got = [x["source_id"] for x in S.search(r["q"], top_k)]
        h1 = bool(got[:1]) and got[0] in r["expect"]
        h3 = any(g in r["expect"] for g in got[:3])
        for key in ("all", r["kind"], r["lang"]):
            hits[key][0] += 1
            hits[key][1] += h1
            hits[key][2] += h3
        if not h3:
            miss.append((r["q"], got))
    return {"n": {k: v[0] for k, v in hits.items()}, "hit1": {k: v[1] for k, v in hits.items()},
            "hit3": {k: v[2] for k, v in hits.items()}, "miss": miss}


def fmt(res: dict) -> str:
    return " | ".join(f"{k} {res['hit1'][k]}/{res['n'][k]} @1, {res['hit3'][k]}/{res['n'][k]} @3" for k in res["n"])


if __name__ == "__main__":
    import os
    rows = load()
    os.environ["RAG_MODE"] = "bm25"
    print("bm25   :", fmt(evaluate(rows)))
    os.environ["RAG_MODE"] = "hybrid"
    dense.reset()
    t = time.perf_counter()
    ids, bodies, _ = S._build()
    ok = dense.warm(ids, bodies)
    print("embedder reachable:", ok, "warm %.2fs" % (time.perf_counter() - t))
    print("hybrid :", fmt(evaluate(rows)))
    if "--sweep" in sys.argv:
        # memoise query vectors so the sweep costs one embed per question
        real, memo = dense.embed, {}
        def cached(texts, prefix=""):
            key = (tuple(texts), prefix)
            if key not in memo:
                memo[key] = real(texts, prefix)
            return memo[key]
        dense.embed = cached
        evaluate(rows)
        out = []
        for k in (5, 10, 20, 60):
            for floor in (0.0, 0.4, 0.5, 0.55, 0.6, 0.65):
                for wd in (0.5, 1.0, 1.5, 2.0, 3.0):
                    S.RRF_K, S.MIN_COSINE, S.W_DENSE = k, floor, wd
                    r = evaluate(rows)
                    out.append((r["hit3"]["all"], r["hit3"]["keyword"], r["hit1"]["all"], k, floor, wd))
        out.sort(reverse=True)
        for o in out[:15]:
            print("hit3 all %d kw %d | hit1 %d | k=%s floor=%s w_dense=%s" % o)
