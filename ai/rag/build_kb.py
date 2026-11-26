"""Generate the Emberfront knowledge base (markdown docs in ai/rag/kb/) from GameData JSON.

Deterministic: same GameData -> byte-identical files. Run from ai/:  python -m rag.build_kb
Docs hold static game rules only, never live match data.
"""
from __future__ import annotations

import json
import os
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
KB_DIR = HERE / "kb"
DEFAULT_DATA = HERE.parent.parent / "Assets" / "_Project" / "Resources" / "GameData"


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


def _doc(source_id: str, kind: str, title: str, body: str) -> str:
    return f"---\nsource_id: {source_id}\ntype: {kind}\ntitle: {title}\n---\n{body.strip()}\n"


def _describe(b: dict, res: dict) -> str:
    """Building description; the farm's own text says "unlimited" but its food node (farm_field) is finite."""
    if b["id"] == "farm":
        node = next((n for n in res["node_types"] if n["id"] == "farm_field"), None)
        if node and not node["infinite"]:
            return (f"Provides a finite food source for workers: a farm field holds {node['amount']} {node['resource']} "
                    "and is gone when exhausted.")
    return b["description"]


def _defence_text(buildings) -> str:
    """One line on defensive buildings (towers shoot arrows) for the counters rule doc."""
    armed = [b for b in buildings if (b.get("attack") or {}).get("damage", 0) > 0]
    if not armed:
        return ""
    parts = _join(f"{b['name']} ({b['attack']['damage']} damage every {b['attack']['interval']} s, "
                  f"{b['attack']['range']} m range)" for b in armed)
    return ("Tower defence: defensive buildings shoot arrows at the nearest enemy unit in range once completed: "
            + parts + ". A watch tower beats one or two early infantry but loses to 5+ cavalry or to swordsmen "
            "(the siege role, double damage vs buildings); archers (9 m range) are outranged by a watch tower.\n")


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
            f"{u['name']} is an Age {u['age']} {u['armor_class']} unit trained at the {names[u['trained_at']]}. "
            f"{u['description']}\n"
            f"Cost: {_cost(u['cost'])}. Population: {u['pop']}. Train time: {u['train_time']} s.\n"
            f"Stats: {u['hp']} HP, {u['damage']} damage, {u['armor']} armor, speed {u['speed']}, "
            f"range {u['range']}, attack interval {u['attack_interval']} s, vision {u['vision']}.\n"
            f"Strengths (good against): {_join(u['strengths'])}.\n"
            f"Weaknesses (weak against): {_join(u['weaknesses'])}.\n"
            f"Counters: to beat {u['name']}, use {_join(countered_by) if countered_by else 'any combat unit'}."
        )
        if u["age"] > 1:
            body += "\nRequirement: Age II must be researched first."
        docs[f"unit_{u['id']}"] = _doc(f"unit_{u['id']}", "unit", u["name"], body)

    for b in buildings:
        body = (
            f"{b['name']} is an Age {b['age']} building. {_describe(b, res)}\n"
            f"Cost: {_cost(b['cost'])}. HP: {b['hp']}. Build time: {b['build_time']} s.\n"
            f"Population bonus: +{b['pop_bonus']}.\n"
            f"Requires: {_join(names[r] for r in b['requires'])}.\n"
            f"Trains: {_join(names[t] for t in b['trains'])}.\n"
            f"Researches: {_join(names[t] for t in b['researches'])}.\n"
            f"Resource drop-off: {_join(b['dropoff'])}."
        )
        atk = b.get("attack") or {}
        if atk.get("damage", 0) > 0 and atk.get("range", 0) > 0 and atk.get("interval", 0) > 0:
            body += (
                f"\nDefence: when completed it shoots arrows at the nearest enemy unit within {atk['range']} m "
                f"of its walls, {atk['damage']} damage (minus target armor) every {atk['interval']} s "
                f"(about {atk['damage'] / atk['interval']:.1f} damage per second). It ignores animals"
                + ("." if atk.get("vs_building") else " and does not shoot buildings.")
            )
        docs[f"building_{b['id']}"] = _doc(f"building_{b['id']}", "building", b["name"], body)

    for t in techs:
        eff = []
        for e in t["effects"]:
            k = e["type"]
            if k == "set_age":
                eff.append(f"advances to Age {'II' if e['value'] == 2 else e['value']}")
            elif k == "unlock_units":
                eff.append("unlocks " + _join(names[x] for x in e["units"]))
            elif k == "building_hp_bonus":
                eff.append(f"+{e['value']} HP for the {names[e['building']]}")
            elif k == "vision_bonus":
                eff.append(f"+{e['value']} vision for the {names[e['building']]}")
            elif k == "damage_bonus":
                who = e.get("units") or e.get("classes")
                eff.append(f"+{e['value']} damage for {_join(who)}" + (" (melee only)" if e.get("melee_only") else ""))
            elif k == "range_bonus":
                eff.append(f"+{e['value']} range for {_join(e['units'])}")
            elif k == "carry_bonus":
                eff.append(f"workers carry +{e['value']} resources")
            elif k == "speed_multiplier":
                eff.append(f"{_join(e['units'])} move x{e['value']} speed")
        prereq = [names[r] for r in t["requires"]]
        age = "Age II" if t["requires_age"] == 2 else "Age I"
        where = names[t["researched_at"]]
        body = (
            f"{t['name']} is a technology researched at the {where}. {t['description']}\n"
            f"Cost: {_cost(t['cost'])}. Research time: {t['time']} s.\n"
            f"Prerequisite and requirements: {_join(prereq)}. Requires {age} (age {t['requires_age']}).\n"
            f"Unlock condition: have {_join(prereq) if prereq else 'no extra building or tech'} "
            f"and be in {age} or later, then research at the {where}.\n"
            f"Effect: {'; '.join(eff)}."
        )
        docs[f"tech_{t['id']}"] = _doc(f"tech_{t['id']}", "tech", t["name"], body)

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
        + _defence_text(buildings) +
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
        f"Starting resources: {_cost(m['start_resources'])}, with 4 workers and a Town Center.\n"
        f"Resource nodes:\n{nodes}\n"
        f"Population cap: {pop_text}; the maximum "
        f"population is {m['max_population']}. To get more population, build Houses ({_cost(house['cost'])}) before the "
        "cap blocks training. Cavalry use 2 pop, Knights 3.\n"
        f"Production queues hold up to {m['queue_max_items']} items."))

    uv = sorted(units, key=lambda u: (u["vision"], u["id"]))
    bv = {x["id"]: x["vision"] for x in buildings}
    tc_bonus = sum(e["value"] for t in techs for e in t["effects"] if e["type"] == "vision_bonus" and e["building"] == "town_center")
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
        f"The Town Center sees {bv['town_center']} (Age II adds +{tc_bonus}), so it spots attackers far before they arrive.\n"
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

    age2 = next(t for t in techs if t["id"] == "age_2")
    age2_units = [names[x] for e in age2["effects"] if e["type"] == "unlock_units" for x in e["units"]]
    age2_buildings = [b["name"] for b in buildings if b["age"] > 1]
    age2_techs = [t["name"] for t in techs if t["requires_age"] > 1]
    docs["rule_ages"] = _doc("rule_ages", "rule", "Ages and advancing to Age II (Çağ atlama, Çağ II)", (
        "The game has two ages. Everyone starts in Age I. How to advance (age up): research the Age II technology "
        f"at the {names[age2['researched_at']]}: it costs {_cost(age2['cost'])}, takes {age2['time']} s and needs a "
        f"finished {_join(names[r] for r in age2['requires'])}. There is no other way to change age, and there is no "
        "Age III.\n"
        f"Age II unlocks the units {_join(age2_units)}, the buildings {_join(age2_buildings)} and the technologies "
        f"{_join(age2_techs)}. It also adds Town Center HP and vision. Everything else is available in Age I.\n"
        "Typical timing: get a Barracks, keep training workers, save the food and gold, then research Age II while "
        "the army holds; advancing too early with no army leaves the base open to a rush."))

    docs["rule_market"] = _doc("rule_market", "rule", "Market trade (Pazar, takas, alım satım)", (
        "A finished Market lets the player trade food, wood and stone against gold, in bundles of 100. "
        "Buy: pay gold, get 100 of the resource (starts at 120 gold). Sell: give 100 of the resource, get gold "
        "(starts at 80 gold). Every buy raises that resource's prices by 5 and every sell lowers them by 5 "
        "(buy price stays between 50 and 250, sell price between 25 and 200), so trading a lot gets expensive. "
        "Gold itself cannot be bought or sold, and one resource cannot be swapped directly for another (food to "
        "stone is two trades: sell food for gold, then buy stone with gold).\n"
        "The Market (100 wood, Age I) also researches the economy upgrades: "
        + _join(names[t] for t in next(b for b in buildings if b["id"] == "market")["researches"]) + ".\n"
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

    docs["rule_victory"] = _doc("rule_victory", "rule", "Victory and defeat", (
        "A player wins when the enemy Town Center is destroyed. A player can also surrender "
        f"(surrender enabled: {str(m['surrender_enabled']).lower()}). Wonder victory: when a player's Wonder "
        f"finishes, a {m['wonder_victory_seconds']} second countdown starts; if the Wonder survives the countdown, "
        "that player wins. Destroying the Wonder cancels the countdown. A disconnected player has a "
        f"{m['disconnect_grace_seconds']} second grace period to reconnect. Protect your Town Center."))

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
