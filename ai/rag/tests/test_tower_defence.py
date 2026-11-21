from pathlib import Path

from rag import build_kb, search as S

DATA_DIR = Path(__file__).resolve().parents[3] / "Assets/_Project/Resources/GameData"


def test_kb_building_docs_describe_defence():
    docs = build_kb.build_docs(DATA_DIR)
    assert "Defence:" in docs["building_watch_tower"]
    assert "11 m" in docs["building_watch_tower"]
    assert "Defence:" in docs["building_castle"]
    assert "Defence:" in docs["building_town_center"]
    assert "Defence:" not in docs["building_house"]
    assert "Tower defence" in docs["rule_counters"]


def test_search_finds_tower_for_defence_question():
    top = [r["source_id"] for r in S.search("does the watch tower shoot arrows", 3)]
    assert "building_watch_tower" in top
