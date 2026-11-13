"""LLM adapters. make_llm() picks one from env LLM_PROVIDER=hybrid|ollama|groq|fake."""
from __future__ import annotations

from ..config import env
from .base import ChatLLM, LLMReply, LLMUnavailable, ToolCall
from .fake import FakeLLM
from .hybrid import HybridLLM
from .openai_compat import OpenAICompatLLM

GROQ_URL = "https://api.groq.com/openai/v1"

__all__ = ["ChatLLM", "LLMReply", "LLMUnavailable", "ToolCall", "FakeLLM", "HybridLLM",
           "OpenAICompatLLM", "make_llm"]


def _keep_alive(value: str) -> str | int:
    """'30m' / '2h' stay strings; a bare number ('-1', '0', '600') is seconds and must be sent as a JSON number."""
    v = value.strip()
    try:
        return int(v)
    except ValueError:
        return v or "30m"


def _ollama() -> OpenAICompatLLM:
    base = env("OLLAMA_URL", "http://127.0.0.1:11434").rstrip("/") + "/v1"
    # keep_alive: Ollama unloads an idle model after 5 min by default; a reload costs ~5-15 s on the next question.
    # Every request (and the gateway warm-up) renews this timer. "-1" = never unload, "0" = unload at once.
    return OpenAICompatLLM("ollama", base, env("OLLAMA_MODEL", "llama3.1:8b"),
                           timeout_s=float(env("OLLAMA_TIMEOUT_S", "30")),
                           extra_body={"keep_alive": _keep_alive(env("OLLAMA_KEEP_ALIVE", "30m"))},
                           max_tokens=int(env("OLLAMA_MAX_TOKENS", "1024")))  # final plans use ~150-300 tokens


def _groq() -> OpenAICompatLLM | None:
    key = env("GROQ_API_KEY")
    if not key:
        return None
    return OpenAICompatLLM("groq", env("GROQ_URL", GROQ_URL), env("GROQ_MODEL", "openai/gpt-oss-20b"),
                           api_key=key, timeout_s=20.0)


def make_llm(provider: str | None = None) -> ChatLLM:
    p = (provider or env("LLM_PROVIDER") or "hybrid").strip().lower()
    if p == "fake":
        return FakeLLM()
    if p == "ollama":
        return _ollama()
    if p == "groq":
        g = _groq()
        if g is None:
            raise LLMUnavailable("LLM_PROVIDER=groq but GROQ_API_KEY is empty")
        return g
    if p != "hybrid":
        raise LLMUnavailable(f"unknown LLM_PROVIDER {p!r} (use ollama|groq|hybrid|fake)")
    return HybridLLM(_ollama(), _groq())
