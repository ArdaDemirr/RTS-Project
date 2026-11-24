import json
import os
import sys

import pytest
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

from mcp_server.gamedata import AI_DIR

EXPECTED = {
    "get_player_resources", "get_army_status", "get_visible_enemies", "get_technology_status",
    "get_base_status", "get_recent_events", "estimate_plan_cost", "search_game_knowledge", "get_strategic_situation",
}


@pytest.mark.asyncio
async def test_stdio_lists_9_tools_and_calls_one(tmp_path):
    env = {**os.environ, "RTS_SESSION_FILE": str(AI_DIR / "fixtures" / "cavalry_north.json")}
    params = StdioServerParameters(command=sys.executable, args=["-m", "mcp_server.server"], cwd=str(AI_DIR), env=env)
    async with stdio_client(params) as (r, w):
        async with ClientSession(r, w) as session:
            await session.initialize()
            tools = (await session.list_tools()).tools
            assert len(tools) == 9
            assert {t.name for t in tools} == EXPECTED
            assert all(t.description for t in tools)
            res = await session.call_tool("get_visible_enemies", {})
            payload = json.loads(res.content[0].text)
            assert payload["enemies"][0]["def_id"] == "cavalry"
            # estimate_plan_cost over the real protocol: list form, flat single-item form, garbage
            from agent.mcp_client import parse_call_result
            ok = parse_call_result(await session.call_tool(
                "estimate_plan_cost", {"items": [{"kind": "unit", "id": "archer", "count": 3}]}))
            flat = parse_call_result(await session.call_tool("estimate_plan_cost", {"unit_type": "archer", "count": 3}))
            assert ok.ok and flat.ok and flat.data == ok.data
            bad = parse_call_result(await session.call_tool("estimate_plan_cost", {"player_id": "1", "plan": "x"}))
            assert not bad.ok
