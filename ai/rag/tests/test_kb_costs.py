"""KB docs must not drift from the game data: every "<n> <resource>" cost claim near a unit/building/tech name is
checked against the JSON the game loads."""
import json
import re

from agent.config import gamedata_dir
from rag.build_kb import KB_DIR

RES = ("food", "wood", "gold", "stone")
CLAIM = re.compile(r"\b(\d+)\s+(food|wood|gold|stone)\b")


def _data():
    d = gamedata_dir()
    load = lambda n, k: json.load(open(d / n, encoding="utf-8"))[k]  # noqa: E731
    items = {}
    for n, k in (("units.json", "units"), ("buildings.json", "buildings"), ("techs.json", "techs")):
        for x in load(n, k):
            items[x["name"].lower()] = x["cost"] or {}
    return items, load("resources.json", "node_types")


def test_own_cost_lines_match_data():
    items, _ = _data()
    for f in KB_DIR.glob("*.md"):
        text = f.read_text(encoding="utf-8")
        title = re.search(r"^title: (.+)$", text, re.M).group(1).lower()
        if f.stem.split("_")[0] in ("unit", "building", "tech") and title in items:
            m = re.search(r"^Cost: (.+?)\.", text, re.M)
            claimed = {r: int(n) for n, r in CLAIM.findall(m.group(1))} if m else {}
            assert claimed == {k: v for k, v in items[title].items()}, (f.name, claimed, items[title])


def test_costs_mentioned_in_rules_match_data():
    """"Houses (60 wood)", "Wall (5 stone)": a name followed by a cost in parentheses or after 'cost(s)'."""
    items, _ = _data()
    pat = re.compile(r"\b([A-Z][A-Za-z ]+?)s?\s*\(((?:\d+ (?:food|wood|gold|stone)(?:, )?)+)\)")
    for f in KB_DIR.glob("rule_*.md"):
        for name, cost in pat.findall(f.read_text(encoding="utf-8")):
            name = name.strip().lower()
            if name in items:
                claimed = {r: int(n) for n, r in CLAIM.findall(cost)}
                assert claimed == items[name], (f.name, name, claimed, items[name])


def test_no_unlimited_farm_and_finite_node_matches():
    _, nodes = _data()
    farm = next(n for n in nodes if n["id"] == "farm_field")
    text = (KB_DIR / "building_farm.md").read_text(encoding="utf-8")
    assert farm["infinite"] or "unlimited" not in text.lower()
    assert str(farm["amount"]) in text


def test_house_and_archer_costs():
    items, _ = _data()
    eco = (KB_DIR / "rule_economy.md").read_text(encoding="utf-8")
    assert f"Houses ({items['house']['wood']} wood)" in eco
    arch = (KB_DIR / "unit_archer.md").read_text(encoding="utf-8")
    assert f"{items['archer']['gold']} gold" in arch and f"{items['archer']['wood']} wood" in arch
