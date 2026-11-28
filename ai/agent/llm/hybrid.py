"""Primary provider with a fallback (LLM_PROVIDER=hybrid: Ollama -> Groq; LLM_PROVIDER=groq-first: Groq -> Ollama).

When the primary fails:
- rate limit (HTTP 429 or the primary's own budget guard): fallback at once, primary skipped until its token budget
  is expected back (Retry-After / x-ratelimit-* headers); never waits, never retries in a loop;
- request rejected (HTTP 400/413/422): fallback for this call only (the provider itself is up);
- anything else (connection refused, timeout, 5xx, 401): fallback, primary skipped for COOLDOWN_S.

Per question (start_request(), called by the agent loop): the whole question goes to the fallback when the primary
reports a token budget below `reserve_tokens` (the tokens one question needs), so a question is not switched to the
other model half-way. Once a question fell back, it stays on the fallback.
"""
from __future__ import annotations

import asyncio
import contextvars
import logging
import time

from .base import LLMRateLimited, LLMReply, LLMRequestRejected, LLMUnavailable

log = logging.getLogger("agent.llm")

# per question (asyncio task context): True = this question already uses the fallback
_on_fallback: contextvars.ContextVar[bool] = contextvars.ContextVar("llm_on_fallback", default=False)


class HybridLLM:
    COOLDOWN_S = 60.0  # after a primary outage, go straight to the fallback for a while
    MIN_RATE_COOLDOWN_S = 2.0
    PROBE_INTERVAL_S = 30.0

    supports_response_schema = True

    def __init__(self, primary, fallback=None, reserve_tokens: int = 0):
        self.primary = primary
        self.fallback = fallback
        self.reserve_tokens = reserve_tokens
        self._primary_down_until = 0.0
        self.name = primary.name if fallback is None else f"hybrid({primary.name}|{fallback.name})"

    @property
    def members(self) -> list:
        return [m for m in (self.primary, self.fallback) if m is not None]

    def start_request(self) -> None:
        """Called once per question before its first LLM call: choose the provider for this question."""
        use_fallback = False
        if self.fallback is not None:
            if time.monotonic() < self._primary_down_until:
                use_fallback = True
            elif self.reserve_tokens and callable(getattr(self.primary, "tokens_available", None)):
                avail = self.primary.tokens_available()
                if avail is not None and avail < self.reserve_tokens:
                    log.info("%s budget %d < %d per question; this question uses %s", self.primary.name,
                             int(avail), self.reserve_tokens, self.fallback.name)
                    use_fallback = True
        _on_fallback.set(use_fallback)

    def request_provider(self) -> str:
        """Name ("provider:model") of the member that answers this question (after start_request)."""
        if self.fallback is not None and (_on_fallback.get() or time.monotonic() < self._primary_down_until):
            return self.fallback.name
        return self.primary.name

    async def _call(self, llm, messages, tools, response_schema):
        if response_schema is not None and getattr(llm, "supports_response_schema", False):
            return await llm.chat(messages, tools, response_schema=response_schema)
        return await llm.chat(messages, tools)

    async def chat(self, messages, tools, response_schema=None) -> LLMReply:
        skip_primary = self.fallback is not None and (_on_fallback.get()
                                                      or time.monotonic() < self._primary_down_until)
        if not skip_primary:
            try:
                return await self._call(self.primary, messages, tools, response_schema)  # reply.provider = who
            except LLMUnavailable as e:
                if self.fallback is None:
                    raise
                if isinstance(e, LLMRateLimited):
                    self._primary_down_until = time.monotonic() + max(e.retry_after_s, self.MIN_RATE_COOLDOWN_S)
                    _on_fallback.set(True)
                elif not isinstance(e, LLMRequestRejected):
                    self._primary_down_until = time.monotonic() + self.COOLDOWN_S
                    _on_fallback.set(True)
                log.warning("primary LLM failed (%s); falling back to %s", e, self.fallback.name)
        try:
            return await self._call(self.fallback, messages, tools, response_schema)
        except LLMUnavailable as e:
            raise LLMUnavailable(f"all providers failed (last: {e})") from None

    def mark_primary_down(self, seconds: float) -> None:
        """Skip the primary for `seconds` (used by the startup probe)."""
        self._primary_down_until = max(self._primary_down_until, time.monotonic() + seconds)

    async def probe_primary(self) -> bool:
        """One cheap reachability check of the primary (GET /models, no tokens). Unreachable -> the primary is
        skipped for 2 * PROBE_INTERVAL_S, so the first question does not pay the primary's deadline."""
        if self.fallback is None:
            return True
        try:
            ok = await self.primary.ping()
        except Exception:  # noqa: BLE001
            ok = False
        if not ok:
            self.mark_primary_down(2 * self.PROBE_INTERVAL_S)
            log.warning("%s unreachable at probe; questions go to %s until it answers again", self.primary.name,
                        self.fallback.name)
        return ok

    async def watch_primary(self) -> None:
        """Background loop (gateway): re-probe the primary every PROBE_INTERVAL_S while it is marked down or was
        unreachable, so an offline start stays cheap for every question and a recovered Groq is used again."""
        while True:
            await asyncio.sleep(self.PROBE_INTERVAL_S)  # warm_up() already probed once at start
            await self.probe_primary()

    async def ping(self) -> bool:
        if await self.primary.ping():
            return True
        return bool(self.fallback) and await self.fallback.ping()
