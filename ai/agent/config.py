"""Paths and env loading shared by agent and gateway."""
from __future__ import annotations

import json
import os
from pathlib import Path

AI_DIR = Path(__file__).resolve().parents[1]
CONTRACTS_DIR = AI_DIR / "contracts"
ACTION_PLAN_SCHEMA_PATH = CONTRACTS_DIR / "action_plan.schema.json"
SNAPSHOT_SCHEMA_PATH = CONTRACTS_DIR / "snapshot.schema.json"

_loaded = False


def load_env() -> None:
    """Load ai/.env once (never overrides variables already set)."""
    global _loaded
    if _loaded:
        return
    _loaded = True
    try:
        from dotenv import load_dotenv
        load_dotenv(AI_DIR / ".env", override=False)
    except ImportError:  # pragma: no cover
        pass


def env(name: str, default: str = "") -> str:
    return os.environ.get(name, default)


def resolve_ai_path(value: str, default: str) -> Path:
    """Resolve a path from env relative to ai/ (contract convention)."""
    p = Path(value or default)
    return p if p.is_absolute() else (AI_DIR / p).resolve()


def runtime_dir() -> Path:
    return resolve_ai_path(env("RTS_RUNTIME_DIR"), "runtime")


def gamedata_dir() -> Path:
    return resolve_ai_path(env("RTS_GAMEDATA_DIR"), "../Assets/_Project/Resources/GameData")


# Ids from ai/contracts/README.md (used to drop hallucinated actions).
UNIT_IDS = {"worker", "spearman", "archer", "cavalry", "swordsman", "knight", "rifleman",
            "horse_archer", "horse_rifleman"}
_FALLBACK_BUILDINGS = {"town_center", "house", "barracks", "archery_range", "stable", "farm", "lumber_camp",
                       "mining_camp"}
# The game has food, wood and gold only (ResourceBag); a building that costs anything else cannot be paid.
_PAYABLE = {"food", "wood", "gold"}
# Placed by dragging / not worth an AI plan: walls and gates.
_NOT_AI_BUILT = {"wall", "wall_door"}


def load_building_ids() -> tuple[set[str], set[str]]:
    """(all building ids, ids an AI BUILD action may use), read from buildings.json like rag/build_kb.py does, so
    the list follows the game data. AI-buildable = not a starter building (the Town Center is given, not built),
    not a wall/gate, and payable with food/wood/gold (every current building is; the old stone prices became wood/gold).
    Falls back to the original 8 ids if the file cannot be read."""
    try:
        with open(gamedata_dir() / "buildings.json", encoding="utf-8") as f:
            rows = json.load(f)["buildings"]
        allb = {b["id"] for b in rows}
        ok = {b["id"] for b in rows if not b.get("starter") and b["id"] not in _NOT_AI_BUILT
              and set(b.get("cost") or {}) <= _PAYABLE}
        if ok:
            return allb, ok
    except (OSError, ValueError, KeyError, TypeError):
        pass
    return set(_FALLBACK_BUILDINGS), _FALLBACK_BUILDINGS - {"town_center"}


ALL_BUILDING_IDS, BUILDING_IDS = load_building_ids()
TECH_IDS = {"age_2", "iron_weapons", "fletching", "wheelbarrow"}
ZONES = {"south_west", "south", "south_east", "west", "center", "east", "north_west", "north",
         "north_east"}
