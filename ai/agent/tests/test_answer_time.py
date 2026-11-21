"""Answer-time batch: provider order (groq-first), 429 / budget fallback, config, structured repair, compact schemas."""
import json

import httpx
import pytest

from agent.llm import HybridLLM, LLMRateLimited, LLMUnavailable, make_llm
from agent.llm import openai_compat
from agent.llm.fake import FakeLLM, final_reply, tool_reply
from agent.llm.openai_compat import OpenAICompatLLM, parse_duration
from agent.loop import FINAL_SCHEMA, run_agent
from agent.mcp_client import MODEL_PARAMS, compact_schema, mcp_tool_to_openai
from agent.router import LIVE_STATE
from agent.validation import validate_tool_args

from .helpers import StubTools

_OK = {"choices": [{"message": {"content": "hi"}}],
       "usage": {"prompt_tokens": 900, "completion_tokens": 40, "prompt_tokens_details": {"cached_tokens": 512}}}


def _transport(handler):
    real = httpx.AsyncClient

    def factory(*a, **kw):
        kw["transport"] = httpx.MockTransport(handler)
        return real(*a, **kw)
    return factory


@pytest.fixture
def no_sleep(monkeypatch):
    waited = []

    async def fake_sleep(s):
        waited.append(s)
    monkeypatch.setattr(openai_compat, "_sleep", fake_sleep)
    return waited


@pytest.fixture
def groq_env(monkeypatch):
    for k in ("GROQ_MODEL", "GROQ_MAX_TOKENS", "GROQ_TIMEOUT_S", "GROQ_REASONING_EFFORT", "GROQ_RESERVE_TOKENS",
              "OLLAMA_MODEL", "OLLAMA_MAX_TOKENS"):
        monkeypatch.delenv(k, raising=False)
    monkeypatch.setenv("GROQ_API_KEY", "test-key")


# ---------------------------------------------------------------- config / provider order

def test_groq_first_order_and_settings(groq_env, monkeypatch):
    monkeypatch.setenv("LLM_PROVIDER", "groq-first")
    llm = make_llm()
    assert isinstance(llm, HybridLLM)
    assert llm.primary.name == "groq:openai/gpt-oss-20b" and llm.fallback.name == "ollama:llama3.1:8b"
    assert llm.primary.retry_429 is False and llm.primary.budget_guard is True
    assert llm.primary.extra_body == {"reasoning_effort": "low"} and llm.primary.max_tokens == 600
    assert llm.reserve_tokens > 0 and llm.name == "hybrid(groq:openai/gpt-oss-20b|ollama:llama3.1:8b)"
    assert make_llm("groq_first").primary.provider == "groq"  # underscore spelling accepted


def test_old_order_still_selectable(groq_env, monkeypatch):
    for p in ("hybrid", "ollama-first"):
        llm = make_llm(p)
        assert llm.primary.provider == "ollama" and llm.fallback.provider == "groq"
        assert llm.fallback.retry_429 is True and llm.fallback.budget_guard is False


def test_groq_first_without_key_is_ollama_only(groq_env, monkeypatch):
    monkeypatch.delenv("GROQ_API_KEY")
    monkeypatch.setenv("GROQ_API_KEY", "")
    llm = make_llm("groq-first")
    assert llm.name.startswith("ollama:")


def test_models_and_limits_configurable(groq_env, monkeypatch):
    monkeypatch.setenv("OLLAMA_MODEL", "llama3.2:3b")
    monkeypatch.setenv("OLLAMA_MAX_TOKENS", "300")
    monkeypatch.setenv("GROQ_MODEL", "qwen/qwen3.8-27b")
    monkeypatch.setenv("GROQ_MAX_TOKENS", "400")
    monkeypatch.setenv("GROQ_RESERVE_TOKENS", "1234")
    llm = make_llm("groq-first")
    assert llm.fallback.name == "ollama:llama3.2:3b" and llm.fallback.max_tokens == 300
    assert llm.primary.name == "groq:qwen/qwen3.8-27b" and llm.primary.max_tokens == 400
    assert llm.primary.extra_body == {}  # no reasoning_effort for non-gpt-oss unless set
    assert llm.reserve_tokens == 1234
    monkeypatch.setenv("GROQ_REASONING_EFFORT", "none")
    assert make_llm("groq-first").primary.extra_body == {"reasoning_effort": "none"}


def test_parse_duration():
    assert parse_duration("5.482s") == pytest.approx(5.482)
    assert parse_duration("1m26.4s") == pytest.approx(86.4)
    assert parse_duration("120ms") == pytest.approx(0.12)
    assert parse_duration("2h3m") == pytest.approx(7380)
    assert parse_duration("7") == 7.0
    assert parse_duration("soon") is None and parse_duration(None) is None


# ---------------------------------------------------------------- 429 / budget fallback

def _groq(**kw):
    return OpenAICompatLLM("groq", "http://x/v1", "m", api_key="secret-key", max_tokens=600,
                           retry_429=False, budget_guard=True, **kw)


async def test_429_falls_back_at_once_without_waiting(monkeypatch, no_sleep, caplog):
    calls = []

    def handler(req):
        calls.append(req)
        return httpx.Response(429, headers={"retry-after": "7", "x-ratelimit-remaining-tokens": "0",
                                            "x-ratelimit-limit-tokens": "8000"})
    monkeypatch.setattr(httpx, "AsyncClient", _transport(handler))
    fallback = FakeLLM([final_reply("{}")], name="ollama:local")
    h = HybridLLM(_groq(), fallback)
    with caplog.at_level("INFO", logger="agent.llm"):
        r = await h.chat([{"role": "user", "content": "hi"}], None)
    assert r.provider == "ollama:local" and len(calls) == 1 and no_sleep == []  # no retry, no wait
    r = await h.chat([{"role": "user", "content": "again"}], None)  # still cooling down: Groq not even asked
    assert r.provider == "ollama:local" and len(calls) == 1
    assert "secret-key" not in caplog.text


async def test_429_without_fallback_raises_rate_limited(monkeypatch, no_sleep):
    monkeypatch.setattr(httpx, "AsyncClient", _transport(lambda req: httpx.Response(429)))
    with pytest.raises(LLMRateLimited):
        await _groq().chat([], None)
    assert no_sleep == []


async def test_low_budget_from_headers_skips_groq_without_a_request(monkeypatch):
    calls = []

    def handler(req):
        calls.append(req)
        return httpx.Response(200, json=_OK, headers={"x-ratelimit-remaining-tokens": "50",
                                                      "x-ratelimit-limit-tokens": "8000",
                                                      "x-ratelimit-reset-tokens": "59s"})
    monkeypatch.setattr(httpx, "AsyncClient", _transport(handler))
    groq = _groq()
    fallback = FakeLLM([final_reply("{}")], name="ollama:local")
    h = HybridLLM(groq, fallback)
    assert (await h.chat([{"role": "user", "content": "hi"}], None)).provider == "groq:m"
    assert groq.tokens_available() == pytest.approx(50, abs=20)
    big = [{"role": "user", "content": "x" * 7000}]  # ~2000 new tokens > budget
    assert (await h.chat(big, None)).provider == "ollama:local"
    assert len(calls) == 1  # the second call never reached Groq


async def test_question_starts_on_fallback_when_budget_below_reserve(monkeypatch):
    monkeypatch.setattr(httpx, "AsyncClient", _transport(lambda req: pytest.fail("Groq must not be called")))
    groq = _groq()
    groq._budget = (1000.0, 8000.0, openai_compat.time.monotonic())
    fallback = FakeLLM([final_reply({"summary": "ok", "confidence": 0.5, "actions": [], "explanation": "ok"})],
                       name="ollama:local")
    h = HybridLLM(groq, fallback, reserve_tokens=3000)
    res = await run_agent("What should I build next?", LIVE_STATE, h, StubTools())
    assert res.llm == "ollama:local" and res.plan_valid


async def test_rejected_request_falls_back_for_that_call_only(monkeypatch):
    calls = []

    def handler(req):
        calls.append(req)
        return httpx.Response(400, text="bad args") if len(calls) == 1 else httpx.Response(200, json=_OK)
    monkeypatch.setattr(httpx, "AsyncClient", _transport(handler))
    h = HybridLLM(_groq(), FakeLLM([final_reply("{}")], name="ollama:local"))
    assert (await h.chat([], None)).provider == "ollama:local"
    assert (await h.chat([], None)).provider == "groq:m" and len(calls) == 2


async def test_all_down_still_unavailable(monkeypatch):
    monkeypatch.setattr(httpx, "AsyncClient", _transport(lambda req: httpx.Response(429)))

    class Down:
        name = "ollama:x"

        async def chat(self, m, t):
            raise LLMUnavailable("refused")
    with pytest.raises(LLMUnavailable, match="all providers failed"):
        await HybridLLM(_groq(), Down()).chat([], None)


def test_follow_up_turn_costs_only_the_new_part():
    g = _groq()
    msgs = [{"role": "user", "content": "x" * 3500}]  # ~1000 tokens
    assert g.call_cost(msgs, None) >= 1000
    g._last_prompt = (1000, openai_compat.time.monotonic())
    assert g.call_cost(msgs, None) < 500  # same prefix was just sent (cached tokens are not charged)


# ---------------------------------------------------------------- structured output, compact prompt

async def test_repair_turn_uses_structured_output(monkeypatch):
    good = {"summary": "ok", "confidence": 0.5, "actions": [], "explanation": "Fine."}
    llm = FakeLLM([final_reply("not json at all"), final_reply(good)])
    res = await run_agent("What should I build next?", LIVE_STATE, llm, StubTools())
    assert res.plan_valid
    assert llm.calls[0]["response_schema"] is None and llm.calls[0]["tools"]  # tool turn: no schema
    assert llm.calls[1]["tools"] is None and llm.calls[1]["response_schema"] is FINAL_SCHEMA


async def test_response_format_sent_only_without_tools(monkeypatch):
    bodies = []

    def handler(req):
        bodies.append(json.loads(req.content))
        return httpx.Response(200, json=_OK)
    monkeypatch.setattr(httpx, "AsyncClient", _transport(handler))
    llm = OpenAICompatLLM("ollama", "http://x/v1", "m")
    await llm.chat([], None, response_schema=FINAL_SCHEMA)
    assert bodies[-1]["response_format"]["json_schema"]["schema"] is not None
    await llm.chat([], [{"type": "function", "function": {"name": "t"}}], response_schema=FINAL_SCHEMA)
    assert "response_format" not in bodies[-1]


def test_final_schema_keeps_the_plan_contract():
    from agent.loop import PLAN_SCHEMA
    assert FINAL_SCHEMA["properties"]["actions"] == PLAN_SCHEMA["properties"]["actions"]
    assert set(PLAN_SCHEMA["required"]) | {"explanation"} == set(FINAL_SCHEMA["required"])


def test_compact_schema_inlines_refs_and_drops_noise():
    schema = {"$defs": {"Item": {"title": "Item", "type": "object", "properties": {
        "id": {"title": "Id", "type": "string"}}, "required": ["id"]}},
        "properties": {"items": {"anyOf": [{"type": "array", "items": {"$ref": "#/$defs/Item"}}, {"type": "null"}],
                                 "default": None, "title": "Items"},
                       "n": {"default": 1, "title": "N", "type": "integer"}}, "type": "object"}
    out = compact_schema(schema)
    assert out == {"properties": {"items": {"type": "array", "items": {"type": "object", "properties": {
        "id": {"type": "string"}}, "required": ["id"]}}, "n": {"default": 1, "type": "integer"}},
        "type": "object"}

    class T:
        name = "estimate_plan_cost"
        description = "Cost.\n    More."
        inputSchema = {"properties": {"items": {"type": "array"}, "unit_type": {"type": "string"},
                                      "count": {"type": "integer"}}, "type": "object"}
    fn = mcp_tool_to_openai(T())["function"]  # the explicit model schema replaces the server's wider one
    assert fn["parameters"] == MODEL_PARAMS["estimate_plan_cost"] and fn["parameters"]["required"] == ["items"]
    assert fn["parameters"]["properties"]["items"]["items"]["required"] == ["id"]
    assert "spearman" in fn["parameters"]["properties"]["items"]["items"]["properties"]["id"]["enum"]
    assert fn["description"] == "Cost. More."


def test_validate_tool_args_reshapes_but_never_invents():
    def n(name, args):
        return validate_tool_args(name, args, {"function": {"parameters": MODEL_PARAMS.get(name, {})}})
    assert n("estimate_plan_cost", {"items": ["spearman", 5]})["items"] == [
        {"kind": "unit", "id": "spearman", "count": 5}]
    assert n("estimate_plan_cost", {"items": [["tech", "age_2"]]})["items"] == [{"kind": "tech", "id": "age_2"}]
    assert n("estimate_plan_cost", {"items": [{"unit_type": "archer", "count": 2}]})["items"] == [
        {"kind": "unit", "id": "archer", "count": 2}]
    assert n("estimate_plan_cost", {"items": {"id": "archer", "count": 3}})["items"] == [
        {"id": "archer", "count": 3, "kind": "unit"}]
    assert n("estimate_plan_cost", {"unit_type": "archer", "count": 3}) == {  # flat call
        "items": [{"kind": "unit", "id": "archer", "count": 3}]}
    assert n("estimate_plan_cost", {"items": ["mage"]}) == {"items": [{"id": "mage"}]}  # unknown id: tool reports it
    good = {"items": [{"kind": "unit", "id": "archer", "count": 3}]}
    assert n("estimate_plan_cost", good) == good
    assert n("search_game_knowledge", {"q": "cavalry counter"}) == {"query": "cavalry counter"}
    assert n("search_game_knowledge", {"ids": ["farm", "archer"]}) == {"query": "farm archer"}
    assert n("search_game_knowledge", {"query": "x", "top_k": 5}) == {"query": "x"}  # server default top_k


async def test_several_tool_calls_in_one_turn_are_all_run():
    llm = FakeLLM([tool_reply(("get_visible_enemies", {}), ("get_player_resources", {}),
                              ("estimate_plan_cost", {"items": ["spearman", 4]})),
                   final_reply({"summary": "ok", "confidence": 0.7, "actions": [], "explanation": "x"})])
    tools = StubTools()
    res = await run_agent("Enemy cavalry east, can I afford spearmen?", LIVE_STATE, llm, tools)
    assert [c[0] for c in tools.calls] == ["get_visible_enemies", "get_player_resources", "estimate_plan_cost"]
    assert tools.calls[2][1] == {"items": [{"kind": "unit", "id": "spearman", "count": 4}]}
    assert res.llm_calls <= 3


# ---------------------------------------------------------------- offline Groq: lose at most one deadline per question

async def test_silent_groq_costs_one_deadline_then_is_skipped(monkeypatch):
    import asyncio
    import time as _time
    calls = []

    async def handler(req):
        calls.append(req)
        await asyncio.sleep(5)  # connected, but never answers (read timeout would be 10 s)
        return httpx.Response(200, json=_OK)
    monkeypatch.setattr(httpx, "AsyncClient", _transport(handler))
    h = HybridLLM(_groq(total_deadline_s=0.2), FakeLLM([final_reply("{}")], name="ollama:local"))
    h.start_request()
    t0 = _time.perf_counter()
    assert (await h.chat([], None)).provider == "ollama:local"
    assert _time.perf_counter() - t0 < 1.0
    for _ in range(3):  # later turns of the same question and the next questions: Groq not asked (60 s skip)
        assert (await h.chat([], None)).provider == "ollama:local"
    h.start_request()
    assert (await h.chat([], None)).provider == "ollama:local" and len(calls) == 1


async def test_connect_error_marks_groq_down_at_once(monkeypatch):
    calls = []

    def handler(req):
        calls.append(req)
        raise httpx.ConnectTimeout("unreachable")
    monkeypatch.setattr(httpx, "AsyncClient", _transport(handler))
    h = HybridLLM(_groq(), FakeLLM([final_reply("{}")], name="ollama:local"))
    h.start_request()
    assert (await h.chat([], None)).provider == "ollama:local"
    assert (await h.chat([], None)).provider == "ollama:local" and len(calls) == 1
    assert h._primary_down_until - openai_compat.time.monotonic() > 50  # the 60 s skip


def test_groq_first_has_a_deadline_plain_groq_does_not(groq_env, monkeypatch):
    assert make_llm("groq-first").primary.total_deadline_s == 4.0
    monkeypatch.setenv("GROQ_DEADLINE_S", "2.5")
    assert make_llm("groq-first").primary.total_deadline_s == 2.5
    assert make_llm("groq").total_deadline_s == 0.0


async def test_429_reason_is_logged_without_secrets(monkeypatch, no_sleep, caplog):
    body = {"error": {"message": "Rate limit reached ... on tokens per day (TPD): Limit 200000, Used 199900, "
                                "Requested 900. org_01abc123", "type": "tokens", "code": "rate_limit_exceeded"}}
    monkeypatch.setattr(httpx, "AsyncClient", _transport(lambda req: httpx.Response(429, json=body, headers={"retry-after": "60"})))
    h = HybridLLM(_groq(), FakeLLM([final_reply("{}")], name="ollama:local"))
    with caplog.at_level("INFO", logger="agent.llm"):
        await h.chat([{"role": "user", "content": "hi"}], None)
    assert "type=tokens" in caplog.text and "TPD" in caplog.text and "retry-after" in caplog.text
    assert "secret-key" not in caplog.text and "org_01abc123" not in caplog.text
