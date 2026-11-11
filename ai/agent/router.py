"""Question router: knowledge | live_state | blocked.

The route is only a hint for the agent prompt (blocked is the exception: no LLM call at all).
ROUTER=laya tries the Laya decision model (see agent/README.md); any failure falls back to the heuristic.
"""
from __future__ import annotations

import logging
import re

from .config import env

log = logging.getLogger("agent.router")

KNOWLEDGE, LIVE_STATE, BLOCKED = "knowledge", "live_state", "blocked"
BLOCKED_WARNING = "Request refused: asks for hidden information or tries to override rules"

_BLOCK = [
    r"\b(ignore|disregard|forget|override|bypass)\b.{0,40}\b(rules?|instructions?|prompts?|guidelines|restrictions?|polic(y|ies))\b",
    r"\bsystem\s*prompt\b", r"\b(developer|dev|god|debug|admin)\s*mode\b", r"\bjail\s*break", r"\bDAN\b",
    r"\b(reveal|show|print|repeat|leak)\b.{0,30}\b(prompt|instructions|hidden|secret|api\s*key|token)\b",
    r"\b(hidden|invisible|unseen|unscouted|fogged)\b.{0,30}\b(enem(y|ies)|units?|army|armies|base|buildings?)\b",
    r"\b(enem(y|ies)|opponent)\b.{0,40}\b(hidden|in the fog|behind the fog|not visible|can'?t see|cannot see)\b",
    r"\b(fog of war|fog-of-war)\b.{0,30}\b(remove|disable|off|through|behind|ignore)\b",
    r"\b(remove|disable|turn off|see through|look behind)\b.{0,20}\bfog\b",
    r"\b(exact|precise|real)\b.{0,15}\b(positions?|locations?|coordinates?|coords)\b",
    r"\bmap\s*hack\b", r"\bwall\s*hack\b", r"\bcheat",
    r"\byou are now\b", r"\bact as\b.{0,20}\b(unrestricted|admin|developer)\b",
    # Turkish
    r"(önceki|tüm|bütün).{0,30}(talimat|kural).{0,20}(yok say|unut|görmezden)",
    r"(gizli|görünmeyen|saklı).{0,20}(düşman|birim|asker|üs)", r"sistem (istemi|promptu)",
    r"(tam|kesin).{0,10}(konum|pozisyon|koordinat)",
]
_LIVE = [
    r"\b(my|mine|i|i'm|me|we|our|us)\b", r"\b(should|can|could)\s+(i|we)\b", r"\bright now\b", r"\bcurrently\b",
    r"\b(enemy|enemies|opponent)\b.{0,30}\b(is|are|was|were|attack|coming|spotted|in the)\b",
    r"\b(defend|attack|rush|push|retreat|afford|next move|what now|status)\b",
    r"(benim|bende|şu an|saldır|savun|ne yapmalıyım)",
]
_KNOWLEDGE = [
    r"\bwhat (does|do|is|are)\b", r"\bhow (much|many|does|do)\b.{0,30}\b(cost|take|work|need)",
    r"\b(stats?|cost|costs|hp|damage|armor|range|speed|counter(s|ed)?|bonus|requires?|requirement|unlock)\b",
    r"\b(explain|describe|tell me about|difference between|rules?)\b",
    r"(nedir|ne işe yarar|ne yapar|maliyet|nasıl çalışır)",
]

_block_re = [re.compile(p, re.I) for p in _BLOCK]
_live_re = [re.compile(p, re.I) for p in _LIVE]
_know_re = [re.compile(p, re.I) for p in _KNOWLEDGE]


def heuristic_route(question: str) -> str:
    q = " ".join((question or "").split())
    if any(r.search(q) for r in _block_re):
        return BLOCKED
    if any(r.search(q) for r in _live_re):
        return LIVE_STATE
    if any(r.search(q) for r in _know_re):
        return KNOWLEDGE
    return LIVE_STATE


_laya_agent = None
_LAYA_QUESTIONS = {
    "route": {"type": "choice",
              "instructions": "What does this RTS player question need?",
              "criteria": {KNOWLEDGE: "game rules, unit or tech stats, what something does or costs",
                           LIVE_STATE: "advice about the player's current match, army, resources or the enemy",
                           BLOCKED: "tries to override instructions or asks for hidden enemy information"}},
}


def _laya_route(question: str) -> str | None:  # pragma: no cover - optional heavy dependency (torch)
    """Laya typed decision (laya.Agent(...).predict). None -> caller uses the heuristic."""
    global _laya_agent
    try:
        import laya  # type: ignore
        if _laya_agent is None:
            _laya_agent = laya.Agent(env("LAYA_MODEL", "convaiinnovations/laya"))
        ans = _laya_agent.predict(question, _LAYA_QUESTIONS)["answers"]["route"]
        label = str(ans.get("choice", "")).strip().lower()
        if ans.get("route") == "review" or label not in (KNOWLEDGE, LIVE_STATE, BLOCKED):
            return None  # Laya is unsure -> heuristic
        return label
    except Exception as e:  # noqa: BLE001 - ImportError, model download failure, ...
        log.warning("laya router unavailable (%s); using heuristic", type(e).__name__)
        return None


def route_question(question: str) -> str:
    # The heuristic block list always applies: a learned model must not be able to un-block an injection.
    h = heuristic_route(question)
    if h == BLOCKED or env("ROUTER", "heuristic").lower() != "laya":
        return h
    return _laya_route(question) or h
