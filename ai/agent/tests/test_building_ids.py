"""AI BUILD ids follow buildings.json (no stale hard-coded list)."""
import json

from agent import config
from agent.config import ALL_BUILDING_IDS, BUILDING_IDS, gamedata_dir, load_building_ids
from agent.loop import SYSTEM_PROMPT, semantic_filter


def _rows():
    return json.loads((gamedata_dir() / "buildings.json").read_text(encoding="utf-8"))["buildings"]


def test_ids_come_from_the_data_file():
    assert ALL_BUILDING_IDS == {b["id"] for b in _rows()}
    assert {"house", "barracks", "archery_range", "stable", "farm", "lumber_camp", "mining_camp"} <= BUILDING_IDS


def test_unpayable_starter_and_wall_buildings_are_not_ai_buildable():
    for b in _rows():
        if set(b["cost"]) - {"food", "wood", "gold"} or b.get("starter") or b["id"] in ("wall", "wall_door"):
            assert b["id"] not in BUILDING_IDS
    assert "town_center" not in BUILDING_IDS and "town_center" in ALL_BUILDING_IDS


def test_prompt_lists_only_buildable_ids_and_filter_drops_others():
    assert "blacksmith" in SYSTEM_PROMPT and "wall_door" not in SYSTEM_PROMPT
    plan = {"summary": "s", "confidence": 0.5, "explanation": "e", "actions": [
        {"action_type": "BUILD", "building_type": "wall_door", "target_zone": "south", "reason": "r"},
        {"action_type": "BUILD", "building_type": "blacksmith", "target_zone": "south", "reason": "r"}]}
    semantic_filter(plan)
    assert [a["building_type"] for a in plan["actions"]] == ["blacksmith"]


def test_fallback_when_file_missing(monkeypatch, tmp_path):
    monkeypatch.setenv("RTS_GAMEDATA_DIR", str(tmp_path))
    allb, ok = load_building_ids()
    assert "house" in ok and "town_center" not in ok and "town_center" in allb
