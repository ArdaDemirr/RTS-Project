#!/usr/bin/env python3
"""Economy / balance analysis for Emberfront (stdlib only, read-only).

Usage: python tools/balance/analyze.py [--sim-minutes 25]

Reads Assets/_Project/Resources/GameData/*.json and prints income, cost in
worker-seconds, unit efficiency, a build-order simulation and map resource totals.
Map node counts come from the RTSMapGenerator settings in the scene
(map_childroom.unity, copied into MAP below); amounts come from resources.json.
"""
import json
import sys
from pathlib import Path

GD = Path(__file__).resolve().parents[2] / "Assets/_Project/Resources/GameData"
RES = ["food", "wood", "gold", "stone"]


def load(n):
    return json.loads((GD / n).read_text(encoding="utf-8"))


units = {u["id"]: u for u in load("units.json")["units"]}
blds = {b["id"]: b for b in load("buildings.json")["buildings"]}
techs = {t["id"]: t for t in load("techs.json")["techs"]}
nodes = {n["id"]: n for n in load("resources.json")["node_types"]}
combat = load("combat.json")
cfg = load("config.json")

CARRY = cfg["economy"]["base_carry_capacity"]
WORKER_SPEED = units["worker"]["speed"]
# Typical one-way walk distances (world units) from the RTSMapGenerator local-spawn
# ranges in the scene (forest 27-35, gold 24-30, stone 26-32, herd 26-33), minus ~4
# for the drop-off footprint. Farms sit next to the TC.
DIST = {"wood": 31 - 4, "food_hunt": 29 - 4, "gold": 27 - 4, "stone": 29 - 4, "farm": 6}
SRC = {"food": ("farm_field", "farm"), "wood": ("tree", "wood"),
       "gold": ("gold_mine", "gold"), "stone": ("stone_mine", "stone")}
# Scene generator settings, per player (local) and shared world.
MAP = {
    "local": {"gold_mine": 1 * 3, "stone_mine": 1 * 3, "tree": 32, "carcass": 6},
    "world": {"gold_mine": 7 * 3, "stone_mine": 5 * 3, "tree": 15 * 65, "carcass": 7 * 5},
}


def income(res, speed=WORKER_SPEED, carry=CARRY, dist=None):
    node, dkey = SRC[res]
    rate = nodes[node]["gather_rate"]
    d = DIST[dkey] if dist is None else dist
    walk = 2 * d / speed
    gather = carry / rate
    return carry / (gather + walk), gather, walk


def wsec_cost(cost):
    """Cost in worker-seconds at typical income."""
    return sum(a / income(r)[0] for r, a in cost.items())


def section(t):
    print("\n" + "=" * 8 + " " + t + " " + "=" * 8)


def fmt(c):
    return " ".join("%s%d" % ("S" if k == "stone" else k[0].upper(), v) for k, v in c.items()) or "-"


def p_income():
    section("1. GATHER INCOME PER WORKER (carry %d, speed %.1f)" % (CARRY, WORKER_SPEED))
    print("%-6s %-12s %6s %7s %7s %8s %8s" % ("res", "node", "rate", "gather", "walkRT", "inc/s", "inc/min"))
    for r in RES:
        i, g, w = income(r)
        print("%-6s %-12s %6.2f %6.1fs %6.1fs %8.3f %8.1f" % (r, SRC[r][0], nodes[SRC[r][0]]["gather_rate"], g, w, i, i * 60))
    i, g, w = income("food", dist=DIST["food_hunt"])
    print("%-6s %-12s %6.2f %6.1fs %6.1fs %8.3f %8.1f" % ("hunt", "food_carcass", nodes["food_carcass"]["gather_rate"], g, w, i, i * 60))
    eff = techs["wheelbarrow"]["effects"]
    cb = [e["value"] for e in eff if e["type"] == "carry_bonus"][0]
    sm = [e["value"] for e in eff if e["type"] == "speed_multiplier"][0]
    print("Wheelbarrow (+%d carry, x%.1f speed):" % (cb, sm))
    for r in RES:
        a = income(r)[0]
        b = income(r, speed=WORKER_SPEED * sm, carry=CARRY + cb)[0]
        print("  %-6s %.3f -> %.3f /s (+%.0f%%)" % (r, a, b, (b / a - 1) * 100))


def p_costs():
    section("2. COST IN WORKER-SECONDS (cost / typical income per worker)")
    print("%-16s %-22s %8s %8s" % ("thing", "cost", "worker-s", "time(s)"))
    for u in units.values():
        print("%-16s %-22s %8.0f %8s" % (u["id"], fmt(u["cost"]), wsec_cost(u["cost"]), u["train_time"]))
    for b in blds.values():
        if b["cost"]:
            print("%-16s %-22s %8.0f %8s" % (b["id"], fmt(b["cost"]), wsec_cost(b["cost"]), b["build_time"]))
    for t in techs.values():
        print("%-16s %-22s %8.0f %8s" % (t["id"], fmt(t["cost"]), wsec_cost(t["cost"]), t["time"]))


def mult(att, armor_class):
    return combat["multipliers"].get(att, {}).get(armor_class, 1.0)


def eff_dmg(u, target_class, target_armor):
    return max(1, round(u["damage"] * mult(u["id"], target_class) - target_armor))


def p_units():
    section("3. UNIT COST-EFFICIENCY (effective HP * DPS per worker-second of cost)")
    rows = []
    for u in units.values():
        if u["id"] == "worker":
            continue
        dps = u["damage"] / u["attack_interval"]
        ehp = u["hp"] * (8 / max(1, 8 - u["armor"]))  # armor vs a typical 8-dmg hit
        ws = wsec_cost(u["cost"])
        rows.append((u["id"], u["age"], u["pop"], u["hp"], dps, ehp * dps, ws, ehp * dps / ws, ehp * dps / ws / u["pop"], u["range"]))
    print("%-14s %3s %3s %4s %5s %8s %6s %7s %9s %5s" % ("unit", "age", "pop", "hp", "dps", "ehp*dps", "w-sec", "pw/ws", "pw/ws/pop", "range"))
    for r in sorted(rows, key=lambda x: (x[1], -x[7])):
        print("%-14s %3d %3d %4d %5.1f %8.0f %6.0f %7.1f %9.1f %5.1f" % r)
    print("\nCounter check (damage per hit incl. multiplier and armor):")
    cls = {"spearman": "infantry", "swordsman": "infantry", "archer": "ranged", "rifleman": "ranged",
           "cavalry": "cavalry", "knight": "cavalry", "horse_archer": "cavalry", "horse_rifleman": "cavalry"}
    for a in ["spearman", "archer", "rifleman", "cavalry", "knight", "swordsman", "horse_archer", "horse_rifleman"]:
        line = ["%s %d" % (d[:5], eff_dmg(units[a], cls[d], units[d]["armor"]))
                for d in ["spearman", "swordsman", "archer", "rifleman", "cavalry", "knight"]]
        print("  %-10s -> %s" % (a, " | ".join(line)))
    missing = [u for u in units if u != "worker" and u not in combat["multipliers"]]
    if missing:
        print("  NOTE: no multiplier rows for %s (all x1.0)." % ", ".join(missing))
    print("\nFull multiplier matrix (combat.json):")
    classes = combat["armor_classes"]
    print("  %-15s %s" % ("attacker", " ".join("%8s" % c for c in classes)))
    for a, row in combat["multipliers"].items():
        print("  %-15s %s" % (a, " ".join("%8.2f" % row.get(c, 1.0) for c in classes)))


def alloc(n):
    gold = 0 if n < 10 else (n - 8) // 4
    stone = 0 if n < 20 else (n - 16) // 8
    food = max(3, n * 38 // 100)
    return {"food": food, "wood": n - gold - stone - food, "gold": gold, "stone": stone}


def p_sim(minutes):
    section("4. BUILD-ORDER SIMULATION (%d min; workers non-stop, house at cap-2, barracks at 8 workers, age II when affordable)" % minutes)
    sr = cfg["match"]["start_resources"]
    stock = {r: float(sr.get(r, 0)) for r in RES}
    start_w = sum(c["count"] for c in cfg["match"]["start_units"] if c["def"] == "worker")
    workers = {"food": start_w // 2, "wood": start_w - start_w // 2, "gold": 0, "stone": 0}
    pop_cap = blds["town_center"]["pop_bonus"]
    max_pop = cfg["match"]["max_population"]
    t, dt = 0.0, 1.0
    train_left = units["worker"]["train_time"]
    build_left, houses, farms = 0.0, 0, 0
    barracks, wheel, age, age_left = False, False, 1, None
    events = []
    marks = {60, 120, 180, 300, 420, 600, 900, 1200, 1500}
    while t < minutes * 60:
        t += dt
        nw = sum(workers.values())
        for r in RES:
            if workers[r]:
                if r == "food" and farms == 0:
                    inc = income("food", dist=DIST["food_hunt"])[0]
                else:
                    inc = income(r, speed=WORKER_SPEED * (1.1 if wheel else 1), carry=CARRY + (5 if wheel else 0))[0]
                stock[r] += inc * workers[r] * dt
        if build_left > 0:
            build_left -= dt
            if build_left <= 0:
                pop_cap += blds["house"]["pop_bonus"]
                houses += 1
                events.append((t, "house #%d done (cap %d)" % (houses, pop_cap)))
        if nw < min(pop_cap, max_pop) and stock["food"] >= 50 and nw < 40:
            train_left -= dt
            if train_left <= 0:
                stock["food"] -= 50
                train_left = units["worker"]["train_time"]
                tgt = alloc(nw + 1)
                for r in RES:
                    if workers[r] < tgt[r]:
                        workers[r] += 1
                        break
                else:
                    workers["wood"] += 1
        if farms == 0 and nw >= 8 and stock["wood"] >= blds["farm"]["cost"]["wood"]:
            stock["wood"] -= blds["farm"]["cost"]["wood"]
            farms = 1
            events.append((t, "first farm (hunt -> farming)"))
        if build_left <= 0 and pop_cap < max_pop and nw >= pop_cap - 2 and stock["wood"] >= blds["house"]["cost"]["wood"]:
            stock["wood"] -= blds["house"]["cost"]["wood"]
            build_left = blds["house"]["build_time"]
        if not barracks and nw >= 8 and stock["wood"] >= blds["barracks"]["cost"]["wood"]:
            stock["wood"] -= blds["barracks"]["cost"]["wood"]
            barracks = True
            events.append((t, "barracks placed (%ds build)" % blds["barracks"]["build_time"]))
        if not wheel and nw >= 12 and all(stock[k] >= v for k, v in techs["wheelbarrow"]["cost"].items()):
            for k, v in techs["wheelbarrow"]["cost"].items():
                stock[k] -= v
            wheel = True
            events.append((t, "wheelbarrow researched"))
        if age == 1 and age_left is None and barracks and all(stock[k] >= v for k, v in techs["age_2"]["cost"].items()):
            for k, v in techs["age_2"]["cost"].items():
                stock[k] -= v
            age_left = techs["age_2"]["time"]
            events.append((t, "AGE II research started (workers %d)" % nw))
        if age_left is not None and age == 1:
            age_left -= dt
            if age_left <= 0:
                age = 2
                events.append((t, "AGE II reached (workers %d)" % nw))
        if int(t) in marks:
            events.append((t, "workers %d %s | stock %s" % (nw, workers, {k: int(v) for k, v in stock.items()})))
    for tt, msg in sorted(events, key=lambda e: e[0]):
        print("  t=%5.0fs (%4.1f min)  %s" % (tt, tt / 60, msg))


def p_map():
    section("5. MAP RESOURCE TOTALS vs CONSUMPTION")
    amt = {"gold": nodes["gold_mine"]["amount"], "stone": nodes["stone_mine"]["amount"],
           "wood": nodes["tree"]["amount"], "food": nodes["food_carcass"]["amount"]}
    key = {"gold": "gold_mine", "stone": "stone_mine", "wood": "tree", "food": "carcass"}
    loc = {r: MAP["local"][key[r]] * amt[r] for r in RES}
    wor = {r: MAP["world"][key[r]] * amt[r] for r in RES}
    print("Per-player local nodes (food = hunt only): %s" % loc)
    print("World nodes shared by both players:        %s" % wor)
    print("(map.json start_resource_nodes are not used by the scene generator; counts above come from the scene.)")
    cons = {r: 0 for r in RES}

    def add(c, n=1):
        for k, v in c.items():
            cons[k] += v * n

    add(units["worker"]["cost"], 35)
    add(blds["house"]["cost"], 8)
    for b in ["barracks", "archery_range", "stable", "blacksmith", "lumber_camp", "mining_camp"]:
        add(blds[b]["cost"])
    for tt in ["age_2", "wheelbarrow", "iron_weapons"]:
        add(techs[tt]["cost"])
    add(blds["watch_tower"]["cost"], 2)
    for uid, n in {"spearman": 8, "archer": 8, "cavalry": 4, "swordsman": 6, "knight": 2}.items():
        add(units[uid]["cost"], n)
    print("\nTypical 20 min consumption (35 workers, 8 houses, 6 buildings, 2 towers, 3 techs, age II, 28 military):")
    for r in RES:
        print("  %-6s consume ~%5d | local supply %5d (%.1fx) | local+world %5d" % (r, cons[r], loc[r], loc[r] / cons[r], loc[r] + wor[r] / 2))
    print("  (food: hunt is exhausted quickly; farms are unlimited at rate %.1f)" % nodes["farm_field"]["gather_rate"])
    print("\nStone sinks: tower %s, castle %s, wall %d, gate %d, wonder %d" % (
        blds["watch_tower"]["cost"].get("stone"), blds["castle"]["cost"].get("stone"),
        blds["wall"]["cost"]["stone"], blds["wall_door"]["cost"]["stone"], blds["wonder"]["cost"]["stone"]))
    s = income("stone")[0]
    print("Stone: tower %.0f s, castle %.0f s of one miner; with 6 miners castle %.0f s" % (
        blds["watch_tower"]["cost"]["stone"] / s, blds["castle"]["cost"]["stone"] / s, blds["castle"]["cost"]["stone"] / s / 6))


def p_misc():
    section("6. MISC CHECKS")
    need = -(-(cfg["match"]["max_population"] - blds["town_center"]["pop_bonus"]) // blds["house"]["pop_bonus"])
    print("Houses to reach pop %d: %d = %d wood = %.0f worker-s of wood" % (
        cfg["match"]["max_population"], need, need * blds["house"]["cost"]["wood"], need * blds["house"]["cost"]["wood"] / income("wood")[0]))
    print("House: %.1f wood per pop slot; worker costs 50 food" % (blds["house"]["cost"]["wood"] / blds["house"]["pop_bonus"]))
    print("Worker pays back its cost in %.0f s (farm food) / %.0f s (wood)" % (50 / income("food")[0], 50 / income("wood")[0]))
    print("Constant worker production needs %.2f food/s = %.1f farmers (a farmer gives %.3f/s)" % (
        50 / units["worker"]["train_time"], 50 / units["worker"]["train_time"] / income("food")[0], income("food")[0]))
    print("Age II: %s, %d s; start stock %s" % (fmt(techs["age_2"]["cost"]), techs["age_2"]["time"], cfg["match"]["start_resources"]))
    print("Castle pop_bonus %d vs max_population %d" % (blds["castle"]["pop_bonus"], cfg["match"]["max_population"]))
    print("Gold miner %.3f/s vs food farmer %.3f/s" % (income("gold")[0], income("food")[0]))


def main():
    minutes = 25
    if "--sim-minutes" in sys.argv:
        minutes = int(sys.argv[sys.argv.index("--sim-minutes") + 1])
    p_income()
    p_costs()
    p_units()
    p_sim(minutes)
    p_map()
    p_misc()


if __name__ == "__main__":
    main()
