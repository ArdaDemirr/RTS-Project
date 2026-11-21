"""MCP stdio client: one long-lived server subprocess per session file.

The MCP server (`python -m mcp_server.server`, cwd ai/) reads only the file named by env RTS_SESSION_FILE,
so each match_id gets its own subprocess. A small pool keeps them alive across requests.
"""
from __future__ import annotations

import asyncio
import copy
import json
import logging
import os
import sys
from collections import OrderedDict
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Protocol

from .config import AI_DIR, gamedata_dir
from .validation import PLAN_IDS

log = logging.getLogger("agent.mcp")

TOOL_TIMEOUT_S = 8.0
START_TIMEOUT_S = 20.0
SECRET_ENV = {"GROQ_API_KEY", "GATEWAY_TOKEN", "OPENAI_API_KEY"}


@dataclass
class ToolResult:
    ok: bool
    data: Any = None
    error: str | None = None


class ToolExecutor(Protocol):
    async def list_tools(self) -> list[dict[str, Any]]: ...  # OpenAI tool schemas

    async def call(self, name: str, args: dict[str, Any]) -> ToolResult: ...


# The parameters the model sees: one explicit schema per tool that takes arguments (other tools: the server's
# schema, compacted). Each is a subset of what the server accepts (a test checks this); ids are enums from
# config.py's GameData lists (the ids a plan may use). The server applies the defaults (count 1, kind from the id,
# search top_k 3), so the model fills only what it must choose. validation.validate_tool_args maps near-miss
# arguments onto this shape before the call.
MODEL_PARAMS: dict[str, dict[str, Any]] = {
    "estimate_plan_cost": {
        "type": "object",
        "properties": {"items": {"type": "array", "items": {
            "type": "object",
            "properties": {"id": {"type": "string", "enum": sorted(PLAN_IDS)},
                           "count": {"type": "integer", "default": 1, "description": "how many (1..20)"}},
            "required": ["id"]}}},
        "required": ["items"]},
    "search_game_knowledge": {
        "type": "object", "properties": {"query": {"type": "string"}}, "required": ["query"]},
    "get_recent_events": {
        "type": "object", "properties": {"seconds": {"type": "integer", "default": 30}}},
}


def compact_schema(node: Any, defs: dict[str, Any] | None = None) -> Any:
    """Pydantic JSON schema -> the same schema with fewer tokens: $refs inlined, titles dropped,
    `anyOf [X, null]` collapsed to X and `default: null` removed. Types, enums, required and descriptions stay."""
    if isinstance(node, list):
        return [compact_schema(n, defs) for n in node]
    if not isinstance(node, dict):
        return node
    if defs is None:
        defs = node.get("$defs", {})
    ref = node.get("$ref")
    if isinstance(ref, str) and ref.startswith("#/$defs/") and ref[8:] in defs:
        return compact_schema(defs[ref[8:]], defs)
    any_of = node.get("anyOf")
    if isinstance(any_of, list):
        rest = [a for a in any_of if a != {"type": "null"}]
        if len(rest) == 1 and len(rest) < len(any_of):
            merged = {k: v for k, v in node.items() if k != "anyOf"}
            merged.update(rest[0])
            node = merged
    out = {}
    for k, v in node.items():
        if k in ("title", "$defs") or (k == "default" and v is None):
            continue
        out[k] = compact_schema(v, defs) if k != "properties" else {pk: compact_schema(pv, defs)
                                                                     for pk, pv in v.items()}
    return out


def mcp_tool_to_openai(tool: Any) -> dict[str, Any]:
    if tool.name in MODEL_PARAMS:
        schema = copy.deepcopy(MODEL_PARAMS[tool.name])
    else:
        schema = compact_schema(dict(getattr(tool, "inputSchema", None) or {"type": "object", "properties": {}}))
        schema.setdefault("type", "object")
        schema.setdefault("properties", {})
    description = " ".join((tool.description or "").split())[:400]
    return {"type": "function",
            "function": {"name": tool.name, "description": description, "parameters": schema}}


def parse_call_result(res: Any) -> ToolResult:
    """CallToolResult -> ToolResult (JSON payload; FastMCP {"result": x} wrapper unwrapped)."""
    data: Any = getattr(res, "structuredContent", None)
    if data is None:
        texts = [c.text for c in (getattr(res, "content", None) or []) if getattr(c, "type", "") == "text"]
        joined = "\n".join(texts)
        try:
            data = json.loads(joined) if joined else None
        except ValueError:
            data = joined
    if isinstance(data, dict) and set(data) == {"result"}:
        data = data["result"]
    if getattr(res, "isError", False):
        return ToolResult(False, data, str(data)[:300] if data else "tool error")
    if isinstance(data, dict) and data.get("error"):
        return ToolResult(False, data, str(data.get("error"))[:300])
    return ToolResult(True, data)


class MCPConnection:
    """Owns one server subprocess. A dedicated task enters/exits the stdio contexts (anyio needs that)."""

    def __init__(self, session_file: Path):
        self.session_file = Path(session_file)
        self._session = None
        self._task: asyncio.Task | None = None
        self._ready = asyncio.Event()
        self._stop = asyncio.Event()
        self._error: BaseException | None = None
        self._tools: list[dict[str, Any]] | None = None
        self._lock = asyncio.Lock()

    @property
    def tool_count(self) -> int | None:
        return len(self._tools) if self._tools is not None else None

    @property
    def alive(self) -> bool:
        return self._task is not None and not self._task.done() and self._session is not None

    async def _run(self) -> None:
        from mcp import ClientSession, StdioServerParameters
        from mcp.client.stdio import stdio_client

        params = StdioServerParameters(
            command=sys.executable, args=["-m", "mcp_server.server"], cwd=str(AI_DIR),
            # Full env (a minimal env can hang the server on Windows), minus secrets the server never needs.
            env={**{k: v for k, v in os.environ.items() if k not in SECRET_ENV}, "RTS_SESSION_FILE": str(self.session_file.resolve()),
                 "RTS_GAMEDATA_DIR": str(gamedata_dir()), "PYTHONIOENCODING": "utf-8"},
        )
        try:
            async with stdio_client(params) as (read, write):
                async with ClientSession(read, write) as session:
                    await session.initialize()
                    self._session = session
                    self._ready.set()
                    await self._stop.wait()
        except BaseException as e:  # noqa: BLE001 - surface any startup failure to the waiter
            self._error = e
        finally:
            self._session = None
            self._ready.set()

    async def start(self) -> None:
        if self.alive:
            return
        self._ready.clear()
        self._stop.clear()
        self._error = None
        self._tools = None
        self._task = asyncio.create_task(self._run())
        try:
            await asyncio.wait_for(self._ready.wait(), START_TIMEOUT_S)
        except asyncio.TimeoutError:
            await self.close()
            raise RuntimeError("MCP server did not start in time") from None
        if self._session is None:
            raise RuntimeError(f"MCP server failed to start: {type(self._error).__name__}: {self._error}")

    async def close(self) -> None:
        self._stop.set()
        if self._task is not None:
            try:
                await asyncio.wait_for(self._task, 5)
            except (asyncio.TimeoutError, Exception):
                self._task.cancel()
        self._task = None
        self._session = None

    async def list_tools(self) -> list[dict[str, Any]]:
        async with self._lock:
            await self.start()
            if self._tools is None:
                res = await asyncio.wait_for(self._session.list_tools(), TOOL_TIMEOUT_S)
                self._tools = [mcp_tool_to_openai(t) for t in res.tools]
            return self._tools

    async def call(self, name: str, args: dict[str, Any]) -> ToolResult:
        try:
            async with self._lock:
                await self.start()
                res = await asyncio.wait_for(self._session.call_tool(name, args), TOOL_TIMEOUT_S)
        except asyncio.TimeoutError:
            await self.close()  # a hung server is restarted on the next call
            return ToolResult(False, None, f"timeout after {TOOL_TIMEOUT_S:.0f}s")
        except Exception as e:  # noqa: BLE001
            if not self.alive:
                await self.close()
            return ToolResult(False, None, f"{type(e).__name__}: {e}"[:300])
        return parse_call_result(res)


class MCPPool:
    """Keeps up to `max_size` live connections keyed by session file (LRU)."""

    def __init__(self, max_size: int = 4):
        self.max_size = max_size
        self._conns: OrderedDict[str, MCPConnection] = OrderedDict()

    async def get(self, session_file: Path) -> MCPConnection:
        key = str(Path(session_file).resolve())
        conn = self._conns.pop(key, None) or MCPConnection(Path(key))
        self._conns[key] = conn
        while len(self._conns) > self.max_size:
            _, old = self._conns.popitem(last=False)
            await old.close()
        return conn

    async def close_all(self) -> None:
        for conn in list(self._conns.values()):
            await conn.close()
        self._conns.clear()
