import pytest

from gateway import app as gw
from rag import dense, search as S


@pytest.fixture(autouse=True)
def _clean(monkeypatch):
    monkeypatch.delenv("RAG_MODE", raising=False)
    dense.reset()
    yield
    dense.reset()


def _run(monkeypatch, calls):
    monkeypatch.setattr(dense, "warm", lambda ids, bodies: calls.append(len(ids)) or False)
    t = gw.start_rag_warm()
    if t is not None:
        t.join(10)
    return t


def test_auto_mode_warms_kb_in_background(monkeypatch):
    calls = []
    t = _run(monkeypatch, calls)
    assert t is not None and not t.is_alive()
    assert calls == [len(S._build()[0])]


def test_hybrid_mode_also_warms(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "hybrid")
    calls = []
    assert _run(monkeypatch, calls) is not None
    assert calls


def test_bm25_mode_skips_warm(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")
    monkeypatch.setattr(dense, "warm", lambda *a: pytest.fail("warm called"))
    assert gw.start_rag_warm() is None


def test_no_embedder_fails_soft(monkeypatch):
    def boom(*a, **k):
        raise ConnectionError("no ollama")

    monkeypatch.setattr(dense, "embed", boom)
    t = gw.start_rag_warm()
    t.join(10)
    assert not t.is_alive()  # no exception escaped, startup was not blocked
    assert dense.warm(*S._build()[:2]) is False
