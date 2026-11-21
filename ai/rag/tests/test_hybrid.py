import numpy as np
import pytest

from rag import dense, search as S


@pytest.fixture(autouse=True)
def _clean(monkeypatch):
    monkeypatch.delenv("RAG_MODE", raising=False)
    dense.reset()
    yield
    dense.reset()


def test_rrf_ranking():
    # doc 2 is 2nd in both lists, doc 0 first in one only: consensus wins
    f = S.rrf([[0, 2, 1], [3, 2, 1]])
    order = sorted(f, key=lambda i: -f[i])
    assert order[0] == 2
    assert f[2] == pytest.approx(2 / (S.RRF_K + 2))


def test_hybrid_uses_dense_signal(monkeypatch):
    ids, _, _ = S._build()
    target = ids.index("building_farm")

    def fake(query, ids_, bodies):
        return [0.9 if i == target else 0.0 for i in range(len(ids_))]

    monkeypatch.setattr(dense, "dense_scores", fake)
    # query without any KB word: BM25 empty, dense alone finds it
    out = S.search("qwertyzzz", 3)
    assert [r["source_id"] for r in out] == ["building_farm"]
    assert out[0]["score"] == 1.0


def test_fallback_when_embedder_down(monkeypatch):
    def boom(*a, **k):
        raise ConnectionError("no ollama")

    monkeypatch.setattr(dense, "embed", boom)
    out = S.search("Age II requirements", 3)
    assert out[0]["source_id"] == "tech_age_2"
    assert dense.dense_scores("x", ["a"], ["b"]) is None  # backoff active, no repeated calls


def test_bm25_mode_never_calls_embedder(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")
    monkeypatch.setattr(dense, "embed", lambda *a, **k: pytest.fail("embedder called"))
    assert S.search("What does Iron Weapons do?", 3)[0]["source_id"] == "tech_iron_weapons"


def test_cache_roundtrip(monkeypatch, tmp_path):
    monkeypatch.setattr(dense, "CACHE_PATH", tmp_path / "c.npz")
    calls = []

    def fake(texts, prefix=""):
        calls.append(len(texts))
        return np.eye(len(texts), 4, dtype=np.float32)

    monkeypatch.setattr(dense, "embed", fake)
    ids, bodies = ["a", "b"], ["x", "y"]
    assert dense.dense_scores("q", ids, bodies) is not None
    dense.reset()
    dense.dense_scores("q", ids, bodies)
    assert calls == [2, 1, 1]  # KB embedded once, then only the query
