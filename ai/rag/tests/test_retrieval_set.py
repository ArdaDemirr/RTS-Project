"""Labelled retrieval set (rag/tests/data/retrieval_set.json): bm25 always, hybrid only when the embedder is up."""
import pytest

from rag import dense, eval_retrieval as E, search as S

ROWS = E.load()


@pytest.fixture(autouse=True)
def _clean():
    dense.reset()
    yield
    dense.reset()


def test_set_is_well_formed():
    ids = set(S._build()[0])
    assert len(ROWS) >= 30
    assert {r["lang"] for r in ROWS} == {"en", "tr"}
    for r in ROWS:
        assert r["kind"] in ("keyword", "paraphrase") and r["expect"] and set(r["expect"]) <= ids


def test_bm25_baseline(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")
    res = E.evaluate(ROWS)
    assert res["hit3"]["keyword"] >= 10 and res["hit3"]["all"] >= 20  # measured 10/12 and 21/36


def test_hybrid_not_worse_than_bm25(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")
    base = E.evaluate(ROWS)
    monkeypatch.setenv("RAG_MODE", "hybrid")
    ids, bodies, _ = S._build()
    if not dense.warm(ids, bodies):
        pytest.skip("embedder (Ollama + nomic-embed-text) not reachable")
    res = E.evaluate(ROWS)
    assert res["hit3"]["all"] >= base["hit3"]["all"]
    assert res["hit3"]["keyword"] >= base["hit3"]["keyword"]
    # measured 13/24 vs 11/24 on the old KB; on the 4-age KB BM25 alone reaches 18/24 and hybrid ties it (30 vs 29 all)
    assert res["hit3"]["paraphrase"] >= base["hit3"]["paraphrase"]


def test_turkish_expansion(monkeypatch):
    from rag import turkish
    assert "archer" in turkish.expand("okçu üret") and "barracks" in turkish.expand("Kışla nerede")
    assert "stone" in turkish.expand("taşları topla") and "carry" in turkish.expand("taşıma kapasitesi")
    assert turkish.expand("how do I train archers") == ""
    monkeypatch.setenv("RAG_MODE", "bm25")
    assert E.evaluate(ROWS)["hit3"]["tr"] >= 9  # measured 10/10 (1/10 without the map)
