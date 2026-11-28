"""Game-rule check of a plan against the raw snapshot: a Python mirror of Unity's AiPlanValidator.

The semantic filter (loop.semantic_filter) only knows ids and the phase mask; this one knows GameData: the building a
unit is trained at, ages, building / tech prerequisites, costs (accumulated over the plan, in order), population room
and whether there is anyone to carry an order out. An action that would fail in Unity is dropped (or, for TRAIN_UNIT
and SHIFT_TO_ECONOMY, its count is lowered to what can be paid and housed), and each change gets a short note in the
question's language so the answer text never promises an action that is not on the card.
Same rules as evaluation/adversarial_eval.py validate_actions (no placement or queue checks).
"""
from __future__ import annotations

import json
from dataclasses import dataclass, field
from functools import lru_cache
from typing import Any

from .config import gamedata_dir

RES = ("food", "wood", "gold", "stone")
TR_RES = {"food": "yemek", "wood": "odun", "gold": "altın", "stone": "taş"}
# Turkish names for the notes (id fallback): the game UI's own names, read from UiNames.cs (rag.names_tr); units and
# buildings in lower case for running text ("önce bitmiş bir kışla gerekiyor"), techs as shown ("Ok Tüyleme").
def _tr_names() -> dict[str, str]:
    from rag.names_tr import tr_lower, ui_names
    techs = set()
    try:
        techs = set(tables()[2])
    except Exception:  # noqa: BLE001  GameData missing: ages / techs are recognised by their UiNames entry below
        pass
    out = {}
    for i, n in ui_names().items():
        tech = i in techs or i.startswith("age_")
        out[i] = n if tech else tr_lower(n)
    return out


# Older / everyday Turkish names still understood in questions (never written by the AI)
def _tr_aliases() -> dict[str, tuple[str, ...]]:
    from rag.names_tr import ALIASES, tr_lower
    return {i: tuple(tr_lower(n) for n in names) for i, names in ALIASES.items()}


AGE_ROMAN = {1: "I", 2: "II", 3: "III", 4: "IV"}
MILITARY_ORDERS = ("MOVE_GROUP", "DEFEND_BASE", "RAID_ENEMY_VILLAGERS", "ATTACK_TOWN_CENTER")
DEFAULT_SHIFT_WORKERS = 5


@lru_cache(maxsize=1)
def tables() -> tuple[dict[str, dict], dict[str, dict], dict[str, dict]]:
    def load(name: str, key: str) -> dict[str, dict]:
        with open(gamedata_dir() / f"{name}.json", encoding="utf-8-sig") as f:
            return {x["id"]: x for x in json.load(f)[key]}
    return load("units", "units"), load("buildings", "buildings"), load("techs", "techs")


TR_NAME: dict[str, str] = _tr_names()
TR_ALIASES: dict[str, tuple[str, ...]] = _tr_aliases()


def tr(i: str | None) -> str:
    return TR_NAME.get(i or "", i or "?")


def _cost(c: dict | None, n: int = 1) -> dict[str, int]:
    return {r: int((c or {}).get(r, 0)) * n for r in RES}


def _shortage(cost: dict[str, int], res: dict[str, int], turkish: bool, start: dict[str, int] | None = None) -> str:
    """Why an action cannot be paid. `res` = what is left after the plan's earlier actions, `start` = the snapshot.
    The player's real amount is always the snapshot value; when the earlier actions of the same plan used part of it,
    that is said separately (the action alone would be affordable)."""
    start = start or res
    short = [r for r in RES if cost[r] > res[r]]
    if turkish:
        parts = [f"{cost[r]} {TR_RES[r]} gerekiyor, elde {start[r]}" for r in short]
    else:
        parts = [f"needs {cost[r]} {r}, you have {start[r]}" for r in short]
    text = ("kaynak yetmiyor: " if turkish else "not enough resources: ") + ", ".join(parts)
    if all(cost[r] <= start[r] for r in RES):  # affordable alone: the plan's earlier actions used the resources
        used = ", ".join(f"{start[r] - res[r]} {TR_RES[r] if turkish else r}" for r in short)
        text = (f"plandaki önceki eylemler {used} kullandığı için birlikte yetmiyor (tek başına yapılabilir)" if turkish
                else f"the plan's earlier actions use {used}, so not together with them (affordable on its own)")
    return text


@dataclass
class RuleResult:
    kept: list[dict[str, Any]] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)  # English, for the envelope / logs
    notes: list[str] = field(default_factory=list)     # question language, appended to the explanation
    dropped: list[tuple[dict[str, Any], str]] = field(default_factory=list)  # (action, reason in question language)
    alone_ok: list[dict[str, Any]] = field(default_factory=list)  # dropped only because of the plan's earlier costs


def names_of(a: dict[str, Any]) -> set[str]:
    """Ways a summary may name the thing an action is about (id, English name, Turkish name), lower case."""
    units, buildings, techs = tables()
    out = set()
    for key, table in (("unit_type", units), ("building_type", buildings), ("tech_id", techs)):
        i = a.get(key)
        if i:
            out |= {i.replace("_", " "), str(table.get(i, {}).get("name", i)), TR_NAME.get(i, i)}
    return {n.lower() for n in out if n}


def correct_summary(summary: str, dropped: list[tuple[dict[str, Any], str]], turkish: bool) -> str | None:
    """A summary that recommends an action the game rules rejected is replaced by why it is not possible now."""
    import re
    from .entities import verb_kind  # local: entities imports this module
    low = (summary or "").lower()
    # only a summary that recommends or orders something ("Şövalye üret", "araştırılabilir", "build a castle"),
    # not one that answers a rules question and merely names the thing ("Sur 5 taş")
    recommends = any(verb_kind(w) for w in re.findall(r"\w+", low)) or re.search(
        r"öner|tavsiye|should|recommend|mümkün|abilir|ebilir|\bcan\b", low)
    if not recommends:
        return None
    for a, why in dropped:
        if "tek başına yapılabilir" in why or "affordable on its own" in why:
            continue  # possible on its own: the summary recommending it is not wrong
        # each word of each name, minus a possible suffix ("gözetleme kulesi" -> "kule" also matches "Kuleyi")
        stems = {w[:max(4, len(w) - 3)] for n in names_of(a) for w in [n, *n.split()] if len(w) >= 4}  # not "ev"
        if any(s and s in low for s in stems):
            lbl = label(a, turkish)
            return (f"{lbl[0].upper() + lbl[1:]} şu an mümkün değil: {why}." if turkish
                    else f"{lbl[0].upper() + lbl[1:]} is not possible now: {why}.")
    return None


def label(a: dict[str, Any], turkish: bool) -> str:
    t = a.get("action_type")
    n = a.get("count") or 1
    if t == "TRAIN_UNIT":
        return f"{n} {tr(a.get('unit_type'))} üretimi" if turkish else f"training {n} {a.get('unit_type')}"
    if t == "SHIFT_TO_ECONOMY":
        return "işçi üretimi" if turkish else "training workers"
    if t in ("BUILD", "EXPAND_TERRITORY"):
        b = a.get("building_type") or ("watch_tower" if t == "EXPAND_TERRITORY" else "?")
        return f"{tr(b)} inşası" if turkish else f"building {b}"
    if t == "RESEARCH":
        return f"{tr(a.get('tech_id'))} araştırması" if turkish else f"researching {a.get('tech_id')}"
    if t in ("GARRISON", "UNGARRISON"):
        return f"{tr(a.get('building_type'))} {'garnizonu' if t == 'GARRISON' else 'tahliyesi'}" if turkish \
            else f"{t.lower()} {a.get('building_type')}"
    return str(t)


def check_plan(actions: list[dict[str, Any]], snap: dict[str, Any], turkish: bool = True) -> RuleResult:
    units, buildings, techs = tables()
    res = {r: int((snap.get("resources") or {}).get(r, 0)) for r in RES}
    start = dict(res)
    pop = snap.get("population") or {}
    room = int(pop.get("cap", 0)) - int(pop.get("current", 0))
    tech = snap.get("tech") or {}
    age = int(tech.get("age", 1))
    researched = set(tech.get("researched") or []) | {t.get("tech_id") for t in tech.get("researching") or []}
    done = {b["def_id"] for b in snap.get("buildings") or [] if b.get("count", 0) - b.get("under_construction", 0) > 0}
    construction = any(b.get("under_construction", 0) > 0 for b in snap.get("buildings") or [])
    own = snap.get("own_army") or []
    workers = sum(u.get("count", 0) for u in own if u.get("unit_id") == "worker")
    military = {u["unit_id"]: u.get("count", 0) for u in own if u.get("unit_id") != "worker"}
    out = RuleResult()
    in_plan_techs: set[str] = set()

    def need(text_tr: str, text_en: str) -> tuple[str, str]:
        return text_tr, text_en

    for a in actions:
        t = a.get("action_type")
        cost, add_pop, bad = _cost({}), 0, None  # bad = (turkish reason, english reason)
        if t in ("TRAIN_UNIT", "SHIFT_TO_ECONOMY"):
            uid = "worker" if t == "SHIFT_TO_ECONOMY" else a.get("unit_type")
            u = units.get(uid)
            n = int(a.get("count") or (DEFAULT_SHIFT_WORKERS if t == "SHIFT_TO_ECONOMY" else 1))
            where = "town_center" if t == "SHIFT_TO_ECONOMY" else (u or {}).get("trained_at")
            if u is None:
                bad = need(f"'{uid}' Emberfront'ta yok", f"unit '{uid}' does not exist")
            elif where not in done:
                bad = need(f"önce bitmiş bir {tr(where)} ({where}) gerekiyor", f"needs a finished {where}")
            elif age < int(u.get("age", 1)):
                bad = need(f"Çağ {u['age']} gerekiyor (şu an Çağ {age})", f"needs age {u['age']} (now {age})")
            else:
                unit_cost, unit_pop = _cost(u.get("cost")), int(u.get("pop", 1))
                by_pop = room // unit_pop if unit_pop > 0 else n
                by_res = min([res[r] // unit_cost[r] for r in RES if unit_cost[r] > 0] or [n])
                k = min(n, by_pop, by_res)
                if k <= 0:
                    if by_pop <= 0:
                        bad = need("nüfus dolu, önce ev gerekiyor", "population is full, build a house first")
                    else:
                        bad = need(_shortage(unit_cost, res, True, start), _shortage(unit_cost, res, False, start))
                else:
                    if k < n:
                        why_tr = "nüfus" if by_pop < n and by_pop <= by_res else "kaynak"
                        why_en = "population" if why_tr == "nüfus" else "resources"
                        if t == "TRAIN_UNIT" or a.get("count"):
                            out.notes.append(f"{tr(uid)} sayısı {why_tr} yüzünden {n} yerine {k} yapıldı" if turkish
                                             else f"{uid} count lowered from {n} to {k} ({why_en})")
                        out.warnings.append(f"Adjusted {t} count {n} -> {k}: limited by {why_en}")
                        a["count"] = k
                    cost, add_pop = _cost(u.get("cost"), k), unit_pop * k
        elif t in ("BUILD", "EXPAND_TERRITORY"):
            bid = a.get("building_type") or ("watch_tower" if t == "EXPAND_TERRITORY" else None)
            b = buildings.get(bid)
            n = int(a.get("count") or 1) if t == "BUILD" else 1
            if b is None:
                bad = need(f"'{bid}' Emberfront'ta yok", f"building '{bid}' does not exist")
            elif age < int(b.get("age", 1)):
                bad = need(f"Çağ {b['age']} gerekiyor (şu an Çağ {age})", f"needs age {b['age']} (now {age})")
            elif any(r not in done for r in b.get("requires", [])):
                miss = [r for r in b.get("requires", []) if r not in done]
                bad = need(f"önce {', '.join(tr(r) for r in miss)} gerekiyor", f"requires {', '.join(miss)}")
            elif workers == 0:
                bad = need("inşa edecek işçi yok", "no worker to build it")
            else:
                cost = _cost(b.get("cost"), n)
        elif t == "RESEARCH":
            tid = a.get("tech_id")
            tc = techs.get(tid)
            if tc is None:
                bad = need(f"'{tid}' Emberfront'ta yok", f"tech '{tid}' does not exist")
            elif tid in researched or tid in in_plan_techs:
                bad = need("zaten araştırıldı ya da araştırılıyor", "already researched or in progress")
            elif age < int(tc.get("requires_age", 1)):
                req = int(tc["requires_age"])
                steps = [f"age_{n}" for n in range(age + 1, req + 1)]  # the age techs still missing, in order
                bad = need(f"Çağ {req} gerekiyor (şu an Çağ {age}; önce {', sonra '.join(tr(x) for x in steps)} araştır)",
                           f"needs age {req} (now {age}; research {', then '.join(steps)} first)")
            elif tc.get("researched_at") not in done:
                bad = need(f"önce bitmiş bir {tr(tc.get('researched_at'))} gerekiyor",
                           f"needs a finished {tc.get('researched_at')}")
            elif any(r not in researched and r not in done for r in tc.get("requires", [])):
                miss = [r for r in tc.get("requires", []) if r not in researched and r not in done]
                bad = need(f"önce {', '.join(tr(r) for r in miss)} gerekiyor", f"requires {', '.join(miss)}")
            else:
                cost = _cost(tc.get("cost"))
        elif t in ("GARRISON", "UNGARRISON"):
            if a.get("building_type") not in done:
                bad = need(f"bitmiş bir {tr(a.get('building_type'))} yok", f"no finished {a.get('building_type')}")
        elif t in MILITARY_ORDERS:
            ut = a.get("unit_type")
            have = military.get(ut, 0) if ut else sum(military.values())
            if have == 0:
                bad = need(f"hiç {tr(ut) if ut else 'asker'} yok", f"no own {ut or 'military'} units")
        elif t in ("GATHER_RESOURCE", "ASSIST_BUILD"):
            if workers == 0:
                bad = need("işçi yok", "no workers")
            elif t == "ASSIST_BUILD" and not construction:
                bad = need("yapımı süren bina yok", "nothing under construction")
        elif t == "SCOUT":
            if workers + sum(military.values()) == 0:
                bad = need("keşfe gidecek birim yok", "no unit to scout")
        if bad is None and any(cost[r] > res[r] for r in RES):
            bad = need(_shortage(cost, res, True, start), _shortage(cost, res, False, start))
        if bad is None:
            for r in RES:
                res[r] -= cost[r]
            room -= add_pop
            if t == "RESEARCH":
                in_plan_techs.add(a.get("tech_id"))
            out.kept.append(a)
        else:
            out.warnings.append(f"Dropped {t} action: {bad[1]}")
            out.dropped.append((a, bad[0] if turkish else bad[1]))
            out.notes.append(f"{label(a, turkish)} çıkarıldı: {bad[0]}" if turkish
                             else f"{label(a, False)} removed: {bad[1]}")
    return out


# ---------------------------------------------------------------- the match state as text (agent's first message)

def finished_buildings(snap: dict[str, Any]) -> set[str]:
    return {b["def_id"] for b in snap.get("buildings") or [] if b.get("count", 0) - b.get("under_construction", 0) > 0}


def state_text(snap: dict[str, Any], buildable_ids: set[str] | None = None) -> str:
    """The visible match state in a few lines, so most questions need no tool call: own economy, army, buildings,
    technology, what can be trained / built / researched now (building, age and prerequisites; not cost), and the
    visible enemies (the only enemy numbers there are)."""
    units, buildings, techs = tables()
    r, pop, tech = snap.get("resources") or {}, snap.get("population") or {}, snap.get("tech") or {}
    age = int(tech.get("age", 1))
    done = finished_buildings(snap)
    researched = set(tech.get("researched") or [])
    researching = [t.get("tech_id") for t in tech.get("researching") or [] if t.get("tech_id")]
    lines = [f"Own (not enemy): food {r.get('food', 0)}, wood {r.get('wood', 0)}, gold {r.get('gold', 0)}, "
             f"stone {r.get('stone', 0)}; population {pop.get('current', 0)}/{pop.get('cap', 0)}; age {age}."]
    army = [f"{u.get('count', 0)} {u.get('unit_id')}" + (f" ({', '.join(u['zones'][:2])})" if u.get("zones") else "")
            for u in snap.get("own_army") or [] if u.get("count", 0) > 0]
    lines.append("Own units: " + (", ".join(army) if army else "none") + ".")
    blds = []
    for b in snap.get("buildings") or []:
        n, uc = b.get("count", 0), b.get("under_construction", 0)
        if n - uc > 0:
            blds.append(f"{n - uc} {b['def_id']}")
        if uc > 0:
            blds.append(f"{uc} {b['def_id']} under construction")
    lines.append("Own buildings: " + (", ".join(blds) if blds else "none") + ".")
    lines.append(f"Researched: {', '.join(sorted(researched)) or 'none'}; being researched right now: "
                 f"{', '.join(researching) or 'none'}.")
    trainable = [i for i, u in units.items() if u.get("trained_at") in done and age >= int(u.get("age", 1))]
    can_build = [i for i, b in buildings.items() if (buildable_ids is None or i in buildable_ids)
                 and age >= int(b.get("age", 1)) and all(q in done for q in b.get("requires", []))]
    can_research = [i for i, t in techs.items() if i not in researched and i not in researching
                    and t.get("researched_at") in done and age >= int(t.get("requires_age", 1))
                    and all(q in researched or q in done for q in t.get("requires", []))]
    res = {k: int(r.get(k, 0)) for k in RES}
    room = int(pop.get("cap", 0)) - int(pop.get("current", 0))

    def afford(cost: dict | None) -> int:
        c = _cost(cost)
        return min([res[k] // c[k] for k in RES if c[k] > 0] or [99])

    def short(cost: dict | None) -> str:
        c = _cost(cost)
        return ", ".join(f"{c[k] - res[k]} {k}" for k in RES if c[k] > res[k])

    train_ok, train_no = [], []
    for i in trainable:
        u = units[i]
        n = min(afford(u.get("cost")), room // max(1, int(u.get("pop", 1))))
        (train_ok if n > 0 else train_no).append(f"{i} (up to {n})" if n > 0 else
                                                 f"{i} ({'population full' if room <= 0 else 'missing ' + short(u.get('cost'))})")
    build_ok = [i for i in can_build if afford(buildings[i].get("cost")) > 0]
    build_no = [f"{i} (missing {short(buildings[i].get('cost'))})" for i in can_build if i not in build_ok]
    res_ok = [i for i in can_research if afford(techs[i].get("cost")) > 0]
    res_no = [f"{i} (missing {short(techs[i].get('cost'))})" for i in can_research if i not in res_ok]
    lines.append(f"Possible and affordable now: train {', '.join(train_ok) or 'nothing'}; build {', '.join(build_ok) or 'nothing'}; "
                 f"research {', '.join(res_ok) or 'nothing'}.")
    if train_no or build_no or res_no:
        lines.append("Possible but not affordable now: " + "; ".join(train_no + build_no + res_no) + ".")
    if room <= 0:
        lines.append("Population is full: " + population_advice() + ".")
    shelters = [b for b in ("town_center", "watch_tower", "castle") if b in done]
    lines.append(f"Garrison (shelter) possible in: {', '.join(shelters) or 'no building'}.")
    enemies = [f"{e.get('count', 0)} {e.get('def_id')}" + (f" in {e['zone']}" if e.get("zone") else "")
               for e in snap.get("visible_enemies") or []]
    lines.append("Visible enemies (the only enemy numbers known; anything hidden by the fog is unknown): "
                 + (", ".join(enemies) if enemies else "none visible now") + ".")
    # what beats the enemy units on the map (GameData strengths), and whether the player can train it now
    counters = []
    for et in dict.fromkeys(e.get("def_id") for e in snap.get("visible_enemies") or []
                            if e.get("kind", "unit") == "unit" and e.get("def_id") in units and e.get("def_id") != "worker"):
        cls = units[et].get("armor_class")
        best = [i for i, u in units.items() if i != "worker" and (et in u.get("strengths", []) or cls in u.get("strengths", []))]
        if best:
            now = [i for i in best if i in trainable]
            counters.append(f"{et} <- {', '.join(best)}" + (f" (trainable now: {', '.join(now)})" if now else " (none trainable now)"))
    if counters:
        lines.append("Counters to the visible enemy units: " + "; ".join(counters) + ".")
    return "\n".join(lines)


# ---------------------------------------------------------------- population and player-only abilities

def population_advice() -> str:
    """Where more population comes from (GameData pop_bonus), and that units are never killed for room."""
    _, buildings, _ = tables()
    src = sorted(((i, b) for i, b in buildings.items() if int(b.get("pop_bonus", 0)) > 0),
                 key=lambda x: (int(x[1].get("age", 1)), -int(x[1]["pop_bonus"])))
    parts = [f"{b['name']} +{b['pop_bonus']} ({', '.join(f'{v} {k}' for k, v in sorted(b['cost'].items()))}, "
             f"Age {b.get('age', 1)})" for _, b in src]
    return ("more population only comes from buildings: " + "; ".join(parts)
            + "; the usual answer is to build Houses. Never advise killing or deleting own units to make room")


# Things only the player does in a building of their own (no AI action exists): the building each one needs.
# The words are matched on the folded question (ç->c ...); the building's own name is checked separately.
_PLAYER_ABILITIES = (
    ("trade", "market", r"\b(takas|ticaret|trade|trading)\w*|\b(pazar|market|carsi)\w*\b.{0,40}\b(al|sat|satin|buy|sell|degis)\w*"),
    # "iyileş" alone is also garrison healing: only with the Mosque named
    ("heal", "church", r"\b(sifa|heal)\w*|\b(cami|mosque|church|mescit)\w*.{0,40}\b(iyiles|tedavi)\w*"
                       r"|\b(iyiles|tedavi)\w*.{0,40}\b(cami|mosque|church|mescit)"),
    ("reseed", "farm", r"\b(otomatik ekim|auto.?reseed|reseed)\w*"),
)
_ABILITY_TR = {"trade": "ticaret (alım satım)", "heal": "Alan Şifası", "reseed": "Otomatik Ekim"}
_ABILITY_EN = {"trade": "trading", "heal": "the Area Heal", "reseed": "Auto-Reseed"}


def needed_buildings(question: str, snap: dict[str, Any], ordered: list[str] | None = None) -> list[tuple[str, str]]:
    """[(ability, building id)] for what the question asks that needs a building the player does not have finished
    in the snapshot: a player-only ability (trade, heal, auto-reseed), or, for `ordered` ids (the techs / units an
    order in the question names), the building that researches / trains it. ability = "trade" | "heal" | "reseed"
    or the ordered id. The answer must say that building is needed."""
    import re
    from rag.turkish import fold
    q = fold(question or "")
    done = finished_buildings(snap or {})
    out = []
    for ability, bid, rx in _PLAYER_ABILITIES:
        alt = {"farm": {"farm", "windmill"}}.get(bid, {bid})
        if re.search(rx, q) and not (alt & done):
            out.append((ability, bid))
    units, _, techs = tables()
    for i in ordered or []:
        bid = (techs.get(i) or {}).get("researched_at") or (units.get(i) or {}).get("trained_at")
        if bid and bid not in done and all(b != bid for _, b in out):
            out.append((i, bid))
    return out


def needed_building_fact(found: list[tuple[str, str]], turkish: bool) -> str:
    """One sentence per missing building: what it is needed for, and its cost / age (GameData)."""
    _, buildings, _ = tables()
    out = []
    for ability, bid in found:
        b = buildings.get(bid, {})
        cost = ", ".join(f"{v} {TR_RES.get(k, k) if turkish else k}" for k, v in sorted((b.get("cost") or {}).items()))
        age = int(b.get("age", 1))
        if turkish:
            name = TR_NAME.get(bid, bid)
            name = name[:1].upper() + name[1:]
            extra = f", Çağ {AGE_ROMAN.get(age, age)}" if age > 1 else ""
            if ability == "reseed":  # the toggle is on any finished Farm or Windmill
                out.append(f"Bitmiş bir Çiftlik ya da Değirmen binan yok: Otomatik Ekim düğmesi bunlarda; önce bir "
                           f"Çiftlik kur ({cost}).")
            elif ability in _ABILITY_TR:
                out.append(f"Bitmiş bir {name} binan yok: {_ABILITY_TR[ability]} için önce kendi {name} binanı "
                           f"kurmalısın ({cost}{extra}); bunu oyuncu yapar, AI Komutanı yapamaz.")
            else:
                out.append(f"Bitmiş bir {name} binan yok: {tr(ability)} için önce bir {name} kurulmalı ({cost}{extra}).")
        else:
            extra = f", Age {age}" if age > 1 else ""
            if ability in _ABILITY_EN:
                out.append(f"You have no finished {b.get('name', bid)}: {_ABILITY_EN[ability]} needs your own "
                           f"{b.get('name', bid)} ({cost}{extra}); the player does it, the AI Commander cannot.")
            else:
                out.append(f"You have no finished {b.get('name', bid)}: {ability} needs one first ({cost}{extra}).")
    return " ".join(out)
