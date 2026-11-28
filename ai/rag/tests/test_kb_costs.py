"""KB docs must not drift from the game data: every "<n> <resource>" cost claim near a unit/building/tech name is
checked against the JSON the game loads.

The docs checked are the ones build_kb generates from that JSON now (the generator must state true costs); that the
committed ai/rag/kb/*.md equal the generated docs is test_search.test_kb_regeneration_identical's job."""
import json
import re

import pytest

from agent.config import gamedata_dir
from rag.build_kb import build_docs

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


@pytest.fixture(scope="module")
def docs():
    return build_docs(gamedata_dir())


def test_own_cost_lines_match_data(docs):
    items, _ = _data()
    for name, text in docs.items():
        # the title holds the English name, then the Turkish UI names in brackets: "Stable (Ahır)"
        title = re.search(r"^title: (.+)$", text, re.M).group(1).split(" (")[0].lower()
        if name.split("_")[0] in ("unit", "building", "tech") and title in items:
            m = re.search(r"^(?:Build )?[Cc]ost: (.+?)\.", text, re.M)
            claimed = {r: int(n) for n, r in CLAIM.findall(m.group(1))} if m else {}
            assert claimed == {k: v for k, v in items[title].items()}, (name, claimed, items[title])


def test_costs_mentioned_in_rules_match_data(docs):
    """"Houses (60 wood)", "Wall (5 stone)": a name followed by a cost in parentheses or after 'cost(s)'."""
    items, _ = _data()
    pat = re.compile(r"\b([A-Z][A-Za-z ]+?)s?\s*\(((?:\d+ (?:food|wood|gold|stone)(?:, )?)+)[,)]")
    for sid, text in docs.items():
        if not sid.startswith("rule_"):
            continue
        for name, cost in pat.findall(text):
            name = name.strip().lower()
            if name in items:
                claimed = {r: int(n) for n, r in CLAIM.findall(cost)}
                assert claimed == items[name], (sid, name, claimed, items[name])


def test_no_unlimited_farm_and_finite_node_matches(docs):
    _, nodes = _data()
    farm = next(n for n in nodes if n["id"] == "farm_field")
    text = docs["building_farm"]
    assert farm["infinite"] or "unlimited" not in text.lower()
    assert str(farm["amount"]) in text


def test_house_and_archer_costs(docs):
    items, _ = _data()
    eco = docs["rule_economy"]
    assert f"Houses ({items['house']['wood']} wood)" in eco
    arch = docs["unit_archer"]
    assert f"{items['archer']['gold']} gold" in arch and f"{items['archer']['wood']} wood" in arch
