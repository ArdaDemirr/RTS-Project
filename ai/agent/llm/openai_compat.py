"""OpenAI-compatible /chat/completions client (Ollama /v1 and Groq)."""
from __future__ import annotations

import asyncio
import json
import logging
import time
import uuid
from typing import Any

import httpx

from .base import LLMReply, LLMUnavailable, ToolCall


log = logging.getLogger("agent.llm")

RETRY_DELAYS_S = (2.0, 5.0)  # used when a 429 has no usable Retry-After; len = max retries
MAX_WAIT_S = 20.0
_RATE_HEADERS = ("x-ratelimit-remaining-requests", "x-ratelimit-remaining-tokens",
                 "x-ratelimit-reset-tokens")


async def _sleep(seconds: float) -> None:  # separate function so tests can patch it
    await asyncio.sleep(seconds)


def _retry_wait(resp: httpx.Response, attempt: int) -> float:
    try:
        wait = float(resp.headers.get("retry-after", ""))
        if wait < 0:
            raise ValueError
    except ValueError:
        wait = RETRY_DELAYS_S[attempt]
    return min(wait, MAX_WAIT_S)


class OpenAICompatLLM:
    def __init__(self, provider: str, base_url: str, model: str, api_key: str = "",
                 timeout_s: float = 40.0, temperature: float = 0.2, extra_body: dict[str, Any] | None = None,
                 max_tokens: int = 0):
        self.provider = provider
        self.extra_body = dict(extra_body or {})  # provider-specific fields, e.g. Ollama keep_alive
        self.max_tokens = max_tokens  # 0 = provider default (no cap)
        self.base_url = base_url.rstrip("/")
        self.model = model
        self._api_key = api_key  # never logged
        self.timeout = httpx.Timeout(timeout_s, connect=3.0)
        self.temperature = temperature
        self.name = f"{provider}:{model}"

    def _headers(self) -> dict[str, str]:
        h = {"Content-Type": "application/json"}
        if self._api_key:
            h["Authorization"] = f"Bearer {self._api_key}"
        return h

    def _log_rate_limits(self, r: httpx.Response) -> None:
        found = {h: r.headers[h] for h in _RATE_HEADERS if h in r.headers}
        if found:
            log.info("%s rate limits: %s", self.name, found)

    async def chat(self, messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None) -> LLMReply:
        body: dict[str, Any] = {"model": self.model, "messages": messages, "temperature": self.temperature,
                                **self.extra_body}
        if self.max_tokens:
            body["max_tokens"] = self.max_tokens
        if tools:
            body["tools"] = tools
            body["tool_choice"] = "auto"
        t0 = time.perf_counter()
        try:
            async with httpx.AsyncClient(timeout=self.timeout) as client:
                attempt = 0
                tool_retried = False
                while True:
                    r = await client.post(f"{self.base_url}/chat/completions", json=body,
                                          headers=self._headers())
                    self._log_rate_limits(r)
                    if r.status_code == 429 and attempt < len(RETRY_DELAYS_S):
                        wait = _retry_wait(r, attempt)
                        log.info("%s HTTP 429, retry %d in %.1fs", self.name, attempt + 1, wait)
                        await _sleep(wait)
                        attempt += 1
                        continue
                    if r.is_error:
                        log.warning("%s HTTP %d: %s", self.name, r.status_code, r.text[:300])
                        if r.status_code == 400 and "tool_use_failed" in r.text and not tool_retried:
                            tool_retried = True
                            continue
                    break
                r.raise_for_status()
                data = r.json()
        except httpx.HTTPStatusError as e:
            # Status only; the body may echo the request, never include headers.
            raise LLMUnavailable(f"{self.name} HTTP {e.response.status_code}") from None
        except (httpx.HTTPError, ValueError) as e:
            raise LLMUnavailable(f"{self.name} {type(e).__name__}") from None
        try:
            msg = data["choices"][0]["message"]
        except (KeyError, IndexError, TypeError):
            raise LLMUnavailable(f"{self.name} returned no choices") from None
        usage = data.get("usage") if isinstance(data, dict) else None
        if isinstance(usage, dict):
            log.info("%s %.2fs prompt=%s completion=%s tools=%s", self.name, time.perf_counter() - t0,
                     usage.get("prompt_tokens"), usage.get("completion_tokens"), bool(tools))
        calls = []
        for tc in msg.get("tool_calls") or []:
            fn = tc.get("function") or {}
            raw = fn.get("arguments")
            if isinstance(raw, dict):
                args = raw
            else:
                try:
                    args = json.loads(raw) if raw else {}
                except ValueError:
                    args = {}
            calls.append(ToolCall(id=tc.get("id") or f"call_{uuid.uuid4().hex[:8]}",
                                  name=fn.get("name", ""), arguments=args if isinstance(args, dict) else {}))
        return LLMReply(content=msg.get("content"), tool_calls=calls, provider=self.name)

    async def ping(self) -> bool:
        try:
            async with httpx.AsyncClient(timeout=httpx.Timeout(3.0)) as client:
                r = await client.get(f"{self.base_url}/models", headers=self._headers())
                return r.status_code == 200
        except httpx.HTTPError:
            return False
