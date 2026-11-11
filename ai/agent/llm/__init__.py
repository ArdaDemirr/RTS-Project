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


def _ollama() -> OpenAICompatLLM:
    base = env("OLLAMA_URL", "http://127.0.0.1:11434").rstrip("/") + "/v1"
    return OpenAICompatLLM("ollama", base, env("OLLAMA_MODEL", "llama3.1:8b"),
                           timeout_s=float(env("OLLAMA_TIMEOUT_S", "30")))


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
