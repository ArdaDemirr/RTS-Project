"""OpenAI-compatible /chat/completions client (Ollama /v1 and Groq)."""
from __future__ import annotations

import json
import uuid
from typing import Any

import httpx

from .base import LLMReply, LLMUnavailable, ToolCall


class OpenAICompatLLM:
    def __init__(self, provider: str, base_url: str, model: str, api_key: str = "",
                 timeout_s: float = 40.0, temperature: float = 0.2):
        self.provider = provider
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

    async def chat(self, messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None) -> LLMReply:
        body: dict[str, Any] = {"model": self.model, "messages": messages, "temperature": self.temperature}
        if tools:
            body["tools"] = tools
            body["tool_choice"] = "auto"
        try:
            async with httpx.AsyncClient(timeout=self.timeout) as client:
                r = await client.post(f"{self.base_url}/chat/completions", json=body, headers=self._headers())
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
