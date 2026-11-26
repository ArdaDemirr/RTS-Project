"""One-off human teaching of the weak states from evaluation/results/adversarial.md item 14 (idempotent).

Run from ai/:  .venv/Scripts/python -m laya.teach_weak_states
Each scenario is the fixture (or the adversarial variant) plus small random jitter of resources and time, taught as
source "human" through Laya.teach, i.e. the same validated path as /v1/laya/teach. The encoder is not touched.
"""
from __future__ import annotations

import copy
import json
import random

from agent.config import AI_DIR
from .runtime import Laya, TeachError, load_book

FIX = AI_DIR / "fixtures"
TAG = "K2 weak-state"
N_EACH = 8
WEIGHT = 0.1  # a seed, not a rule: 7 neighbours at sim 1 (k) weigh 3.5, below one fresh human teach (5.0)


def _fx(name: str) -> dict:
    return json.loads((FIX / f"{name}.json").read_text(encoding="utf-8"))


def _army_advantage() -> dict:  # same patch as evaluation/adversarial_eval.py VARIANTS["army_advantage"]
    s = _fx("enemy_army_destroyed")
    s["visible_enemies"] = [{"kind": "unit", "def_id": "spearman", "count": 3, "zone": "north_east"},
                            {"kind": "unit", "def_id": "worker", "count": 9, "zone": "north_east"},
                            {"kind": "building", "def_id": "town_center", "count": 1, "zone": "north_east"}]
    s["recent_events"] = [{"type": "enemy_spotted", "zone": "north_east", "def_id": "spearman", "seconds_ago": 10}]
    return s


def _scenarios():
    # name, base snapshot, resource jitter (min, max) per resource or None to keep, heads, note
    yield ("poor_economy_broke", _fx("poor_economy"), {"food": (0, 45), "wood": (0, 55), "gold": (0, 0)},
           {"production": "NONE", "workers": "GATHER_FOOD", "army": "HOLD"},
           "Poor, 0 gold, cannot pay anything: build nothing, workers gather food, army holds.")
    yield ("poor_economy_no_gold", _fx("poor_economy"), {"food": (60, 160), "wood": (60, 120), "gold": (0, 0)},
           {"production": "TRAIN_VILLAGER", "workers": "GATHER_GOLD", "army": "HOLD"},
           "0 gold but food for workers: keep training workers, send them to gold, no threat.")
    yield ("army_advantage", _army_advantage(), {"food": (300, 900), "wood": (200, 500), "gold": (150, 400)},
           {"production": "TRAIN_VILLAGER", "workers": "GATHER_GOLD", "army": "ATTACK"},
           "Army stronger than the visible enemy: press the advantage and raid their villagers.")
    yield ("cavalry_attack", _fx("cavalry_north"), {"food": (200, 600), "wood": (150, 450), "gold": (60, 220)},
           {"production": "TRAIN_SOLDIER", "workers": "GATHER_WOOD", "army": "DEFEND_BASE"},
           "5 enemy cavalry visible just after an attack: defend the base and train spearmen, not workers.")


def teach_all(laya: Laya | None = None, seed: int = 11) -> list[str]:
    laya = laya or Laya()
    have = {e.get("note", "") for e in load_book(laya.book_path)}
    rng, log = random.Random(seed), []
    for name, base, jitter, heads, why in _scenarios():
        for i in range(N_EACH):
            note = f"{TAG} {name} #{i}"
            if note in have:
                continue
            s = copy.deepcopy(base)
            for r, (lo, hi) in jitter.items():
                s["resources"][r] = rng.randint(lo, hi)
            s["game_time"] = round(s.get("game_time", 300) * rng.uniform(0.8, 1.3), 1)
            try:
                laya.teach(s, heads, note=note, reasons={h: why for h in heads}, weight=WEIGHT)
                log.append(f"ok   {note}")
            except TeachError as e:
                log.append(f"FAIL {note}: {e}")
    return log


if __name__ == "__main__":
    print("\n".join(teach_all()))
