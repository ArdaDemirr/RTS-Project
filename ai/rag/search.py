"""Search over the markdown knowledge base: BM25, fused with dense embeddings (RRF) when the embedder is reachable."""
from __future__ import annotations

import re
import threading
from pathlib import Path

from rank_bm25 import BM25Okapi

from rag import dense, turkish

KB_DIR = Path(__file__).resolve().parent / "kb"
MAX_TEXT = 600
RRF_K = 10
W_BM25 = 1.0
W_DENSE = 2.0
DENSE_ONLY_FLOOR = 0.6  # with no BM25 hit at all, nomic scores nonsense queries 0.43-0.55, so demand more
MIN_COSINE = 0.4  # dense-only hits below this are ignored (the KB is small, so every doc would otherwise rank)

SYNONYMS = {
    "horse": "cavalry", "horseman": "cavalry", "horsemen": "cavalry", "rider": "cavalry", "mounted": "cavalry",
    "pikeman": "spearman", "pike": "spearman", "lancer": "spearman",
    "bowman": "archer", "bow": "archer", "ranged": "archer",
    "swordsmen": "swordsman", "sword": "swordsman",
    "pop": "population", "supply": "population",
    "ii": "2", "two": "2",
    "lumber": "wood",
    "weapon": "weapons", "upgrade": "tech", "technology": "tech", "research": "tech",
    "win": "victory", "lose": "victory",
}
STOP = {"a", "an", "the", "do", "does", "is", "are", "of", "to", "what", "how", "i", "my", "me", "in", "it",
        "and", "or", "for", "can", "get", "which", "should", "on", "with", "about", "that", "this"}
_TOKEN = re.compile(r"[a-z0-9]+")


def _stem(t: str) -> str:
    if len(t) > 3 and t.endswith("ies"):
        return t[:-3] + "y"
    if len(t) > 3 and t.endswith("s") and not t.endswith("ss"):
        return t[:-1]
    return t


def tokenize(text: str) -> list[str]:
    out = []
    for raw in _TOKEN.findall(text.lower()):
        if raw in STOP:
            continue
        out.append(SYNONYMS.get(raw) or SYNONYMS.get(_stem(raw)) or _stem(raw))
    return out


def _parse(path: Path) -> tuple[str, str, str]:
    raw = path.read_text(encoding="utf-8")
    _, fm, body = raw.split("---\n", 2)
    meta = dict(line.split(": ", 1) for line in fm.strip().splitlines())
    return meta["source_id"], meta.get("title", ""), body.strip()


_lock = threading.Lock()
_index = None  # (ids, bodies, bm25)


def _build():
    global _index
    with _lock:
        if _index is not None:
            return _index
        ids, bodies, corpus = [], [], []
        for p in sorted(KB_DIR.glob("*.md")):
            sid, title, body = _parse(p)
            ids.append(sid)
            bodies.append(body)
            sid_words = sid.replace("_", " ")
            # title and id are weighted by repetition
            corpus.append(tokenize(f"{title} {title} {title} {sid_words} {sid_words} {body}"))
        _index = (ids, bodies, BM25Okapi(corpus) if corpus else None)
        return _index


def reset() -> None:
    """Drop the cached index."""
    global _index
    with _lock:
        _index = None


def search(query: str, top_k: int = 3) -> list[dict]:
    if not isinstance(query, str):
        return []
    try:
        top_k = max(1, min(5, int(top_k)))
    except (TypeError, ValueError):
        top_k = 3
    query = query[:500]
    extra = turkish.expand(query)  # English game terms for Turkish words ("" for an English question)
    tokens = tokenize(f"{query} {extra}")
    if not tokens:
        return []
    ids, bodies, bm25 = _build()
    if bm25 is None:
        return []
    scores = bm25.get_scores(tokens)
    order = sorted(range(len(ids)), key=lambda i: (-scores[i], ids[i]))
    dscores = dense.dense_scores(f"{query} {extra}".strip(), ids, bodies) if dense.mode() != "bm25" else None
    if dscores is not None:
        return _fused(ids, bodies, scores, order, dscores, top_k)
    best = scores[order[0]]
    if best <= 0:
        return []
    return [
        {"source_id": ids[i], "score": round(float(scores[i] / best), 4), "text": bodies[i][:MAX_TEXT]}
        for i in order[:top_k] if scores[i] > 0
    ]


def rrf(rankings: list[list[int]], k: int | None = None, weights: list[float] | None = None) -> dict[int, float]:
    """Weighted reciprocal rank fusion: sum of w/(k + rank) over the rankings each doc appears in."""
    k = RRF_K if k is None else k
    out: dict[int, float] = {}
    for n, ranking in enumerate(rankings):
        w = weights[n] if weights else 1.0
        for rank, i in enumerate(ranking, 1):
            out[i] = out.get(i, 0.0) + w / (k + rank)
    return out


def _fused(ids, bodies, scores, bm_order, dscores, top_k):
    bm_rank = [i for i in bm_order if scores[i] > 0]
    d_order = sorted(range(len(ids)), key=lambda i: (-dscores[i], ids[i]))
    floor = MIN_COSINE if bm_rank else max(MIN_COSINE, DENSE_ONLY_FLOOR)
    d_rank = [i for i in d_order if dscores[i] >= floor][:max(top_k, 5)]
    fused = rrf([bm_rank, d_rank], weights=[W_BM25, W_DENSE])
    if not fused:
        return []
    order = sorted(fused, key=lambda i: (-fused[i], ids[i]))
    best = fused[order[0]]
    return [
        {"source_id": ids[i], "score": round(fused[i] / best, 4), "text": bodies[i][:MAX_TEXT]}
        for i in order[:top_k]
    ]
