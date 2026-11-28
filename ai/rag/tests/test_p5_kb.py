"""KB coverage (P5): victory conditions from config.json / MatchController.cs, one retrievable doc per tech with its
Turkish name, and the researching building + age stated in English and Turkish. Queries generated from GameData."""
import json

import pytest

from agent.config import gamedata_dir
from rag import dense, search as S
from rag.build_kb import build_docs
from rag.names_tr import locative, ui_names


@pytest.fixture(autouse=True)
def _bm25(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")  # deterministic, no embedder needed
    dense.reset()
    yield
    dense.reset()


def _load(name, key):
    return json.loads((gamedata_dir() / name).read_text(encoding="utf-8-sig"))[key]


TECHS = _load("techs.json", "techs")
BUILDINGS = {b["id"]: b for b in _load("buildings.json", "buildings")}
MATCH = json.loads((gamedata_dir() / "config.json").read_text(encoding="utf-8-sig"))["match"]


@pytest.fixture(scope="module")
def docs():
    return build_docs(gamedata_dir())


def test_every_tech_has_a_doc_with_a_turkish_name_and_its_building(docs):
    ui = ui_names()
    for t in TECHS:
        doc = docs.get(f"tech_{t['id']}")
        assert doc, t["id"]
        assert ui.get(t["id"]), f"no Turkish UI name for {t['id']}"
        assert ui[t["id"]] in doc
        where = BUILDINGS[t["researched_at"]]["name"]
        assert f"Researched at (building): {where} (Turkish: {ui[t['researched_at']]})" in doc, t["id"]
        assert f"{locative(ui[t['researched_at']])} araştırılır" in doc, t["id"]


@pytest.mark.parametrize("t", TECHS, ids=[t["id"] for t in TECHS])
def test_each_tech_turkish_name_retrieves_its_doc(t):
    name = ui_names()[t["id"]]
    for q in (name, f"{name} nedir?", f"{name} hangi binada araştırılır?", t["name"]):
        top = [h["source_id"] for h in S.search(q, top_k=3)]
        assert f"tech_{t['id']}" in top, (q, top)


def test_victory_doc_states_the_rules(docs):
    v = docs["rule_victory"]
    secs = MATCH["wonder_victory_seconds"]
    assert f"{secs} second countdown" in v and f"{secs} saniye" in v
    assert "Town Center" in v and "Şehir Merkezi" in v and "draw" in v and "berabere" in v
    assert "surrender" in v.lower() and "teslim" in v
    assert "leaves" in v and "forfeit immediately" in v and "hükmen" in v  # no grace period: NetworkBootstrap -> OpponentLeft
    assert f"{secs} second" in docs["building_wonder"] and f"{secs} saniye" in docs["building_wonder"]


@pytest.mark.parametrize("q", ["Nasıl kazanırım?", "Oyunu nasıl kazanırım", "zafer koşulları neler", "Ne zaman kaybederim?",
                               "Teslim olabilir miyim?", "Harika kaç saniye ayakta kalmalı?", "harika kaç saniye",
                               "How do I win?", "How long must the Wonder survive?"])
def test_victory_questions_find_the_rule(q):
    top = [h["source_id"] for h in S.search(q, top_k=3)]
    assert {"rule_victory", "building_wonder"} & set(top), (q, top)


def test_wonder_seconds_reach_the_snippet():
    secs = MATCH["wonder_victory_seconds"]
    text = " ".join(h["text"] for h in S.snippets("Harika kaç saniye ayakta kalırsa kazanırım?"))
    assert f"{secs} saniye" in text or f"{secs} second" in text


def test_age_4_is_researched_at_the_town_center(docs):
    d = docs["tech_age_4"]
    assert "Researched at (building): Town Center (Turkish: Şehir Merkezi)" in d and "Çağ III gerekir" in d
    top = [h["source_id"] for h in S.search("Çağ IV hangi binada araştırılır?", top_k=3)]
    assert "tech_age_4" in top
