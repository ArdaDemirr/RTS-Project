"""Provider-neutral chat interface (OpenAI chat-completions message shapes)."""
from __future__ import annotations

from dataclasses import dataclass, field
from typing import Any, Protocol


class LLMUnavailable(RuntimeError):
    """No LLM provider could be reached (gateway maps this to 503)."""


class LLMRateLimited(LLMUnavailable):
    """HTTP 429, or the provider's remaining token budget is too low for this request.
    `retry_after_s`: when the budget is expected back (0 = unknown)."""

    def __init__(self, msg: str, retry_after_s: float = 0.0):
        super().__init__(msg)
        self.retry_after_s = retry_after_s


class LLMRequestRejected(LLMUnavailable):
    """HTTP 4xx other than 429 (bad request for this conversation); the provider itself is up."""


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
    usage: dict[str, int] = field(default_factory=dict)  # {"prompt", "cached", "completion"} tokens when reported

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

    # response_schema (optional keyword, only for adapters with supports_response_schema = True): JSON schema the
    # answer must follow (structured output). Only sent on turns without tools.
    async def chat(self, messages: list[dict[str, Any]], tools: list[dict[str, Any]] | None) -> LLMReply: ...

    async def ping(self) -> bool: ...
