"""AgentService: what the gateway calls. Holds the LLM and the MCP connection pool."""
from __future__ import annotations

from pathlib import Path

from .config import env
from .llm import make_llm
from .loop import AgentResult, run_agent
from .mcp_client import MCPConnection, MCPPool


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
        result = await run_agent(question, route, self.llm, conn, prefetch=env("AGENT_PREFETCH", "0") == "1")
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
