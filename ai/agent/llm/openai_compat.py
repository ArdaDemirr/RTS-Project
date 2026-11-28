"""OpenAI-compatible /chat/completions client (Ollama /v1 and Groq)."""
from __future__ import annotations

import asyncio
import json
import logging
import re
import time
import uuid
from typing import Any

import httpx

from .base import LLMRateLimited, LLMReply, LLMRequestRejected, LLMUnavailable, ToolCall


log = logging.getLogger("agent.llm")

RETRY_DELAYS_S = (2.0, 5.0)  # used when a 429 has no usable Retry-After; len = max retries
MAX_WAIT_S = 20.0
_RATE_HEADERS = ("x-ratelimit-remaining-requests", "x-ratelimit-remaining-tokens",
                 "x-ratelimit-reset-tokens")
CHARS_PER_TOKEN = 3.5  # rough prompt-size estimate for the budget guard (JSON + English text)
# Groq does not count cached prompt tokens against the per-minute budget, and max_tokens is not reserved
# (measured, evaluation/results/answer-time.md). A follow-up turn of the same question resends the previous prompt
# as its prefix, so it costs about the new part only. CALL_OVERHEAD covers the completion and cache-block rounding.
CALL_OVERHEAD = 300
PREFIX_TTL_S = 120.0


async def _sleep(seconds: float) -> None:  # separate function so tests can patch it
    await asyncio.sleep(seconds)


def parse_duration(value: str | None) -> float | None:
    """Groq reset headers: '5.482s', '1m26.4s', '2h3m', '120ms' -> seconds (None if unreadable)."""
    if not value:
        return None
    v = value.strip()
    try:
        return float(v)
    except ValueError:
        pass
    parts = re.findall(r"(\d+(?:\.\d+)?)(ms|h|m|s)", v)
    if not parts or "".join(n + u for n, u in parts) != v:
        return None
    mult = {"ms": 0.001, "s": 1.0, "m": 60.0, "h": 3600.0}
    return sum(float(n) * mult[u] for n, u in parts)


def _retry_wait(resp: httpx.Response, attempt: int) -> float:
    try:
        wait = float(resp.headers.get("retry-after", ""))
        if wait < 0:
            raise ValueError
    except ValueError:
        wait = RETRY_DELAYS_S[attempt]
    return min(wait, MAX_WAIT_S)


_SECRET_RX = re.compile(r"(gsk_[A-Za-z0-9]+|org_[A-Za-z0-9]+|sk-[A-Za-z0-9_-]{8,}|Bearer\s+\S+)")
_LIMIT_KINDS = {"TPM": "tokens per minute", "TPD": "tokens per day", "RPM": "requests per minute",
                "RPD": "requests per day"}


def rate_limit_info(r: httpx.Response) -> dict[str, Any]:
    """What an HTTP 429 says: error type/code, which limit (TPM/TPD/RPM/RPD), Retry-After and the x-ratelimit-*
    values. Keys and organisation ids are masked; no request data, no auth headers."""
    typ = code = msg = ""
    try:
        err = r.json().get("error") or {}
        typ, code, msg = str(err.get("type") or ""), str(err.get("code") or ""), str(err.get("message") or "")
    except (ValueError, AttributeError):
        msg = r.text[:200]
    msg = _SECRET_RX.sub("***", " ".join(msg.split()))[:300]
    kind = next((f"{k} ({v})" for k, v in _LIMIT_KINDS.items() if f"({k})" in msg or f" {v}" in msg), "unknown")
    hdr = {h: r.headers[h] for h in ("retry-after", *_RATE_HEADERS, "x-ratelimit-limit-tokens",
                                     "x-ratelimit-limit-requests", "x-ratelimit-reset-requests") if h in r.headers}
    return {"status": r.status_code, "error_type": typ or "?", "error_code": code or "?", "limit": kind,
            "retry_after": r.headers.get("retry-after"), "headers": hdr, "message": msg}


def describe_429(r: httpx.Response) -> str:
    """One log line for an HTTP 429 (see rate_limit_info)."""
    i = rate_limit_info(r)
    return f"type={i['error_type']} code={i['error_code']} limit={i['limit']} headers={i['headers']} message={i['message']!r}"


# The gateway sets this to write the 429 details into its JSONL event log (called with a dict, must not raise).
event_sink = None


def _emit_rate_limit(provider: str, r: httpx.Response) -> None:
    if event_sink is None:
        return
    try:
        event_sink({"provider": provider, **rate_limit_info(r)})
    except Exception:  # noqa: BLE001  logging must never break a request
        log.debug("rate-limit event sink failed", exc_info=True)


def estimate_tokens(messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None) -> int:
    chars = len(json.dumps(messages, ensure_ascii=False)) + (len(json.dumps(tools)) if tools else 0)
    return int(chars / CHARS_PER_TOKEN)


class OpenAICompatLLM:
    """retry_429=True: a 429 is retried (at most len(RETRY_DELAYS_S) times, waits capped at MAX_WAIT_S).
    retry_429=False (used when another provider is the fallback): a 429 raises LLMRateLimited at once.
    budget_guard=True also refuses a call locally (no HTTP request, LLMRateLimited) when the token budget read from
    the last x-ratelimit-* headers, refilled linearly since then, is smaller than the estimated cost of the call."""

    supports_response_schema = True

    def __init__(self, provider: str, base_url: str, model: str, api_key: str = "",
                 timeout_s: float = 40.0, temperature: float = 0.0, extra_body: dict[str, Any] | None = None,
                 max_tokens: int = 0, retry_429: bool = True, budget_guard: bool = False,
                 total_deadline_s: float = 0.0):
        self.provider = provider
        self.extra_body = dict(extra_body or {})  # provider-specific fields, e.g. Ollama keep_alive
        self.max_tokens = max_tokens  # 0 = provider default (no cap)
        self.base_url = base_url.rstrip("/")
        self.model = model
        self._api_key = api_key  # never logged
        self.timeout = httpx.Timeout(timeout_s, connect=3.0)
        self.temperature = temperature
        self.retry_429 = retry_429
        self.budget_guard = budget_guard
        # >0: the whole call (connect + answer, incl. the one tool_use_failed retry) must finish within this time,
        # else LLMUnavailable. Used when a fallback exists, so a dead or silent provider costs at most this once.
        self.total_deadline_s = total_deadline_s
        self.name = f"{provider}:{model}"
        # last token budget seen in the headers: (remaining, limit per minute, monotonic time read)
        self._budget: tuple[float, float, float] | None = None
        self._last_prompt: tuple[int, float] | None = None  # (prompt tokens of the last answered call, time)

    def _headers(self) -> dict[str, str]:
        h = {"Content-Type": "application/json"}
        if self._api_key:
            h["Authorization"] = f"Bearer {self._api_key}"
        return h

    def _read_rate_limits(self, r: httpx.Response) -> None:
        found = {h: r.headers[h] for h in _RATE_HEADERS if h in r.headers}
        if found:
            log.info("%s rate limits: %s", self.name, found)
        try:
            remaining = float(r.headers["x-ratelimit-remaining-tokens"])
        except (KeyError, ValueError):
            return
        try:
            limit = float(r.headers.get("x-ratelimit-limit-tokens") or 0)
        except ValueError:
            limit = 0.0
        if limit <= 0:  # no limit header: derive the refill rate from the reset time if possible
            reset = parse_duration(r.headers.get("x-ratelimit-reset-tokens"))
            limit = remaining + 1 if not reset else max(remaining, 1.0) * 60.0 / max(reset, 1e-3)
        self._budget = (remaining, limit, time.monotonic())

    def tokens_available(self) -> float | None:
        """Tokens-per-minute budget left now (None = unknown / no limit headers seen yet)."""
        if self._budget is None:
            return None
        remaining, limit, at = self._budget
        return min(limit, remaining + (time.monotonic() - at) * limit / 60.0)

    def seconds_until(self, tokens: float) -> float:
        """How long until `tokens` are available again (0 if they already are or the budget is unknown)."""
        avail = self.tokens_available()
        if avail is None or avail >= tokens or self._budget is None:
            return 0.0
        return (tokens - avail) * 60.0 / max(self._budget[1], 1.0)

    def call_cost(self, messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None) -> int:
        """Estimated tokens this call takes from the budget: the prompt part not cached by the previous call
        (a recent call with a prompt at most this long is taken as the cached prefix) + CALL_OVERHEAD."""
        est = estimate_tokens(messages, tools)
        if self._last_prompt is not None:
            last, at = self._last_prompt
            if time.monotonic() - at < PREFIX_TTL_S and last <= est * 1.25:
                return max(0, est - last) + CALL_OVERHEAD
        return est + CALL_OVERHEAD

    async def chat(self, messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None,
                   response_schema: dict[str, Any] | None = None) -> LLMReply:
        body: dict[str, Any] = {"model": self.model, "messages": messages, "temperature": self.temperature,
                                **self.extra_body}
        if self.max_tokens:
            body["max_tokens"] = self.max_tokens
        if tools:
            body["tools"] = tools
            body["tool_choice"] = "auto"
        elif response_schema:
            # Structured output (Ollama: grammar-constrained; Groq: best-effort json_schema). Never together with
            # tools: Groq rejects that combination, and on Ollama it would rule out tool calls.
            body["response_format"] = {"type": "json_schema",
                                       "json_schema": {"name": "answer", "schema": response_schema,
                                                       "strict": False}}
        if self.budget_guard:
            need = self.call_cost(messages, tools)
            avail = self.tokens_available()
            if avail is not None and avail < need:
                log.info("%s token budget low (%d left, ~%d needed); not sent", self.name, int(avail), need)
                raise LLMRateLimited(f"{self.name} token budget low", retry_after_s=self.seconds_until(need))
        t0 = time.perf_counter()
        if self.total_deadline_s > 0:
            try:
                data = await asyncio.wait_for(self._post(body), self.total_deadline_s)
            except asyncio.TimeoutError:
                raise LLMUnavailable(f"{self.name} no answer within {self.total_deadline_s:g}s") from None
        else:
            data = await self._post(body)
        return self._reply(data, t0, tools, response_schema)

    async def _post(self, body: dict[str, Any]) -> Any:
        try:
            async with httpx.AsyncClient(timeout=self.timeout) as client:
                attempt = 0
                tool_retried = False
                while True:
                    r = await client.post(f"{self.base_url}/chat/completions", json=body,
                                          headers=self._headers())
                    self._read_rate_limits(r)
                    if r.status_code == 429:
                        log.warning("%s HTTP 429 %s", self.name, describe_429(r))
                        _emit_rate_limit(self.name, r)
                        if not self.retry_429:  # a fallback exists: never wait here
                            wait = _retry_wait(r, 0) if r.headers.get("retry-after") else 0.0
                            log.info("%s HTTP 429, no retry (retry-after %.1fs)", self.name, wait)
                            if self._budget is not None:
                                self._budget = (0.0, self._budget[1], time.monotonic())
                            raise LLMRateLimited(f"{self.name} HTTP 429", retry_after_s=wait)
                        if attempt < len(RETRY_DELAYS_S):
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
            code = e.response.status_code
            if code == 429:
                raise LLMRateLimited(f"{self.name} HTTP 429") from None
            if code in (400, 413, 422):  # this conversation was rejected; the provider itself works
                raise LLMRequestRejected(f"{self.name} HTTP {code}") from None
            raise LLMUnavailable(f"{self.name} HTTP {code}") from None
        except (httpx.HTTPError, ValueError) as e:
            raise LLMUnavailable(f"{self.name} {type(e).__name__}") from None
        return data

    def _reply(self, data: Any, t0: float, tools, response_schema) -> LLMReply:
        try:
            msg = data["choices"][0]["message"]
        except (KeyError, IndexError, TypeError):
            raise LLMUnavailable(f"{self.name} returned no choices") from None
        usage = data.get("usage") if isinstance(data, dict) else None
        counted: dict[str, int] = {}
        if isinstance(usage, dict):
            details = usage.get("prompt_tokens_details") or {}
            cached = details.get("cached_tokens") if isinstance(details, dict) else None
            log.info("%s %.2fs prompt=%s cached=%s completion=%s tools=%s schema=%s", self.name,
                     time.perf_counter() - t0, usage.get("prompt_tokens"), cached, usage.get("completion_tokens"),
                     bool(tools), bool(response_schema and not tools))
            if isinstance(usage.get("prompt_tokens"), int):
                self._last_prompt = (usage["prompt_tokens"], time.monotonic())
            for key, src in (("prompt", usage.get("prompt_tokens")), ("cached", cached),
                             ("completion", usage.get("completion_tokens"))):
                if isinstance(src, int):
                    counted[key] = src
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
        return LLMReply(content=msg.get("content"), tool_calls=calls, provider=self.name, usage=counted)

    async def ping(self) -> bool:
        try:
            async with httpx.AsyncClient(timeout=httpx.Timeout(3.0)) as client:
                r = await client.get(f"{self.base_url}/models", headers=self._headers())
                return r.status_code == 200
        except httpx.HTTPError:
            return False
