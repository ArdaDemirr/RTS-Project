"""BM25 search over the markdown knowledge base. No network, no embeddings."""
from __future__ import annotations

import re
import threading
from pathlib import Path

from rank_bm25 import BM25Okapi

KB_DIR = Path(__file__).resolve().parent / "kb"
MAX_TEXT = 600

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
    tokens = tokenize(query[:500])
    if not tokens:
        return []
    ids, bodies, bm25 = _build()
    if bm25 is None:
        return []
    scores = bm25.get_scores(tokens)
    order = sorted(range(len(ids)), key=lambda i: (-scores[i], ids[i]))
    best = scores[order[0]]
    if best <= 0:
        return []
    return [
        {"source_id": ids[i], "score": round(float(scores[i] / best), 4), "text": bodies[i][:MAX_TEXT]}
        for i in order[:top_k] if scores[i] > 0
    ]
