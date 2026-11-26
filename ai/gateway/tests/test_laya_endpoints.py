"""/v1/laya, /v1/laya/teach and the Laya-neighbor injection into /v1/ask."""
import json
import shutil
from pathlib import Path

import pytest

pytest.importorskip("torch")

from agent.loop import validate_plan  # noqa: E402
from agent.semantic import situation_line  # noqa: E402
from agent.service import load_situation  # noqa: E402
from gateway import app as gw  # noqa: E402
from laya.runtime import DEFAULT_BOOK, DEFAULT_MODEL, Laya  # noqa: E402

from .test_app import AUTH, client  # noqa: E402,F401  (fixture)

FIX = Path(__file__).resolve().parents[2] / "fixtures"


def fx(name):
    return json.loads((FIX / f"{name}.json").read_text(encoding="utf-8"))


@pytest.fixture
def laya(client, tmp_path, monkeypatch):  # noqa: F811
    book = tmp_path / "book.json"
    shutil.copy(DEFAULT_BOOK, book)
    inst = Laya(DEFAULT_MODEL, book)
    gw.app.dependency_overrides[gw.get_laya] = lambda: inst
    monkeypatch.setattr(gw, "get_laya", lambda: inst)  # /v1/ask calls it directly
    return inst


def test_laya_requires_token(client, laya):  # noqa: F811
    r = client.post("/v1/laya", json={"match_id": "m", "snapshot": fx("enemy_army_destroyed")})
    assert r.status_code == 401


def test_laya_decide_shape(client, laya):  # noqa: F811
    r = client.post("/v1/laya", headers=AUTH, json={"match_id": "m", "snapshot": fx("enemy_army_destroyed")})
    assert r.status_code == 200
    d = r.json()
    assert set(d) >= {"heads", "reasons", "confidence", "novelty", "confident", "plan", "neighbors", "ms"}
    assert d["heads"]["production"] not in ("TRAIN_ARCHER", "TRAIN_SOLDIER")
    assert validate_plan(d["plan"]) is None and d["ms"] < 100


def test_laya_rejects_invalid_snapshot(client, laya):  # noqa: F811
    r = client.post("/v1/laya", headers=AUTH, json={"match_id": "m", "snapshot": {"slot": 0}})
    assert r.status_code == 422


def test_laya_teach_then_decide(client, laya):  # noqa: F811
    s = fx("poor_economy")
    before = client.post("/v1/laya", headers=AUTH, json={"snapshot": s}).json()
    new = next(o for o in before["legal"]["army"] if o != before["heads"]["army"])
    r = client.post("/v1/laya/teach", headers=AUTH,
                    json={"snapshot": s, "heads": {**before["heads"], "army": new}, "note": "T key"})
    assert r.status_code == 200 and r.json()["ok"] and r.json()["example"]["source"] == "human"
    after = client.post("/v1/laya", headers=AUTH, json={"snapshot": s}).json()
    assert after["heads"]["army"] == new and after["book_size"] == before["book_size"] + 1


def test_laya_teach_illegal_is_422(client, laya):  # noqa: F811
    r = client.post("/v1/laya/teach", headers=AUTH,
                    json={"snapshot": fx("enemy_army_destroyed"), "heads": {"production": "TRAIN_ARCHER"}})
    assert r.status_code == 422 and "izin verilmiyor" in r.json()["detail"]


def test_laya_unavailable_is_503(client, monkeypatch):  # noqa: F811
    gw.app.dependency_overrides[gw.get_laya] = lambda: None
    r = client.post("/v1/laya", headers=AUTH, json={"snapshot": fx("enemy_army_destroyed")})
    assert r.status_code == 503


def test_ask_injects_neighbors_when_not_confident(client, laya, monkeypatch):  # noqa: F811
    monkeypatch.setenv("LAYA_CONF", "1.01")  # force "not confident"
    r = client.post("/v1/ask", headers=AUTH, json={"match_id": "RoomA-P1", "question": "What should I do now?",
                                                   "snapshot": fx("enemy_army_destroyed")})
    assert r.status_code == 200
    session = Path(client.svc.asked[-1][2])
    side = session.with_suffix(".laya.txt")
    assert side.exists() and "Nearest taught examples" in side.read_text(encoding="utf-8")
    line = situation_line(load_situation(session))
    assert "Laya memory is not confident" in line and "->" in line


def test_ask_no_injection_when_confident(client, laya, monkeypatch):  # noqa: F811
    monkeypatch.setenv("LAYA_CONF", "0.0")
    monkeypatch.setenv("LAYA_NOVELTY", "1.01")
    r = client.post("/v1/ask", headers=AUTH, json={"match_id": "RoomA-P1", "question": "What should I do now?",
                                                   "snapshot": fx("enemy_army_destroyed")})
    assert r.status_code == 200
    assert not Path(client.svc.asked[-1][2]).with_suffix(".laya.txt").exists()
