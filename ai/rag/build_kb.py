"""Generate the Emberfront knowledge base (markdown docs in ai/rag/kb/) from GameData JSON.

Deterministic: same GameData -> byte-identical files. Run from ai/:  python -m rag.build_kb
Docs hold static game rules only, never live match data.
"""
from __future__ import annotations

import json
import os
import re
import sys
from pathlib import Path

try:
    from rag import names_tr
except ImportError:  # run as a plain script from ai/rag
    import names_tr  # type: ignore

HERE = Path(__file__).resolve().parent
KB_DIR = HERE / "kb"
DEFAULT_DATA = HERE.parent.parent / "Assets" / "_Project" / "Resources" / "GameData"
# The Mosque (Cami = the church building) area heal is a building ability, not GameData: its numbers are the constants
# of this Unity script, read from the source so the KB follows the code.
MOSQUE_HEAL_CS = HERE.parent.parent / "Assets" / "_Project" / "Scripts" / "Gameplay" / "Building" / "MosqueHealService.cs"
# Market trade constants (prices, step, limits) live in this Unity script; read from the source like the heal above.
MARKET_CS = HERE.parent.parent / "Assets" / "_Project" / "Scripts" / "Gameplay" / "Economy" / "MarketService.cs"
ROMAN = {1: "I", 2: "II", 3: "III", 4: "IV", 5: "V"}
AGE_ERA = {1: "Dark Age", 2: "Feudal Age", 3: "Castle Age", 4: "Imperial Age"}  # as in the age techs' descriptions


def _load(data_dir: Path, name: str) -> dict:
    with open(data_dir / name, encoding="utf-8") as f:
        return json.load(f)


def _cost(c: dict) -> str:
    if not c:
        return "free"
    return ", ".join(f"{v} {k}" for k, v in sorted(c.items()))


def _join(items) -> str:
    items = list(items)
    return ", ".join(items) if items else "none"


def _age(n) -> str:
    n = int(n)
    return f"Age {ROMAN.get(n, n)}"


def _who(e: dict, names: dict) -> str:
    """Who an effect applies to: unit ids (by name), armor classes, or one building / all buildings."""
    if e.get("units"):
        return _join(names.get(x, x) for x in e["units"])
    if e.get("classes"):
        return _join(f"{c} units" for c in e["classes"])
    b = e.get("building")
    if b == "all":
        return "all buildings"
    if b:
        return f"the {names.get(b, b)}"
    return "units"


def _pct(v) -> str:
    """A multiplier as a change: 1.15 -> '+15%', 4.0 -> 'x4'."""
    v = float(v)
    if v >= 2:
        return f"x{v:g}"
    return f"{(v - 1) * 100:+.0f}%"


def _effect(e: dict, names: dict) -> str:
    """One tech effect as readable text. Every type gets a sentence; an unknown type falls back to its own fields,
    so no effect (and no tech) silently disappears from the KB."""
    k, v = e["type"], e.get("value")
    who = _who(e, names)
    known = {
        "set_age": lambda: f"advances to {_age(v)}",
        "unlock_units": lambda: "unlocks " + _join(names.get(x, x) for x in e.get("units", [])),
        "vision_bonus": lambda: f"+{v:g} vision for {who}",
        "damage_bonus": lambda: f"+{v:g} attack damage for {who}" + (" (melee only)" if e.get("melee_only") else ""),
        "unit_damage_bonus": lambda: f"+{v:g} attack damage for {who}",
        "range_bonus": lambda: f"+{v:g} m range for {who}",
        "armor_bonus": lambda: f"+{v:g} armor for {who}",
        "carry_bonus": lambda: f"workers carry +{v:g} resources per trip",
        "speed_multiplier": lambda: f"{who} move {_pct(v)} faster",
        "worker_hp_bonus": lambda: f"workers get +{v:g} HP",
        "worker_damage_bonus": lambda: f"workers get +{v:g} attack damage",
        "farm_food_bonus": lambda: f"every farm holds +{v:g} more food",
        "gather_multiplier": lambda: f"workers gather {e.get('resource', 'resources')} {_pct(v)} faster",
        "market_fee_discount": lambda: f"Market trades are {v:g} gold better per trade (buy cheaper, sell higher)",
        "unit_cost_food_discount": lambda: f"{who} cost {v:g} less food",
        "building_damage_bonus": lambda: f"{who} deal +{v:g} damage to buildings",
        "unit_hp_multiplier": lambda: f"{who} get {_pct(v)} max HP",
        "unit_hp_bonus": lambda: f"{who} get +{v:g} HP",
        "attack_speed_multiplier": lambda: f"{who} attack {_pct(v)} faster",
        "vs_spearman_bonus": lambda: f"{who} deal +{v:g} damage against Spearmen",
        "garrison_heal_multiplier": lambda: f"units garrisoned in buildings heal {_pct(v)} as fast",
        "build_speed_multiplier": lambda: f"workers construct buildings {_pct(v)} faster",
        "train_speed_multiplier": lambda: f"military units train {_pct(v)} faster",
        "building_hp_multiplier": lambda: f"all buildings get {_pct(v)} HP",
        "building_hp_bonus": lambda: f"+{v:g} HP for {who}",
        "building_armor_bonus": lambda: f"+{v:g} armor for {who}",
        "building_attack_bonus": lambda: f"+{v:g} attack damage for {who}",
        "building_range_bonus": lambda: f"+{v:g} m range for {who}",
    }
    if k in known:
        return known[k]()
    extra = ", ".join(f"{f} {val}" for f, val in sorted(e.items()) if f not in ("type", "value"))
    return f"{k.replace('_', ' ')} {v}" + (f" ({extra})" if extra else "")


def _mosque_heal() -> dict:
    """Constants of the Mosque area heal from MosqueHealService.cs (fallback: the values at the time of writing)."""
    vals = {"RadiusMeters": 12.0, "DurationSeconds": 2.0, "CooldownSeconds": 25.0, "TotalHealAmount": 80, "GoldCost": 75,
            "MaxCastRangeMeters": 30.0}
    try:
        src = MOSQUE_HEAL_CS.read_text(encoding="utf-8-sig")
        for name in vals:
            m = re.search(rf"const\s+\w+\s+{name}\s*=\s*([\d.]+)f?\s*;", src)
            if m:
                vals[name] = float(m.group(1))
    except OSError:
        pass
    return {k: (int(v) if float(v).is_integer() else v) for k, v in vals.items()}


def _market() -> dict:
    """Trade constants of MarketService.cs (fallback: the values at the time of writing)."""
    vals = {"StandardBundleAmount": 100, "PriceShiftStep": 5, "MinBuyPrice": 50, "MaxBuyPrice": 250,
            "MinSellPrice": 25, "MaxSellPrice": 200, "buyPrice": 120, "sellPrice": 80}
    try:
        src = MARKET_CS.read_text(encoding="utf-8-sig")
        for name in vals:
            m = re.search(rf"\b(?:const\s+)?int\s+{name}\s*=\s*(\d+)\s*;", src)
            if m:
                vals[name] = int(m.group(1))
    except OSError:
        pass
    return vals


def _tr(i: str) -> str:
    """Turkish UI name of an id (UiNames.cs), "" when the UI has none."""
    return names_tr.name(i) or ""


def _title(i: str, english: str) -> str:
    """Doc title: the English name plus the Turkish UI name and the names players also use ("Blacksmith (Demirci,
    Demirhane)"), so a Turkish question that names the thing finds its doc."""
    tr = [n for n in (_tr(i), *names_tr.aliases(i)) if n and n != english]
    return f"{english} ({', '.join(tr)})" if tr else english


def _named(i: str, english: str) -> str:
    """"Stable (Turkish: Ahır)" for the first sentence of a doc."""
    tr = _tr(i)
    return f"{english} (Turkish: {tr})" if tr and tr != english else english


def _with_tr(i: str, english: str) -> str:
    """"Barracks (Kışla)" inside a sentence."""
    tr = _tr(i)
    return f"{english} ({tr})" if tr and tr != english else english


def _cost_tr(c: dict) -> str:
    tr = {"food": "yemek", "wood": "odun", "gold": "altın", "stone": "taş"}
    return ", ".join(f"{v} {tr.get(k, k)}" for k, v in sorted(c.items())) or "yok"


def _doc(source_id: str, kind: str, title: str, body: str) -> str:
    return f"---\nsource_id: {source_id}\ntype: {kind}\ntitle: {title}\n---\n{body.strip()}\n"


def _describe(b: dict, res: dict) -> str:
    """Building description; the farm's own text says "unlimited" but its food node (farm_field) is finite."""
    if b["id"] == "farm":
        node = next((n for n in res["node_types"] if n["id"] == "farm_field"), None)
        if node and not node["infinite"]:
            return (f"Provides a finite food source for workers: a farm field holds {node['amount']} {node['resource']}. "
                    + _reseed_text(b))
    return b["description"]


def _reseed_text(farm: dict) -> str:
    """Farm Auto-Reseed (Otomatik Ekim, PlayerState.AutoReseedFarms / ResourceNode.Deplete): one toggle per player."""
    return ("Farm Auto-Reseed (Turkish: Otomatik Ekim) is a toggle button on any finished Farm or Windmill, off at "
            "the start. When Auto-Reseed is ON, an exhausted farm is re-sown in place automatically for the farm cost "
            f"({_cost(farm['cost'])} per reseed) if the player has it. When it is OFF, or that cost cannot be paid, "
            "the exhausted farm is gone and must be built again. Only the player switches Auto-Reseed; the AI "
            "Commander cannot.")


def _defence_text(buildings, units) -> str:
    """One line on defensive buildings (towers shoot arrows) for the counters rule doc."""
    armed = [b for b in buildings if (b.get("attack") or {}).get("damage", 0) > 0]
    if not armed:
        return ""
    parts = _join(f"{b['name']} ({b['attack']['damage']} damage every {b['attack']['interval']} s, "
                  f"{b['attack']['range']} m range)" for b in armed)
    tower = next((b for b in buildings if b["id"] == "watch_tower"), None)
    archer = next((u for u in units if u["id"] == "archer"), None)
    outrange = ""
    if tower and archer and (tower.get("attack") or {}).get("range"):
        tr, ar = tower["attack"]["range"], archer["range"]
        outrange = (f"; archers ({ar:g} m range) are outranged by a watch tower ({tr:g} m)" if ar < tr else
                    f"; archers ({ar:g} m range) can shoot a watch tower ({tr:g} m) from outside its reach" if ar > tr else
                    f"; archers and a watch tower have the same range ({ar:g} m)")
    return ("Tower defence: defensive buildings shoot arrows at the nearest enemy unit in range once completed: "
            + parts + ". A watch tower beats one or two early infantry but loses to 5+ cavalry or to swordsmen "
            "(the siege role, double damage vs buildings)" + outrange + ".\n")


def build_docs(data_dir: Path) -> dict[str, str]:
    units = _load(data_dir, "units.json")["units"]
    buildings = _load(data_dir, "buildings.json")["buildings"]
    techs = _load(data_dir, "techs.json")["techs"]
    combat = _load(data_dir, "combat.json")
    res = _load(data_dir, "resources.json")
    cfg = _load(data_dir, "config.json")
    names = {x["id"]: x["name"] for x in units + buildings + techs}
    docs: dict[str, str] = {}

    for u in units:
        countered_by = sorted(
            o["name"] for o in units if u["armor_class"] in o["strengths"] or u["id"] in o["strengths"]
        )
        body = (
            f"{_named(u['id'], u['name'])} is an {_age(u['age'])} {u['armor_class']} unit trained at the "
            f"{_with_tr(u['trained_at'], names[u['trained_at']])}. "
            f"{u['description']}\n"
            f"Cost: {_cost(u['cost'])}. Population: {u['pop']}. Train time: {u['train_time']} s.\n"
            f"Stats: {u['hp']} HP, {u['damage']} damage, {u['armor']} armor, speed {u['speed']}, "
            f"range {u['range']}, attack interval {u['attack_interval']} s, vision {u['vision']}.\n"
            f"Strengths (good against): {_join(u['strengths'])}.\n"
            f"Weaknesses (weak against): {_join(u['weaknesses'])}.\n"
            f"Counters: to beat {u['name']}, use {_join(countered_by) if countered_by else 'any combat unit'}."
        )
        if u["age"] > 1:
            body += f"\nRequirement: {_age(u['age'])} must be researched first (it cannot be trained before that)."
        docs[f"unit_{u['id']}"] = _doc(f"unit_{u['id']}", "unit", _title(u["id"], u["name"]), body)

    for b in buildings:
        body = (
            f"{_named(b['id'], b['name'])}{' (in the game: the Mosque)' if b['id'] == 'church' else ''} is "
            + (f"the starting building every player has from Age I (a new one can be built from {_age(b['age'])}). "
               if b.get("starter") else f"an {_age(b['age'])} building. ")
            + f"{_describe(b, res)}\n"
            f"Build cost: {_cost(b['cost'])}. HP: {b['hp']}. Build time: {b['build_time']} s.\n"
            f"Population bonus: +{b['pop_bonus']}.\n"
            f"Requires: {_join(names[r] for r in b['requires'])}.\n"
            f"Trains: {_join(names[t] for t in b['trains'])}.\n"
            f"Researches: {_join(names[t] for t in b['researches'])}.\n"
            f"Resource drop-off: {_join(b['dropoff'])}."
        )
        if b["age"] > 1 and b.get("starter"):
            body += (f"\nEvery player starts the match with one {b['name']} already standing, and that starting "
                     f"{b['name']} works from Age I (it is not illegal and needs no age). Only building a NEW, "
                     f"additional {b['name']} needs {_age(b['age'])} or later.")
        elif b["age"] > 1:
            body += f"\nAge requirement: it can only be built in {_age(b['age'])} or later."
        if b.get("build_limit"):
            body += f"\nBuild limit: at most {b['build_limit']} per player."
        if b["id"] == "church":
            h = _mosque_heal()
            body += (f"\nBuild cost and ability cost are different: building the Mosque (Cami) costs {_cost(b['cost'])}; "
                     f"its Area Heal ability (Şifa Duası, hotkey Q) costs {h['GoldCost']} gold per cast and heals every friendly living unit inside a {h['RadiusMeters']} m circle "
                     f"chosen by the player (its center at most {h['MaxCastRangeMeters']} m from the Mosque) for a total of +{h['TotalHealAmount']} HP over {h['DurationSeconds']} s, then "
                     f"has a {h['CooldownSeconds']} s cooldown. The Mosque must be finished; it is cast by the player "
                     "(the AI Commander has no heal action).")
        atk = b.get("attack") or {}
        if atk.get("damage", 0) > 0 and atk.get("range", 0) > 0 and atk.get("interval", 0) > 0:
            body += (
                f"\nDefence: when completed it shoots arrows at the nearest enemy unit within {atk['range']} m "
                f"of its walls, {atk['damage']} damage (minus target armor) every {atk['interval']} s "
                f"(about {atk['damage'] / atk['interval']:.1f} damage per second). It ignores animals"
                + ("." if atk.get("vs_building") else " and does not shoot buildings.")
            )
        if b["id"] == "market":
            body += ("\nTrading resources needs the player's OWN finished Market: without one, build a Market first "
                     "(see the Market trade rule).")
        if b["id"] == "windmill":
            body += "\n" + _reseed_text(next(x for x in buildings if x["id"] == "farm"))
        if b["id"] == "wonder":
            secs = cfg["match"]["wonder_victory_seconds"]
            body += (f"\nWonder victory: when the Wonder is finished a {secs} second countdown starts; if the Wonder "
                     f"is still standing after {secs} seconds, its owner wins the match. Destroying it cancels the "
                     f"countdown (see the victory rule).\nTürkçe: Harika bitince {secs} saniyelik geri sayım başlar; "
                     f"Harika {secs} saniye ayakta kalırsa sahibi maçı kazanır. Harika yıkılırsa geri sayım iptal olur.")
        docs[f"building_{b['id']}"] = _doc(f"building_{b['id']}", "building", _title(b["id"], b["name"]), body)

    for t in techs:
        eff = [_effect(e, names) for e in t["effects"]]
        prereq = [names.get(r, r) for r in t["requires"]]
        age = _age(t["requires_age"])
        where = names[t["researched_at"]]
        body = (
            f"{_named(t['id'], t['name'])} is a technology that can be researched at the {where}"
            + (f" (Turkish: {names_tr.locative(_tr(t['researched_at']))} araştırılır)" if _tr(t['researched_at']) else "")
            + f". {t['description']}\n"
            f"Cost: {_cost(t['cost'])}. Research time: {t['time']} s.\n"
            f"Prerequisite and requirements: {_join(prereq)}. Requires {age} (age {t['requires_age']}).\n"
            f"Unlock condition: have {_join(prereq) if prereq else 'no extra building or tech'} "
            f"and be in {age} or later, then research at the {where}.\n"
            f"Effect: {'; '.join(eff)}."
        )
        # one unambiguous line per tech: which building researches it and which age it needs, English and Turkish
        tr_where = _tr(t["researched_at"])
        tr_age = f"Çağ {ROMAN.get(t['requires_age'], t['requires_age'])}"
        body += (f"\nResearched at (building): {where}" + (f" (Turkish: {tr_where})" if tr_where else "")
                 + f"; required age: {age} ({tr_age}).")
        if _tr(t["id"]) and tr_where:
            body += (f"\nTürkçe: {_tr(t['id'])} {names_tr.locative(tr_where)} araştırılır; {tr_age} gerekir. "
                     f"Maliyet: {_cost_tr(t['cost'])}.")
        docs[f"tech_{t['id']}"] = _doc(f"tech_{t['id']}", "tech", _title(t["id"], t["name"]), body)

    mult = combat["multipliers"]
    lines = []
    for att in sorted(mult):
        good = [f"{c} x{v}" for c, v in mult[att].items() if v > 1.0]
        bad = [f"{c} x{v}" for c, v in mult[att].items() if v < 1.0]
        lines.append(f"- {names.get(att, att)}: bonus vs {_join(good)}; reduced vs {_join(bad)}.")
    docs["rule_counters"] = _doc("rule_counters", "rule", "Unit counters (rock-paper-scissors)", (
        "Combat is rock-paper-scissors. Spearmen counter cavalry and knights (double damage). Archers and "
        "riflemen beat spearmen and swordsmen from range. Cavalry and knights beat archers and workers but "
        "lose to spearmen. Swordsmen deal double damage to buildings.\n"
        + _defence_text(buildings, units) +
        "Damage multipliers by attacker (from combat data):\n" + "\n".join(lines) + "\n"
        f"Armor classes: {_join(combat['armor_classes'])}.\nDamage formula: {combat['damage_formula']}."))

    m, eco = cfg["match"], cfg["economy"]
    house = next(b for b in buildings if b["id"] == "house")
    nodes = "\n".join(
        f"- {n['id']}: gives {n['resource']}, gather rate {n['gather_rate']}"
        + (", unlimited" if n["infinite"] else f", {n['amount']} total")
        for n in res["node_types"]
    )
    pop_text = ", ".join(f"{b['name']} +{b['pop_bonus']}" for b in buildings if b["pop_bonus"])
    dropoff_text = "; ".join(
        f"{b['name']} {'all' if len(b['dropoff']) == len(res['resource_types']) else _join(b['dropoff'])}"
        for b in buildings if b["dropoff"])
    docs["rule_economy"] = _doc("rule_economy", "rule", "Economy, gathering and population", (
        f"Workers gather {len(res['resource_types'])} resources: {_join(res['resource_types'])}. Resources must be carried to a "
        f"drop-off building ({dropoff_text}). "
        "Stone is mined from stone mines like gold and pays for defensive and prestige buildings: "
        + _join(f"{b['name']} ({_cost(b['cost'])})" for b in buildings if b["cost"].get("stone")) + ". "
        f"Base carry capacity is {eco['base_carry_capacity']}.\n"
        f"Starting resources: {_cost(m['start_resources'])}, with 4 workers, 1 Cavalry scout (Süvari) and a Town Center.\n"
        f"Resource nodes:\n{nodes}\n"
        f"Population cap: {pop_text}; the maximum "
        f"population is {m['max_population']}. To get more population, build Houses ({_cost(house['cost'])}) before the "
        "cap blocks training. Population full (nüfus dolu): build a House (Ev, +" + str(house["pop_bonus"]) + " each); "
        "never kill or delete your own units to make room. Units that use more than 1 population: "
        + _join(f"{u['name']} {u['pop']}" for u in units if u["pop"] > 1) + ".\n"
        f"Production queues hold up to {m['queue_max_items']} items."))

    uv = sorted(units, key=lambda u: (u["vision"], u["id"]))
    bv = {x["id"]: x["vision"] for x in buildings}
    tc_bonus = [(t, e["value"]) for t in techs if t["id"].startswith("age_") for e in t["effects"]
                if e["type"] == "vision_bonus" and e.get("building") == "town_center"]
    tc_text = ", ".join(f"{t['name']} +{v:g}" for t, v in tc_bonus) or "no age bonus"
    all_vision = [f"{t['name']} +{e['value']:g}" for t in techs for e in t["effects"]
                  if e["type"] == "vision_bonus" and e.get("building") == "all"]
    docs["rule_fog_of_war"] = _doc("rule_fog_of_war", "rule", "Fog of war and vision", (
        "The map is hidden by fog of war (vision, line of sight, scouting). Each cell is in one of three states: "
        "unexplored (black), explored but not visible (grey veil, remembered terrain only; enemy units there are "
        "not shown) and visible (clear). You only see enemies inside the vision range of your own units and "
        f"buildings. Fog is recalculated every {cfg['fog']['update_interval_seconds']} s on a grid of "
        f"{cfg['fog']['cell_size']} unit cells.\n"
        "Unit vision: " + ", ".join(f"{u['name']} {u['vision']}" for u in uv) + ". "
        f"The units with the longest sight are {uv[-1]['name']} ({uv[-1]['vision']}) and {uv[-2]['name']} ({uv[-2]['vision']}); "
        f"Workers see {next(u for u in units if u['id'] == 'worker')['vision']}.\n"
        "Building vision: " + ", ".join(f"{b['name']} {b['vision']}" for b in sorted(buildings, key=lambda b: (-b["vision"], b["id"]))) + ". "
        f"The Town Center sees {bv['town_center']} (each age up adds vision: {tc_text}), so it spots attackers far before they arrive. "
        + (f"Technologies that add vision to all buildings: {_join(all_vision)}.\n" if all_vision else "\n") +
        "Scouting with fast mounted units (Cavalry, Horse Archer, Horse Rifleman) reveals enemy positions. "
        "The AI Commander only knows what you currently see: enemies outside your vision are never listed."))

    docs["rule_stances"] = _doc("rule_stances", "rule", "Unit stances (Saldırgan, Bölgeni Koru, Yerini Koru, Pasif)", (
        "Combat units have four stances (tactical modes, Turkish names in brackets). Hotkeys Z, X, C, V set the "
        "stance of the selected units.\n"
        "- Aggressive [Saldırgan, Z]: attacks any enemy it sees (scans its whole vision range) and chases a fleeing "
        "enemy across the map. Default for soldiers.\n"
        "- Defensive [Bölgeni Koru, X]: guards the area around the spot where it stands; attacks enemies that enter "
        "the guard area and returns to its spot if the enemy leaves it or the unit is dragged too far. Default for Workers.\n"
        "- Stand Ground [Yerini Koru, C]: never moves by itself; attacks only enemies within its own attack range "
        "(good for Archers and Riflemen holding a position).\n"
        "- Passive [Pasif, V]: never attacks, not even when attacked; useful for scouts and for keeping units out "
        "of a fight. Wildlife is passive.\n"
        "Stances are set by the player in the game; the AI Commander cannot change them, but it can see them: "
        "the army status lists how many units of each type are in each stance."))

    docs["rule_garrison"] = _doc("rule_garrison", "rule", "Garrison / shelter (Garnizon, Sığınma, Tahliye)", (
        "Units can shelter inside defensive buildings (garrison, Turkish: garnizon, sığınmak, binaya girmek). "
        "Only the Town Center (15 units), the Watch Tower (5 units) and the Castle (20 units) accept a garrison, and only "
        "once they are fully built. Any own unit except wildlife can enter (workers, soldiers); a full building takes no more.\n"
        "Sheltered units are hidden from the map and cannot be hurt, and they add arrow fire to the building, so "
        "garrisoning workers or archers is the standard answer to a raid on your base. Units walk to the building "
        "before they go inside.\n"
        "Ungarrison (tahliye, binadan çıkar) ejects everyone next to the building. With Back to Work (işe dön) the workers "
        "return to what they were doing before (gathering, building or repairing); without it they just stand outside.\n"
        "AI Commander actions: GARRISON (building_type town_center, watch_tower or castle; optional unit_type, default workers; "
        "optional count) and UNGARRISON (building_type; optional back_to_work true). Examples: 'put the villagers into the "
        "Town Center' (köylüleri binaya sok) is GARRISON worker into town_center; 'let them out and back to work' "
        "(tahliye et, işe dön) is UNGARRISON town_center with back_to_work true."))

    age_techs = sorted((t for t in techs for e in t["effects"] if e["type"] == "set_age"),
                       key=lambda t: next(e["value"] for e in t["effects"] if e["type"] == "set_age"))
    max_age = max([1] + [int(e["value"]) for t in age_techs for e in t["effects"] if e["type"] == "set_age"])
    steps, per_age = [], []
    for t in age_techs:
        n = int(next(e["value"] for e in t["effects"] if e["type"] == "set_age"))
        need = _join([names.get(r, r) for r in t["requires"]])
        steps.append(f"- {_age(n)} ({AGE_ERA.get(n, '')}): research '{t['name']}' at the {names[t['researched_at']]} "
                     f"in {_age(t['requires_age'])}; costs {_cost(t['cost'])}, takes {t['time']} s, needs {need}.")
    for n in range(1, max_age + 1):
        un = [u["name"] for u in units if int(u["age"]) == n]
        bn = [b["name"] + (" (Cami)" if b["id"] == "church" else "")
              + (" (a new one; the starting one works from Age I)" if b.get("starter") else "")
              for b in buildings if int(b["age"]) == n]
        tn = [t["name"] for t in techs if int(t["requires_age"]) == n and t not in age_techs]
        per_age.append(f"- {_age(n)}: units {_join(un)}; buildings {_join(bn)}; technologies {_join(tn)}.")
    tc = next((b for b in buildings if b["id"] == "town_center"), None)
    hp_line = ""
    if tc and tc.get("hp_by_age"):
        hp_line = (f"Every age up also strengthens all buildings (HP and armor per age, e.g. Town Center HP "
                   f"{' / '.join(str(x) for x in tc['hp_by_age'])} in {' / '.join(_age(i + 1) for i in range(len(tc['hp_by_age'])))}) "
                   "and units get stronger base stats per age.\n")
    docs["rule_ages"] = _doc("rule_ages", "rule",
                             "Ages and advancing (Çağ atlama: Çağ I, Çağ II, Çağ III, Çağ IV)", (
        "How advancing ages works (Turkish: çağ atlama sistemi, çağ nasıl atlanır). "
        f"The game has {max_age} ages: " + ", ".join(f"{_age(n)} ({AGE_ERA.get(n, '')})" for n in range(1, max_age + 1))
        + ". Everyone starts in Age I. Ages go up one at a time, only by researching the next age technology at the "
        f"Town Center; there is no other way to change age and nothing after {_age(max_age)}.\n"
        "How to advance (age up):\n" + "\n".join(steps) + "\n"
        "What each age unlocks (anything needs its age or a later one):\n" + "\n".join(per_age) + "\n"
        + hp_line +
        "Typical timing: get a Barracks, keep training workers, save the food and gold, then research the next age "
        "while the army holds; advancing too early with no army leaves the base open to a rush."))

    market = next(b for b in buildings if b["id"] == "market")
    mk = _market()
    n = mk["StandardBundleAmount"]
    guild = [(t, e["value"]) for t in techs for e in t["effects"] if e["type"] == "market_fee_discount"]
    docs["rule_market"] = _doc("rule_market", "rule", "Market trade (Pazar, takas, alım satım)", (
        # first sentence = the prices (search.focus always keeps it), then the own-Market requirement
        f"Market prices (Pazar fiyatları): buying {n} food, wood or stone starts at {mk['buyPrice']} gold and selling "
        f"{n} starts at {mk['sellPrice']} gold; every buy raises that resource's buy and sell price by "
        f"{mk['PriceShiftStep']} and every sell lowers both by {mk['PriceShiftStep']} (buy price {mk['MinBuyPrice']}-"
        f"{mk['MaxBuyPrice']}, sell price {mk['MinSellPrice']}-{mk['MaxSellPrice']}), so trading a lot gets expensive. "
        "Trading needs the player's OWN finished Market (Pazar): with no Market of your own (or only one under "
        f"construction) there is no trade at all; build a Market first ({_cost(market['cost'])}). "
        f"Trades are in bundles of {n}: buy = pay gold, get {n} of the resource; sell = give {n}, get gold. "
        + "".join(f"{t['name']} ({_tr(t['id']) or t['name']}) makes every trade {v:g} gold better (buy cheaper, sell "
                  "higher). " for t, v in guild) +
        "Gold itself cannot be bought or sold, and one resource cannot be swapped directly for another (food to "
        "stone is two trades: sell food for gold, then buy stone with gold).\n"
        f"The Market ({_cost(market['cost'])}, {_age(market['age'])}"
        + (f", at most {market['build_limit']} per player" if market.get("build_limit") else "")
        + ") also researches the economy upgrades: "
        + _join(names[t] for t in market["researches"]) + ".\n"
        "The trade is done by the player at the Market; the AI Commander can advise when to trade but has no "
        "trade action."))

    wall = next(b for b in buildings if b["id"] == "wall")
    gate = next(b for b in buildings if b["id"] == "wall_door")
    docs["rule_walls_gates"] = _doc("rule_walls_gates", "rule", "Walls and gates (Sur, Duvar, Kapı)", (
        f"Walls ({_cost(wall['cost'])} per segment, {wall['hp']} HP) block movement for everyone. A Gate "
        f"({_cost(gate['cost'])}, {gate['hp']} HP, needs a Wall) is built into a wall: it opens only for the owner's "
        "units and stays closed and impassable for enemies. Walls and gates do not shoot; Swordsmen deal double "
        "damage to buildings and are the usual answer to a wall. Use them to funnel attackers into Watch Tower or "
        "Town Center fire and to protect workers.\n"
        "Walls, gates and Town Centers are placed by the player; the AI Commander cannot build them (its BUILD "
        "action covers the other buildings)."))

    # victory conditions as MatchController.cs / MatchRules.cs / WonderCountdown.cs judge them (host side)
    wsec = m["wonder_victory_seconds"]  # disconnect_grace_seconds exists in config.json but no script reads it
    surrender = ("A player can surrender at any time from the in-game menu (Esc, Surrender); the opponent then "
                 "wins." if m["surrender_enabled"] else "Surrender is disabled in this match setup.")
    docs["rule_victory"] = _doc("rule_victory", "rule",
                                "Victory and defeat: how to win (Zafer, yenilgi, nasıl kazanılır, Harika, teslim olmak)", (
        "How to win (nasıl kazanılır) - there are four ways a match ends:\n"
        "1. Town Center destroyed: a player whose Town Center (Şehir Merkezi) is destroyed loses, and the other "
        "player wins. If both Town Centers fall at the same time the match is a draw. Protect your Town Center.\n"
        f"2. Wonder victory: build a Wonder (Harika, Age IV). When it is finished a {wsec} second countdown starts; "
        f"if the Wonder is still standing after {wsec} seconds, its owner wins. Destroying the Wonder cancels the "
        "countdown.\n"
        f"3. Surrender: {surrender}\n"
        "4. Opponent leaves: if the other player leaves or disconnects, the player who stays wins by forfeit "
        "immediately (there is no reconnect grace period).\n"
        "Türkçe: Rakibin Şehir Merkezi'ni yıkarsan kazanırsın; kendi Şehir Merkezin yıkılırsa kaybedersin (ikisi "
        f"birden yıkılırsa berabere). Harika (Çağ IV) bitince {wsec} saniyelik geri sayım başlar; Harika {wsec} "
        "saniye ayakta kalırsa maçı kazanırsın, Harika yıkılırsa geri sayım iptal olur. "
        + ("Oyun menüsünden (Esc) teslim olabilirsin; teslim olan kaybeder. " if m["surrender_enabled"] else "")
        + "Rakip oyundan ayrılırsa veya bağlantısı kopsa kalan oyuncu hemen hükmen kazanır (bekleme süresi yok)."))

    # Static (not from GameData): what the AI Commander itself is, so "Laya nedir?", "sen kimsin?",
    # "hangi modeli kullanıyorsun?" and "nasıl karar veriyorsun?" get a correct, short answer.
    docs["rule_ai_commander"] = _doc("rule_ai_commander", "rule",
                                     "AI Commander: Laya and the LLM advisor (AI Komutanı, Laya, yapay zeka modeli)", (
        "The Emberfront AI Commander (AI Komutanı) is the in-game strategy advisor of one player. It has two layers.\n"
        "Laya is the fast decision layer (hızlı karar katmanı): a kNN (k nearest neighbours) memory of taught examples. "
        "It turns the visible game state into 34 numbers, a small encoder makes an embedding, and the 7 closest taught "
        "examples vote on three decisions (production, workers, army) in about 1 ms. The vote share is its confidence; "
        "when the state is new and far from every example, Laya says it is not sure (emin değil) and passes the nearest "
        "examples to the LLM. New examples can be taught during play.\n"
        "The LLM advisor is a large language model (dil modeli): the local Llama 3.1 8B through Ollama, or the cloud "
        "model gpt-oss-20b on Groq when it is configured. It reads the question, calls the game tools over MCP "
        "(resources, army, visible enemies, technology, this knowledge base) and writes the answer and an action plan.\n"
        "How it decides (nasıl karar verir): only from what the player can see now (fog of war) and the game rules in "
        "this knowledge base. Every action is checked against the game rules (building, age, cost, population) before "
        "it is shown, and the player approves or rejects it. It cannot add resources, remove the fog or change rules.\n"
        "Architecture (mimari): Unity sends the fog-filtered snapshot of the match and the question to a local Python "
        "gateway (FastAPI, bearer token). The gateway routes the question (game rules, live match, off-topic, or a "
        "refused rule-breaking request), asks Laya, retrieves the matching rules from this knowledge base (BM25 plus "
        "embeddings), and runs the LLM agent with the MCP game tools. The plan is checked against the game rules in "
        "Python and again by Unity's validator before the player approves it.\n"
        "What it can order: train units, build (not walls, gates or Town Centers), research, gather, garrison and "
        "ungarrison, move or attack with the army, raid, scout, expand. It cannot trade at the Market or change unit "
        "stances; the player does those."))
    return docs


def main(data_dir: Path | None = None, kb_dir: Path = KB_DIR) -> int:
    env_dir = os.environ.get("RTS_GAMEDATA_DIR")  # relative values are relative to ai/ (contract)
    data_dir = Path(data_dir) if data_dir else (HERE.parent / env_dir).resolve() if env_dir else DEFAULT_DATA
    docs = build_docs(data_dir)
    kb_dir.mkdir(parents=True, exist_ok=True)
    for old in kb_dir.glob("*.md"):
        if old.stem not in docs:
            old.unlink()
    for sid, text in sorted(docs.items()):
        with open(kb_dir / f"{sid}.md", "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    return len(docs)


if __name__ == "__main__":
    print(f"wrote {main(Path(sys.argv[1]) if len(sys.argv) > 1 else None)} docs to {KB_DIR}")
