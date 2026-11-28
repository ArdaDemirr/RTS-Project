"""Semantic game state: the raw fog-filtered snapshot -> the context a strategy advisor needs.

The LLM got raw numbers ("cavalry: 0 visible") and gave context-blind advice (more archers after the enemy army was
destroyed). analyze() derives named fields, a rule-based game phase, the legal actions and a phase-based soft mask.
It is deterministic (no LLM) and uses only the snapshot, so it sees what the player sees (fog of war).
Used by: the MCP tool get_strategic_situation, the situation line in the agent's first message, the post-plan filter
(loop.semantic_filter) and features() (fixed-length vector for a later kNN model).

Army strength (workers and buildings excluded):
    strength = sum(count * total_cost/100 * hp)    total_cost = food+wood+gold+stone from units.json
    hp = avg_hp_pct/100 for own units; enemy units count at full HP (only visible ones: a lower bound).
    e.g. spearman 0.8, archer 0.9, cavalry 1.2, knight 1.9 per unit.

Phase rules (first match wins):
    UNDER_ATTACK          an under_attack / building_lost event <= 20 s ago (unless the enemy army was destroyed
                          since and no enemy military is visible), or visible enemy military in an own base zone,
                          or >= THREAT_NEAR_MIN visible enemy military in a zone next to a base zone (not yet attacking)
                          unless the own army is clearly stronger (the ARMY_ADVANTAGE ratio)
    ENEMY_ARMY_DESTROYED  enemy_army_destroyed event <= 60 s ago (or >= 2 enemy_unit_killed <= 60 s ago) and no
                          enemy military visible now
    ARMY_ADVANTAGE        enemy military visible, own strength >= 3 and >= 2x the visible enemy strength
    EXPAND                a resource surplus and at least one free zone
    EARLY_ECONOMY         otherwise (build the economy)
"""
from __future__ import annotations

import json
import math
from functools import lru_cache
from typing import Any

from .config import ACTION_PLAN_SCHEMA_PATH, ZONES, gamedata_dir

PHASES = ("EARLY_ECONOMY", "UNDER_ATTACK", "ARMY_ADVANTAGE", "ENEMY_ARMY_DESTROYED", "EXPAND")
ACTION_TYPES = tuple(json.loads(ACTION_PLAN_SCHEMA_PATH.read_text(encoding="utf-8"))
                     ["properties"]["actions"]["items"]["properties"]["action_type"]["enum"])
STRATEGIC_ACTIONS = ("RAID_ENEMY_VILLAGERS", "ATTACK_TOWN_CENTER", "EXPAND_TERRITORY", "SHIFT_TO_ECONOMY")
RESOURCES = ("food", "wood", "gold", "stone")

ATTACK_WINDOW_S = 20      # an attack event this recent means the base is under attack now
DESTROYED_WINDOW_S = 60   # the enemy army counts as destroyed this long after the event
ADVANTAGE_RATIO = 2.0     # own strength / visible enemy strength for ARMY_ADVANTAGE
MIN_ARMY = 3.0            # below this own strength there is no army to press with
SURPLUS_MIN = 400         # a surplus resource has at least this much ...
SURPLUS_FACTOR = 1.5      # ... and at least 1.5x the second-largest resource
WORKER = "worker"
GARRISON_BUILDINGS = {"town_center", "watch_tower", "castle"}
MAX_EVENT_LINES = 5
THREAT_NEAR_MIN = 4       # visible enemy military next to the base that counts as a threat (Unity card threshold)
_GRID = ("south_west", "south", "south_east", "west", "center", "east", "north_west", "north", "north_east")


def neighbor_zones(zone: str) -> set[str]:
    """The 3x3 zone grid (GameData zones.json): zones touching `zone`, diagonals included."""
    if zone not in _GRID:
        return set()
    i = _GRID.index(zone)
    x, z = i % 3, i // 3
    return {_GRID[zz * 3 + xx] for xx in range(x - 1, x + 2) for zz in range(z - 1, z + 2)
            if 0 <= xx < 3 and 0 <= zz < 3 and (xx, zz) != (x, z)}


@lru_cache(maxsize=1)
def _unit_costs() -> dict[str, int]:
    try:
        with open(gamedata_dir() / "units.json", encoding="utf-8-sig") as f:
            rows = json.load(f)["units"]
        return {u["id"]: sum(int(v) for k, v in (u.get("cost") or {}).items() if k in RESOURCES) for u in rows}
    except Exception:  # noqa: BLE001  missing GameData -> every unit weighs 1.0
        return {}


def unit_weight(def_id: str) -> float:
    return _unit_costs().get(def_id, 100) / 100.0


def army_strength(entries: list[dict[str, Any]], use_hp: bool) -> float:
    total = 0.0
    for e in entries:
        if e.get("unit_id", e.get("def_id")) == WORKER or e.get("kind", "unit") != "unit":
            continue
        hp = (e.get("avg_hp_pct", 100) / 100.0) if use_hp else 1.0
        total += e.get("count", 0) * unit_weight(e.get("unit_id", e.get("def_id", ""))) * hp
    return round(total, 1)


def _resource_surplus(res: dict[str, int]) -> str:
    amounts = sorted(((res.get(r, 0), r) for r in RESOURCES), reverse=True)
    (top, name), (second, _) = amounts[0], amounts[1]
    return name.upper() if top >= SURPLUS_MIN and top >= SURPLUS_FACTOR * max(second, 1) else "NONE"


def _event_text(e: dict[str, Any]) -> str:
    t, z, d, s = e.get("type", ""), e.get("zone"), e.get("def_id"), int(round(e.get("seconds_ago", 0)))
    where = f" in {z}" if z else ""
    return {
        "enemy_army_destroyed": f"Enemy army destroyed {s} s ago",
        "enemy_unit_killed": f"Killed an enemy {d or 'unit'}{where} {s} s ago",
        "under_attack": f"Under attack{where} {s} s ago",
        "unit_lost": f"Lost a {d or 'unit'}{where} {s} s ago",
        "building_lost": f"Lost a {d or 'building'}{where} {s} s ago",
        "enemy_spotted": f"Enemy {d or 'unit'} spotted{where} {s} s ago",
        "age_up": f"Advanced to a new age {s} s ago",
        "building_completed": f"Finished a {d or 'building'}{where} {s} s ago",
    }.get(t, f"{t.replace('_', ' ')}{(' ' + d) if d else ''}{where} {s} s ago")


def analyze(snap: dict[str, Any]) -> dict[str, Any]:
    """Semantic state of one snapshot (field names follow the course example, snake_case like the snapshot)."""
    own = snap.get("own_army") or []
    enemies = snap.get("visible_enemies") or []
    events = sorted(snap.get("recent_events") or [], key=lambda e: e.get("seconds_ago", 0))
    res = snap.get("resources") or {}
    buildings = {b["def_id"]: b for b in snap.get("buildings") or [] if b.get("count", 0) - b.get("under_construction", 0) > 0}

    my = army_strength(own, use_hp=True)
    enemy_mil = [e for e in enemies if e.get("kind") == "unit" and e.get("def_id") != WORKER]
    en = army_strength(enemy_mil, use_hp=False)
    enemy_workers = [e for e in enemies if e.get("kind") == "unit" and e.get("def_id") == WORKER]
    villagers = sum(e.get("count", 0) for e in enemy_workers)
    workers = sum(u.get("count", 0) for u in own if u.get("unit_id") == WORKER)
    my_military = sum(u.get("count", 0) for u in own if u.get("unit_id") != WORKER)

    # enemy town center: the new optional snapshot field, else a visible enemy town_center building (hp unknown)
    etc = snap.get("enemy_town_center") or None
    tc_seen = next((e for e in enemies if e.get("kind") == "building" and e.get("def_id") == "town_center"), None)
    tc_health = round(etc["hp_pct"] / 100.0, 2) if isinstance(etc, dict) and isinstance(etc.get("hp_pct"), (int, float)) else None
    tc_zone = (etc or {}).get("zone") or (tc_seen or {}).get("zone")
    tc_known = bool(etc) or tc_seen is not None

    # zones: base = where own workers are + own finished buildings (events); explored = everywhere seen
    base_zones = {z for u in own if u.get("unit_id") == WORKER for z in u.get("zones", [])}
    base_zones |= {e["zone"] for e in events if e.get("type") == "building_completed" and e.get("zone")}
    enemy_zones = {e["zone"] for e in enemies if e.get("zone")}
    enemy_zones |= {e["zone"] for e in events if e.get("zone") and e.get("type") in
                    ("enemy_spotted", "enemy_unit_killed", "under_attack", "unit_lost", "building_lost")}
    if tc_zone:
        enemy_zones.add(tc_zone)
    explored = {z for u in own for z in u.get("zones", [])} | enemy_zones | base_zones
    free_zones = sorted(z for z in explored - base_zones - enemy_zones if z in ZONES)

    def recent(types: tuple[str, ...], window: float) -> list[dict[str, Any]]:
        return [e for e in events if e.get("type") in types and e.get("seconds_ago", 1e9) <= window]

    attacks = recent(("under_attack", "building_lost"), ATTACK_WINDOW_S)
    destroyed_ev = recent(("enemy_army_destroyed",), DESTROYED_WINDOW_S)
    kills = recent(("enemy_unit_killed",), DESTROYED_WINDOW_S)
    destroyed = bool(destroyed_ev or len(kills) >= 2) and en == 0
    attacked_after_destroyed = bool(attacks) and (not destroyed_ev or attacks[0]["seconds_ago"] < destroyed_ev[0]["seconds_ago"])
    enemy_in_base = any(e.get("zone") in base_zones for e in enemy_mil)
    near = set().union(*(neighbor_zones(z) for z in base_zones)) - base_zones if base_zones else set()
    near_count = sum(e.get("count", 0) for e in enemy_mil if e.get("zone") in near)
    advantage = en > 0 and my >= MIN_ARMY and my >= ADVANTAGE_RATIO * en
    near_threat = near_count >= THREAT_NEAR_MIN and not advantage
    surplus = _resource_surplus(res)

    if enemy_in_base or near_threat or (attacks and not (destroyed and not attacked_after_destroyed)):
        phase = "UNDER_ATTACK"
    elif destroyed:
        phase = "ENEMY_ARMY_DESTROYED"
    elif advantage:
        phase = "ARMY_ADVANTAGE"
    elif surplus != "NONE" and free_zones:
        phase = "EXPAND"
    else:
        phase = "EARLY_ECONOMY"

    texts = [_event_text(e) for e in events[:MAX_EVENT_LINES]]
    if villagers:
        zones = sorted({e["zone"] for e in enemy_workers if e.get("zone")})
        texts.append(f"{villagers} enemy villagers visible in {', '.join(zones)}")

    sem: dict[str, Any] = {
        "phase": phase,
        "my_army_strength": my,
        "enemy_army_strength": en,
        "army_ratio": f"{round(my)}:{round(en)}",
        "enemy_army_note": "visible enemies only (lower bound)",
        "enemy_villagers_visible": villagers,
        "enemy_villager_zones": sorted({e["zone"] for e in enemy_workers if e.get("zone")}),
        "enemy_town_center_health": tc_health,
        "enemy_town_center_zone": tc_zone,
        "resource_surplus": surplus,
        "free_territory": bool(free_zones),
        "free_zones": free_zones,
        "base_zones": sorted(base_zones),
        "recent_events_text": texts,
        "threat": None,
    }
    # the visible enemy military at / next to the base while UNDER_ATTACK (what the defense must counter)
    if phase == "UNDER_ATTACK":
        close = [e for e in enemy_mil if e.get("zone") in base_zones or e.get("zone") in near]
        if close:
            units: dict[str, int] = {}
            for e in close:
                units[e["def_id"]] = units.get(e["def_id"], 0) + e.get("count", 0)
            sem["threat"] = {
                "units": dict(sorted(units.items(), key=lambda kv: (-kv[1], kv[0]))),
                "count": sum(units.values()),
                "zones": sorted({e["zone"] for e in close}),
                "at_base": enemy_in_base or bool(attacks),  # inside a base zone or already hitting something
            }
    construction = any(b.get("under_construction", 0) > 0 for b in snap.get("buildings") or [])
    legal = legal_actions(sem, workers=workers, military=my_military, buildings=set(buildings), tc_known=tc_known,
                          construction=construction)
    sem["legal_actions"] = legal
    sem["soft_masked_actions"] = [m for m in soft_mask(sem) if m["action_type"] in legal]
    return sem


def legal_actions(sem: dict[str, Any], *, workers: int, military: int, buildings: set[str], tc_known: bool,
                  construction: bool = False) -> list[str]:
    """Action types that can be carried out at all right now (hard mask; the Unity validator checks details)."""
    ok = {
        "TRAIN_UNIT": bool(buildings),
        "BUILD": workers > 0,
        "MOVE_GROUP": military > 0,
        "RESEARCH": bool(buildings),
        "GARRISON": bool(buildings & GARRISON_BUILDINGS),
        "UNGARRISON": bool(buildings & GARRISON_BUILDINGS),
        "RAID_ENEMY_VILLAGERS": military > 0 and sem["enemy_villagers_visible"] > 0,
        "ATTACK_TOWN_CENTER": military > 0 and tc_known,
        "EXPAND_TERRITORY": workers > 0 and sem["free_territory"],
        "SHIFT_TO_ECONOMY": "town_center" in buildings,
        "GATHER_RESOURCE": workers > 0,
        "ASSIST_BUILD": workers > 0 and construction,
        "DEFEND_BASE": military > 0,
        "SCOUT": military + workers > 0,
    }
    return [a for a in ACTION_TYPES if ok.get(a, True)]


def soft_mask(sem: dict[str, Any]) -> list[dict[str, str]]:
    """Phase-based soft mask: legal but wrong for this phase. scope 'military' = only military unit types."""
    phase, ratio = sem["phase"], sem["army_ratio"]
    out: list[dict[str, str]] = []

    def mask(action: str, reason: str, scope: str = "") -> None:
        out.append({"action_type": action, **({"scope": scope} if scope else {}), "reason": reason})

    if phase == "ENEMY_ARMY_DESTROYED":
        if sem["my_army_strength"] >= MIN_ARMY:
            mask("TRAIN_UNIT", f"enemy army destroyed (army {ratio}); press the advantage instead", "military")
        mask("GARRISON", "no enemy army left to hide from")
        mask("DEFEND_BASE", "no enemy army left; press the advantage instead")
    elif phase == "UNDER_ATTACK":
        for a in ("EXPAND_TERRITORY", "SHIFT_TO_ECONOMY", "RAID_ENEMY_VILLAGERS", "ATTACK_TOWN_CENTER", "SCOUT"):
            mask(a, "base is under attack; defend first")
    elif phase == "ARMY_ADVANTAGE":
        mask("GARRISON", f"own army is stronger ({ratio}); no need to hide")
    elif phase == "EXPAND":
        mask("GARRISON", "no threat seen; expand instead")
    elif phase == "EARLY_ECONOMY":
        mask("ATTACK_TOWN_CENTER", "no army advantage yet; build the economy first")
    return out


_ORDER_FIELD = {"TRAIN_UNIT": "unit_type", "BUILD": "building_type", "EXPAND_TERRITORY": "building_type",
                "RESEARCH": "tech_id"}


def masked_reason(action: dict[str, Any], sem: dict[str, Any],
                  explicit: dict[str, set[str]] | None = None) -> str | None:
    """Why the post-plan filter drops this action (illegal or soft-masked), else None.
    `explicit` = what the player ordered himself ({"ids": ..., "actions": ...}): the soft mask is a strategy
    preference for the AI's own suggestions, so an explicit order skips it; the hard mask (legal_actions) never."""
    t = action.get("action_type")
    if t not in sem.get("legal_actions", ACTION_TYPES):
        return "not possible in the current game state"
    if explicit and (t in explicit.get("actions", ()) or action.get(_ORDER_FIELD.get(t, "")) in explicit.get("ids", ())):
        return None
    for m in sem.get("soft_masked_actions", []):
        if m["action_type"] != t:
            continue
        if m.get("scope") == "military" and action.get("unit_type") == WORKER:
            continue
        return f"{m['reason']} (phase {sem['phase']})"
    return None


def situation_line(sem: dict[str, Any]) -> str:
    """Compact text for the agent's first message (~60-90 tokens)."""
    parts = [f"phase={sem['phase']}", f"army strength {sem['army_ratio']} (mine:visible enemy)"]
    if sem["enemy_villagers_visible"]:
        parts.append(f"enemy villagers visible {sem['enemy_villagers_visible']} in {', '.join(sem['enemy_villager_zones'])}")
    if sem["enemy_town_center_health"] is not None or sem["enemy_town_center_zone"]:
        hp = f" {round(sem['enemy_town_center_health'] * 100)}% HP" if sem["enemy_town_center_health"] is not None else ""
        parts.append(f"enemy town center{hp} in {sem['enemy_town_center_zone'] or 'unknown zone'}")
    parts.append(f"resource surplus {sem['resource_surplus']}")
    parts.append(f"free zones: {', '.join(sem['free_zones']) or 'none'}")
    if sem.get("threat"):
        t = sem["threat"]
        parts.append("threat: " + ", ".join(f"{n} {u}" for u, n in t["units"].items())
                     + f" {'in' if t['at_base'] else 'next to'} the base ({', '.join(t['zones'])})")
    if sem["recent_events_text"]:
        parts.append("events: " + "; ".join(sem["recent_events_text"][:2]))
    line = "Situation (computed from the snapshot): " + "; ".join(parts) + "."
    line += f"\nLegal actions: {', '.join(sem['legal_actions'])}."
    if sem["soft_masked_actions"]:
        line += " Avoid now: " + "; ".join(
            f"{m['action_type']}{' ' + m['scope'] if m.get('scope') else ''} ({m['reason']})"
            for m in sem["soft_masked_actions"]) + "."
    if sem.get("laya_hint"):  # nearest taught examples (gateway, when Laya is not confident): retrieval by Laya
        line += "\n" + sem["laya_hint"]
    return line


# ---------------------------------------------------------------- numeric features (for a later kNN model)

FEATURE_NAMES = (
    *(f"phase_{p.lower()}" for p in PHASES),  # one-hot, PHASES order
    "my_army_strength", "enemy_army_strength",
    "army_ratio_log2",            # log2((my+1)/(enemy+1))
    "enemy_villagers_visible",
    "enemy_town_center_health",   # 0..1, -1 = unknown
    "enemy_town_center_known",    # 0/1
    "food_k", "wood_k", "gold_k", "stone_k",  # resources / 1000
    *(f"surplus_{r}" for r in RESOURCES),     # one-hot (all 0 = NONE)
    "free_territory", "free_zone_count",
    "pop_used_ratio",             # current / cap (1 if cap 0)
    "workers", "age",
    "attack_recent",              # under_attack/building_lost <= 20 s
    "enemy_army_destroyed_recent",
    "game_time_min",
    # appended for Laya (its head masks and the soldier type depend on them)
    "my_military_count", "enemy_military_count", "enemy_cavalry_visible",
    "has_town_center", "has_barracks", "has_archery_range", "construction_pending",
)
CAVALRY_IDS = frozenset({"cavalry", "knight", "horse_archer", "horse_rifleman"})


def features(snap: dict[str, Any]) -> list[float]:
    """Fixed-length numeric vector (len(FEATURE_NAMES), same order) of a RAW snapshot."""
    sem = analyze(snap)
    res = snap.get("resources") or {}
    pop = snap.get("population") or {}
    events = snap.get("recent_events") or []
    tc_known = sem["enemy_town_center_zone"] is not None or sem["enemy_town_center_health"] is not None
    v: list[float] = [1.0 if sem["phase"] == p else 0.0 for p in PHASES]
    v += [sem["my_army_strength"], sem["enemy_army_strength"],
          math.log2((sem["my_army_strength"] + 1) / (sem["enemy_army_strength"] + 1)),
          float(sem["enemy_villagers_visible"]),
          sem["enemy_town_center_health"] if sem["enemy_town_center_health"] is not None else -1.0,
          1.0 if tc_known else 0.0]
    v += [res.get(r, 0) / 1000.0 for r in RESOURCES]
    v += [1.0 if sem["resource_surplus"] == r.upper() else 0.0 for r in RESOURCES]
    v += [1.0 if sem["free_territory"] else 0.0, float(len(sem["free_zones"])),
          (pop.get("current", 0) / pop["cap"]) if pop.get("cap") else 1.0,
          float(sum(u.get("count", 0) for u in snap.get("own_army") or [] if u.get("unit_id") == WORKER)),
          float((snap.get("tech") or {}).get("age", 1)),
          1.0 if any(e.get("type") in ("under_attack", "building_lost") and e.get("seconds_ago", 1e9) <= ATTACK_WINDOW_S
                     for e in events) else 0.0,
          1.0 if any(e.get("type") == "enemy_army_destroyed" and e.get("seconds_ago", 1e9) <= DESTROYED_WINDOW_S
                     for e in events) else 0.0,
          float(snap.get("game_time", 0)) / 60.0]
    own = snap.get("own_army") or []
    enemy_units = [e for e in snap.get("visible_enemies") or [] if e.get("kind") == "unit" and e.get("def_id") != WORKER]
    done = {b["def_id"] for b in snap.get("buildings") or [] if b.get("count", 0) - b.get("under_construction", 0) > 0}
    v += [float(sum(u.get("count", 0) for u in own if u.get("unit_id") != WORKER)),
          float(sum(e.get("count", 0) for e in enemy_units)),
          float(sum(e.get("count", 0) for e in enemy_units if e.get("def_id") in CAVALRY_IDS)),
          1.0 if "town_center" in done else 0.0, 1.0 if "barracks" in done else 0.0,
          1.0 if "archery_range" in done else 0.0,
          1.0 if any(b.get("under_construction", 0) > 0 for b in snap.get("buildings") or []) else 0.0]
    return [round(float(x), 4) for x in v]
