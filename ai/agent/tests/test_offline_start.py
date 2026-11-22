"""Groq unreachable at gateway start: the first question must not wait for Groq (startup probe + warm-up) and the
Groq 429 reason is logged without secrets."""
import time

import httpx

from agent.llm import HybridLLM, warm_up
from agent.llm.base import LLMReply, LLMUnavailable
from agent.llm.fake import FakeLLM, final_reply
from agent.llm.openai_compat import describe_429
from agent.loop import run_agent
from agent.router import LIVE_STATE

from .helpers import StubTools

PLAN = {"summary": "ok", "confidence": 0.5, "actions": [], "explanation": "ok."}


class DeadGroq:
    """Primary that is unreachable: ping fails, and a chat would hang for `hang_s` before failing."""
    name = "groq:dead"
    provider = "groq"
    supports_response_schema = True

    def __init__(self, reachable=False):
        self.reachable, self.chats = reachable, 0

    async def ping(self):
        return self.reachable

    async def chat(self, messages, tools, response_schema=None):
        self.chats += 1
        raise LLMUnavailable("groq unreachable")


class FakeOllama(FakeLLM):
    provider = "ollama"


async def test_probe_marks_unreachable_primary_down_so_first_question_skips_it():
    groq, ollama = DeadGroq(), FakeOllama([final_reply(PLAN)], name="ollama:fake")
    h = HybridLLM(groq, ollama)
    assert await h.probe_primary() is False
    res = await run_agent("Can I afford 3 archers?", LIVE_STATE, h, StubTools())
    assert groq.chats == 0 and res.llm == "ollama:fake" and res.plan_valid


async def test_reachable_primary_is_not_marked_down():
    groq, ollama = DeadGroq(reachable=True), FakeOllama(name="ollama:fake")
    h = HybridLLM(groq, ollama)
    assert await h.probe_primary() is True
    assert h._primary_down_until == 0.0


async def test_warm_up_loads_ollama_with_tools_and_probes_primary():
    groq, ollama = DeadGroq(), FakeOllama([final_reply("OK")], name="ollama:fake")
    h = HybridLLM(groq, ollama)
    tools = [{"type": "function", "function": {"name": "get_army_status", "parameters": {}}}]
    await warm_up(h, "SYSTEM", tools)
    assert len(ollama.calls) == 1 and ollama.calls[0]["tools"] == tools   # same shape as a real question
    assert ollama.calls[0]["messages"][0]["content"] == "SYSTEM"
    assert groq.chats == 0                                                  # Groq is only probed, never asked
    assert time.monotonic() < h._primary_down_until                          # ... and marked down


async def test_warm_up_survives_a_failing_ollama():
    class BadOllama(FakeOllama):
        async def chat(self, *a, **k):
            raise LLMUnavailable("ollama down")
    h = HybridLLM(DeadGroq(), BadOllama(name="ollama:bad"))
    await warm_up(h, "SYSTEM", [])  # must not raise


def test_describe_429_masks_secrets_and_names_the_limit():
    body = {"error": {"message": "Rate limit reached for model `openai/gpt-oss-20b` in organization `org_01abc123` "
                                "service tier `on_demand` on tokens per minute (TPM): Limit 8000, Used 7900, "
                                "Requested 900. Please try again in 3.2s. key gsk_SECRET99",
                      "type": "tokens", "code": "rate_limit_exceeded"}}
    r = httpx.Response(429, json=body, headers={"retry-after": "4", "x-ratelimit-remaining-tokens": "100",
                                                "authorization": "Bearer gsk_SECRET99"})
    text = describe_429(r)
    assert "type=tokens" in text and "code=rate_limit_exceeded" in text and "TPM" in text
    assert "retry-after" in text and "Limit 8000" in text
    assert "org_01abc123" not in text and "gsk_SECRET99" not in text and "authorization" not in text
    assert "type=?" in describe_429(httpx.Response(429, text="slow down"))


def test_rate_limit_info_is_structured_and_masked():
    from agent.llm.openai_compat import rate_limit_info
    r = httpx.Response(429, json={"error": {"message": "limit on tokens per minute (TPM) key gsk_SECRET99",
                                            "type": "tokens", "code": "rate_limit_exceeded"}},
                       headers={"retry-after": "4", "authorization": "Bearer gsk_SECRET99"})
    i = rate_limit_info(r)
    assert i["status"] == 429 and i["retry_after"] == "4" and i["limit"].startswith("TPM")
    assert "gsk_SECRET99" not in str(i) and "authorization" not in i["headers"]
