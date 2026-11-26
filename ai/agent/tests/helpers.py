"""Stub tool executor for tests (no MCP subprocess)."""
from __future__ import annotations

from typing import Any

from agent.mcp_client import MODEL_PARAMS, ToolResult

TOOL_NAMES = ["get_player_resources", "get_army_status", "get_visible_enemies", "get_technology_status",
              "get_base_status", "get_recent_events", "estimate_plan_cost", "search_game_knowledge",
              "get_strategic_situation"]

DEFAULT_DATA: dict[str, Any] = {
    "get_player_resources": {"own_resources": {"wood": 320, "food": 410, "gold": 180, "stone": 0},
                             "own_population": {"current": 14, "cap": 20},
                             "enemy_resources": "unknown: never visible (fog of war)"},
    "get_army_status": {"units": [{"unit_id": "archer", "count": 3, "avg_hp_pct": 87, "zones": ["east"]}],
                        "total_military": 3},
    "get_visible_enemies": {"enemies": [{"kind": "unit", "def_id": "cavalry", "count": 3, "zone": "east"}],
                            "note": "only currently visible enemies (fog of war)"},
    "get_technology_status": {"age": 1, "researched": [], "researching": [], "available_next": ["age_2"]},
    "get_base_status": {"buildings": [], "population": {"current": 14, "cap": 20}},
    "get_recent_events": {"events": [], "window_seconds": 30},
    "get_strategic_situation": {"phase": "EARLY_ECONOMY", "army_ratio": "3:4", "legal_actions": ["TRAIN_UNIT"],
                                "soft_masked_actions": []},
    "estimate_plan_cost": {"total": {"wood": 0, "food": 100, "gold": 0}, "affordable": True, "shortage": {}},
    "search_game_knowledge": {"results": [
        {"source_id": "tech_iron_weapons", "score": 0.91, "text": "Iron Weapons: +2 melee attack."},
        {"source_id": "unit_swordsman", "score": 0.42, "text": "Swordsman ..."}]},
}


class StubTools:
    def __init__(self, data: dict[str, Any] | None = None, fail: set[str] | None = None):
        self.data = {**DEFAULT_DATA, **(data or {})}
        self.fail = fail or set()
        self.calls: list[tuple[str, dict]] = []

    async def list_tools(self) -> list[dict[str, Any]]:
        # the parameter schemas the real client shows the model (argument-free tools: none)
        return [{"type": "function", "function": {"name": n, "description": n,
                                                  "parameters": MODEL_PARAMS.get(n, {"type": "object", "properties": {}})}}
                for n in TOOL_NAMES]

    async def call(self, name: str, args: dict[str, Any]) -> ToolResult:
        self.calls.append((name, args))
        if name in self.fail:
            return ToolResult(False, None, "boom")
        return ToolResult(True, self.data[name])
