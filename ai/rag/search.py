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
MIN_RAW_SNIPPET = 6.0  # BM25 score below which no rule is injected (measured: real matches 7-25, noise 0-4)
W_DENSE_TR = 0.5  # Turkish question with expanded game terms
DENSE_ONLY_FLOOR = 0.6  # with no BM25 hit at all, nomic scores nonsense queries 0.43-0.55, so demand more
MIN_COSINE = 0.4
NAMED_BOOST = 0.5  # a doc whose unit / building / tech the question names gets this share of the best BM25 score
W_NAMED = 1.0  # ... and, with embeddings, its own RRF ranking  # dense-only hits below this are ignored (the KB is small, so every doc would otherwise rank)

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
    "chatgpt": "llm", "gpt": "llm", "ai": "laya",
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
            corpus.append(tokenize(turkish.fold(f"{title} {title} {title} {sid_words} {sid_words} {body}")))
        _index = (ids, bodies, BM25Okapi(corpus) if corpus else None)
        return _index


def reset() -> None:
    """Drop the cached index."""
    global _index
    with _lock:
        _index = None


def search(query: str, top_k: int = 3, dense_ok: bool = True, min_raw: float = 0.0) -> list[dict]:
    """min_raw: with BM25 only, no hits unless the best raw BM25 score reaches it (a weak match is noise)."""
    if not isinstance(query, str):
        return []
    try:
        top_k = max(1, min(5, int(top_k)))
    except (TypeError, ValueError):
        top_k = 3
    query = query[:500]
    extra = turkish.expand(query)  # English game terms for Turkish words ("" for an English question)
    # folded (ç->c, ğ->g, ı->i ...) so a Turkish word stays one token instead of ASCII fragments ("çağa" -> "caga",
    # not "a"), which used to match random Turkish fragments in the docs
    # the game terms found for Turkish words count twice: the raw Turkish words mostly match the few Turkish
    # descriptions in the docs ("karşı" in a worker tech), not the rule that answers the question
    tokens = tokenize(f"{turkish.fold(query)} {extra} {extra}")
    # an amount in the question ("900 yemek") is not a search term: it matched stat numbers (Wall: 900 HP)
    tokens = [t for t in tokens if not (t.isdigit() and len(t) >= 3)]
    if not tokens:
        return []
    ids, bodies, bm25 = _build()
    if bm25 is None:
        return []
    scores = bm25.get_scores(tokens)
    named = named_docs(query, ids)
    if named and max(scores) > 0:
        # entity linking: "Okçu nedir?" is about the Archer doc, not about every "Archer Armor" tech that shares words
        top = max(scores)
        for i in named:
            scores[i] += NAMED_BOOST * top
    order = sorted(range(len(ids)), key=lambda i: (-scores[i], ids[i]))
    dscores = dense.dense_scores(f"{query} {extra}".strip(), ids, bodies) if dense_ok and dense.mode() != "bm25" else None
    if dscores is not None:
        # the embedder is English-centric: on a Turkish question with game terms found (extra), BM25 over the
        # expanded terms is the better ranker, so the dense side only breaks ties there
        return _fused(ids, bodies, scores, order, dscores, top_k, W_DENSE_TR if extra else W_DENSE, named)
    best = scores[order[0]]
    if best <= 0 or best < min_raw:
        return []
    return [
        {"source_id": ids[i], "score": round(float(scores[i] / best), 4), "text": bodies[i][:MAX_TEXT]}
        for i in order[:top_k] if scores[i] > 0
    ]


_SENT = re.compile(r"(?<=[.!?])\s+|\n+")


def focus(body: str, query_tokens: set[str], max_chars: int) -> str:
    """The part of a KB doc that answers the query: its first sentence (what the doc is about) plus the sentences
    that share the most terms with the query, kept in document order, within max_chars."""
    sents = [s.strip() for s in _SENT.split(body) if s.strip()]
    if not sents or len(body) <= max_chars:
        return body[:max_chars]
    scored = sorted(range(1, len(sents)), key=lambda i: (-len(set(tokenize(sents[i])) & query_tokens), i))
    keep, used = {0}, len(sents[0])
    for i in scored:
        if used + len(sents[i]) + 1 > max_chars:
            continue
        keep.add(i)
        used += len(sents[i]) + 1
    return " ".join(sents[i] for i in sorted(keep))


def snippets(query: str, top_k: int = 3, max_chars: int = 500, dense_ok: bool = False) -> list[dict]:
    """search() with each hit cut to the sentences relevant to the query (for the agent's first message).
    BM25 only by default: no embedding call on every question (the embed model would compete with the LLM for VRAM),
    and BM25 over the Turkish expansion ranks Turkish questions better than the English-centric embedder."""
    hits = search(query, top_k, dense_ok, MIN_RAW_SNIPPET)
    if not hits:
        return []
    ids, bodies, _ = _build()
    full = dict(zip(ids, bodies))
    qt = set(tokenize(f"{query} {turkish.expand(query)}"))
    return [{**h, "text": focus(full[h["source_id"]], qt, max_chars)} for h in hits]


def rrf(rankings: list[list[int]], k: int | None = None, weights: list[float] | None = None) -> dict[int, float]:
    """Weighted reciprocal rank fusion: sum of w/(k + rank) over the rankings each doc appears in."""
    k = RRF_K if k is None else k
    out: dict[int, float] = {}
    for n, ranking in enumerate(rankings):
        w = weights[n] if weights else 1.0
        for rank, i in enumerate(ranking, 1):
            out[i] = out.get(i, 0.0) + w / (k + rank)
    return out


def named_docs(query: str, ids: list[str]) -> list[int]:
    """Indexes of the unit / building / tech docs whose thing the query names (Turkish UI name, alias or English
    name, with suffixes: "Ahır'da", "Demirhane"), in the order named."""
    from rag.names_tr import mentions
    pos = {sid: n for n, sid in enumerate(ids)}
    out = []
    for _, _, i in mentions(query):
        for kind in ("unit", "building", "tech"):
            n = pos.get(f"{kind}_{i}")
            if n is not None and n not in out:
                out.append(n)
    return out


def _fused(ids, bodies, scores, bm_order, dscores, top_k, w_dense=W_DENSE, named=()):
    bm_rank = [i for i in bm_order if scores[i] > 0]
    d_order = sorted(range(len(ids)), key=lambda i: (-dscores[i], ids[i]))
    floor = MIN_COSINE if bm_rank else max(MIN_COSINE, DENSE_ONLY_FLOOR)
    d_rank = [i for i in d_order if dscores[i] >= floor][:max(top_k, 5)]
    fused = rrf([bm_rank, d_rank, list(named)], weights=[W_BM25, w_dense, W_NAMED])
    if not fused:
        return []
    order = sorted(fused, key=lambda i: (-fused[i], ids[i]))
    best = fused[order[0]]
    return [
        {"source_id": ids[i], "score": round(fused[i] / best, 4), "text": bodies[i][:MAX_TEXT]}
        for i in order[:top_k]
    ]
