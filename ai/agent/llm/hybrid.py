"""Ollama first, Groq on connection error / timeout / HTTP error."""
from __future__ import annotations

import logging
import time

from .base import LLMReply, LLMUnavailable

log = logging.getLogger("agent.llm")


class HybridLLM:
    COOLDOWN_S = 60.0  # after a primary failure, go straight to the fallback for a while

    def __init__(self, primary, fallback=None):
        self.primary = primary
        self.fallback = fallback
        self._primary_down_until = 0.0
        self.name = primary.name if fallback is None else f"hybrid({primary.name}|{fallback.name})"

    async def chat(self, messages, tools) -> LLMReply:
        if self.fallback is None or time.monotonic() >= self._primary_down_until:
            try:
                return await self.primary.chat(messages, tools)  # reply.provider tells who answered
            except LLMUnavailable as e:
                if self.fallback is None:
                    raise
                self._primary_down_until = time.monotonic() + self.COOLDOWN_S
                log.warning("primary LLM failed (%s); falling back to %s", e, self.fallback.name)
        try:
            return await self.fallback.chat(messages, tools)
        except LLMUnavailable as e:
            raise LLMUnavailable(f"all providers failed (last: {e})") from None

    async def ping(self) -> bool:
        if await self.primary.ping():
            return True
        return bool(self.fallback) and await self.fallback.ping()
