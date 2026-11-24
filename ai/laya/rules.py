"""Rule-based teacher: bootstraps the move book (source "rule") so Laya works before any LLM teaching.

Deterministic, phase-driven, and always legal (each head falls back along a priority list to its first legal option).
The LLM teacher (teach_offline.py) later adds examples with source "llm"; T-key teaching adds source "human".
"""
from __future__ import annotations

from typing import Any

from agent import semantic as S

from .heads import HEADS, Ctx, legal_mask


def _pick(prefs: list[str], legal: dict[str, bool]) -> str | None:
    for p in prefs:
        if legal.get(p):
            return p
    return None


def decide(ctx: Ctx) -> tuple[dict[str, str | None], dict[str, str]]:
    sem, snap = ctx.sem, ctx.snap
    phase, ratio = sem["phase"], sem["army_ratio"]
    mask = legal_mask(ctx)
    res = snap.get("resources") or {}
    my, en = sem["my_army_strength"], sem["enemy_army_strength"]
    pop = snap.get("population") or {}
    housed_out = pop.get("cap", 0) - pop.get("current", 0) <= 2

    # production
    if phase == "UNDER_ATTACK":
        prod = ["TRAIN_SOLDIER", "TRAIN_ARCHER", "BUILD_TOWER", "BUILD_HOUSE", "NONE"]
        why_p = f"base under attack ({ratio}); more defenders"
    elif phase == "ENEMY_ARMY_DESTROYED":
        prod = ["TRAIN_VILLAGER", "BUILD_HOUSE", "NONE"]
        why_p = f"enemy army destroyed ({ratio}); grow the economy, no more military"
    elif phase == "ARMY_ADVANTAGE":
        prod = ["TRAIN_VILLAGER", "BUILD_HOUSE", "NONE"] if ctx.workers < 20 else ["TRAIN_SOLDIER", "TRAIN_ARCHER", "BUILD_HOUSE", "NONE"]
        why_p = f"army advantage ({ratio}); {'economy' if ctx.workers < 20 else 'keep the pressure'}"
    elif phase == "EXPAND":
        prod = ["BUILD_TOWER", "BUILD_HOUSE", "TRAIN_VILLAGER", "NONE"]
        why_p = f"{sem['resource_surplus']} surplus and free zones; claim territory"
    else:
        if en > my and en > 0:
            prod = ["TRAIN_SOLDIER", "TRAIN_ARCHER", "BUILD_TOWER", "NONE"]
            why_p = f"visible enemy army stronger ({ratio}); build defenders"
        elif ctx.workers < 18:
            prod = ["TRAIN_VILLAGER", "BUILD_HOUSE", "NONE"]
            why_p = f"only {ctx.workers} workers; boom the economy"
        elif my < 6:
            prod = ["TRAIN_ARCHER", "TRAIN_SOLDIER", "TRAIN_VILLAGER", "NONE"]
            why_p = f"economy ok, army small ({ratio}); build an army"
        else:
            prod = ["TRAIN_VILLAGER", "BUILD_HOUSE", "NONE"]
            why_p = "economy first"
    if housed_out and phase != "UNDER_ATTACK":
        prod = ["BUILD_HOUSE"] + prod
        why_p = "population capped; build a house"

    # workers
    if phase == "UNDER_ATTACK" and en > my and mask["workers"].get("FLEE_TO_BASE"):
        work = ["FLEE_TO_BASE"]
        why_w = f"enemy stronger in the base ({ratio}); shelter workers"
    elif ctx.construction:
        work = ["BUILD"]
        why_w = "unfinished construction; help build"
    else:
        low = sorted(("food", "wood", "gold"), key=lambda k: res.get(k, 0))
        if snap.get("tech", {}).get("age", 1) >= 2 and res.get("stone", 0) < 100:
            low = low[:1] + ["stone"] + low[1:]
        work = [f"GATHER_{k.upper()}" for k in low]
        why_w = f"{low[0]} is the lowest resource ({res.get(low[0], 0)})"
    work += [f"GATHER_{k.upper()}" for k in S.RESOURCES]

    # army
    if phase == "UNDER_ATTACK":
        arm = ["DEFEND_BASE", "HOLD"] if my >= 0.7 * en else ["RETREAT", "DEFEND_BASE", "HOLD"]
        why_a = f"base under attack ({ratio}); {'defend' if my >= 0.7 * en else 'too weak, pull back'}"
    elif phase in ("ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE"):
        arm = ["ATTACK", "SCOUT", "HOLD"]
        why_a = f"{'enemy army destroyed' if phase == 'ENEMY_ARMY_DESTROYED' else 'army advantage'} ({ratio}); press it"
    elif phase == "EXPAND":
        arm = ["SCOUT", "HOLD"] if ctx.military else ["HOLD"]
        why_a = "watch the new territory"
    else:
        if ctx.military == 0 and snap.get("game_time", 0) < 300:
            arm = ["SCOUT", "HOLD"]
            why_a = "no army yet; scout with a worker"
        elif en > 0 and en > my:
            arm = ["DEFEND_BASE", "HOLD"]
            why_a = f"enemy army stronger ({ratio}); stay home"
        else:
            arm = ["HOLD", "SCOUT"] if sem["enemy_town_center_zone"] or ctx.military < 4 else ["SCOUT", "HOLD"]
            why_a = "no advantage yet; hold" if arm[0] == "HOLD" else "find the enemy base"

    heads = {"production": _pick(prod + list(HEADS["production"]), mask["production"]),
             "workers": _pick(work + list(HEADS["workers"]), mask["workers"]),
             "army": _pick(arm + list(HEADS["army"]), mask["army"])}
    reasons = {"production": why_p, "workers": why_w, "army": why_a}
    return heads, reasons


def label(snap: dict[str, Any]) -> tuple[dict[str, str | None], dict[str, str]]:
    return decide(Ctx(snap))
