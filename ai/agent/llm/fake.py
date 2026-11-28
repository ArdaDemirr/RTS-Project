"""Deterministic scripted LLM for tests (no network)."""
from __future__ import annotations

import json
from typing import Any, Callable

from .base import LLMReply, ToolCall


def tool_reply(*calls: tuple[str, dict[str, Any]]) -> LLMReply:
    return LLMReply(content=None,
                    tool_calls=[ToolCall(id=f"call_{i}", name=n, arguments=a) for i, (n, a) in enumerate(calls)])


def final_reply(obj: Any, prefix: str = "") -> LLMReply:
    text = obj if isinstance(obj, str) else json.dumps(obj)
    return LLMReply(content=prefix + text)


EMPTY_FINAL = {"summary": "No action needed.", "confidence": 0.5, "actions": [],
               "explanation": "Nothing urgent was found."}


class FakeLLM:
    """Returns scripted replies in order; repeats the last one when the script runs out.

    `script` items are LLMReply or callables(messages, tools) -> LLMReply.
    """

    supports_response_schema = True

    def __init__(self, script: list[LLMReply | Callable[..., LLMReply]] | None = None, name: str = "fake:scripted"):
        self.script = list(script) if script else [final_reply(EMPTY_FINAL)]
        self.name = name
        self.calls: list[dict[str, Any]] = []

    async def chat(self, messages, tools, response_schema=None) -> LLMReply:
        self.calls.append({"messages": [dict(m) for m in messages], "tools": tools,
                           "response_schema": response_schema})
        item = self.script[min(len(self.calls) - 1, len(self.script) - 1)]
        reply = item(messages, tools) if callable(item) else item
        return LLMReply(content=reply.content, tool_calls=list(reply.tool_calls), provider=self.name,
                        usage=dict(reply.usage))

    async def ping(self) -> bool:
        return True
