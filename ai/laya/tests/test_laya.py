"""Laya: latency, professor's scenario, instant teaching, novelty, legal mask, converter, offline-teaching checks."""
import copy
import json
import shutil
import statistics
import time
from pathlib import Path

import pytest

from agent.config import SNAPSHOT_SCHEMA_PATH
from agent.loop import validate_plan
from jsonschema import Draft202012Validator

torch = pytest.importorskip("torch")

from laya import rules, states  # noqa: E402
from laya.heads import HEAD_NAMES, HEADS, Ctx, heads_to_plan, legal_mask, to_action  # noqa: E402
from laya.runtime import DEFAULT_BOOK, DEFAULT_MODEL, Laya, TeachError, hint_text, load_book, make_example  # noqa: E402
from laya.teach_offline import build_prompt, validate  # noqa: E402

FIX = Path(__file__).resolve().parents[2] / "fixtures"
SNAP_VALIDATOR = Draft202012Validator(json.loads(SNAPSHOT_SCHEMA_PATH.read_text(encoding="utf-8")))


def fx(name):
    return json.loads((FIX / f"{name}.json").read_text(encoding="utf-8"))


@pytest.fixture(scope="module")
def laya(tmp_path_factory):
    book = tmp_path_factory.mktemp("laya") / "move_book.json"
    shutil.copy(DEFAULT_BOOK, book)
    return Laya(DEFAULT_MODEL, book)


def ood_state():
    s = copy.deepcopy(states.generate(1, seed=4242)[0])
    s["resources"] = {"food": 60000, "wood": 55000, "gold": 70000, "stone": 50000}
    s["own_army"] = [{"unit_id": "worker", "count": 180, "avg_hp_pct": 100, "zones": ["south_west"]},
                     {"unit_id": "knight", "count": 400, "avg_hp_pct": 100, "zones": ["center"]}]
    s["population"] = {"current": 580, "cap": 600}
    s["game_time"] = 20000
    return s


# ---------------------------------------------------------------- data + artifacts

def test_generated_states_are_valid_snapshots_and_cover_all_phases():
    ss = states.generate(200, seed=5)
    assert all(not list(SNAP_VALIDATOR.iter_errors(s)) for s in ss)
    assert {Ctx(s).sem["phase"] for s in ss} == {"EARLY_ECONOMY", "UNDER_ATTACK", "ARMY_ADVANTAGE",
                                                  "ENEMY_ARMY_DESTROYED", "EXPAND"}
    assert states.generate(3, seed=5) == ss[:3]  # deterministic (offline teaching resumes by index)


def test_artifacts_small_and_bootstrap_book_marked_rule():
    assert DEFAULT_MODEL.stat().st_size < 500_000
    book = load_book(DEFAULT_BOOK)
    assert len(book) >= 1000
    rule = [e for e in book if e["source"] == "rule"]
    assert len(rule) >= 1000
    assert set(book[0]) >= {"features", "state_summary", "heads", "reasons", "source", "ts"}
    assert all(e["heads"]["production"] in HEADS["production"] for e in rule)


# ---------------------------------------------------------------- runtime

def test_decide_latency_under_100ms(laya):
    ss = states.generate(60, seed=11)
    laya.decide(ss[0])  # warm
    ms = []
    for s in ss:
        t0 = time.perf_counter()
        laya.decide(s)
        ms.append((time.perf_counter() - t0) * 1000)
    assert statistics.median(ms) < 100 and max(ms) < 100, ms


def test_decide_shape_and_plan_valid(laya):
    d = laya.decide(fx("enemy_army_destroyed"))
    assert set(d) >= {"heads", "reasons", "confidence", "novelty", "confident", "plan", "neighbors", "ms"}
    assert set(d["heads"]) == set(HEAD_NAMES)
    assert validate_plan(d["plan"]) is None
    assert 0 <= d["confidence"] <= 1 and 0 <= d["novelty"] <= 1
    assert d["neighbors"] and {"summary", "heads", "source", "sim"} <= set(d["neighbors"][0])
    assert "Nearest taught examples" in hint_text(d)


def test_professor_scenario_enemy_army_destroyed_never_trains_military(laya):
    d = laya.decide(fx("enemy_army_destroyed"))
    assert d["phase"] == "ENEMY_ARMY_DESTROYED"
    assert d["heads"]["production"] not in ("TRAIN_ARCHER", "TRAIN_SOLDIER")
    assert d["heads"]["army"] == "ATTACK"
    assert d["plan"]["actions"] and not any(a["action_type"] == "TRAIN_UNIT" and a["unit_type"] != "worker"
                                            for a in d["plan"]["actions"])
    gen = [s for s in states.generate(150, seed=21, scenario="ENEMY_ARMY_DESTROYED")
           if Ctx(s).sem["phase"] == "ENEMY_ARMY_DESTROYED"]
    assert len(gen) > 100
    for s in gen:
        assert laya.decide(s)["heads"]["production"] not in ("TRAIN_ARCHER", "TRAIN_SOLDIER")


def test_mask_beats_a_poisoned_memory(tmp_path):
    """Even a memory full of 'train soldiers' examples for this exact state cannot make Laya train military."""
    s = fx("enemy_army_destroyed")
    bad = [make_example(s, {"production": "TRAIN_SOLDIER", "workers": "GATHER_FOOD", "army": "HOLD"}, {}, "human")] * 7
    book = tmp_path / "poisoned.json"
    book.write_text(json.dumps(bad), encoding="utf-8")
    d = Laya(DEFAULT_MODEL, book).decide(s)
    assert d["heads"]["production"] == "NONE" and d["head_confidence"]["production"] == 0.0
    assert d["confident"] is False


def test_teach_changes_next_decision_immediately(laya):
    s = fx("under_attack")
    before = laya.decide(s)
    legal = legal_mask(Ctx(s))
    new = next(o for o in HEADS["production"] if legal["production"][o] and o != before["heads"]["production"])
    n0, disk0 = len(laya.book), len(load_book(laya.book_path))
    r = laya.teach(s, {"production": new, "workers": before["heads"]["workers"], "army": before["heads"]["army"]},
                   note="teacher says so")
    assert r["ok"] and r["book_size"] == n0 + 1 and r["example"]["source"] == "human"
    after = laya.decide(s)
    assert after["heads"]["production"] == new
    assert after["neighbors"][0]["source"] == "human" and after["neighbors"][0]["sim"] > 0.99
    assert len(load_book(laya.book_path)) == disk0 + 1  # persisted (appended to the file on disk)


def test_teach_appends_to_disk_not_stale_memory(tmp_path):
    """A teach must not overwrite examples another process (teach_offline) wrote after this Laya was loaded."""
    book = tmp_path / "book.json"
    shutil.copy(DEFAULT_BOOK, book)
    inst = Laya(DEFAULT_MODEL, book)
    disk = load_book(book)
    extra = make_example(fx("under_attack"), {"production": "NONE", "workers": None, "army": "HOLD"}, {}, "llm")
    book.write_text(json.dumps(disk + [extra]), encoding="utf-8")  # written by "another process"
    s = fx("poor_economy")
    d = inst.decide(s)
    inst.teach(s, d["heads"], persist=True)
    assert len(load_book(book)) == len(disk) + 2


def test_default_book_votes_with_llm_and_human_only():
    from laya.runtime import active_examples
    book = load_book(DEFAULT_BOOK)
    assert sum(e["source"] == "llm" for e in book) >= 1000
    assert {e["source"] for e in active_examples(book)} <= {"llm", "human"}
    rule_only = [e for e in book if e["source"] == "rule"]
    assert active_examples(rule_only) == rule_only  # bootstrap fallback


def test_teach_rejects_illegal_or_unknown(laya):
    s = fx("enemy_army_destroyed")
    with pytest.raises(TeachError, match="izin verilmiyor"):
        laya.teach(s, {"production": "TRAIN_SOLDIER"}, persist=False)
    with pytest.raises(TeachError, match="Bilinmeyen"):
        laya.teach(s, {"production": "BUILD_CASTLE"}, persist=False)
    with pytest.raises(TeachError, match="Bilinmeyen baş"):
        laya.teach(s, {"economy": "TRAIN_VILLAGER"}, persist=False)


def test_novelty_high_out_of_distribution(laya):
    d_in = laya.decide(states.generate(1, seed=77)[0])
    d_out = laya.decide(ood_state())
    assert d_in["novelty"] < 0.25
    assert d_out["novelty"] >= 0.25 and d_out["confident"] is False


def test_legal_mask_respected_everywhere(laya):
    for s in states.generate(150, seed=31):
        ctx = Ctx(s)
        mask = legal_mask(ctx)
        d = laya.decide(s)
        for h in HEAD_NAMES:
            o = d["heads"][h]
            assert o is None or mask[h][o], (h, o, ctx.sem["phase"])
        assert validate_plan(d["plan"]) is None


def test_no_units_means_no_orders(laya):
    s = fx("poor_economy")
    s["own_army"] = []
    s["population"]["current"] = 0
    d = laya.decide(s)
    assert d["heads"]["workers"] is None and d["heads"]["army"] == "HOLD"
    assert all(a["action_type"] not in ("GATHER_RESOURCE", "SCOUT") for a in d["plan"]["actions"])


# ---------------------------------------------------------------- converter

def test_head_to_plan_mapping():
    s = fx("enemy_army_destroyed")  # villagers visible in north_east, enemy TC known
    ctx = Ctx(s)
    assert to_action("army", "ATTACK", ctx) == {"action_type": "RAID_ENEMY_VILLAGERS", "target_zone": "north_east",
                                                "reason": "Laya army: ATTACK"}
    s2 = copy.deepcopy(s)
    s2["visible_enemies"] = [e for e in s2["visible_enemies"] if e["def_id"] != "worker"]
    assert to_action("army", "ATTACK", Ctx(s2))["action_type"] == "ATTACK_TOWN_CENTER"
    s3 = copy.deepcopy(s2)
    s3["visible_enemies"], s3["enemy_town_center"] = [], None
    assert to_action("army", "ATTACK", Ctx(s3))["action_type"] == "SCOUT"
    assert to_action("production", "TRAIN_SOLDIER", ctx)["unit_type"] == "swordsman"
    cav = fx("cavalry_north")
    assert to_action("production", "TRAIN_SOLDIER", Ctx(cav))["unit_type"] == "spearman"
    assert to_action("production", "TRAIN_VILLAGER", ctx)["unit_type"] == "worker"
    assert to_action("production", "BUILD_TOWER", ctx)["building_type"] == "watch_tower"
    assert to_action("workers", "GATHER_WOOD", ctx)["resource_type"] == "wood"
    assert to_action("workers", "BUILD", ctx)["action_type"] == "ASSIST_BUILD"
    flee = to_action("workers", "FLEE_TO_BASE", ctx)
    assert flee["action_type"] == "GARRISON" and flee["building_type"] == "town_center"
    assert to_action("army", "DEFEND_BASE", ctx)["action_type"] == "DEFEND_BASE"
    assert to_action("army", "RETREAT", ctx) == {"action_type": "MOVE_GROUP", "target_zone": "south_west",
                                                 "reason": "Laya army: RETREAT"}
    assert to_action("army", "HOLD", ctx) is None and to_action("production", "NONE", ctx) is None
    plan = heads_to_plan({"production": "TRAIN_VILLAGER", "workers": "GATHER_GOLD", "army": "ATTACK"}, ctx, {}, 0.8)
    assert validate_plan(plan) is None and len(plan["actions"]) == 3


def test_production_respects_the_unit_age():
    """GameData ages: the swordsman and the archer need Age II, so Laya never orders them in Age I."""
    s = fx("enemy_army_destroyed")  # Age II, barracks + archery range, no enemy cavalry
    assert to_action("production", "TRAIN_SOLDIER", Ctx(s))["unit_type"] == "swordsman"
    s["tech"] = {"age": 1, "researched": [], "researching": []}
    ctx = Ctx(s)
    assert to_action("production", "TRAIN_SOLDIER", ctx)["unit_type"] == "spearman"  # Age I soldier
    assert legal_mask(ctx)["production"]["TRAIN_ARCHER"] is False  # archery range alone is not enough in Age I


def test_rule_teacher_is_always_legal():
    for s in states.generate(200, seed=41):
        ctx = Ctx(s)
        heads, _ = rules.decide(ctx)
        mask = legal_mask(ctx)
        assert all(heads[h] is None or mask[h][heads[h]] for h in HEAD_NAMES)


# ---------------------------------------------------------------- offline teaching validation (no LLM call)

def test_teacher_answer_validation():
    ctx = Ctx(fx("enemy_army_destroyed"))
    ok = {"production": "train_villager", "workers": "GATHER_GOLD", "army": "ATTACK", "reasons": {"army": "16:0"}}
    heads, reasons = validate(ok, ctx)
    assert heads == {"production": "TRAIN_VILLAGER", "workers": "GATHER_GOLD", "army": "ATTACK"}
    with pytest.raises(ValueError, match="askerî üretim|mümkün değil|düşman ordusu"):
        validate({**ok, "production": "TRAIN_ARCHER"}, ctx)
    with pytest.raises(ValueError, match="unknown option"):
        validate({**ok, "army": "CHARGE"}, ctx)
    with pytest.raises(ValueError, match="missing"):
        validate({"production": "NONE"}, ctx)
    with pytest.raises(ValueError, match="FLEE_TO_BASE"):
        validate({**ok, "workers": "FLEE_TO_BASE"}, ctx)
    p = build_prompt(ctx)
    assert "TRAIN_ARCHER" not in p.split("Legal options per head")[1].split("\n")[1]
    assert "phase=ENEMY_ARMY_DESTROYED" in p


def test_reasons_are_turkish_and_farm_fallback(laya):
    s = copy.deepcopy(states.generate(1, seed=7)[0])
    d = laya.decide(s)
    assert all(r and not any(w in r for w in ("the ", "build ", "gather ")) for r in d["reasons"].values())
    snap = copy.deepcopy(s)
    snap["game_time"], snap["resources"]["food"], snap["resources"]["wood"] = 400, 10, 200  # farm costs 60 wood
    snap["buildings"] = [b for b in snap.get("buildings", []) if b["def_id"] != "farm"]
    snap["buildings"].append({"def_id": "town_center", "count": 1, "under_construction": 0})
    snap["own_army"] = [{"unit_id": "worker", "count": 5, "avg_hp_pct": 100, "zones": ["south_west"]}]
    a = to_action("workers", "GATHER_FOOD", Ctx(snap))
    assert a["action_type"] == "BUILD" and a["building_type"] == "farm"
    snap["buildings"].append({"def_id": "farm", "count": 1, "under_construction": 0})
    assert to_action("workers", "GATHER_FOOD", Ctx(snap))["action_type"] == "GATHER_RESOURCE"


# ---------------------------------------------------------------- K2: affordability
def _rich_snap(**res):
    s = copy.deepcopy(fx("under_attack"))
    s["resources"] = {"food": 0, "wood": 0, "gold": 0, "stone": 0, **res}
    s["population"] = {"current": 10, "cap": 100}
    s["recent_events"] = []
    s["visible_enemies"] = []
    return s


def test_train_count_bounded_by_resources():
    from laya.heads import affordable
    s = _rich_snap(food=200)  # worker costs 50 food -> 4, not 5
    ctx = Ctx(s)
    a = to_action("production", "TRAIN_VILLAGER", ctx)
    assert a["unit_type"] == "worker" and a["count"] == 4 == affordable("worker", s["resources"])
    s["resources"]["food"] = 5000
    assert to_action("production", "TRAIN_VILLAGER", Ctx(s))["count"] == 5  # the cap still applies
    s["population"] = {"current": 98, "cap": 100}
    assert to_action("production", "TRAIN_VILLAGER", Ctx(s))["count"] == 2  # pop room still applies


def test_unaffordable_options_are_masked():
    s = _rich_snap(food=40, wood=10, gold=0, stone=0)
    m = legal_mask(Ctx(s))["production"]
    assert not m["TRAIN_VILLAGER"] and not m["TRAIN_ARCHER"] and not m["TRAIN_SOLDIER"]
    assert not m["BUILD_HOUSE"] and not m["BUILD_TOWER"] and m["NONE"]
    s["resources"] = {"food": 50, "wood": 60, "gold": 0, "stone": 0}
    m = legal_mask(Ctx(s))["production"]
    assert m["TRAIN_VILLAGER"] and m["BUILD_HOUSE"] and not m["BUILD_TOWER"]  # tower needs 125 stone


def test_laya_never_proposes_unaffordable_count(laya):
    from laya.heads import affordable
    bad = 0
    for s in states.generate(300, seed=77):
        for a in laya.decide(s)["plan"]["actions"]:
            if a["action_type"] == "TRAIN_UNIT":
                bad += a["count"] > affordable(a["unit_type"], s["resources"])
            elif a["action_type"] == "BUILD":
                bad += affordable(a["building_type"], s["resources"]) < 1
    assert bad == 0


def test_weak_states_taught(laya):
    cav = laya.decide(fx("cavalry_north"))
    assert cav["heads"]["army"] == "DEFEND_BASE" and cav["heads"]["production"] != "TRAIN_VILLAGER"
    poor = laya.decide(fx("poor_economy"))
    assert poor["heads"]["army"] == "HOLD" and poor["heads"]["production"] == "NONE"


# ---------------------------------------------------------------- P4b: threat response (counter unit, defense)
def _threat_snap(**over):
    s = {"match_id": "t", "slot": 0, "game_time": 600.0,
         "resources": {"food": 500, "wood": 300, "gold": 200, "stone": 100},
         "population": {"current": 20, "cap": 40},
         "own_army": [{"unit_id": "worker", "count": 16, "avg_hp_pct": 100, "zones": ["south_west"]},
                      {"unit_id": "spearman", "count": 2, "avg_hp_pct": 100, "zones": ["south_west"]}],
         "visible_enemies": [{"kind": "unit", "def_id": "archer", "count": 4, "zone": "south"}],
         "tech": {"age": 2, "researched": ["age_2"], "researching": []},
         "buildings": [{"def_id": d, "count": 1, "hp_pct": 100, "under_construction": 0}
                       for d in ("town_center", "barracks", "stable", "house")],
         "recent_events": [{"type": "enemy_spotted", "zone": "south", "def_id": "archer", "seconds_ago": 3}]}
    s.update(over)
    assert not list(SNAP_VALIDATOR.iter_errors(s))
    return s


def test_threat_near_base_trains_the_counter_unit(laya):
    from laya.heads import affordable
    s = _threat_snap()
    d = laya.decide(s)
    assert d["phase"] == "UNDER_ATTACK" and d["confident"] and d["threat_rule"] == ["production", "workers", "army"]
    assert d["heads"] == {"production": "TRAIN_SOLDIER", "workers": "GATHER_FOOD", "army": "DEFEND_BASE"}
    train = d["plan"]["actions"][0]
    assert train["unit_type"] == "cavalry" and 1 <= train["count"] <= affordable("cavalry", s["resources"])
    assert "4 okçuya karşı" in d["reasons"]["production"] and "süvari" in d["reasons"]["production"]
    assert validate_plan(d["plan"]) is None and d["ms"] < 100


def test_threat_broke_gathers_the_missing_resource(laya):
    s = _threat_snap(resources={"food": 40, "wood": 30, "gold": 10, "stone": 0})
    d = laya.decide(s)
    assert d["heads"] == {"production": "NONE", "workers": "GATHER_GOLD", "army": "DEFEND_BASE"} and d["confident"]
    assert "altın" in d["reasons"]["production"] and "süvari" in d["reasons"]["production"]
    assert not any(a["action_type"] == "TRAIN_UNIT" for a in d["plan"]["actions"])


def test_threat_attacking_the_town_center_shelters_workers(laya):
    s = _threat_snap()
    s["visible_enemies"][0]["zone"] = "south_west"
    s["recent_events"].insert(0, {"type": "under_attack", "zone": "south_west", "seconds_ago": 1})
    d = laya.decide(s)
    assert d["heads"] == {"production": "TRAIN_SOLDIER", "workers": "FLEE_TO_BASE", "army": "DEFEND_BASE"}
    assert "Şehir Merkezi" in d["reasons"]["workers"]


def test_threat_without_a_true_counter_still_trains_defenders():
    s = _threat_snap(tech={"age": 1, "researched": [], "researching": []})
    s["buildings"] = [b for b in s["buildings"] if b["def_id"] != "stable"]
    a = to_action("production", "TRAIN_SOLDIER", Ctx(s))
    assert a["unit_type"] == "spearman"  # Age I: the only soldier
    from laya.heads import threat_choice
    assert threat_choice(Ctx(s))["production"] == "TRAIN_SOLDIER"


def test_threat_rule_yields_to_the_players_teaching(laya):
    s = _threat_snap()
    assert laya.decide(s)["heads"]["production"] == "TRAIN_SOLDIER"
    laya.teach(s, {"production": "TRAIN_VILLAGER"}, persist=False)
    d = laya.decide(s)
    assert d["heads"]["production"] == "TRAIN_VILLAGER" and "production" not in d["threat_rule"]


def test_train_count_respects_unit_pop():
    s = _threat_snap(population={"current": 5, "cap": 10})  # cavalry takes 2 pop: 5 free -> 2 cavalry
    a = to_action("production", "TRAIN_SOLDIER", Ctx(s))
    assert a["unit_type"] == "cavalry" and a["count"] == 2
    s = _threat_snap(population={"current": 9, "cap": 10})  # 1 free: no cavalry fits, the spearman does
    assert to_action("production", "TRAIN_SOLDIER", Ctx(s))["unit_type"] == "spearman"


def test_pop_cap_reason_says_population_full_not_food_short():
    from laya.heads import threat_choice, unit_cost
    from laya.reasons_tr import reason_tr
    s = _threat_snap(population={"current": 40, "cap": 40})  # food 500 is plenty for the counter unit
    c = Ctx(s)
    ch = threat_choice(c)
    assert ch["production"] in ("NONE", "BUILD_TOWER")
    r = reason_tr("production", ch["production"], c)
    assert "nüfus sınırı dolu" in r and "ev inşa et" in r and "yemek yetmiyor" not in r
    assert f"{unit_cost('house')['wood']} odun" in r
    assert "yemek yetmiyor" not in reason_tr("workers", ch["workers"], c)
