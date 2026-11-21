"""Dense retriever: KB embeddings from a local Ollama embedding model, cached in rag/embeddings_cache.npz.

Embeds the KB once (then loaded from the cache while the model and the KB text are unchanged); a query costs one
embedding call. Never downloads anything: if Ollama or the model is missing, `available()` is False and the caller
falls back to BM25.

Env: RAG_MODE = auto (default: hybrid when the embedder is reachable) | hybrid (same, explicit) | bm25 (never use it)
     RAG_EMBED_MODEL (default nomic-embed-text), OLLAMA_URL (default http://127.0.0.1:11434).
"""
from __future__ import annotations

import hashlib
import os
import time
from pathlib import Path

import numpy as np

CACHE_PATH = Path(__file__).resolve().parent / "embeddings_cache.npz"
RETRY_AFTER_S = 60.0
TIMEOUT_S = 5.0
KEEP_ALIVE = "30m"  # keep the small embed model resident so queries do not pay a model reload
_SKIP_UNTIL = 0.0
_state: dict = {}  # {"key": str, "ids": list, "mat": ndarray}


def mode() -> str:
    m = os.environ.get("RAG_MODE", "auto").strip().lower()
    return m if m in ("auto", "hybrid", "bm25") else "auto"


def model_name() -> str:
    return os.environ.get("RAG_EMBED_MODEL", "nomic-embed-text").strip() or "nomic-embed-text"


def _url() -> str:
    return os.environ.get("OLLAMA_URL", "http://127.0.0.1:11434").rstrip("/")


def embed(texts: list[str], prefix: str = "") -> np.ndarray:
    """Embed texts with Ollama /api/embed. Raises on any failure. Rows are L2-normalised."""
    import httpx
    r = httpx.post(_url() + "/api/embed", json={"model": model_name(), "input": [prefix + t for t in texts], "keep_alive": KEEP_ALIVE},
                   timeout=TIMEOUT_S if len(texts) == 1 else 120.0)
    r.raise_for_status()
    mat = np.asarray(r.json()["embeddings"], dtype=np.float32)
    if mat.ndim != 2 or mat.shape[0] != len(texts):
        raise ValueError("unexpected embedding response")
    norms = np.linalg.norm(mat, axis=1, keepdims=True)
    return mat / np.where(norms == 0, 1, norms)


def _key(ids: list[str], bodies: list[str]) -> str:
    h = hashlib.sha256(model_name().encode())
    for i, b in zip(ids, bodies):
        h.update(i.encode())
        h.update(b.encode())
    return h.hexdigest()


def reset() -> None:
    global _SKIP_UNTIL
    _state.clear()
    _SKIP_UNTIL = 0.0


def _load(ids: list[str], bodies: list[str]):
    """Matrix for the KB: from the cache file if its key matches, else embed once and write the cache."""
    key = _key(ids, bodies)
    if _state.get("key") == key:
        return _state["mat"]
    mat = None
    try:
        with np.load(CACHE_PATH, allow_pickle=False) as z:
            if str(z["key"]) == key:
                mat = z["mat"]
    except Exception:
        mat = None
    if mat is None:
        mat = embed(bodies, "search_document: ")
        try:
            tmp = CACHE_PATH.with_name("embeddings_cache.npz.tmp.npz")
            np.savez(tmp, key=np.array(key), mat=mat)
            os.replace(tmp, CACHE_PATH)
        except Exception:
            pass  # cache is an optimisation only
    _state.update(key=key, ids=ids, mat=mat)
    return mat


def dense_scores(query: str, ids: list[str], bodies: list[str]):
    """Cosine similarity of the query to each KB doc (list aligned with ids), or None when unavailable."""
    global _SKIP_UNTIL
    if mode() == "bm25" or time.monotonic() < _SKIP_UNTIL:
        return None
    try:
        mat = _load(ids, bodies)
        q = embed([query], "search_query: ")[0]
        return (mat @ q).tolist()
    except Exception:
        _SKIP_UNTIL = time.monotonic() + RETRY_AFTER_S
        return None


def warm(ids: list[str], bodies: list[str]) -> bool:
    """Build/load the KB vectors now (startup). True if the dense path is usable."""
    return dense_scores("warm up", ids, bodies) is not None
