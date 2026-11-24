"""Representative raw snapshots (snapshot.schema.json shape) for training, the bootstrap move book and teaching.

generate(n, seed) is deterministic: state i of a seed is always the same, so offline teaching can resume by index.
Each state is drawn from a scenario template aimed at one phase (EARLY_ECONOMY, UNDER_ATTACK, ARMY_ADVANTAGE,
ENEMY_ARMY_DESTROYED, EXPAND) with random variation; the real phase is whatever agent.semantic computes from it.
"""
from __future__ import annotations

import random
from typing import Any

from agent.config import ZONES

SCENARIOS = ("EARLY_ECONOMY", "UNDER_ATTACK", "ARMY_ADVANTAGE", "ENEMY_ARMY_DESTROYED", "EXPAND")
MILITARY = ("spearman", "archer", "cavalry", "swordsman", "knight")
ENEMY_MILITARY = ("spearman", "archer", "cavalry", "swordsman", "knight", "horse_archer")
ZONE_LIST = sorted(ZONES)
OPPOSITE = {"south_west": "north_east", "south": "north", "south_east": "north_west", "west": "east",
            "east": "west", "north_west": "south_east", "north": "south", "north_east": "south_west",
            "center": "center"}


def _army(r: random.Random, total: int, zones: list[str]) -> list[dict[str, Any]]:
    out: dict[str, int] = {}
    for _ in range(total):
        t = r.choice(MILITARY)
        out[t] = out.get(t, 0) + 1
    return [{"unit_id": t, "count": c, "avg_hp_pct": r.randint(35, 100), "zones": r.sample(zones, k=1)}
            for t, c in out.items()]


def _enemies(r: random.Random, total: int, zone: str) -> list[dict[str, Any]]:
    out: dict[str, int] = {}
    for _ in range(total):
        t = r.choice(ENEMY_MILITARY)
        out[t] = out.get(t, 0) + 1
    return [{"kind": "unit", "def_id": t, "count": c, "zone": zone} for t, c in out.items()]


def one(r: random.Random, scenario: str | None = None, idx: int = 0) -> dict[str, Any]:
    sc = scenario or r.choice(SCENARIOS)
    base = r.choice(["south_west", "south_east", "north_west", "north_east"])
    enemy_base = OPPOSITE[base]
    t = r.uniform(60, 1500)
    age = 1 if t < 500 else r.choice([1, 2, 2, 3]) if t < 1100 else r.choice([2, 3, 3])
    workers = r.randint(3, 8) if t < 200 else r.randint(6, 30)
    own: list[dict[str, Any]] = [{"unit_id": "worker", "count": workers, "avg_hp_pct": r.randint(70, 100), "zones": [base]}]
    enemies: list[dict[str, Any]] = []
    events: list[dict[str, Any]] = []
    res = {k: r.randint(0, 600) for k in ("food", "wood", "gold", "stone")}
    military = 0
    roam = [base] + r.sample([z for z in ZONE_LIST if z not in (base, enemy_base)], k=r.randint(0, 3))

    if sc == "EARLY_ECONOMY":
        military = r.choice([0, 0, r.randint(1, 6)])
        res = {k: r.randint(0, 350) for k in res}
        if r.random() < 0.25:
            enemies += _enemies(r, r.randint(1, 3), r.choice(roam))
    elif sc == "UNDER_ATTACK":
        military = r.randint(0, 14)
        enemies += _enemies(r, r.randint(2, 15), base if r.random() < 0.7 else r.choice(roam))
        events.append({"type": "under_attack", "zone": base, "seconds_ago": round(r.uniform(1, 18), 1)})
        if r.random() < 0.4:
            events.append({"type": "unit_lost", "zone": base, "def_id": "worker", "seconds_ago": round(r.uniform(1, 25), 1)})
        if r.random() < 0.2:
            events.append({"type": "building_lost", "zone": base, "def_id": "house", "seconds_ago": round(r.uniform(1, 18), 1)})
    elif sc == "ARMY_ADVANTAGE":
        military = r.randint(8, 30)
        enemies += _enemies(r, r.randint(1, 4), r.choice([z for z in ZONE_LIST if z != base]))
    elif sc == "ENEMY_ARMY_DESTROYED":
        military = r.randint(2, 25)
        ago = round(r.uniform(2, 55), 1)
        if r.random() < 0.8:
            events.append({"type": "enemy_army_destroyed", "zone": "center", "seconds_ago": ago})
        for k in range(r.randint(1, 4)):
            events.append({"type": "enemy_unit_killed", "zone": "center", "def_id": r.choice(ENEMY_MILITARY),
                           "seconds_ago": round(ago + 1 + k * r.uniform(0.5, 3), 1)})
    elif sc == "EXPAND":
        military = r.randint(0, 12)
        rich = r.choice(["food", "wood", "gold", "stone"])
        res[rich] = r.randint(600, 2500)
        for k in res:
            if k != rich:
                res[k] = min(res[k], int(res[rich] / 1.6))
        roam = [base] + r.sample([z for z in ZONE_LIST if z not in (base, enemy_base)], k=r.randint(1, 4))

    if military:
        own += _army(r, military, roam)
    if r.random() < (0.6 if sc in ("ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE") else 0.2):
        enemies.append({"kind": "unit", "def_id": "worker", "count": r.randint(2, 12), "zone": enemy_base})
    tc = None
    if r.random() < (0.5 if sc in ("ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE") else 0.15):
        visible = r.random() < 0.6
        tc = {"hp_pct": r.randint(20, 100), "zone": enemy_base, "visible": visible}
        if visible:
            enemies.append({"kind": "building", "def_id": "town_center", "count": 1, "zone": enemy_base})
    if r.random() < 0.3:
        events.append({"type": "building_completed", "zone": base, "def_id": r.choice(["house", "barracks", "farm"]),
                       "seconds_ago": round(r.uniform(1, 30), 1)})

    houses = r.randint(1, 10)
    cap = min(200, 5 + 5 * houses + (10 if t > 400 else 0))
    current = workers + military
    cap = min(200, max(cap, current + r.randint(3, 15))) if r.random() < 0.8 else current  # sometimes housed out
    buildings = [{"def_id": "town_center", "count": 1, "hp_pct": r.randint(40, 100) if sc == "UNDER_ATTACK" else 100,
                  "under_construction": 0, "training": []},
                 {"def_id": "house", "count": houses, "hp_pct": 100, "under_construction": 0, "training": []}]
    if t > 180 and r.random() < 0.85:
        buildings.append({"def_id": "barracks", "count": 1, "hp_pct": 100, "under_construction": 0, "training": []})
    if t > 300 and r.random() < 0.6:
        buildings.append({"def_id": "archery_range", "count": 1, "hp_pct": 100, "under_construction": 0, "training": []})
    if r.random() < 0.25:
        pending = r.choice(["house", "watch_tower", "farm", "lumber_camp"])
        buildings.append({"def_id": pending, "count": 1, "hp_pct": r.randint(5, 80), "under_construction": 1, "training": []})
    if r.random() < 0.05:  # rare: town center lost
        buildings = [b for b in buildings if b["def_id"] != "town_center"]

    snap: dict[str, Any] = {
        "match_id": f"laya-gen-{idx}", "slot": 0, "game_time": round(t, 1),
        "resources": res, "population": {"current": current, "cap": cap},
        "own_army": own, "visible_enemies": enemies[:64],
        "tech": {"age": age, "researched": [], "researching": []},
        "buildings": buildings, "recent_events": sorted(events, key=lambda e: e["seconds_ago"]),
    }
    if tc is not None:
        snap["enemy_town_center"] = tc
    return snap


def generate(n: int, seed: int = 0, scenario: str | None = None) -> list[dict[str, Any]]:
    """n states; scenarios rotate so every phase is covered."""
    out = []
    for i in range(n):
        r = random.Random(seed * 1_000_003 + i)
        out.append(one(r, scenario or SCENARIOS[i % len(SCENARIOS)], idx=i))
    return out
