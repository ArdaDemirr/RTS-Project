"""LLM adapters. make_llm() picks one from env LLM_PROVIDER=groq-first|hybrid|ollama|groq|fake
(hybrid = Ollama first, Groq fallback; groq-first = Groq first, Ollama fallback)."""
from __future__ import annotations

import asyncio
import copy
import logging

import httpx

from ..config import env
from .base import ChatLLM, LLMRateLimited, LLMReply, LLMRequestRejected, LLMUnavailable, ToolCall
from .fake import FakeLLM
from .hybrid import HybridLLM
from .openai_compat import OpenAICompatLLM

GROQ_URL = "https://api.groq.com/openai/v1"
DEFAULT_GROQ_MODEL = "openai/gpt-oss-20b"
# Tokens a WHOLE question may take from the Groq budget (at most GROQ_TOOL_ROUNDS=2 tool rounds + the answer, ~2k each;
# the own-economy line in the first message saves rounds). evaluation/results/adversarial.md:
# a question starts on Groq only with this much left, so it runs entirely on Groq or entirely on Ollama.
DEFAULT_RESERVE = 5000
WARMUP_TIMEOUT_S = 90.0  # loading llama3.1:8b cold can take > 30 s (the per-call OLLAMA_TIMEOUT_S)
log = logging.getLogger("agent.llm")

__all__ = ["ChatLLM", "LLMRateLimited", "LLMReply", "LLMRequestRejected", "LLMUnavailable", "ToolCall", "FakeLLM", "HybridLLM",
           "OpenAICompatLLM", "make_llm", "warm_up"]


def _keep_alive(value: str) -> str | int:
    """'30m' / '2h' stay strings; a bare number ('-1', '0', '600') is seconds and must be sent as a JSON number."""
    v = value.strip()
    try:
        return int(v)
    except ValueError:
        return v or "30m"


def _temperature() -> float:
    """LLM_TEMPERATURE (default 0: the same state gets the same advice). Bad values fall back to 0."""
    try:
        return max(0.0, min(2.0, float(env("LLM_TEMPERATURE", "0"))))
    except ValueError:
        return 0.0


def _ollama() -> OpenAICompatLLM:
    base = env("OLLAMA_URL", "http://127.0.0.1:11434").rstrip("/") + "/v1"
    # keep_alive: Ollama unloads an idle model after 5 min by default; a reload costs ~5-15 s on the next question.
    # Every request (and the gateway warm-up) renews this timer. "-1" = never unload, "0" = unload at once.
    return OpenAICompatLLM("ollama", base, env("OLLAMA_MODEL", "llama3.1:8b"),
                           timeout_s=float(env("OLLAMA_TIMEOUT_S", "30")), temperature=_temperature(),
                           extra_body={"keep_alive": _keep_alive(env("OLLAMA_KEEP_ALIVE", "30m")),
                                       **_ollama_penalties()},
                           max_tokens=int(env("OLLAMA_MAX_TOKENS", "300")))  # compact plans use ~60-150 tokens; caps a runaway


def _ollama_penalties() -> dict:
    """llama3.1 at temperature 0 can loop on one phrase. repeat_penalty (Ollama option, default 1.1 here) and
    frequency_penalty (OpenAI field Ollama maps to its sampler) damp that; OLLAMA_REPEAT_PENALTY /
    OLLAMA_FREQUENCY_PENALTY override, "off" or empty sends nothing. The loop also cuts repeated phrases."""
    out: dict = {}
    for key, name, default in (("repeat_penalty", "OLLAMA_REPEAT_PENALTY", "1.1"),
                               ("frequency_penalty", "OLLAMA_FREQUENCY_PENALTY", "0.2")):
        v = env(name, default).strip().lower()
        try:
            if v not in ("", "off"):
                out[key] = float(v)
        except ValueError:
            pass
    return out


def _groq_reasoning(model: str) -> dict:
    """gpt-oss models think before answering; 'low' keeps that short (reasoning tokens count against max_tokens
    and the per-minute token budget). GROQ_REASONING_EFFORT overrides it; 'off' sends nothing."""
    effort = env("GROQ_REASONING_EFFORT", "low" if "gpt-oss" in model else "").strip().lower()
    return {} if effort in ("", "off") else {"reasoning_effort": effort}


def _groq(first: bool = False) -> OpenAICompatLLM | None:
    """first=True (groq-first): a 429 is never retried and the token budget from the x-ratelimit-* headers is
    checked before each call, so a rate-limited question goes to Ollama at once instead of waiting."""
    key = env("GROQ_API_KEY")
    if not key:
        return None
    model = env("GROQ_MODEL", DEFAULT_GROQ_MODEL)
    return OpenAICompatLLM("groq", env("GROQ_URL", GROQ_URL), model, api_key=key,
                           timeout_s=float(env("GROQ_TIMEOUT_S", "10")), temperature=_temperature(),
                           extra_body=_groq_reasoning(model),
                           max_tokens=int(env("GROQ_MAX_TOKENS", "600")),
                           retry_429=not first, budget_guard=first,
                           # groq-first: a dead / silent Groq costs one question at most this long, then Ollama
                           # answers and Groq is skipped for 60 s (normal Groq calls take 0.5-1 s, slowest seen 4 s)
                           total_deadline_s=float(env("GROQ_DEADLINE_S", "4")) if first else 0.0)


def make_llm(provider: str | None = None) -> ChatLLM:
    p = (provider or env("LLM_PROVIDER") or "groq-first").strip().lower().replace("_", "-")
    if p == "fake":
        return FakeLLM()
    if p == "ollama":
        return _ollama()
    if p == "groq":
        g = _groq()
        if g is None:
            raise LLMUnavailable("LLM_PROVIDER=groq but GROQ_API_KEY is empty")
        return g
    if p == "groq-first":
        g = _groq(first=True)
        if g is None:  # no key: local model only
            log.warning("LLM_PROVIDER=groq-first but GROQ_API_KEY is empty; using Ollama only")
            return _ollama()
        return HybridLLM(g, _ollama(), reserve_tokens=int(env("GROQ_RESERVE_TOKENS", str(DEFAULT_RESERVE))))
    if p not in ("hybrid", "ollama-first"):
        raise LLMUnavailable(f"unknown LLM_PROVIDER {p!r} (use groq-first|hybrid|ollama|groq|fake)")
    return HybridLLM(_ollama(), _groq())


async def warm_up(llm, system_prompt: str, tools: list | None = None) -> None:
    """Gateway start (background): load the local Ollama model and, in parallel, probe the cloud primary once.
    The warm-up request has the shape of a real one (system prompt + the tool schemas), so Ollama's first real
    question is not a cold start. A cloud model needs no warm-up (it would only spend rate-limit budget); it is only
    probed (GET /models, no tokens), so an unreachable Groq is skipped from the very first question on."""
    members = getattr(llm, "members", [llm])
    jobs = []
    for m in members:
        if getattr(m, "provider", "") == "ollama":
            msgs = [{"role": "system", "content": system_prompt}, {"role": "user", "content": "Question: Reply with OK."}]
            # a cold model load takes longer than one answer: own, longer timeout (the per-call one stays short)
            w = copy.copy(m)
            if hasattr(w, "timeout"):
                w.timeout = httpx.Timeout(float(env("OLLAMA_WARMUP_TIMEOUT_S", str(WARMUP_TIMEOUT_S))), connect=3.0)
            jobs.append(w.chat(msgs, tools or None))
    if callable(getattr(llm, "probe_primary", None)):
        jobs.append(llm.probe_primary())
    for r in await asyncio.gather(*jobs, return_exceptions=True):
        if isinstance(r, Exception):
            log.warning("LLM warm-up step failed: %s", r)
