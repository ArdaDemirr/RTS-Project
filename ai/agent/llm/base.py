"""Provider-neutral chat interface (OpenAI chat-completions message shapes)."""
from __future__ import annotations

from dataclasses import dataclass, field
from typing import Any, Protocol


class LLMUnavailable(RuntimeError):
    """No LLM provider could be reached (gateway maps this to 503)."""


@dataclass
class ToolCall:
    id: str
    name: str
    arguments: dict[str, Any]


@dataclass
class LLMReply:
    content: str | None
    tool_calls: list[ToolCall] = field(default_factory=list)
    provider: str = ""  # "provider:model" that actually answered

    def as_message(self) -> dict[str, Any]:
        """Assistant message to append to the conversation."""
        import json
        msg: dict[str, Any] = {"role": "assistant", "content": self.content or ""}
        if self.tool_calls:
            msg["tool_calls"] = [
                {"id": tc.id, "type": "function",
                 "function": {"name": tc.name, "arguments": json.dumps(tc.arguments)}}
                for tc in self.tool_calls
            ]
        return msg


class ChatLLM(Protocol):
    name: str  # "provider:model"

    async def chat(self, messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None) -> LLMReply: ...

    async def ping(self) -> bool: ...
