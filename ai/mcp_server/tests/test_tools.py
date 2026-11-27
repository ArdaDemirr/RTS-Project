import json
import sys
from pathlib import Path

import jsonschema
import pytest

from mcp_server import server
from mcp_server.gamedata import AI_DIR

FIX = AI_DIR / "fixtures"
SCHEMA = json.loads((AI_DIR / "contracts" / "snapshot.schema.json").read_text(encoding="utf-8"))


@pytest.fixture(autouse=True)
def _log(tmp_path, monkeypatch):
    monkeypatch.setattr(server, "LOG_PATH", tmp_path / "logs" / "tool_calls.jsonl")
    return tmp_path / "logs" / "tool_calls.jsonl"


def use(monkeypatch, name):
    monkeypatch.setenv("RTS_SESSION_FILE", str(FIX / name))


@pytest.mark.parametrize("name", ["cavalry_north", "poor_economy", "stale_snapshot", "knowledge_only", "under_attack",
                                  "enemy_army_destroyed"])
def test_fixtures_valid(name):
    if name == "enemy_army_destroyed" and "enemy_town_center" not in SCHEMA["properties"]:
        pytest.skip("needs the batch-G snapshot schema (enemy_town_center, enemy_army_destroyed events)")
    jsonschema.validate(json.loads((FIX / f"{name}.json").read_text(encoding="utf-8")), SCHEMA)


def test_strategic_situation_tool(monkeypatch):
    use(monkeypatch, "under_attack.json")
    r = server.get_strategic_situation()
    assert r["phase"] == "UNDER_ATTACK" and r["army_ratio"] == "4:7"
    assert "EXPAND_TERRITORY" in {m["action_type"] for m in r["soft_masked_actions"]}
    assert len(json.dumps(r)) < 2500  # fits the agent's tool-result budget (loop.TOOL_RESULT_CHARS)


def test_resources(monkeypatch):
    use(monkeypatch, "cavalry_north.json")
    r = server.get_player_resources()
    assert r["own_resources"] == {"wood": 320, "food": 410, "gold": 180, "stone": 0}
    assert r["own_population"] == {"current": 14, "cap": 20}
    assert r["enemy_resources"].startswith("unknown")  # fog of war: the model must not read these as the enemy's


def test_army_excludes_workers(monkeypatch):
    use(monkeypatch, "cavalry_north.json")
    r = server.get_army_status()
    assert r["total_military"] == 5
    assert {u["unit_id"] for u in r["units"]} == {"spearman"}  # Age I: spearmen are the only soldiers


def test_enemies(monkeypatch):
    use(monkeypatch, "cavalry_north.json")
    r = server.get_visible_enemies()
    assert r["enemies"][0] == {"kind": "unit", "def_id": "cavalry", "count": 5, "zone": "north"}
    assert "fog of war" in r["note"]


def test_enemies_none(monkeypatch):
    use(monkeypatch, "knowledge_only.json")
    assert server.get_visible_enemies()["enemies"] == []


def test_tech_available(monkeypatch):
    use(monkeypatch, "cavalry_north.json")  # age 1, loom done, barracks built
    r = server.get_technology_status()
    assert r["age"] == 1 and r["researched"] == ["loom"]
    assert "age_2" in r["available_next"]
    assert "iron_weapons" not in r["available_next"]  # needs age 2
    assert "loom" not in r["available_next"] and "wheelbarrow" not in r["available_next"]  # done / Age II


def test_tech_missing_building(monkeypatch):
    use(monkeypatch, "knowledge_only.json")  # no barracks
    assert "age_2" not in server.get_technology_status()["available_next"]


def test_base(monkeypatch):
    use(monkeypatch, "cavalry_north.json")
    r = server.get_base_status()
    assert {b["def_id"] for b in r["buildings"]} == {"town_center", "barracks", "house"}
    assert r["population"]["cap"] == 20


def test_events_filter_and_clamp(monkeypatch):
    use(monkeypatch, "cavalry_north.json")
    assert len(server.get_recent_events(30)["events"]) == 1
    assert len(server.get_recent_events(60)["events"]) == 2
    assert server.get_recent_events(9999)["window_seconds"] == 120
    assert len(server.get_recent_events(9999)["events"]) == 3
    assert server.get_recent_events(-5)["window_seconds"] == 1


def test_stale_events_outside_window(monkeypatch):
    use(monkeypatch, "stale_snapshot.json")
    assert server.get_recent_events(120)["events"][0]["def_id"] == "house"
    assert len(server.get_recent_events(120)["events"]) == 1


def test_estimate_affordable(monkeypatch):
    use(monkeypatch, "cavalry_north.json")
    r = server.estimate_plan_cost([{"kind": "unit", "id": "archer", "count": 2}])
    assert r["affordable"] is True and r["shortage"] == {}
    assert r["available"] == {"wood": 320, "food": 410, "gold": 180, "stone": 0}


def test_estimate_shortage(monkeypatch):
    use(monkeypatch, "poor_economy.json")
    r = server.estimate_plan_cost(
        [{"kind": "building", "id": "barracks"}, {"kind": "tech", "id": "age_2"}]
    )
    assert r["total"] == {"wood": 175, "food": 500, "gold": 0, "stone": 0}  # barracks 175 wood + Age II 500 food
    assert r["affordable"] is False
    assert r["shortage"] == {"wood": 165, "food": 480}


def test_estimate_stone_building(monkeypatch, tmp_path):
    snap = json.loads((FIX / "cavalry_north.json").read_text(encoding="utf-8"))
    snap["resources"]["stone"] = 100
    jsonschema.validate(snap, SCHEMA)
    f = tmp_path / "s.json"
    f.write_text(json.dumps(snap), encoding="utf-8")
    monkeypatch.setenv("RTS_SESSION_FILE", str(f))
    assert server.get_player_resources()["own_resources"]["stone"] == 100
    r = server.estimate_plan_cost([{"kind": "building", "id": "watch_tower"}])
    assert r["total"]["stone"] == 125 and r["available"]["stone"] == 100
    assert r["affordable"] is False and r["shortage"] == {"stone": 25}


def test_estimate_count_clamped(monkeypatch):
    use(monkeypatch, "poor_economy.json")
    a = server.estimate_plan_cost([{"kind": "unit", "id": "worker", "count": 500}])
    b = server.estimate_plan_cost([{"kind": "unit", "id": "worker", "count": 20}])
    assert a["total"] == b["total"]
    c = server.estimate_plan_cost([{"kind": "unit", "id": "worker", "count": 0}])
    assert c["total"]["food"] == 50


def test_estimate_unknown_id(monkeypatch):
    use(monkeypatch, "poor_economy.json")
    r = server.estimate_plan_cost([{"kind": "unit", "id": "dragon"}])
    assert r["error"] == "UNKNOWN_DEF_ID"
    r = server.estimate_plan_cost([{"kind": "unit", "id": "barracks"}])  # wrong kind
    assert r["error"] == "UNKNOWN_DEF_ID"


def test_estimate_limits(monkeypatch):
    use(monkeypatch, "poor_economy.json")
    assert server.estimate_plan_cost([])["error"] == "INVALID_ARGUMENT"
    many = [{"kind": "unit", "id": "worker"}] * 11
    assert server.estimate_plan_cost(many)["error"] == "INVALID_ARGUMENT"


def test_search_rag_unavailable(monkeypatch):
    monkeypatch.setattr(server, "_rag_search", None)  # RAG failed to import at startup
    use(monkeypatch, "knowledge_only.json")
    r = server.search_game_knowledge("spearman counters")
    assert r == {"results": [], "error": "RAG_UNAVAILABLE"}


def test_search_with_fake_rag(monkeypatch):
    import types

    calls = []

    def fake(query, top_k):
        calls.append(top_k)
        return [{"source_id": f"s{i}", "score": 0.5, "text": "t"} for i in range(top_k)]

    monkeypatch.setattr(server, "_rag_search", fake)
    r = server.search_game_knowledge("what beats cavalry", top_k=99)
    assert calls == [5] and len(r["results"]) == 5
    assert server.search_game_knowledge("x", top_k=0)["results"][0]["source_id"] == "s0"


def test_search_validation():
    assert server.search_game_knowledge("")["error"] == "INVALID_ARGUMENT"
    assert server.search_game_knowledge("a" * 301)["error"] == "INVALID_ARGUMENT"


def test_missing_session(monkeypatch):
    monkeypatch.delenv("RTS_SESSION_FILE", raising=False)
    assert server.get_player_resources()["error"] == "NO_SESSION"
    monkeypatch.setenv("RTS_SESSION_FILE", str(FIX / "nope.json"))
    assert server.get_player_resources()["error"] == "NO_SESSION"


def test_invalid_session(monkeypatch, tmp_path):
    bad = tmp_path / "bad.json"
    bad.write_text(json.dumps({"match_id": "x"}), encoding="utf-8")
    monkeypatch.setenv("RTS_SESSION_FILE", str(bad))
    r = server.get_army_status()
    assert r["error"] == "INVALID_SESSION"
    bad.write_text("{not json", encoding="utf-8")
    assert server.get_army_status()["error"] == "INVALID_SESSION"


def test_fresh_read_each_call(monkeypatch, tmp_path):
    f = tmp_path / "s.json"
    data = json.loads((FIX / "poor_economy.json").read_text(encoding="utf-8"))
    f.write_text(json.dumps(data), encoding="utf-8")
    monkeypatch.setenv("RTS_SESSION_FILE", str(f))
    assert server.get_player_resources()["own_resources"]["wood"] == 10
    data["resources"]["wood"] = 99
    f.write_text(json.dumps(data), encoding="utf-8")
    assert server.get_player_resources()["own_resources"]["wood"] == 99


def test_no_hidden_info(monkeypatch):
    """Tools only echo snapshot content: every enemy returned must be in the snapshot's visible list."""
    use(monkeypatch, "cavalry_north.json")
    snap = json.loads((FIX / "cavalry_north.json").read_text(encoding="utf-8"))
    out = json.dumps(
        [server.get_visible_enemies(), server.get_base_status(), server.get_army_status(),
         server.get_recent_events(120), server.get_technology_status()]
    )
    for key in ("enemy_base", "hidden", "position", "x", "z"):
        assert f'"{key}"' not in out
    assert server.get_visible_enemies()["enemies"] == snap["visible_enemies"]


def test_logging(monkeypatch, _log):
    use(monkeypatch, "poor_economy.json")
    server.get_player_resources()
    server.estimate_plan_cost([{"kind": "unit", "id": "dragon"}])
    lines = [json.loads(l) for l in _log.read_text(encoding="utf-8").splitlines()]
    assert [l["tool"] for l in lines] == ["get_player_resources", "estimate_plan_cost"]
    assert lines[0]["status"] == "OK" and lines[0]["error"] is None
    assert lines[1]["status"] == "ERROR" and lines[1]["error"] == "UNKNOWN_DEF_ID"
    for l in lines:
        assert set(l) == {"ts", "tool", "args", "duration_ms", "status", "error"}


def test_estimate_accepts_flat_single_item(monkeypatch):
    use(monkeypatch, "poor_economy.json")
    flat = server.estimate_plan_cost(unit_type="archer", count=3)
    assert flat == server.estimate_plan_cost([{"kind": "unit", "id": "archer", "count": 3}])
    assert server.estimate_plan_cost(tech_id="age_2")["total"] == {"wood": 0, "food": 0, "gold": 0, "stone": 0} | \
        server.estimate_plan_cost([{"kind": "tech", "id": "age_2"}])["total"]
    assert server.estimate_plan_cost(building_type="house")["total"]["wood"] > 0
    # garbage stays an error: unknown id, two kinds at once, nothing usable
    assert server.estimate_plan_cost(unit_type="dragon")["error"] == "UNKNOWN_DEF_ID"
    assert server.estimate_plan_cost(unit_type="archer", tech_id="age_2")["error"] == "INVALID_ARGUMENT"
    assert server.estimate_plan_cost()["error"] == "INVALID_ARGUMENT"


def test_army_reports_stances_and_old_snapshots_still_valid(monkeypatch, tmp_path):
    snap = json.loads((FIX / "cavalry_north.json").read_text(encoding="utf-8"))
    for g in snap["own_army"]:
        if g["unit_id"] == "spearman":
            g["stances"] = {"passive": 2, "stand_ground": 3}
    jsonschema.validate(snap, SCHEMA)
    f = tmp_path / "s.json"
    f.write_text(json.dumps(snap), encoding="utf-8")
    monkeypatch.setenv("RTS_SESSION_FILE", str(f))
    units = {u["unit_id"]: u for u in server.get_army_status()["units"]}
    assert units["spearman"]["stances"] == {"passive": 2, "stand_ground": 3}
    old = json.loads(json.dumps(snap))
    del old["own_army"][1]["stances"]  # an older snapshot without stances is still valid
    jsonschema.validate(old, SCHEMA)
    bad = json.loads(json.dumps(snap))
    bad["own_army"][1]["stances"] = {"sleeping": 1}
    with pytest.raises(jsonschema.ValidationError):
        jsonschema.validate(bad, SCHEMA)
