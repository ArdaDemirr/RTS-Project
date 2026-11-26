"""Emberfront MCP server (stdio). Nine narrow tools over the fog-filtered session snapshot."""
from __future__ import annotations

import functools
import json
import time
from datetime import datetime, timezone
from typing import Literal

from mcp.server.fastmcp import FastMCP
from pydantic import BaseModel, Field

from .gamedata import AI_DIR, get_gamedata
from .session import ToolError, load_snapshot

try:  # import RAG (numpy) at startup: importing it lazily inside a stdio request stalled the reply on Windows
    from rag.search import search as _rag_search
except Exception:  # RAG missing -> the tool reports RAG_UNAVAILABLE
    _rag_search = None

try:  # imported at startup for the same reason; agent.config needs the GameData files
    from agent.semantic import analyze as _analyze
except Exception:
    _analyze = None

LOG_PATH = AI_DIR / "logs" / "tool_calls.jsonl"
MAX_QUERY = 300
RES = ("wood", "food", "gold", "stone")

mcp = FastMCP("emberfront")


def _log(tool: str, args: dict, start: float, status: str, error: str | None) -> None:
    try:
        LOG_PATH.parent.mkdir(parents=True, exist_ok=True)
        rec = {
            "ts": datetime.now(timezone.utc).isoformat(),
            "tool": tool,
            "args": args,
            "duration_ms": round((time.perf_counter() - start) * 1000, 2),
            "status": status,
            "error": error,
        }
        with open(LOG_PATH, "a", encoding="utf-8") as f:
            f.write(json.dumps(rec, ensure_ascii=False, default=lambda o: getattr(o, "model_dump", lambda: str(o))()) + "\n")
    except Exception:
        pass  # logging must never break a tool


def logged(fn):
    """Log each call and turn ToolError into a structured error dict."""

    @functools.wraps(fn)
    def wrapper(*args, **kwargs):
        start = time.perf_counter()
        try:
            out = fn(*args, **kwargs)
        except ToolError as e:
            _log(fn.__name__, kwargs, start, "ERROR", e.code)
            return e.to_dict()
        except Exception as e:  # unexpected: still structured, never a crash
            _log(fn.__name__, kwargs, start, "ERROR", "INTERNAL_ERROR")
            return {"error": "INTERNAL_ERROR", "message": type(e).__name__}
        err = out.get("error") if isinstance(out, dict) else None
        _log(fn.__name__, kwargs, start, "ERROR" if err else "OK", err)
        return out

    return wrapper


def _clamp(v: int, lo: int, hi: int) -> int:
    return max(lo, min(hi, int(v)))


@mcp.tool()
@logged
def get_player_resources() -> dict:
    """YOUR OWN wood, food, gold, stone and population (current/cap). Enemy resources are never visible."""
    s = load_snapshot()
    return {"own_resources": {**{r: 0 for r in RES}, **s["resources"]},
            "own_population": s["population"],
            "enemy_resources": "unknown: enemy resources, economy and hidden units are never visible (fog of war)"}


@mcp.tool()
@logged
def get_army_status() -> dict:
    """Own military units per type: count, average HP percent, zones, stances (count per stance: aggressive, defensive, stand_ground, passive; workers excluded)."""
    s = load_snapshot()
    units = [dict(u) for u in s["own_army"] if u["unit_id"] != "worker"]
    return {"units": units, "total_military": sum(u["count"] for u in units)}


@mcp.tool()
@logged
def get_visible_enemies() -> dict:
    """Enemies visible now (kind, type, count, zone). Hidden enemies are never included."""
    s = load_snapshot()
    return {
        "enemies": list(s["visible_enemies"]),
        "note": "only currently visible enemies (fog of war)",
    }


@mcp.tool()
@logged
def get_technology_status() -> dict:
    """Current age, researched techs, techs in progress, techs available next."""
    s = load_snapshot()
    gd = get_gamedata()
    tech = s["tech"]
    done = set(tech["researched"])
    busy = {r["tech_id"] for r in tech["researching"]}
    built = {b["def_id"] for b in s["buildings"] if b["count"] - b["under_construction"] > 0}
    nxt = []
    for tid, t in gd.techs.items():
        if tid in done or tid in busy or tech["age"] < t.get("requires_age", 1):
            continue
        if all(r in done or r in built for r in t.get("requires", [])):
            nxt.append(tid)
    return {
        "age": tech["age"],
        "researched": list(tech["researched"]),
        "researching": list(tech["researching"]),
        "available_next": nxt,
    }


@mcp.tool()
@logged
def get_base_status() -> dict:
    """Own buildings (count, HP percent, unfinished count, training queue) and population."""
    s = load_snapshot()
    return {"buildings": list(s["buildings"]), "population": s["population"]}


@mcp.tool()
@logged
def get_recent_events(seconds: int = 30) -> dict:
    """Recent game events (attacks, losses, completions) of the last `seconds` (1..120)."""
    seconds = _clamp(seconds, 1, 120)
    s = load_snapshot()
    ev = [e for e in s["recent_events"] if e["seconds_ago"] <= seconds]
    return {"events": ev, "window_seconds": seconds}


@mcp.tool()
@logged
def get_strategic_situation() -> dict:
    """Derived strategic state: game phase, army strength ratio (visible enemies only), enemy villagers and town center, resource surplus, free zones, recent events as text, legal actions and actions to avoid in this phase."""
    snap = load_snapshot()
    if _analyze is None:
        raise ToolError("SEMANTIC_UNAVAILABLE", "strategic analysis is not available")
    return _analyze(snap)


class PlanItem(BaseModel):
    kind: Literal["unit", "building", "tech"] | None = Field(default=None, description="optional: taken from the id")
    id: str = Field(description="GameData id, e.g. 'archer', 'barracks', 'age_2'")
    count: int = Field(default=1, description="how many (clamped 1..20)")


@mcp.tool()
@logged
def estimate_plan_cost(items: list[PlanItem] | None = None, unit_type: str | None = None,
                       building_type: str | None = None, tech_id: str | None = None, count: int = 1) -> dict:
    """Cost of planned items vs current resources: total, affordable, shortage. Max 10 items."""
    # A single item may also be given flat as unit_type / building_type / tech_id (+ count); the agent hides these
    # parameters from the model (shorter prompt) but they stay accepted because small models send them anyway.
    if not items:
        # small models often call it like a plan action ({"unit_type": "archer", "count": 3}): one flat item
        flat = [(k, v) for k, v in (("unit", unit_type), ("building", building_type), ("tech", tech_id)) if v]
        if len(flat) > 1:
            raise ToolError("INVALID_ARGUMENT", "give one of unit_type, building_type, tech_id (or use items)")
        if flat:
            items = [{"kind": flat[0][0], "id": str(flat[0][1]), "count": count}]
    if not items:
        raise ToolError("INVALID_ARGUMENT", "items must not be empty")
    if len(items) > 10:
        raise ToolError("INVALID_ARGUMENT", "at most 10 items")
    gd = get_gamedata()
    total = dict.fromkeys(RES, 0)
    for it in items:
        if isinstance(it, dict):  # direct (non-MCP) callers
            try:
                it = PlanItem(**it)
            except Exception:
                raise ToolError("INVALID_ARGUMENT", "item needs id (and count)")
        if len(it.id) > 64:
            raise ToolError("INVALID_ARGUMENT", "id too long")
        if it.kind is None:  # ids are unique across the three tables
            it.kind = next((k for k in ("unit", "building", "tech") if it.id in gd.table(k)), "unit")
        if it.id not in gd.table(it.kind):
            raise ToolError("UNKNOWN_DEF_ID", f"unknown {it.kind} id: {it.id[:64]!r}")
        n = _clamp(it.count, 1, 20)
        for r, v in gd.cost(it.kind, it.id).items():
            total[r] += v * n
    res = load_snapshot()["resources"]
    avail = {r: res.get(r, 0) for r in RES}  # stone is optional in older snapshots
    shortage = {r: total[r] - avail[r] for r in RES if total[r] > avail[r]}
    return {"total": total, "available": avail, "affordable": not shortage, "shortage": shortage}


@mcp.tool()
@logged
def search_game_knowledge(query: str, top_k: int = 3) -> dict:
    """Search the game rules knowledge base (units, counters, techs, buildings). Returns passages with source_id."""
    query = (query or "").strip()
    if not query:
        raise ToolError("INVALID_ARGUMENT", "query must not be empty")
    if len(query) > MAX_QUERY:
        raise ToolError("INVALID_ARGUMENT", f"query longer than {MAX_QUERY} characters")
    top_k = _clamp(top_k, 1, 5)
    if _rag_search is None:
        return {"results": [], "error": "RAG_UNAVAILABLE"}
    try:
        hits = _rag_search(query, top_k)
    except Exception:
        return {"results": [], "error": "RAG_UNAVAILABLE"}
    return {
        "results": [
            {"source_id": str(h.get("source_id")), "score": h.get("score"), "text": h.get("text", "")}
            for h in hits[:top_k]
        ]
    }


if __name__ == "__main__":
    mcp.run(transport="stdio")
