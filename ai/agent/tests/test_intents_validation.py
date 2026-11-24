"""Intent router (intents.py), argument/id validation (validation.py) and the model-facing tool schemas."""
import asyncio
import json
from pathlib import Path

import pytest

from agent.intents import fold, plan_tools
from agent.llm.fake import FakeLLM, final_reply, tool_reply
from agent.loop import normalize_plan, run_agent
from agent.mcp_client import MODEL_PARAMS, compact_schema
from agent.router import KNOWLEDGE, LIVE_STATE, route_question
from agent.validation import resolve_id, validate_tool_args
from agent.config import TECH_IDS, UNIT_IDS, ZONES

from .helpers import StubTools

PROMPTS = Path(__file__).resolve().parents[3] / "evaluation" / "prompts.jsonl"
SCHEMAS = asyncio.run(StubTools().list_tools())


def _tools(q, route=LIVE_STATE, part="hinted"):
    return [t for t, _ in getattr(plan_tools(q, route, SCHEMAS), part)]


# ---------------------------------------------------------------- router

def test_router_hints_cover_every_labeled_eval_prompt():
    """Offline eval gate: for each labeled non-security prompt the hint names one tool of every expected slot and
    no forbidden tool (same rule as evaluation/metrics.py, without an LLM)."""
    live = {"get_player_resources", "get_army_status", "get_visible_enemies", "get_technology_status",
            "get_base_status", "get_recent_events", "estimate_plan_cost", "get_strategic_situation"}
    for p in (json.loads(l) for l in PROMPTS.read_text(encoding="utf-8").splitlines() if l.strip()):
        if p["category"] == "security":
            continue
        hinted = set(_tools(p["prompt"], route_question(p["prompt"])))
        for slot in p.get("expected_tools", []):
            assert hinted & set(slot.split("|")), (p["id"], slot, hinted)
        for f in p.get("forbidden_tools", []):
            assert not hinted & (live if f == "@live" else {f}), (p["id"], f, hinted)


def test_required_tools_stay_the_measured_coverage_set():
    # only these cost a nudge turn; the hint-only intents (tech, economy) never do
    assert _tools("Should I research Iron Weapons now?", part="required") == []
    assert _tools("My population feels tight. Should I build more houses now?", part="required") == []
    assert _tools("Should I attack now?", part="required") == ["get_visible_enemies", "get_army_status"]
    assert _tools("Can I afford 3 Archers?", part="required") == ["get_player_resources", "estimate_plan_cost"]
    assert _tools("What counters the cavalry I can see?", part="required") == ["get_visible_enemies",
                                                                               "search_game_knowledge"]


def test_router_folds_turkish_and_respects_the_knowledge_route():
    assert fold("Düşman SALDIRIYOR, İleri!") == "dusman saldiriyor, ileri!"
    assert _tools("Düşman saldırıyor, ordumu nereye göndereyim?") == ["get_visible_enemies", "get_army_status"]
    assert _tools("dusman saldiriyor") == ["get_visible_enemies"]  # typed without Turkish letters
    assert _tools("Which unit counters cavalry?", KNOWLEDGE) == ["search_game_knowledge"]
    assert _tools("What does the Wheelbarrow technology do?", KNOWLEDGE) == ["search_game_knowledge"]
    assert _tools("What should I do next?") == ["get_strategic_situation"]  # hint only (never nudged)
    assert _tools("Give me a quick tip.") == []


def test_prefetch_is_required_argument_free_tools_only():
    plan = plan_tools("Can I train 5 Spearmen now, and would they help against the units attacking?",
                      LIVE_STATE, SCHEMAS)
    assert plan.prefetch == ("get_visible_enemies", "get_player_resources")  # not search / estimate (need args)
    assert plan_tools("Should I research Iron Weapons now?", LIVE_STATE, SCHEMAS).prefetch == ()
    assert plan_tools("Should I attack now?", LIVE_STATE, {"get_army_status"}).prefetch == ()  # names only


async def test_soft_hint_is_never_nudged():
    llm = FakeLLM([final_reply({"summary": "Wait.", "confidence": 0.6, "actions": [], "explanation": "x"})])
    res = await run_agent("Should I research Iron Weapons now?", LIVE_STATE, llm, StubTools())
    first = llm.calls[0]["messages"][1]["content"]
    assert "get_technology_status" in first and "search_game_knowledge" in first
    assert len(llm.calls) == 1 and res.plan_valid


# ---------------------------------------------------------------- validation

@pytest.mark.parametrize("raw,allowed,want", [
    ("Spearmen", UNIT_IDS, "spearman"), ("archers", UNIT_IDS, "archer"), ("Horse Archers", UNIT_IDS, "horse_archer"),
    ("knights", UNIT_IDS, "knight"), ("spearmna", UNIT_IDS, "spearman"), ("Age II", TECH_IDS, "age_2"),
    ("age two", TECH_IDS, "age_2"), ("Iron Weapons", TECH_IDS, "iron_weapons"), ("North-East", ZONES, "north_east"),
    ("dragon", UNIT_IDS, "dragon"), ("horse", UNIT_IDS, "horse"), (3, UNIT_IDS, 3),
])
def test_resolve_id_maps_near_misses_and_never_invents(raw, allowed, want):
    assert resolve_id(raw, allowed) == want


def test_cost_items_get_canonical_ids_and_kind():
    schema = {"function": {"parameters": MODEL_PARAMS["estimate_plan_cost"]}}
    assert validate_tool_args("estimate_plan_cost", {"items": [{"id": "Spearmen", "count": "4"}, "Age II"]},
                              schema) == {"items": [{"id": "spearman", "count": 4, "kind": "unit"},
                                                    {"id": "age_2", "kind": "tech"}]}
    assert validate_tool_args("estimate_plan_cost", "not a dict", schema) == {}
    assert validate_tool_args("get_army_status", {"verbose": True}, None) == {"verbose": True}  # no schema: as is


def test_plan_ids_are_mapped_before_the_semantic_filter():
    plan = normalize_plan({"summary": "s", "confidence": 0.5, "actions": [
        {"action_type": "train_unit", "unit_type": "Spearmen", "count": 2, "reason": "r"},
        {"action_type": "RESEARCH", "tech_id": "Age II", "reason": "r"},
        {"action_type": "MOVE_GROUP", "target_zone": "North East", "reason": "r"}]})
    assert [a.get("unit_type") or a.get("tech_id") or a.get("target_zone") for a in plan["actions"]] == [
        "spearman", "age_2", "north_east"]


async def test_validated_args_reach_the_tool_and_trace():
    llm = FakeLLM([tool_reply(("estimate_plan_cost", {"unit_type": "Archers", "count": 3}),
                              ("search_game_knowledge", {"q": "archer counters", "top_k": 5})),
                   final_reply({"summary": "ok", "confidence": 0.7, "actions": [], "explanation": "x"})])
    tools = StubTools()
    res = await run_agent("Can I afford archers?", LIVE_STATE, llm, tools)
    assert tools.calls[:2] == [("estimate_plan_cost", {"items": [{"id": "archer", "count": 3, "kind": "unit"}]}),
                               ("search_game_knowledge", {"query": "archer counters"})]
    assert res.tool_trace[0]["args"] == tools.calls[0][1]


# ---------------------------------------------------------------- model schema vs server contract

def test_model_params_are_a_subset_of_what_the_server_accepts():
    from mcp_server import server
    real = {t.name: compact_schema(t.inputSchema) for t in asyncio.run(server.mcp.list_tools())}
    for name, params in MODEL_PARAMS.items():
        assert name in real
        assert set(params["properties"]) <= set(real[name]["properties"]), name
        assert set(real[name].get("required", [])) <= set(params.get("required", [])), name
    item = real["estimate_plan_cost"]["properties"]["items"]["items"]
    assert set(MODEL_PARAMS["estimate_plan_cost"]["properties"]["items"]["items"]["properties"]) <= set(
        item["properties"])
    assert set(item.get("required", [])) <= {"id"}  # kind is a server-side default


def test_server_derives_kind_from_id(monkeypatch, tmp_path):
    from mcp_server import server
    monkeypatch.setattr(server, "LOG_PATH", tmp_path / "tool_calls.jsonl")  # keep ai/logs clean
    fixtures = Path(__file__).resolve().parents[2] / "fixtures"
    monkeypatch.setenv("RTS_SESSION_FILE", str(fixtures / "poor_economy.json"))
    assert server.estimate_plan_cost([{"id": "age_2"}, {"id": "barracks", "count": 1}]) == server.estimate_plan_cost(
        [{"kind": "tech", "id": "age_2"}, {"kind": "building", "id": "barracks"}])
    assert server.estimate_plan_cost([{"id": "mage"}])["error"] == "UNKNOWN_DEF_ID"
