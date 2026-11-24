"""Laya evaluation.

Default (--cv): 5-fold cross-validation over the LLM-taught move-book examples. Each fold of LLM examples is held
out and predicted by kNN over a book built from the rest, in these configurations:
    a  rule-only        the 1000 rule examples (no LLM example at all)
    b  llm-only         the other 4 LLM folds
    c  rule+llm         rule examples + the other 4 LLM folds (rule weight 1)
    d  rule+llm, low    same, rule examples weighted 0.2 (fallback only)
Reported per config: per-head accuracy against the LLM teacher, all-heads accuracy, share of states passing the
confidence gate (confidence >= 0.6 and novelty < 0.25), accuracy on gated vs not-gated states, novelty distribution,
decide() latency, and the professor's scenario (ENEMY_ARMY_DESTROYED: no military production by teacher or Laya).
Also the teacher pilot (laya/pilot_report.json: llama3.1:8b vs qwen2.5:7b) and an out-of-distribution check.

--rule-teacher: the older check (agreement with the rule teacher on fresh generated states).

Run from the repo root:  ai/.venv/Scripts/python evaluation/laya_eval.py [--cv] [--rule-teacher] [--md]
"""
from __future__ import annotations

import argparse
import json
import random
import statistics
import sys
from pathlib import Path

AI = Path(__file__).resolve().parents[1] / "ai"
sys.path.insert(0, str(AI))

import torch  # noqa: E402

from laya import rules, runtime, states  # noqa: E402
from laya.heads import HEAD_NAMES, Ctx  # noqa: E402
from laya.runtime import Laya  # noqa: E402
from laya.teach_offline import TEACH_SEED  # noqa: E402

MILITARY = ("TRAIN_ARCHER", "TRAIN_SOLDIER")
CONFIGS = {"a_rule_only": ("rule", 1.0), "b_llm_only": ("llm", None), "c_rule_llm": ("both", 1.0),
           "d_rule_llm_low_rule": ("both", 0.2)}
LLM_S = {"llama3.1:8b (local, pilot median)": 2.5, "Groq (cloud, verifier)": 4.0}


def ood_state() -> dict:
    s = states.generate(1, seed=4242)[0]
    s["resources"] = {"food": 60000, "wood": 55000, "gold": 70000, "stone": 50000}
    s["own_army"] = [{"unit_id": "worker", "count": 180, "avg_hp_pct": 100, "zones": ["south_west"]},
                     {"unit_id": "knight", "count": 400, "avg_hp_pct": 100, "zones": ["center"]}]
    s["population"] = {"current": 580, "cap": 600}
    s["game_time"] = 20000
    s["tech"]["age"] = 9
    return s


def _pct(xs: list[float], q: float) -> float:
    xs = sorted(xs)
    return round(xs[min(len(xs) - 1, int(q * len(xs)))], 3) if xs else 0.0


def _use_book(laya: Laya, book: list[dict]) -> None:
    laya.book = book
    laya.emb = laya.encoder.embed([e["features"] for e in book])


def cross_validate(folds: int = 5, seed: int = 0) -> dict:
    laya = Laya()
    full = runtime.load_book(laya.book_path)
    rule = [e for e in full if e["source"] == "rule"]
    llm = [e for e in full if e["source"] == "llm"]
    snaps = states.generate(1000, seed=TEACH_SEED)
    state_of = [snaps[int(e["note"].split("#")[1].split()[0])] for e in llm]
    order = list(range(len(llm)))
    random.Random(seed).shuffle(order)
    fold_of = {i: k % folds for k, i in enumerate(order)}
    default_w = dict(runtime.SOURCE_WEIGHT)
    out: dict = {"llm_examples": len(llm), "rule_examples": len(rule), "folds": folds, "configs": {}}

    # professor's scenario, teacher side
    ead = [i for i in range(len(llm)) if Ctx(state_of[i]).sem["phase"] == "ENEMY_ARMY_DESTROYED"]
    out["enemy_army_destroyed_states"] = len(ead)
    out["teacher_military_in_ead"] = sum(llm[i]["heads"]["production"] in MILITARY for i in ead)

    for name, (which, rule_w) in CONFIGS.items():
        runtime.SOURCE_WEIGHT = {**default_w, **({"rule": rule_w} if rule_w is not None else {})}
        ok = {h: 0 for h in HEAD_NAMES}
        all3 = 0
        gated = [0, 0]      # n, all-3 correct
        ungated = [0, 0]
        gated_head = {h: 0 for h in HEAD_NAMES}
        nov, ms = [], []
        laya_mil_ead = 0
        for f in range(folds):
            train = [llm[i] for i in range(len(llm)) if fold_of[i] != f]
            book = rule if which == "rule" else train if which == "llm" else rule + train
            _use_book(laya, book)
            for i in (i for i in range(len(llm)) if fold_of[i] == f):
                d = laya.decide(state_of[i])
                hit = [d["heads"][h] == llm[i]["heads"][h] for h in HEAD_NAMES]
                for h, x in zip(HEAD_NAMES, hit):
                    ok[h] += x
                all3 += all(hit)
                g = gated if d["confident"] else ungated
                g[0] += 1
                g[1] += all(hit)
                if d["confident"]:
                    for h, x in zip(HEAD_NAMES, hit):
                        gated_head[h] += x
                nov.append(d["novelty"])
                ms.append(d["ms"])
                if i in ead and d["heads"]["production"] in MILITARY:
                    laya_mil_ead += 1
        n = len(llm)
        out["configs"][name] = {
            "head_accuracy": {h: round(ok[h] / n, 3) for h in HEAD_NAMES}, "all_heads_accuracy": round(all3 / n, 3),
            "gate_rate": round(gated[0] / n, 3),
            "all_heads_accuracy_gated": round(gated[1] / max(gated[0], 1), 3),
            "all_heads_accuracy_not_gated": round(ungated[1] / max(ungated[0], 1), 3),
            "head_accuracy_gated": {h: round(gated_head[h] / max(gated[0], 1), 3) for h in HEAD_NAMES},
            "novelty": {"median": _pct(nov, 0.5), "p90": _pct(nov, 0.9), "p99": _pct(nov, 0.99),
                        "share_below_0.25": round(sum(x < 0.25 for x in nov) / n, 3)},
            "decide_ms": {"median": _pct(ms, 0.5), "p95": _pct(ms, 0.95), "max": round(max(ms), 2)},
            "laya_military_in_ead": laya_mil_ead}
    runtime.SOURCE_WEIGHT = default_w

    _use_book(laya, full)
    o = laya.decide(ood_state())
    out["ood"] = {"novelty": o["novelty"], "confident": o["confident"]}
    pilot = AI / "laya" / "pilot_report.json"
    out["pilot"] = json.loads(pilot.read_text(encoding="utf-8")) if pilot.exists() else None
    med = statistics.median(c["decide_ms"]["median"] for c in out["configs"].values())
    out["latency_vs_llm"] = {"laya_ms_median": med,
                             **{k: {"s": v, "speedup_x": round(v * 1000 / med)} for k, v in LLM_S.items()}}
    out["encoder"] = laya.encoder.meta
    return out


def rule_teacher_check(n: int = 500, seed: int = 999) -> dict:
    laya = Laya()
    agree = {h: 0 for h in HEAD_NAMES}
    for s in states.generate(n, seed=seed):
        d = laya.decide(s)
        truth, _ = rules.decide(Ctx(s))
        for h in HEAD_NAMES:
            agree[h] += d["heads"][h] == truth[h]
    return {"states": n, "head_agreement_with_rule_teacher": {h: round(agree[h] / n, 3) for h in HEAD_NAMES}}


def markdown(r: dict) -> str:
    rows = ["| Config | production | workers | army | all 3 | gated | acc gated | acc not gated | novelty med / p90 | ms med / p95 |",
            "|---|---|---|---|---|---|---|---|---|---|"]
    for name, c in r["configs"].items():
        h = c["head_accuracy"]
        rows.append(f"| {name} | {h['production']:.2f} | {h['workers']:.2f} | {h['army']:.2f} | "
                    f"{c['all_heads_accuracy']:.2f} | {c['gate_rate']:.2f} | {c['all_heads_accuracy_gated']:.2f} | "
                    f"{c['all_heads_accuracy_not_gated']:.2f} | {c['novelty']['median']:.3f} / {c['novelty']['p90']:.3f} | "
                    f"{c['decide_ms']['median']} / {c['decide_ms']['p95']} |")
    return "\n".join(rows)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--rule-teacher", action="store_true")
    ap.add_argument("--md", action="store_true", help="also print the config table as markdown")
    a = ap.parse_args()
    torch.set_num_threads(1)
    if a.rule_teacher:
        print(json.dumps(rule_teacher_check(), indent=2))
    else:
        res = cross_validate()
        print(json.dumps(res, indent=2))
        if a.md:
            print(markdown(res))
