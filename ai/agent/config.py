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


# The game has food, wood, gold and stone (ResourceBag); a building that costs anything else cannot be paid.
_PAYABLE = {"food", "wood", "gold", "stone"}
# Placed by dragging / not worth an AI plan: walls and gates.
_NOT_AI_BUILT = {"wall", "wall_door"}


def _read_gamedata_rows(filename: str, key: str) -> list[dict]:
    path = gamedata_dir() / filename
    try:
        with open(path, encoding="utf-8") as f:
            data = json.load(f)
    except FileNotFoundError as e:
        raise FileNotFoundError(f"GameData file not found: {path}") from e
    except Exception as e:
        raise RuntimeError(f"GameData file unreadable at {path}: {e}") from e

    if not isinstance(data, dict) or key not in data or not isinstance(data[key], list):
        raise RuntimeError(f"GameData file unreadable at {path}: missing or invalid key '{key}'")
    return data[key]


def load_unit_ids() -> set[str]:
    """All unit ids, read from units.json."""
    path = gamedata_dir() / "units.json"
    rows = _read_gamedata_rows("units.json", "units")
    try:
        return {u["id"] for u in rows}
    except Exception as e:
        raise RuntimeError(f"GameData file unreadable at {path}: {e}") from e


def load_tech_ids() -> set[str]:
    """All tech ids, read from techs.json."""
    path = gamedata_dir() / "techs.json"
    rows = _read_gamedata_rows("techs.json", "techs")
    try:
        return {t["id"] for t in rows}
    except Exception as e:
        raise RuntimeError(f"GameData file unreadable at {path}: {e}") from e


def load_building_ids() -> tuple[set[str], set[str]]:
    """(all building ids, ids an AI BUILD action may use), read from buildings.json like rag/build_kb.py does, so
    the list follows the game data. AI-buildable = not a starter building (the Town Center is given, not built),
    not a wall/gate, payable with food/wood/gold/stone (every current building is), and not marked
    "placeable": false. That optional field (default true) is set by hand on a building that has no entry in
    Unity's BuildingPlacementManager catalog, which Unity rejects as NO_PLACEMENT.
    """
    path = gamedata_dir() / "buildings.json"
    rows = _read_gamedata_rows("buildings.json", "buildings")
    try:
        allb = {b["id"] for b in rows}
        ok = {b["id"] for b in rows if not b.get("starter") and b["id"] not in _NOT_AI_BUILT
              and b.get("placeable", True) is not False and set(b.get("cost") or {}) <= _PAYABLE}
        return allb, ok
    except Exception as e:
        raise RuntimeError(f"GameData file unreadable at {path}: {e}") from e


UNIT_IDS = load_unit_ids()
ALL_BUILDING_IDS, BUILDING_IDS = load_building_ids()
TECH_IDS = load_tech_ids()
# Buildings that can shelter units (BuildingGarrison.GetCapacityFor in Unity): GARRISON / UNGARRISON building_type.
GARRISON_BUILDING_IDS = frozenset({"town_center", "watch_tower", "castle"}) & ALL_BUILDING_IDS
ZONES = {"south_west", "south", "south_east", "west", "center", "east", "north_west", "north",
         "north_east"}


# --- RAG retrieval mode (read by rag/dense.py; the rag package reads the same env names directly) ---
RAG_MODE = env("RAG_MODE", "auto").strip().lower()  # auto (hybrid if the embedder is reachable) | hybrid | bm25
RAG_EMBED_MODEL = env("RAG_EMBED_MODEL", "nomic-embed-text")  # Ollama embedding model
