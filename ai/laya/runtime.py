"""Laya runtime: embed the state, find the nearest move-book examples, vote per head (legal mask first).

decide(snapshot) -> {heads, reasons, confidence, head_confidence, novelty, confident, plan, neighbors, ms}
teach(snapshot, heads, note) appends an example (source "human") and it takes effect on the very next decide():
no weights change, the example simply becomes a neighbor.

Vote per head: neighbor weight = source weight * exp((cos_sim - 1) / TAU); neighbors whose label is masked right now
are skipped; choice = largest weight; head confidence = winning share of the legal weight. confidence = the lowest
head confidence; novelty = 1 - best cosine similarity (raised to the range excess when a feature lies outside the
training range, see LayaEncoder.range_excess). confident = confidence >= LAYA_CONF and novelty < LAYA_NOVELTY.

Threat rule: under a visible threat (heads.threat_choice) a head takes the rule's counter / defense option with head
confidence 1.0, unless a full-weight human example of this very state (sim >= TAUGHT_SIM) labels that head: the
player's own teaching still wins on the next decide(). A decision made entirely by the rule is confident whatever its
novelty (the rule does not depend on the memory).
"""
from __future__ import annotations

import json
import math
import os
import threading
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import torch

from agent.config import env
from agent.semantic import features

from .encoder import LayaEncoder
from .reasons_tr import reason_tr
from .heads import HEAD_NAMES, HEADS, NOOP, Ctx, heads_to_plan, legal_mask, option_block, state_summary, threat_choice

HERE = Path(__file__).resolve().parent
DEFAULT_MODEL = HERE / "laya.pt"
DEFAULT_BOOK = HERE / "move_book.json"
SOURCE_WEIGHT = {"human": 5.0, "llm": 2.0, "rule": 1.0}
TAU = 0.05
NEIGHBORS_SHOWN = 5
TAUGHT_SIM = 0.98  # a human example this similar is "this very state" (it overrides the threat rule for its heads)


def conf_threshold() -> float:
    return float(env("LAYA_CONF", "0.6"))


def novelty_threshold() -> float:
    return float(env("LAYA_NOVELTY", "0.25"))


def load_book(path: Path) -> list[dict[str, Any]]:
    if not path.exists():
        return []
    return json.loads(path.read_text(encoding="utf-8"))


def save_book(path: Path, book: list[dict[str, Any]]) -> None:
    """One example per line (readable diffs); atomic replace."""
    tmp = path.with_suffix(f".{uuid.uuid4().hex[:6]}.tmp")
    tmp.write_text("[\n" + ",\n".join(json.dumps(e, ensure_ascii=False) for e in book) + "\n]\n", encoding="utf-8")
    os.replace(tmp, path)


def make_example(snap: dict[str, Any], heads: dict[str, str | None], reasons: dict[str, str] | None,
                 source: str, note: str = "", ctx: Ctx | None = None) -> dict[str, Any]:
    ctx = ctx or Ctx(snap)
    e: dict[str, Any] = {"features": features(snap), "state_summary": state_summary(ctx),
                         "heads": {h: heads.get(h) for h in HEAD_NAMES},
                         "reasons": {h: (reasons or {}).get(h, "")[:200] for h in HEAD_NAMES},
                         "source": source, "ts": datetime.now(timezone.utc).isoformat(timespec="seconds")}
    if note:
        e["note"] = note[:300]
    return e


def active_examples(book: list[dict[str, Any]]) -> list[dict[str, Any]]:
    """Examples that vote. Default LAYA_SOURCES=llm,human: the rule examples are only the bootstrap and are used
    when no LLM/human example exists yet (5-fold CV, evaluation/results/laya.md: all-heads accuracy vs the LLM
    teacher 0.53 llm-only, 0.48 with rule examples at weight 0.2, 0.38 at weight 1)."""
    keep = {s.strip() for s in env("LAYA_SOURCES", "llm,human").split(",") if s.strip()}
    active = [e for e in book if e.get("source", "rule") in keep]
    return active or book


class TeachError(ValueError):
    pass


class Laya:
    def __init__(self, model_path: Path | None = None, book_path: Path | None = None, k: int | None = None):
        self.model_path = Path(model_path or env("LAYA_MODEL") or DEFAULT_MODEL)
        self.book_path = Path(book_path or env("LAYA_BOOK") or DEFAULT_BOOK)
        self.k = k or int(env("LAYA_K", "7"))
        self.encoder = LayaEncoder(self.model_path)
        self.book = active_examples(load_book(self.book_path))
        self.emb = self.encoder.embed([e["features"] for e in self.book]) if self.book else torch.zeros(0, 1)
        self.lock = threading.Lock()

    # ------------------------------------------------------------ decide
    def decide(self, snap: dict[str, Any]) -> dict[str, Any]:
        t0 = time.perf_counter()
        ctx = Ctx(snap)
        mask = legal_mask(ctx)
        f = features(snap)
        q = self.encoder.embed([f])[0]
        with self.lock:
            book, emb = self.book, self.emb
        if not book:
            sims = torch.zeros(0)
        else:
            sims = emb @ q
        k = min(self.k, len(book))
        top = torch.topk(sims, k) if k else None
        idx = top.indices.tolist() if top is not None else []
        sim = [float(s) for s in top.values] if top is not None else []
        novelty = round(min(1.0, max(1.0 - (sim[0] if sim else 0.0), self.encoder.range_excess(f))), 3)

        heads: dict[str, str | None] = {}
        reasons: dict[str, str] = {}
        head_conf: dict[str, float] = {}
        threat = threat_choice(ctx)
        ruled: list[str] = []
        for h in HEAD_NAMES:
            legal = mask[h]
            if threat.get(h) and legal.get(threat[h]) and not any(
                    book[j].get("source") == "human" and book[j].get("weight", 1.0) >= 1.0 and s >= TAUGHT_SIM
                    and legal.get(book[j]["heads"].get(h) or "") for j, s in zip(idx, sim)):
                heads[h], head_conf[h], reasons[h] = threat[h], 1.0, ""
                ruled.append(h)
                continue
            votes: dict[str, float] = {}
            best_reason: dict[str, tuple[float, str]] = {}
            for j, s in zip(idx, sim):
                ex = book[j]
                opt = ex["heads"].get(h)
                if not opt or not legal.get(opt):
                    continue
                w = SOURCE_WEIGHT.get(ex.get("source", "rule"), 1.0) * ex.get("weight", 1.0) * math.exp((s - 1.0) / TAU)
                votes[opt] = votes.get(opt, 0.0) + w
                r = ex.get("reasons", {}).get(h) or ex.get("note", "")
                if r and w > best_reason.get(opt, (-1, ""))[0]:
                    best_reason[opt] = (w, r)
            if votes:
                choice = max(votes, key=votes.get)
                heads[h] = choice
                head_conf[h] = round(votes[choice] / sum(votes.values()), 3)
                reasons[h] = best_reason.get(choice, (0, ""))[1]
            else:
                fallback = NOOP.get(h) or next((o for o in HEADS[h] if legal[o]), None)
                heads[h] = fallback
                head_conf[h] = 0.0  # no legal precedent: escalate (heads without any legal option are not scored)
                reasons[h] = ""
        for h in HEAD_NAMES:  # user-facing text is Turkish, built from the current state (book reasons stay as stored)
            reasons[h] = reason_tr(h, heads[h], ctx)
        scored = [c for h, c in head_conf.items() if any(mask[h].values())]
        confidence = round(min(scored) if scored else 0.0, 3)
        all_ruled = bool(ruled) and all(h in ruled for h in HEAD_NAMES if any(mask[h].values()))
        confident = confidence >= conf_threshold() and (novelty < novelty_threshold() or all_ruled)
        plan = heads_to_plan(heads, ctx, {h: f"Laya: {reasons[h]}" for h in reasons}, confidence)
        neighbors = [{"summary": book[j]["state_summary"], "heads": book[j]["heads"], "source": book[j].get("source"),
                      "sim": round(s, 3), **({"note": book[j]["note"]} if book[j].get("note") else {})}
                     for j, s in list(zip(idx, sim))[:NEIGHBORS_SHOWN]]
        return {"heads": heads, "reasons": reasons, "confidence": confidence, "head_confidence": head_conf,
                "novelty": novelty, "confident": confident, "phase": ctx.sem["phase"], "plan": plan,
                "neighbors": neighbors, "legal": {h: [o for o, ok in m.items() if ok] for h, m in mask.items()},
                "book_size": len(book), "threat": ctx.sem.get("threat"), "threat_rule": ruled,
                "ms": round((time.perf_counter() - t0) * 1000, 2)}

    # ------------------------------------------------------------ teach
    def teach(self, snap: dict[str, Any], heads: dict[str, Any], note: str = "", source: str = "human",
              reasons: dict[str, str] | None = None, persist: bool = True, weight: float = 1.0) -> dict[str, Any]:
        """Validate (known option, legal now) and append; takes effect on the next decide()."""
        ctx = Ctx(snap)
        clean: dict[str, str | None] = {}
        for h, opt in (heads or {}).items():
            if h not in HEADS:
                raise TeachError(f"Bilinmeyen baş (head) '{h}' (kullanılabilir: {', '.join(HEAD_NAMES)})")
            if opt in (None, ""):
                clean[h] = None
                continue
            opt = str(opt).strip().upper()
            if opt not in HEADS[h]:
                raise TeachError(f"Bilinmeyen {h} seçeneği '{opt}' (kullanılabilir: {', '.join(HEADS[h])})")
            why = option_block(h, opt, ctx)
            if why:
                raise TeachError(f"{h}={opt} şu an izin verilmiyor: {why}")
            clean[h] = opt
        if not any(clean.values()):
            raise TeachError("Hiçbir seçenek verilmedi")
        ex = make_example(snap, clean, reasons or {h: note for h in clean if clean[h]}, source, note, ctx)
        if weight != 1.0:
            ex["weight"] = weight
        e = self.encoder.embed([ex["features"]])
        with self.lock:
            self.book = self.book + [ex]
            self.emb = torch.cat([self.emb, e]) if len(self.emb) and self.emb.shape[1] == e.shape[1] else e
            if persist:  # append to what is on disk NOW: another process (teach_offline) may have written since load
                save_book(self.book_path, load_book(self.book_path) + [ex])
            size = len(self.book)
        return {"ok": True, "book_size": size, "example": {k: v for k, v in ex.items() if k != "features"}}


def hint_text(d: dict[str, Any]) -> str:
    """Neighbor text injected into the LLM's first message when Laya is not confident (RAG: retrieval by Laya)."""
    lines = [f"Laya memory is not confident here (confidence {d['confidence']}, novelty {d['novelty']}). "
             f"Nearest taught examples (state -> production / workers / army), use them only as precedents:"]
    for n in d["neighbors"]:
        h = n["heads"]
        note = f"; note: {n['note']}" if n.get("note") else ""
        lines.append(f"- [{n['source']}, sim {n['sim']}] {n['summary']} -> {h.get('production') or '-'} / "
                     f"{h.get('workers') or '-'} / {h.get('army') or '-'}{note}")
    return "\n".join(lines)


_instance: Laya | None = None
_instance_lock = threading.Lock()


def get_laya() -> Laya:
    """Process-wide Laya (loaded once; raises if laya.pt is missing or stale)."""
    global _instance
    with _instance_lock:
        if _instance is None:
            _instance = Laya()
        return _instance
