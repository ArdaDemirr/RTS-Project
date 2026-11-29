"""AgentService: what the gateway calls. Holds the LLM and the MCP connection pool."""
from __future__ import annotations

import json
import logging
from pathlib import Path
from typing import Any

from .config import env
from .llm import make_llm
from .loop import INJECT_MODE, TOOLS_MODE, AgentResult, run_agent
from .mcp_client import MCPConnection, MCPPool
from .semantic import analyze

log = logging.getLogger("agent.service")


def load_situation(session_file: Path) -> dict[str, Any] | None:
    """Semantic state of the session snapshot (the gateway validated it already); None if it cannot be read."""
    try:
        sem = analyze(json.loads(Path(session_file).read_text(encoding="utf-8-sig")))
        hint = Path(session_file).with_suffix(".laya.txt")  # written by the gateway when Laya is not confident
        if hint.exists():
            sem["laya_hint"] = hint.read_text(encoding="utf-8")
        return sem
    except Exception as e:  # noqa: BLE001  the agent still works without it
        log.warning("semantic state unavailable: %s", e)
        return None


def agent_mode() -> str:
    """AGENT_MODE: "tools" (default, the demo setting: the model picks and calls the MCP tools itself; ~10k Groq tokens
    and ~10 s per question, see evaluation/results/adversarial.md, Doğrulama 6) or "inject" (state + rules in the
    prompt, one answer turn, no MCP calls; ~3k tokens, ~1.3 s). Unknown values mean "tools"."""
    return INJECT_MODE if env("AGENT_MODE", TOOLS_MODE).strip().lower() == INJECT_MODE else TOOLS_MODE


def load_snapshot(session_file: Path) -> dict[str, Any] | None:
    """The raw session snapshot for the game-rule check of the plan; None if it cannot be read."""
    try:
        return json.loads(Path(session_file).read_text(encoding="utf-8-sig"))
    except Exception as e:  # noqa: BLE001
        log.warning("snapshot unavailable for the rule check: %s", e)
        return None


class AgentService:
    def __init__(self, llm=None, pool: MCPPool | None = None):
        self.llm = llm or make_llm()
        self.pool = pool or MCPPool()
        self.mcp_tools = 0  # last known tool count (for /v1/health)

    @property
    def llm_name(self) -> str:
        return self.llm.name

    async def ask(self, question: str, route: str, session_file: Path) -> AgentResult:
        conn = await self.pool.get(session_file)
        # AGENT_MODE=tools (default): the model calls the MCP tools it needs; =inject: state + rules in the prompt
        result = await run_agent(question, route, self.llm, conn, prefetch=env("AGENT_PREFETCH", "0") == "1",
                                 situation=load_situation(session_file), snapshot=load_snapshot(session_file),
                                 mode=agent_mode())
        if conn.tool_count is not None:
            self.mcp_tools = conn.tool_count
        return result

    async def probe_tools(self, session_file: Path) -> int:
        """Start a throwaway server once to learn the tool count (non-fatal)."""
        conn = MCPConnection(session_file)
        try:
            self.mcp_tools = len(await conn.list_tools())
        finally:
            await conn.close()
        return self.mcp_tools

    async def tool_schemas(self, session_file: Path) -> list:
        """Tool schemas as the model sees them (throwaway server; used by the gateway warm-up)."""
        conn = MCPConnection(session_file)
        try:
            tools = await conn.list_tools()
            self.mcp_tools = len(tools)
            return tools
        finally:
            await conn.close()

    async def close(self) -> None:
        await self.pool.close_all()
