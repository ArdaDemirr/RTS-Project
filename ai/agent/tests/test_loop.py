import json

import pytest

from agent.llm import LLMReply, LLMUnavailable
from agent.llm.fake import FakeLLM, final_reply, tool_reply
from agent.loop import extract_json, run_agent, validate_plan
from agent.mcp_client import ToolResult, parse_call_result
from agent.router import KNOWLEDGE, LIVE_STATE

from .helpers import StubTools

KNOWLEDGE_PLAN = {"summary": "Iron Weapons gives +2 melee attack (tech_iron_weapons).", "confidence": 0.9,
                  "actions": [], "explanation": "Iron Weapons adds +2 melee attack. Source: tech_iron_weapons."}
LIVE_PLAN = {"summary": "Train spearmen against the east cavalry.", "confidence": 0.8,
             "actions": [{"action_type": "TRAIN_UNIT", "unit_type": "spearman", "count": 4,
                          "reason": "Spearmen counter cavalry."},
                         {"action_type": "RESEARCH", "tech_id": "age_2", "reason": "Affordable."}],
             "explanation": "Three cavalry are visible in the east. Spearmen counter them."}


async def test_knowledge_question_uses_only_search():
    llm = FakeLLM([tool_reply(("search_game_knowledge", {"query": "iron weapons", "top_k": 3})),
                   final_reply(KNOWLEDGE_PLAN)])
    tools = StubTools()
    res = await run_agent("What does Iron Weapons do?", KNOWLEDGE, llm, tools, inject_knowledge=False)
    assert [c[0] for c in tools.calls] == ["search_game_knowledge"]
    assert res.plan_valid and validate_plan(res.plan) is None
    assert res.evidence[0] == {"source_id": "tech_iron_weapons", "score": 0.91}
    assert res.tool_trace[0]["status"] == "OK" and res.tool_trace[0]["result_count"] == 2
    assert "knowledge question" in llm.calls[0]["messages"][1]["content"]
    assert res.warnings == []


async def test_live_question_uses_several_tools_and_cites():
    llm = FakeLLM([
        tool_reply(("get_visible_enemies", {}), ("get_player_resources", {}), ("get_army_status", {})),
        tool_reply(("estimate_plan_cost", {"items": [{"kind": "unit", "id": "spearman", "count": 4}]}),
                   ("search_game_knowledge", {"query": "counter cavalry"})),
        final_reply(LIVE_PLAN, prefix="```json\n") ,
    ])
    tools = StubTools()
    res = await run_agent("Enemy cavalry is in the east. Can I defend?", LIVE_STATE, llm, tools)
    assert [t["tool"] for t in res.tool_trace] == ["get_visible_enemies", "get_player_resources",
                                                   "get_army_status", "estimate_plan_cost", "search_game_knowledge"]
    assert len(res.plan["actions"]) == 2 and res.plan_valid
    assert res.explanation.startswith("Three cavalry")
    assert all(set(t) == {"tool", "args", "duration_ms", "status", "result_count"} for t in res.tool_trace)
    # tool results were fed back as tool messages with matching ids
    msgs = llm.calls[1]["messages"]
    assert msgs[-1]["role"] == "tool" and msgs[-2]["role"] == "tool"


async def test_step_limit_forces_final_answer():
    llm = FakeLLM([tool_reply(("get_army_status", {}))] * 6 + [final_reply(LIVE_PLAN)])
    tools = StubTools()
    res = await run_agent("status?", LIVE_STATE, llm, tools, max_steps=6)
    assert len(tools.calls) == 6
    assert llm.calls[-1]["tools"] is None  # final turn offered no tools
    assert any("step limit" in w for w in res.warnings)
    assert res.plan_valid


async def test_invalid_plan_retry_then_empty_plan():
    bad = {"summary": "x", "confidence": 2, "actions": [{"action_type": "NUKE", "reason": "y"}]}
    llm = FakeLLM([final_reply(bad), final_reply("still not json")])
    res = await run_agent("What should I do?", LIVE_STATE, llm, StubTools())
    assert llm.calls[-1]["messages"][-1]["content"].startswith("Your JSON is invalid")
    assert len(llm.calls) == 2
    assert res.plan == {"summary": "No valid plan could be produced.", "confidence": 0.0, "actions": []}
    assert not res.plan_valid and any("valid ActionPlan" in w for w in res.warnings)


async def test_invalid_plan_fallback_text_is_turkish_for_a_turkish_question():
    bad = {"summary": "x", "confidence": 2, "actions": [{"action_type": "NUKE", "reason": "y"}]}
    llm = FakeLLM([final_reply(bad), final_reply("still not json")])
    res = await run_agent("Şimdi ne yapmalıyım?", LIVE_STATE, llm, StubTools())
    assert res.plan["summary"] == "Geçerli bir plan üretilemedi." and res.plan["actions"] == []
    assert res.explanation.startswith("Bu soru için geçerli bir plan üretemedim")


async def test_invalid_plan_repaired_on_retry():
    llm = FakeLLM([final_reply("I think you should train spearmen."), final_reply(LIVE_PLAN)])
    res = await run_agent("help", LIVE_STATE, llm, StubTools())
    assert res.plan_valid and len(llm.calls) == 2


async def test_tool_failure_limits_confidence():
    llm = FakeLLM([tool_reply(("get_visible_enemies", {})), final_reply(LIVE_PLAN)])
    res = await run_agent("enemy?", LIVE_STATE, llm, StubTools(fail={"get_visible_enemies"}))
    assert res.tool_trace[0]["status"] == "ERROR"
    assert res.plan["confidence"] <= 0.5
    assert any("confidence is limited" in w for w in res.warnings)


async def test_unknown_ids_dropped_and_unknown_tool_rejected():
    plan = dict(LIVE_PLAN, actions=[{"action_type": "TRAIN_UNIT", "unit_type": "dragon", "count": 1, "reason": "r"},
                                    {"action_type": "MOVE_GROUP", "target_zone": "East", "reason": "r"}])
    llm = FakeLLM([tool_reply(("delete_enemy_base", {})), final_reply(plan)])
    tools = StubTools()
    res = await run_agent("x", LIVE_STATE, llm, tools)
    assert tools.calls == []  # not forwarded
    assert res.tool_trace[0]["status"] == "ERROR"
    assert res.plan["actions"] == [{"action_type": "MOVE_GROUP", "target_zone": "east", "reason": "r"}]
    assert any("dragon" in w for w in res.warnings)


async def test_inline_tool_call_text_is_understood():
    llm = FakeLLM([LLMReply(content='{"name": "get_player_resources", "parameters": {}}'),
                   final_reply(LIVE_PLAN)])
    tools = StubTools()
    res = await run_agent("gold?", LIVE_STATE, llm, tools)
    assert tools.calls == [("get_player_resources", {})]
    assert res.plan_valid


async def test_llm_unavailable_propagates():
    class Down:
        name = "down"

        async def chat(self, m, t):
            raise LLMUnavailable("down")
    with pytest.raises(LLMUnavailable):
        await run_agent("x", LIVE_STATE, Down(), StubTools())


def test_extract_json_tolerates_fences_and_prose():
    obj, prose = extract_json('Sure!\n```json\n{"summary": "a", "confidence": 0.5, "actions": []}\n```\nBye.')
    assert obj["summary"] == "a" and "Sure!" in prose


def test_parse_call_result_unwraps_and_flags_errors():
    class R:
        structuredContent = {"result": {"error": "UNKNOWN_DEF_ID", "message": "x"}}
        isError = False
        content = []
    r = parse_call_result(R())
    assert isinstance(r, ToolResult) and not r.ok and r.error == "UNKNOWN_DEF_ID"

    class T:
        structuredContent = None
        isError = False
        content = [type("C", (), {"type": "text", "text": json.dumps({"wood": 1})})()]
    assert parse_call_result(T()).data == {"wood": 1}


async def test_uncited_source_and_single_tool_lower_confidence():
    plan = dict(LIVE_PLAN, confidence=1.0,
                actions=[{"action_type": "BUILD", "building_type": "barracks", "reason": "search (source_id: 1)"}])
    llm = FakeLLM([tool_reply(("get_army_status", {})), final_reply(plan)])
    res = await run_agent("Can I defend?", LIVE_STATE, llm, StubTools())
    assert res.plan["confidence"] <= 0.5
    assert any("not retrieved (1)" in w for w in res.warnings)


async def test_retrieved_citation_is_fine():
    plan = dict(KNOWLEDGE_PLAN, confidence=0.9)
    llm = FakeLLM([tool_reply(("search_game_knowledge", {"query": "iron"})), final_reply(plan)])
    res = await run_agent("What does Iron Weapons do?", KNOWLEDGE, llm, StubTools())
    assert res.plan["confidence"] == 0.9 and res.warnings == []


async def test_plan_inside_tool_arguments_is_final_answer():
    llm = FakeLLM([tool_reply(("search_game_knowledge", LIVE_PLAN))])
    tools = StubTools()
    res = await run_agent("What should I do next?", LIVE_STATE, llm, tools)
    assert tools.calls == [] and res.plan_valid and len(llm.calls) == 1
    assert res.plan["actions"][0]["unit_type"] == "spearman"


async def test_coverage_check_asks_once_for_a_missing_tool():
    # answers a counter question without the rules -> asked once to search, then its answer is accepted
    llm = FakeLLM([tool_reply(("get_player_resources", {})), final_reply(LIVE_PLAN),
                   tool_reply(("search_game_knowledge", {"query": "spearman counters"})), final_reply(LIVE_PLAN)])
    tools = StubTools()
    res = await run_agent("Would spearmen help against cavalry?", LIVE_STATE, llm, tools, inject_knowledge=False)
    nudge = llm.calls[2]["messages"][-1]["content"]
    assert nudge.startswith("Before answering, call") and "search_game_knowledge" in nudge
    assert "get_visible_enemies" in nudge  # "cavalry" also needs the visible enemies
    assert [c[0] for c in tools.calls] == ["get_player_resources", "search_game_knowledge"]
    assert res.plan_valid and len(llm.calls) == 4


async def test_coverage_check_silent_when_tools_were_called():
    llm = FakeLLM([tool_reply(("get_visible_enemies", {}), ("search_game_knowledge", {"query": "counter cavalry"})),
                   final_reply(LIVE_PLAN)])
    res = await run_agent("What counters the cavalry I can see?", LIVE_STATE, llm, StubTools())
    assert len(llm.calls) == 2 and res.plan_valid


async def test_hint_names_likely_tools_in_first_message():
    llm = FakeLLM([final_reply(LIVE_PLAN)])
    await run_agent("What counters the cavalry I can see?", LIVE_STATE, llm, StubTools())
    first = llm.calls[0]["messages"][1]["content"]
    assert "Tools this question likely needs:" in first
    assert "get_visible_enemies" in first and "search_game_knowledge" in first


async def test_no_hint_for_neutral_question():
    llm = FakeLLM([final_reply(LIVE_PLAN)])
    await run_agent("Give me a quick tip.", LIVE_STATE, llm, StubTools())
    assert "likely needs" not in llm.calls[0]["messages"][1]["content"]


async def test_knowledge_route_hints_and_nudges_search_only():
    llm = FakeLLM([final_reply(KNOWLEDGE_PLAN), tool_reply(("search_game_knowledge", {"query": "counter"})),
                   final_reply(KNOWLEDGE_PLAN)])
    res = await run_agent("Which unit counters cavalry?", KNOWLEDGE, llm, StubTools(), inject_knowledge=False)
    first = llm.calls[0]["messages"][1]["content"]
    assert "search_game_knowledge" in first.split("likely needs:")[1] and "get_visible_enemies" not in first
    nudge = llm.calls[1]["messages"][-1]["content"]
    assert nudge.startswith("Before answering, call") and "search_game_knowledge" in nudge
    assert "get_visible_enemies" not in nudge and res.plan_valid


async def test_attack_question_hints_own_army_and_cost_questions_hint_resources():
    llm = FakeLLM([final_reply(LIVE_PLAN)])
    await run_agent("Should I attack now?", LIVE_STATE, llm, StubTools())
    first = llm.calls[0]["messages"][1]["content"]
    assert "get_visible_enemies" in first and "get_army_status" in first
    llm = FakeLLM([final_reply(LIVE_PLAN)])
    await run_agent("Can I train 5 Spearmen now, and would they help against the units attacking?",
                    LIVE_STATE, llm, StubTools())
    first = llm.calls[0]["messages"][1]["content"]
    assert "get_player_resources" in first and "estimate_plan_cost" in first


async def test_knowledge_route_returns_no_actions():
    plan = dict(KNOWLEDGE_PLAN, actions=[{"action_type": "TRAIN_UNIT", "unit_type": "spearman", "count": 2,
                                          "reason": "Counters cavalry."}])
    res = await run_agent("Which unit counters archers?", KNOWLEDGE, FakeLLM([final_reply(plan)]), StubTools())
    assert res.plan_valid and res.plan["actions"] == []


async def test_prefetch_runs_hinted_argument_free_tools_before_first_turn():
    # "counter ... cavalry I can see" hints get_visible_enemies (prefetchable) and search_game_knowledge (needs a query)
    llm = FakeLLM([tool_reply(("search_game_knowledge", {"query": "counter cavalry"})), final_reply(LIVE_PLAN)])
    tools = StubTools()
    res = await run_agent("What counters the cavalry I can see?", LIVE_STATE, llm, tools, prefetch=True, inject_knowledge=False)
    first = llm.calls[0]["messages"]
    assert "Already fetched for you" in first[1]["content"] and "get_visible_enemies" in first[1]["content"]
    assert "search_game_knowledge" in first[1]["content"].split("likely needs:")[1]
    assert "get_visible_enemies" not in first[1]["content"].split("likely needs:")[1].split("Already")[0]
    # results ride inside the (last) user message, so Ollama's llama3.1 template still shows the tool schemas
    assert len(first) == 2 and first[1]["role"] == "user" and '"def_id": "cavalry"' in first[1]["content"]
    assert [(t["tool"], t.get("origin")) for t in res.tool_trace] == [("get_visible_enemies", "prefetch"),
                                                                     ("search_game_knowledge", None)]
    assert len(llm.calls) == 2 and res.plan_valid  # no coverage nudge needed


async def test_prefetch_repeat_call_is_served_from_cache_and_off_by_default():
    llm = FakeLLM([tool_reply(("get_visible_enemies", {}), ("search_game_knowledge", {"query": "x"})),
                   final_reply(LIVE_PLAN)])
    tools = StubTools()
    res = await run_agent("What counters the cavalry I can see?", LIVE_STATE, llm, tools, prefetch=True)
    assert [c[0] for c in tools.calls] == ["get_visible_enemies", "search_game_knowledge"]  # enemies read once
    assert res.tool_trace[1]["tool"] == "get_visible_enemies" and res.tool_trace[1]["cached"] is True
    llm = FakeLLM([final_reply(LIVE_PLAN)])
    res = await run_agent("What counters the cavalry I can see?", LIVE_STATE, llm, StubTools())
    assert "Already fetched" not in llm.calls[0]["messages"][1]["content"] and res.tool_trace == []


async def test_prefetch_never_on_knowledge_route_and_failure_limits_confidence():
    llm = FakeLLM([tool_reply(("search_game_knowledge", {"query": "counter"})), final_reply(KNOWLEDGE_PLAN)])
    tools = StubTools()
    await run_agent("Which unit counters cavalry?", KNOWLEDGE, llm, tools, prefetch=True, inject_knowledge=False)
    assert [c[0] for c in tools.calls] == ["search_game_knowledge"]
    llm = FakeLLM([tool_reply(("search_game_knowledge", {"query": "x"})), final_reply(LIVE_PLAN)])
    res = await run_agent("What counters the cavalry I can see?", LIVE_STATE, llm,
                          StubTools(fail={"get_visible_enemies"}), prefetch=True)
    assert res.tool_trace[0]["status"] == "ERROR" and res.plan["confidence"] <= 0.5


def test_coerce_args_parses_json_and_python_literal_strings():
    from agent.validation import parse_string_values as coerce_args
    want = [{"kind": "unit", "id": "archer", "count": 3}]
    assert coerce_args({"items": '[{"kind": "unit", "id": "archer", "count": 3}]'}) == {"items": want}
    assert coerce_args({"items": "[{'kind': 'unit', 'id': 'archer', 'count': 3}]"}) == {"items": want}
    assert coerce_args({"items": "[not valid", "query": "cavalry", "n": 2}) == {"items": "[not valid",
                                                                                "query": "cavalry", "n": 2}
    assert coerce_args({"items": "[__import__('os')]"})["items"] == "[__import__('os')]"  # never evaluated


async def test_service_prefetch_is_opt_in(monkeypatch, tmp_path):
    import agent.service as service

    class Pool:
        async def get(self, _):
            t = StubTools()
            t.tool_count = 8
            return t

    seen = []

    async def fake_run_agent(*a, prefetch=False, **kw):
        seen.append(prefetch)
        from agent.loop import AgentResult
        return AgentResult(plan={}, explanation="")
    monkeypatch.setattr(service, "run_agent", fake_run_agent)
    svc = service.AgentService(llm=FakeLLM(), pool=Pool())
    monkeypatch.delenv("AGENT_PREFETCH", raising=False)
    await svc.ask("q", LIVE_STATE, tmp_path / "s.json")
    monkeypatch.setenv("AGENT_PREFETCH", "1")
    await svc.ask("q", LIVE_STATE, tmp_path / "s.json")
    assert seen == [False, True]
