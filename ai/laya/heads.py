"""Laya's three factorized heads, their legal mask and the head -> action-plan converter.

Heads (the game picks concrete targets):
    production  TRAIN_VILLAGER TRAIN_ARCHER TRAIN_SOLDIER BUILD_HOUSE BUILD_TOWER NONE
    workers     GATHER_FOOD GATHER_WOOD GATHER_GOLD GATHER_STONE BUILD FLEE_TO_BASE
    army        ATTACK DEFEND_BASE RETREAT SCOUT HOLD

An option is legal when (1) the head's own precondition holds (a building to train in, a worker to order, ...) and
(2) the plan action it converts to is neither illegal nor soft-masked by agent.semantic for the current phase.
Extra sanity rule (professor's example): no military production while the visible enemy army strength is 0 and the
phase is ENEMY_ARMY_DESTROYED or ARMY_ADVANTAGE (press the advantage instead).

Threat rule (threat_choice): when agent.semantic reports a visible enemy army at / next to the base (sem["threat"]),
each head gets a preferred legal option: production = the affordable unit that best counters the visible enemy
(GameData units.json strengths/weaknesses + combat.json multipliers), else any affordable defender, else a tower,
else NONE; workers = shelter in the town center when the enemy is inside the base and not clearly weaker, else gather
the resource the counter unit lacks most; army = DEFEND_BASE. TRAIN_SOLDIER then trains the counter from the barracks
or the stable, TRAIN_ARCHER from the archery range. runtime.decide uses it unless the player taught this exact state.
"""
from __future__ import annotations

import json
from functools import lru_cache
from typing import Any

from agent import semantic as S
from agent.config import gamedata_dir
from agent.texts_tr import tr_reason

HEADS: dict[str, tuple[str, ...]] = {
    "production": ("TRAIN_VILLAGER", "TRAIN_ARCHER", "TRAIN_SOLDIER", "BUILD_HOUSE", "BUILD_TOWER", "NONE"),
    "workers": ("GATHER_FOOD", "GATHER_WOOD", "GATHER_GOLD", "GATHER_STONE", "BUILD", "FLEE_TO_BASE"),
    "army": ("ATTACK", "DEFEND_BASE", "RETREAT", "SCOUT", "HOLD"),
}
HEAD_NAMES = tuple(HEADS)
NOOP = {"production": "NONE", "army": "HOLD"}  # always legal; workers has no no-op (no workers -> no choice)
MILITARY_PRODUCTION = ("TRAIN_ARCHER", "TRAIN_SOLDIER")
TRAIN_COUNT_MAX = 5
FARM_FOOD_LOW = 150  # GATHER_FOOD becomes BUILD farm when there is no farm, food is below this ...
FARM_AFTER_S = 180   # ... and the game is at least this old (early berries/animals assumed gone)


@lru_cache(maxsize=4)
def _unit_rows(path: str) -> tuple[dict[str, dict[str, Any]], dict[str, dict[str, float]]]:
    """(units.json rows by id, combat.json multipliers attacker -> armor class -> x)."""
    rows: dict[str, dict[str, Any]] = {}
    mult: dict[str, dict[str, float]] = {}
    try:
        with open(f"{path}/units.json", encoding="utf-8-sig") as f:
            rows = {u["id"]: u for u in json.load(f)["units"]}
    except (OSError, ValueError, KeyError):
        pass
    try:
        with open(f"{path}/combat.json", encoding="utf-8-sig") as f:
            mult = json.load(f).get("multipliers") or {}
    except (OSError, ValueError, KeyError):
        pass
    return rows, mult


def units_data() -> tuple[dict[str, dict[str, Any]], dict[str, dict[str, float]]]:
    return _unit_rows(str(gamedata_dir()))


def counter_score(unit: str, enemies: dict[str, int]) -> float:
    """How well `unit` fights this enemy mix (count-weighted): combat multiplier vs the enemy armor class,
    +1 when the enemy is in the unit's strengths, -1 when it is in its weaknesses. 1.0 = neutral."""
    rows, mult = units_data()
    me = rows.get(unit) or {}
    total = n_all = 0.0
    for e, n in enemies.items():
        cls = (rows.get(e) or {}).get("armor_class", "")
        x = float((mult.get(unit) or {}).get(cls, 1.0))
        x += 1.0 if e in (me.get("strengths") or []) else 0.0
        x -= 1.0 if e in (me.get("weaknesses") or []) else 0.0
        total += n * x
        n_all += n
    return total / n_all if n_all else 1.0


COUNTER_MIN = 1.5  # counter_score from which a unit really counters the enemy (strength, or a 1.5x multiplier)
# which production option trains which units while under threat (by the building that trains them)
_OPTION_BUILDINGS = {"TRAIN_SOLDIER": ("barracks", "stable"), "TRAIN_ARCHER": ("archery_range",)}


@lru_cache(maxsize=4)
def _defs(path: str) -> tuple[dict[str, dict[str, int]], dict[str, int]]:
    """(cost, age) of every unit and building in GameData."""
    costs: dict[str, dict[str, int]] = {}
    ages: dict[str, int] = {}
    for fn, key in (("units.json", "units"), ("buildings.json", "buildings")):
        try:
            with open(f"{path}/{fn}", encoding="utf-8-sig") as f:
                for row in json.load(f)[key]:
                    costs[row["id"]] = {r: int(v) for r, v in (row.get("cost") or {}).items()}
                    ages[row["id"]] = int(row.get("age", 1) or 1)
        except (OSError, ValueError, KeyError):
            pass  # no game data: no affordability / age bound (the game validator still checks)
    return costs, ages


def _costs(path: str) -> dict[str, dict[str, int]]:
    return _defs(path)[0]


def unit_cost(def_id: str) -> dict[str, int]:
    return _costs(str(gamedata_dir())).get(def_id, {})


def required_age(def_id: str) -> int:
    """The age a unit/building needs (GameData `age`; unknown id: 1, the game validator still checks)."""
    return _defs(str(gamedata_dir()))[1].get(def_id, 1)


def age_allows(def_id: str, age: int) -> bool:
    return age >= required_age(def_id)


def affordable(def_id: str, resources: dict[str, Any]) -> int:
    """How many of this unit/building the resources pay for (a free or unknown id: no bound)."""
    cost = {r: c for r, c in unit_cost(def_id).items() if c > 0}
    if not cost:
        return TRAIN_COUNT_MAX
    return max(0, min(int(resources.get(r, 0) or 0) // c for r, c in cost.items()))


class Ctx:
    """What the mask and the converter need from one raw snapshot (computed once)."""

    def __init__(self, snap: dict[str, Any], sem: dict[str, Any] | None = None):
        self.snap = snap
        self.sem = sem or S.analyze(snap)
        own = snap.get("own_army") or []
        self.workers = sum(u.get("count", 0) for u in own if u.get("unit_id") == S.WORKER)
        self.military = sum(u.get("count", 0) for u in own if u.get("unit_id") != S.WORKER)
        self.done = {b["def_id"] for b in snap.get("buildings") or [] if b.get("count", 0) - b.get("under_construction", 0) > 0}
        self.has_farm = any(b.get("def_id") == "farm" and b.get("count", 0) > 0 for b in snap.get("buildings") or [])
        self.construction = any(b.get("under_construction", 0) > 0 for b in snap.get("buildings") or [])
        pop = snap.get("population") or {}
        self.pop_room = max(0, pop.get("cap", 0) - pop.get("current", 0))
        self.res = snap.get("resources") or {}
        self.age = int((snap.get("tech") or {}).get("age", 1) or 1)
        self.enemy_cavalry = any(e.get("kind") == "unit" and e.get("def_id") in S.CAVALRY_IDS
                                 for e in snap.get("visible_enemies") or [])
        base = self.sem["base_zones"]
        self.base_zone = base[0] if base else None
        self.threat = self.sem.get("threat")
        self._counter: dict[str, tuple[str, float] | None] = {}
        self._threat_choice: dict[str, str] | None = None


_TRAIN_UNIT = {"TRAIN_VILLAGER": S.WORKER, "TRAIN_ARCHER": "archer", "TRAIN_SOLDIER": "swordsman"}


def _candidates(option: str, ctx: Ctx, need_money: bool = True) -> list[str]:
    """Military units this option can train now: building finished, age reached (and paid for at least once)."""
    rows, _ = units_data()
    blds = _OPTION_BUILDINGS.get(option, ())
    return [u for u, r in rows.items() if u != S.WORKER and r.get("trained_at") in blds and r.get("trained_at") in ctx.done
            and age_allows(u, ctx.age) and (not need_money or (affordable(u, ctx.res) > 0 and pop_fits(u, ctx) > 0))]


def best_counter(option: str, ctx: Ctx, need_money: bool = True) -> tuple[str, float] | None:
    """(unit, counter_score) of the best unit this option can train against the visible threat; ties -> cheaper."""
    key = f"{option}:{need_money}"
    if key not in ctx._counter:
        enemies = (ctx.threat or {}).get("units") or {}
        cands = _candidates(option, ctx, need_money)
        best = max(cands, key=lambda u: (round(counter_score(u, enemies), 3), -sum(unit_cost(u).values()), u),
                   default=None)
        ctx._counter[key] = (best, counter_score(best, enemies)) if best else None
    return ctx._counter[key]


def _train_unit(option: str, ctx: Ctx) -> str:
    """The unit an option trains. Under a visible threat: the best affordable counter of that building family.
    Soldier otherwise: spearman against cavalry, else swordsman, but the swordsman needs its age (Age II), so before
    that the soldier is the spearman."""
    if ctx.threat and option in _OPTION_BUILDINGS:
        best = best_counter(option, ctx)
        if best:
            return best[0]
    if option != "TRAIN_SOLDIER":
        return _TRAIN_UNIT[option]
    if ctx.enemy_cavalry or not age_allows("swordsman", ctx.age):
        return "spearman"
    return "swordsman"


def unit_pop(unit: str) -> int:
    """Population one unit takes (units.json `pop`, e.g. cavalry 2, knight 3; unknown: 1)."""
    return max(1, int((units_data()[0].get(unit) or {}).get("pop", 1) or 1))


def pop_fits(unit: str, ctx: Ctx) -> int:
    """How many of this unit the free population room holds."""
    return ctx.pop_room // unit_pop(unit)


def train_count(unit: str, ctx: Ctx) -> int:
    """Units to order: at most TRAIN_COUNT_MAX, the pop room (in units of this unit's pop) and what the resources
    pay for (never 0 here)."""
    return max(1, min(TRAIN_COUNT_MAX, pop_fits(unit, ctx), affordable(unit, ctx.res)))


def to_action(head: str, option: str, ctx: Ctx, reason: str = "") -> dict[str, Any] | None:
    """One head choice -> one action_plan action (None = nothing to do)."""
    sem = ctx.sem
    reason = (reason or f"Laya {head}: {option}")[:250]
    a: dict[str, Any] | None = None
    if option in _TRAIN_UNIT:
        unit = _train_unit(option, ctx)
        a = {"action_type": "TRAIN_UNIT", "unit_type": unit, "count": train_count(unit, ctx)}
    elif option in ("BUILD_HOUSE", "BUILD_TOWER"):
        a = {"action_type": "BUILD", "building_type": "house" if option == "BUILD_HOUSE" else "watch_tower"}
        if ctx.base_zone:
            a["target_zone"] = ctx.base_zone
    elif option == "GATHER_FOOD" and not ctx.has_farm and age_allows("farm", ctx.age) and affordable("farm", ctx.res) > 0 and ctx.workers > 0 and "town_center" in ctx.done             and (ctx.snap.get("resources") or {}).get("food", 0) < FARM_FOOD_LOW             and ctx.snap.get("game_time", 0) >= FARM_AFTER_S:
        # no farm yet, food low and the early wild food is likely gone (the snapshot lists no food nodes): farm it
        a = {"action_type": "BUILD", "building_type": "farm"}
        if ctx.base_zone:
            a["target_zone"] = ctx.base_zone
        reason = "Çiftlik yok ve yemek az; yemek için çiftlik inşa et."
    elif option.startswith("GATHER_"):
        a = {"action_type": "GATHER_RESOURCE", "resource_type": option[7:].lower()}
    elif option == "BUILD":
        a = {"action_type": "ASSIST_BUILD"}
    elif option == "FLEE_TO_BASE":
        a = {"action_type": "GARRISON", "building_type": "town_center", "unit_type": S.WORKER}
    elif option == "ATTACK":
        if sem["enemy_villagers_visible"] > 0:
            a = {"action_type": "RAID_ENEMY_VILLAGERS"}
            if sem["enemy_villager_zones"]:
                a["target_zone"] = sem["enemy_villager_zones"][0]
        elif sem["enemy_town_center_zone"] or sem["enemy_town_center_health"] is not None:
            a = {"action_type": "ATTACK_TOWN_CENTER"}
        else:
            a = {"action_type": "SCOUT"}
    elif option == "DEFEND_BASE":
        a = {"action_type": "DEFEND_BASE"}
        if ctx.base_zone:
            a["target_zone"] = ctx.base_zone
    elif option == "RETREAT":
        a = {"action_type": "MOVE_GROUP", "target_zone": ctx.base_zone} if ctx.base_zone else None
    elif option == "SCOUT":
        a = {"action_type": "SCOUT"}
    if a is not None:
        a["reason"] = reason
    return a


def _precondition(head: str, option: str, ctx: Ctx) -> bool:
    if option in ("NONE", "HOLD"):
        return True
    if option in _TRAIN_UNIT:  # needs the building, its age, pop room and money for at least one unit
        unit = _train_unit(option, ctx)
        need = (units_data()[0].get(unit) or {}).get("trained_at") or \
            {"TRAIN_VILLAGER": "town_center", "TRAIN_ARCHER": "archery_range", "TRAIN_SOLDIER": "barracks"}[option]
        return need in ctx.done and age_allows(unit, ctx.age) and pop_fits(unit, ctx) > 0 and affordable(unit, ctx.res) > 0
    if option in ("BUILD_HOUSE", "BUILD_TOWER") or head == "workers":
        if ctx.workers <= 0:
            return False
        if option == "BUILD_HOUSE":
            return age_allows("house", ctx.age) and affordable("house", ctx.res) > 0
        if option == "BUILD_TOWER":
            return age_allows("watch_tower", ctx.age) and affordable("watch_tower", ctx.res) > 0
        if option == "BUILD":
            return ctx.construction
        if option == "FLEE_TO_BASE":
            return "town_center" in ctx.done
        return True
    if option == "SCOUT":
        return ctx.military + ctx.workers > 0
    if option == "RETREAT":
        return ctx.military > 0 and ctx.base_zone is not None
    return ctx.military > 0  # ATTACK, DEFEND_BASE


def sanity_reason(option: str, ctx: Ctx) -> str | None:
    """Rule beyond the semantic soft mask (also used to validate LLM teaching answers)."""
    sem = ctx.sem
    if option in MILITARY_PRODUCTION and sem["enemy_army_strength"] == 0 and sem["phase"] in (
            "ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE"):
        return tr_reason(f"enemy army strength is 0 (phase {sem['phase']}); no military production")
    if option == "FLEE_TO_BASE" and sem["phase"] != "UNDER_ATTACK":
        return tr_reason("workers flee only when the base is under attack")
    if option == "RETREAT" and sem["phase"] == "ENEMY_ARMY_DESTROYED":
        return tr_reason("enemy army destroyed; no reason to retreat")
    return None


def option_block(head: str, option: str, ctx: Ctx) -> str | None:
    """None if the option is legal now, else why not."""
    if not _precondition(head, option, ctx):
        return tr_reason("not possible in the current game state")
    a = to_action(head, option, ctx)
    if a is not None:
        why = S.masked_reason(a, ctx.sem)
        if why:
            return tr_reason(why)
    return sanity_reason(option, ctx)


def res_after_production(ctx: Ctx) -> dict[str, int]:
    """Resources left once the threat rule's production order is paid (what the workers should refill)."""
    res = {r: int(ctx.res.get(r, 0) or 0) for r in S.RESOURCES}
    prod = (ctx._threat_choice or {}).get("production")
    a = to_action("production", prod, ctx) if prod else None
    if a:
        cost = unit_cost(a.get("unit_type") or a.get("building_type") or "")
        n = a.get("count", 1)
        for r, c in cost.items():
            if r in res:
                res[r] = max(0, res[r] - c * n)
    return res


def missing_resource(unit: str | None, ctx: Ctx) -> str | None:
    """The resource that limits `unit` most after the production order (lowest coverage of its cost)."""
    cost = {r: c for r, c in unit_cost(unit).items() if c > 0} if unit else {}
    if not cost:
        return None
    res = res_after_production(ctx)
    return min(cost, key=lambda r: (res.get(r, 0) / cost[r], r))


def threat_target_unit(ctx: Ctx) -> str | None:
    """The unit the defense wants: the best affordable counter, else the best one the buildings could train (unpaid)."""
    best = None
    for o in MILITARY_PRODUCTION:
        c = best_counter(o, ctx, need_money=True) or best_counter(o, ctx, need_money=False)
        if c and (best is None or c[1] > best[1]):
            best = c
    return best[0] if best else None


def threat_choice(ctx: Ctx) -> dict[str, str]:
    """Preferred legal option per head under a visible threat ({} when there is none). Computed once per Ctx."""
    if ctx._threat_choice is not None:
        return ctx._threat_choice
    out: dict[str, str] = {}
    t = ctx.threat
    if t:
        def ok(h: str, o: str) -> bool:
            return option_block(h, o, ctx) is None

        trains = [(o, best_counter(o, ctx)[1]) for o in MILITARY_PRODUCTION if best_counter(o, ctx) and ok("production", o)]
        if trains:
            out["production"] = max(trains, key=lambda x: x[1])[0]
        elif ok("production", "BUILD_TOWER"):
            out["production"] = "BUILD_TOWER"
        else:
            out["production"] = "NONE"
        if ctx.workers > 0:
            sem = ctx.sem
            weaker = sem["my_army_strength"] < S.ADVANTAGE_RATIO * sem["enemy_army_strength"]
            if t.get("at_base") and weaker and ok("workers", "FLEE_TO_BASE"):
                out["workers"] = "FLEE_TO_BASE"
            else:
                ctx._threat_choice = out  # production is decided: missing_resource subtracts its cost
                r = missing_resource(threat_target_unit(ctx), ctx)
                left = res_after_production(ctx)
                order = ([r] if r else []) + sorted(S.RESOURCES, key=lambda k: left.get(k, 0))
                w = next((f"GATHER_{k.upper()}" for k in order if ok("workers", f"GATHER_{k.upper()}")), None)
                if w:
                    out["workers"] = w
        out["army"] = "DEFEND_BASE" if ok("army", "DEFEND_BASE") else "HOLD"
    ctx._threat_choice = out
    return out


def legal_mask(ctx: Ctx) -> dict[str, dict[str, bool]]:
    return {h: {o: option_block(h, o, ctx) is None for o in opts} for h, opts in HEADS.items()}


def heads_to_plan(heads: dict[str, str | None], ctx: Ctx, reasons: dict[str, str] | None = None,
                  confidence: float = 0.0) -> dict[str, Any]:
    """Head choices -> an action_plan.schema.json plan (NONE / HOLD / no choice -> no action)."""
    reasons = reasons or {}
    actions = []
    for h in HEAD_NAMES:
        opt = heads.get(h)
        if not opt:
            continue
        a = to_action(h, opt, ctx, reasons.get(h, ""))
        if a is not None:
            actions.append(a)
    summary = "Laya: " + ", ".join(f"{h}={heads.get(h) or '-'}" for h in HEAD_NAMES) + f" (faz {ctx.sem['phase']})."
    return {"summary": summary[:400], "confidence": round(max(0.0, min(1.0, confidence)), 3), "actions": actions}


def state_summary(ctx: Ctx) -> str:
    """Compact human-readable line stored with every move-book example (and shown to the LLM as a neighbor)."""
    sem, snap = ctx.sem, ctx.snap
    res = snap.get("resources") or {}
    pop = snap.get("population") or {}
    parts = [f"phase={sem['phase']}", f"army {sem['army_ratio']}", f"workers {ctx.workers}",
             f"military {ctx.military}", f"pop {pop.get('current', 0)}/{pop.get('cap', 0)}",
             "res F{food} W{wood} G{gold} S{stone}".format(**{r: res.get(r, 0) for r in S.RESOURCES})]
    if sem["enemy_villagers_visible"]:
        parts.append(f"enemy villagers {sem['enemy_villagers_visible']}")
    if sem["enemy_town_center_zone"]:
        parts.append(f"enemy TC known ({sem['enemy_town_center_zone']})")
    if ctx.enemy_cavalry:
        parts.append("enemy cavalry visible")
    if sem["resource_surplus"] != "NONE":
        parts.append(f"surplus {sem['resource_surplus']}")
    if ctx.construction:
        parts.append("construction pending")
    return "; ".join(parts)
