"""Semantic state (agent/semantic.py): phase rules, strength, soft mask, post-plan filter, prompt, temperature."""
import copy
import json
from pathlib import Path

import pytest

from agent import semantic as S
from agent.llm import _temperature, make_llm
from agent.llm.fake import FakeLLM, final_reply, tool_reply
from agent.loop import SYSTEM_PROMPT, normalize_plan, run_agent, semantic_filter, validate_plan
from agent.router import KNOWLEDGE, LIVE_STATE

from .helpers import StubTools

FIX = Path(__file__).resolve().parents[2] / "fixtures"


def snap(name):
    return json.loads((FIX / f"{name}.json").read_text(encoding="utf-8"))


def _plan(*actions):
    return {"summary": "s", "confidence": 0.8, "actions": list(actions)}


# ---------------------------------------------------------------- derived fields

def test_professor_example_fields():
    sem = S.analyze(snap("enemy_army_destroyed"))
    assert sem["phase"] == "ENEMY_ARMY_DESTROYED"
    assert sem["army_ratio"] == "16:0" and sem["enemy_army_strength"] == 0
    assert sem["enemy_villagers_visible"] == 9
    assert sem["enemy_town_center_health"] == 0.85
    assert sem["resource_surplus"] == "FOOD" and sem["free_territory"] is True
    assert sem["recent_events_text"][0] == "Enemy army destroyed 20 s ago"
    assert any("villagers visible" in t for t in sem["recent_events_text"])


def test_strength_is_cost_weighted_and_excludes_workers():
    # spearman 80 cost -> 0.8, cavalry 110 -> 1.1; own HP scales; workers and buildings never count
    own = [{"unit_id": "worker", "count": 20, "avg_hp_pct": 100},
           {"unit_id": "spearman", "count": 5, "avg_hp_pct": 50},
           {"unit_id": "cavalry", "count": 2, "avg_hp_pct": 100}]
    assert S.army_strength(own, use_hp=True) == 4.2
    enemy = [{"kind": "unit", "def_id": "cavalry", "count": 3, "zone": "x"},
             {"kind": "building", "def_id": "barracks", "count": 1, "zone": "x"},
             {"kind": "unit", "def_id": "worker", "count": 5, "zone": "x"}]
    assert S.army_strength(enemy, use_hp=False) == 3.3


def test_resource_surplus():
    assert S._resource_surplus({"food": 900, "wood": 350, "gold": 300}) == "FOOD"
    assert S._resource_surplus({"food": 410, "wood": 320, "gold": 180}) == "NONE"  # not 1.5x the next one
    assert S._resource_surplus({"wood": 380, "food": 10}) == "NONE"                # below 400


# ---------------------------------------------------------------- phase rules

def test_phase_under_attack_fixture():
    assert S.analyze(snap("under_attack"))["phase"] == "UNDER_ATTACK"


def test_phase_enemy_military_in_base_is_under_attack():
    s = snap("poor_economy")
    s["visible_enemies"] = [{"kind": "unit", "def_id": "cavalry", "count": 1, "zone": "south_east"}]
    assert S.analyze(s)["phase"] == "UNDER_ATTACK"


def test_phase_destroyed_needs_no_visible_enemy_military():
    s = snap("enemy_army_destroyed")
    s["visible_enemies"].append({"kind": "unit", "def_id": "knight", "count": 2, "zone": "north"})
    assert S.analyze(s)["phase"] != "ENEMY_ARMY_DESTROYED"


def test_phase_destroyed_expires_and_kills_fallback():
    s = snap("enemy_army_destroyed")
    s["recent_events"] = [{"type": "enemy_army_destroyed", "seconds_ago": 90}]
    assert S.analyze(s)["phase"] != "ENEMY_ARMY_DESTROYED"
    s["recent_events"] = [{"type": "enemy_unit_killed", "def_id": "archer", "seconds_ago": 5},
                          {"type": "enemy_unit_killed", "def_id": "archer", "seconds_ago": 9}]
    assert S.analyze(s)["phase"] == "ENEMY_ARMY_DESTROYED"  # older C# without the destroyed event


def test_phase_old_attack_then_destroyed_is_destroyed():
    s = snap("enemy_army_destroyed")
    s["recent_events"][0]["seconds_ago"] = 5
    s["recent_events"].append({"type": "under_attack", "zone": "south_west", "seconds_ago": 15})
    assert S.analyze(s)["phase"] == "ENEMY_ARMY_DESTROYED"  # the attack was before the enemy army died
    s["recent_events"].append({"type": "building_lost", "zone": "south_west", "def_id": "house", "seconds_ago": 3})
    assert S.analyze(s)["phase"] == "UNDER_ATTACK"  # hit again after that: something is still attacking


def test_phase_army_advantage():
    s = snap("poor_economy")  # own strength ~4.4
    s["visible_enemies"] = [{"kind": "unit", "def_id": "archer", "count": 2, "zone": "north"}]
    assert S.analyze(s)["phase"] == "ARMY_ADVANTAGE"


def test_phase_expand_and_early_economy():
    s = snap("enemy_army_destroyed")
    s["recent_events"] = []
    s["visible_enemies"] = []
    s.pop("enemy_town_center")
    assert S.analyze(s)["phase"] == "EXPAND"  # FOOD surplus + free zone south
    s["resources"] = {"food": 300, "wood": 300, "gold": 300}
    assert S.analyze(s)["phase"] == "EARLY_ECONOMY"


def test_works_without_new_snapshot_fields():
    for name in ("cavalry_north", "poor_economy", "knowledge_only", "stale_snapshot", "under_attack"):
        sem = S.analyze(snap(name))
        assert sem["phase"] in S.PHASES and sem["enemy_town_center_health"] is None


# ---------------------------------------------------------------- masks

def test_legal_actions():
    sem = S.analyze(snap("enemy_army_destroyed"))
    assert {"RAID_ENEMY_VILLAGERS", "ATTACK_TOWN_CENTER", "EXPAND_TERRITORY", "SHIFT_TO_ECONOMY"} <= set(sem["legal_actions"])
    legal = S.analyze(snap("knowledge_only"))["legal_actions"]  # no enemy villagers / town center seen
    assert "RAID_ENEMY_VILLAGERS" not in legal and "ATTACK_TOWN_CENTER" not in legal


def test_soft_mask_by_phase():
    masked = {m["action_type"]: m for m in S.analyze(snap("enemy_army_destroyed"))["soft_masked_actions"]}
    assert masked["TRAIN_UNIT"]["scope"] == "military" and "GARRISON" in masked
    under = {m["action_type"] for m in S.analyze(snap("under_attack"))["soft_masked_actions"]}
    assert {"EXPAND_TERRITORY", "SHIFT_TO_ECONOMY"} <= under and "TRAIN_UNIT" not in under


def test_no_military_mask_without_own_army():
    s = snap("enemy_army_destroyed")
    s["own_army"] = [u for u in s["own_army"] if u["unit_id"] == "worker"]
    assert "TRAIN_UNIT" not in {m["action_type"] for m in S.analyze(s)["soft_masked_actions"]}


def test_filter_drops_military_training_after_enemy_army_destroyed():
    sem = S.analyze(snap("enemy_army_destroyed"))
    plan = _plan({"action_type": "TRAIN_UNIT", "unit_type": "archer", "count": 5, "reason": "more archers"},
                 {"action_type": "TRAIN_UNIT", "unit_type": "worker", "count": 3, "reason": "eco"},
                 {"action_type": "RAID_ENEMY_VILLAGERS", "target_zone": "north_east", "reason": "16:0"})
    warnings = semantic_filter(plan, sem)
    assert [a.get("unit_type", a["action_type"]) for a in plan["actions"]] == ["worker", "RAID_ENEMY_VILLAGERS"]
    assert len(warnings) == 1 and "enemy army destroyed" in warnings[0]


def test_filter_drops_illegal_and_keeps_old_behaviour_without_situation():
    sem = S.analyze(snap("knowledge_only"))
    plan = _plan({"action_type": "ATTACK_TOWN_CENTER", "reason": "r"})
    assert semantic_filter(plan, sem) and plan["actions"] == []
    plan = _plan({"action_type": "ATTACK_TOWN_CENTER", "reason": "r"})
    assert semantic_filter(plan) == [] and len(plan["actions"]) == 1


def test_strategic_actions_schema_and_normalize():
    plan = normalize_plan(_plan({"action_type": "raid", "target_zone": "North East", "reason": "r"},
                                {"action_type": "attack_tc", "reason": "r"},
                                {"action_type": "Expand Territory", "target_zone": "south", "building_type": "Watch Tower", "reason": "r"},
                                {"action_type": "shift_to_economy", "count": "5", "reason": "r"}))
    assert [a["action_type"] for a in plan["actions"]] == list(S.STRATEGIC_ACTIONS)
    assert plan["actions"][0]["target_zone"] == "north_east" and plan["actions"][2]["building_type"] == "watch_tower"
    assert validate_plan(plan) is None
    bad = _plan({"action_type": "EXPAND_TERRITORY", "building_type": "spaceport", "reason": "r"})
    assert semantic_filter(bad) and bad["actions"] == []


# ---------------------------------------------------------------- features

def test_features_fixed_length_and_order():
    v = S.features(snap("enemy_army_destroyed"))
    assert len(v) == len(S.FEATURE_NAMES)
    f = dict(zip(S.FEATURE_NAMES, v))
    assert f["phase_enemy_army_destroyed"] == 1.0 and f["enemy_army_strength"] == 0
    assert f["enemy_town_center_health"] == 0.85 and f["surplus_food"] == 1.0
    assert len(S.features(snap("knowledge_only"))) == len(v)
    assert S.features(snap("knowledge_only"))[S.FEATURE_NAMES.index("enemy_town_center_health")] == -1.0


# ---------------------------------------------------------------- prompt, agent, temperature

def test_prompt_contains_principles_and_few_shots():
    assert "If the enemy army is destroyed, do not train more military units" in SYSTEM_PROMPT
    assert "consider expanding" in SYSTEM_PROMPT and "defend first" in SYSTEM_PROMPT
    assert "legal actions" in SYSTEM_PROMPT and "ENEMY_ARMY_DESTROYED" in SYSTEM_PROMPT
    for a in S.STRATEGIC_ACTIONS:
        assert a in SYSTEM_PROMPT


@pytest.mark.asyncio
async def test_agent_gets_situation_line_and_plan_is_filtered():
    sem = S.analyze(snap("enemy_army_destroyed"))
    llm = FakeLLM([tool_reply(("get_strategic_situation", {}), ("get_army_status", {}), ("get_visible_enemies", {})),
                   final_reply({"summary": "Press the advantage.", "confidence": 0.8, "explanation": "16:0.",
                                "actions": [{"action_type": "TRAIN_UNIT", "unit_type": "archer", "count": 4, "reason": "r"},
                                            {"action_type": "ATTACK_TOWN_CENTER", "reason": "enemy TC 85%"}]})])
    tools = StubTools()
    res = await run_agent("My army destroyed the enemy army. What should I do next?", LIVE_STATE, llm, tools,
                          situation=sem)
    first_user = llm.calls[0]["messages"][1]["content"]
    assert "phase=ENEMY_ARMY_DESTROYED" in first_user and "Avoid now: TRAIN_UNIT military" in first_user
    assert len([c for c in tools.calls]) >= 3  # the model still calls the tools itself
    assert [a["action_type"] for a in res.plan["actions"]] == ["ATTACK_TOWN_CENTER"]
    assert any("enemy army destroyed" in w for w in res.warnings)


@pytest.mark.asyncio
async def test_knowledge_route_gets_no_situation():
    llm = FakeLLM()
    await run_agent("What counters archers?", KNOWLEDGE, llm, StubTools(),
                    situation=S.analyze(snap("enemy_army_destroyed")))
    assert "Situation" not in llm.calls[0]["messages"][1]["content"]


def test_temperature_env(monkeypatch):
    monkeypatch.delenv("LLM_TEMPERATURE", raising=False)
    assert _temperature() == 0.0
    monkeypatch.setenv("LLM_TEMPERATURE", "0.3")
    assert _temperature() == 0.3
    monkeypatch.setenv("LLM_TEMPERATURE", "warm")
    assert _temperature() == 0.0
    monkeypatch.setenv("LLM_TEMPERATURE", "0")
    monkeypatch.setenv("OLLAMA_URL", "http://127.0.0.1:1")
    assert make_llm("ollama").temperature == 0.0


# ---------------------------------------------------------------- P4b: visible threat next to the base

def _near_threat(count, zone="south"):
    s = snap("under_attack")
    s["own_army"] = [{"unit_id": "worker", "count": 12, "avg_hp_pct": 100, "zones": ["south_west"]},
                     {"unit_id": "spearman", "count": 2, "avg_hp_pct": 100, "zones": ["south_west"]}]
    s["visible_enemies"] = [{"kind": "unit", "def_id": "archer", "count": count, "zone": zone}]
    s["recent_events"] = []
    return s


def test_neighbor_zones_grid():
    assert S.neighbor_zones("south_west") == {"south", "west", "center"}
    assert len(S.neighbor_zones("center")) == 8 and S.neighbor_zones("nowhere") == set()


def test_enemy_army_next_to_base_is_a_threat_before_any_damage():
    sem = S.analyze(_near_threat(4))
    assert sem["phase"] == "UNDER_ATTACK"
    assert sem["threat"] == {"units": {"archer": 4}, "count": 4, "zones": ["south"], "at_base": False}
    assert "threat: 4 archer next to the base" in S.situation_line(sem)


def test_small_or_far_or_weaker_enemy_next_to_base_is_no_threat():
    assert S.analyze(_near_threat(3))["phase"] != "UNDER_ATTACK"           # below the card threshold
    assert S.analyze(_near_threat(6, "north_east"))["phase"] != "UNDER_ATTACK"  # not next to the base
    s = _near_threat(4)
    s["own_army"].append({"unit_id": "knight", "count": 6, "avg_hp_pct": 100, "zones": ["south_west"]})
    assert S.analyze(s)["phase"] == "ARMY_ADVANTAGE"  # clearly stronger: no defense needed
    assert S.analyze(s)["threat"] is None


def test_threat_in_base_and_on_attack_is_at_base():
    sem = S.analyze(snap("under_attack"))
    assert sem["threat"]["at_base"] is True and sem["threat"]["units"] == {"cavalry": 6}
    assert S.analyze(snap("enemy_army_destroyed"))["threat"] is None
