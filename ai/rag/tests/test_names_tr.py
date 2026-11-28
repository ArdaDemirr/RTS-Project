"""Turkish UI names (UiNames.cs) reach the right KB doc: titles, generated stems, entity linking."""
import pytest

from rag import search as S
from rag import turkish
from rag.names_tr import ALIASES, game_names, mentions, ui_names


@pytest.fixture(autouse=True)
def _bm25(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")
    S.reset()


def test_every_game_thing_has_a_ui_name():
    ui = ui_names()
    assert game_names() and all(i in ui for i in game_names())


def test_every_turkish_name_and_alias_finds_its_doc():
    misses = []
    for i in game_names():
        for name in (ui_names().get(i), *ALIASES.get(i, ())):
            top = [h["source_id"] for h in S.search(f"{name} nedir?", 3, dense_ok=False)]
            if not any(t.endswith("_" + i) for t in top):
                misses.append((name, top))
    assert not misses


@pytest.mark.parametrize("q, doc", [("Demirhane'de neler var?", "building_blacksmith"),
                                    ("Okçu Ocağında ne üretilir?", "building_archery_range"),
                                    ("Ahırda hangi birimler var?", "building_stable"),
                                    ("Otomatik ekim açıkken tarla bitince ne olur?", "building_farm"),
                                    ("Çağ atlama sistemi nasıl işliyor?", "rule_ages")])
def test_suffixed_names_and_mechanics(q, doc):
    assert doc in [h["source_id"] for h in S.search(q, 3, dense_ok=False)]


def test_generated_stems_do_not_steal_other_names():
    assert "dragoon" not in turkish.expand("Düşmanın 5 süvarisine karşı ne yapayım?")  # "süvarisi" of the Dragoon
    assert "fog" not in turkish.expand("Çağ atlama sistemi")  # "sistem" is not "sis"
    assert turkish.expand("Demirhane") == "blacksmith"


def test_mentions_prefers_the_longest_name():
    assert [i for _, _, i in mentions("Okçuluk Alanı'nda okçu")] == ["archery_range", "archer"]
    assert [i for _, _, i in mentions("Sur Kapısı ve Sur")] == ["wall_door", "wall"]
