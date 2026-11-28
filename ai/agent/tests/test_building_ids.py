"""GameData ids (buildings, units, techs) follow GameData JSON (no stale hard-coded list)."""
import json
import pytest

from agent import config
from agent.config import (
    ALL_BUILDING_IDS,
    BUILDING_IDS,
    TECH_IDS,
    UNIT_IDS,
    gamedata_dir,
    load_building_ids,
    load_tech_ids,
    load_unit_ids,
)
from agent.loop import SYSTEM_PROMPT, semantic_filter


def _building_rows():
    return json.loads((gamedata_dir() / "buildings.json").read_text(encoding="utf-8"))["buildings"]


def _unit_rows():
    return json.loads((gamedata_dir() / "units.json").read_text(encoding="utf-8"))["units"]


def _tech_rows():
    return json.loads((gamedata_dir() / "techs.json").read_text(encoding="utf-8"))["techs"]


def test_ids_come_from_the_data_file():
    assert ALL_BUILDING_IDS == {b["id"] for b in _building_rows()}
    assert {"house", "barracks", "archery_range", "stable", "farm", "lumber_camp", "mining_camp"} <= BUILDING_IDS
    assert UNIT_IDS == {u["id"] for u in _unit_rows()}
    assert TECH_IDS == {t["id"] for t in _tech_rows()}
    assert isinstance(UNIT_IDS, set) and all(isinstance(x, str) for x in UNIT_IDS)
    assert isinstance(TECH_IDS, set) and all(isinstance(x, str) for x in TECH_IDS)
    assert isinstance(ALL_BUILDING_IDS, set) and all(isinstance(x, str) for x in ALL_BUILDING_IDS)
    assert isinstance(BUILDING_IDS, set) and all(isinstance(x, str) for x in BUILDING_IDS)


def test_unpayable_starter_and_wall_buildings_are_not_ai_buildable():
    for b in _building_rows():
        if set(b["cost"]) - {"food", "wood", "gold", "stone"} or b.get("starter") or b["id"] in ("wall", "wall_door"):
            assert b["id"] not in BUILDING_IDS
    assert "town_center" not in BUILDING_IDS and "town_center" in ALL_BUILDING_IDS


def test_stone_cost_buildings_are_ai_buildable():
    # watch_tower costs wood + stone; stone is a real resource now, so it must be payable.
    watch_tower = next(b for b in _building_rows() if b["id"] == "watch_tower")
    assert set(watch_tower["cost"]) == {"wood", "stone"}
    assert "watch_tower" in BUILDING_IDS
    assert "castle" in BUILDING_IDS
    assert "wonder" in BUILDING_IDS


def test_prompt_lists_only_buildable_ids_and_filter_drops_others():
    assert "blacksmith" in SYSTEM_PROMPT and "wall_door" not in SYSTEM_PROMPT
    plan = {"summary": "s", "confidence": 0.5, "explanation": "e", "actions": [
        {"action_type": "BUILD", "building_type": "wall_door", "target_zone": "south", "reason": "r"},
        {"action_type": "BUILD", "building_type": "blacksmith", "target_zone": "south", "reason": "r"}]}
    semantic_filter(plan)
    assert [a["building_type"] for a in plan["actions"]] == ["blacksmith"]


def test_missing_file_raises_clear_error(monkeypatch, tmp_path):
    monkeypatch.setenv("RTS_GAMEDATA_DIR", str(tmp_path))
    for fn, fname in [
        (load_building_ids, "buildings.json"),
        (load_unit_ids, "units.json"),
        (load_tech_ids, "techs.json"),
    ]:
        expected_path = tmp_path / fname
        with pytest.raises(FileNotFoundError) as exc_info:
            fn()
        assert str(expected_path) in str(exc_info.value)


def test_unreadable_file_raises_clear_error(monkeypatch, tmp_path):
    monkeypatch.setenv("RTS_GAMEDATA_DIR", str(tmp_path))
    for fn, fname in [
        (load_building_ids, "buildings.json"),
        (load_unit_ids, "units.json"),
        (load_tech_ids, "techs.json"),
    ]:
        bad_file = tmp_path / fname
        bad_file.write_text("{corrupt json", encoding="utf-8")
        with pytest.raises(RuntimeError) as exc_info:
            fn()
        assert str(bad_file) in str(exc_info.value)
        bad_file.unlink()


def test_invalid_schema_file_raises_clear_error(monkeypatch, tmp_path):
    monkeypatch.setenv("RTS_GAMEDATA_DIR", str(tmp_path))
    cases = [
        (load_building_ids, "buildings.json", '{"buildings": "not_a_list"}'),
        (load_unit_ids, "units.json", '{"wrong_key": []}'),
        (load_tech_ids, "techs.json", '{"techs": [{"missing_id": 1}]}'),
    ]
    for fn, fname, bad_content in cases:
        bad_file = tmp_path / fname
        bad_file.write_text(bad_content, encoding="utf-8")
        with pytest.raises(RuntimeError) as exc_info:
            fn()
        assert str(bad_file) in str(exc_info.value)
        bad_file.unlink()


def test_placeable_false_building_is_not_ai_buildable(monkeypatch, tmp_path):
    rows = _building_rows()
    for b in rows:
        if b["id"] == "market":
            b["placeable"] = False
    (tmp_path / "buildings.json").write_text(json.dumps({"buildings": rows}), encoding="utf-8")
    monkeypatch.setenv("RTS_GAMEDATA_DIR", str(tmp_path))
    allb, ok = load_building_ids()
    assert "market" in allb and "market" not in ok and "house" in ok


def test_town_center_cost_matches_unity_fallback():
    tc = next(b for b in _building_rows() if b["id"] == "town_center")
    # 4-Age balance (a5b43c1e): 275 wood + 100 stone. The editor-only BuildingPlacementManager catalog fallback says
    # 275 wood (it has no stone field; C#, not read when GameData loads); the AI follows GameData.
    assert tc["cost"] == {"wood": 275, "stone": 100}
