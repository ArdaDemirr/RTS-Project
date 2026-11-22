"""GARRISON / UNGARRISON plan actions (TASKS 3.6): schema, normalization, semantic filter, prompt and KB."""
from agent.llm.fake import FakeLLM, final_reply
from agent.loop import SYSTEM_PROMPT, normalize_plan, run_agent, semantic_filter, validate_plan
from agent.router import LIVE_STATE
from rag import search as S
from rag.turkish import expand

from .helpers import StubTools


def _plan(*actions):
    return {"summary": "s", "confidence": 0.7, "actions": list(actions)}


def test_schema_accepts_garrison_and_ungarrison():
    plan = _plan({"action_type": "GARRISON", "building_type": "town_center", "unit_type": "worker", "count": 5, "reason": "r"},
                 {"action_type": "UNGARRISON", "building_type": "town_center", "back_to_work": True, "reason": "r"})
    assert validate_plan(plan) is None


def test_schema_rejects_non_boolean_back_to_work():
    plan = _plan({"action_type": "UNGARRISON", "building_type": "castle", "back_to_work": "yes", "reason": "r"})
    assert validate_plan(plan) is not None


def test_normalize_maps_near_miss_ids_and_back_to_work_text():
    plan = normalize_plan(_plan({"action_type": "ungarrison", "building_type": "Town Center", "back_to_work": "true", "reason": "r"},
                                {"action_type": "garrison", "building_type": "watch tower", "unit_type": "Workers", "reason": "r"}))
    assert plan["actions"][0] == {"action_type": "UNGARRISON", "building_type": "town_center", "back_to_work": True, "reason": "r"}
    assert plan["actions"][1]["building_type"] == "watch_tower" and plan["actions"][1]["unit_type"] == "worker"
    assert validate_plan(plan) is None


def test_semantic_filter_drops_buildings_that_cannot_garrison_and_unknown_units():
    plan = _plan({"action_type": "GARRISON", "building_type": "barracks", "reason": "r"},
                 {"action_type": "GARRISON", "building_type": "castle", "unit_type": "dragon", "reason": "r"},
                 {"action_type": "UNGARRISON", "building_type": "farm", "reason": "r"},
                 {"action_type": "GARRISON", "building_type": "castle", "unit_type": "archer", "reason": "r"})
    warnings = semantic_filter(plan)
    assert len(plan["actions"]) == 1 and plan["actions"][0]["unit_type"] == "archer"
    assert len(warnings) == 3 and "barracks" in warnings[0] and "dragon" in warnings[1]


def test_system_prompt_lists_garrison_actions():
    assert "GARRISON" in SYSTEM_PROMPT and "UNGARRISON" in SYSTEM_PROMPT and "back_to_work" in SYSTEM_PROMPT


async def test_agent_keeps_a_valid_garrison_plan():
    plan = _plan({"action_type": "GARRISON", "building_type": "town_center", "unit_type": "worker", "reason": "Raid incoming."})
    res = await run_agent("Köylüleri binaya sok", LIVE_STATE, FakeLLM([final_reply(plan)]), StubTools())
    assert res.plan_valid and res.plan["actions"][0]["action_type"] == "GARRISON"


def test_turkish_garrison_words_expand_to_garrison_terms():
    for q in ("köylüleri binaya sok", "garnizona sığın", "tahliye et", "işe dön"):
        assert "garrison" in expand(q) or "ungarrison" in expand(q), q


def test_kb_finds_garrison_doc_in_both_languages():
    for q in ("how does garrison work", "köylüleri binaya sok", "garnizon nedir", "binadan tahliye et işe dön"):
        assert "rule_garrison" in [r["source_id"] for r in S.search(q, 3)], q
