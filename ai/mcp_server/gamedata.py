"""GameData loader: id whitelists and costs, read from the Unity GameData JSON files."""
from __future__ import annotations

import json
import os
from functools import lru_cache
from pathlib import Path

AI_DIR = Path(__file__).resolve().parent.parent
DEFAULT_DIR = AI_DIR.parent / "Assets" / "_Project" / "Resources" / "GameData"


def gamedata_dir() -> Path:
    env = os.environ.get("RTS_GAMEDATA_DIR")
    # a relative value (e.g. from ai/.env) is relative to ai/, not to the current directory
    return (AI_DIR / env).resolve() if env else DEFAULT_DIR


class GameData:
    def __init__(self, directory: Path):
        def load(name: str, key: str) -> list[dict]:
            with open(directory / f"{name}.json", encoding="utf-8-sig") as f:
                return json.load(f)[key]

        self.units = {u["id"]: u for u in load("units", "units")}
        self.buildings = {b["id"]: b for b in load("buildings", "buildings")}
        self.techs = {t["id"]: t for t in load("techs", "techs")}

    def table(self, kind: str) -> dict[str, dict]:
        return {"unit": self.units, "building": self.buildings, "tech": self.techs}[kind]

    def cost(self, kind: str, def_id: str) -> dict[str, int]:
        c = self.table(kind)[def_id].get("cost", {})
        return {r: int(c.get(r, 0)) for r in ("wood", "food", "gold", "stone")}


@lru_cache(maxsize=4)
def _load(path: str) -> GameData:
    return GameData(Path(path))


def get_gamedata() -> GameData:
    return _load(str(gamedata_dir()))
