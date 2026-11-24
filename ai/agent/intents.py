"""Deterministic intent router: which tools a question needs (one table, no LLM).

Each intent is a small vocabulary plus the tools it needs. The question is folded to ASCII lower case and split
into words once; an intent matches when one of its terms (word, or word prefix ending in "*") or phrases occurs.
Game ids from config.py (e.g. "iron weapons", "age 2") also count as terms, so the vocabulary follows GameData.

The result drives three things in loop.py:
  hinted   - named in the first user message ("Tools this question likely needs: ...")
  required - asked for once more if the model answers without them (the coverage nudge)
  prefetch - required tools that take no arguments; run before the first LLM turn when AGENT_PREFETCH=1
Only `required` intents cost an extra LLM turn, so they are kept to the cases the evaluation showed the small
local model skipping (enemies, counters, own army, affordability). `soft` intents only add to the hint.
"""
from __future__ import annotations

import re
import unicodedata
from dataclasses import dataclass
from typing import Any, Iterable

from .config import TECH_IDS
from .router import KNOWLEDGE

SEARCH_TOOL = "search_game_knowledge"


@dataclass(frozen=True)
class Intent:
    name: str
    tools: tuple[tuple[str, str], ...]  # (tool, why it is needed) - the why is shown to the model in the hint
    terms: tuple[str, ...] = ()    # single words; "x*" = any word starting with x
    phrases: tuple[str, ...] = ()  # word sequences
    required: bool = True          # False: hint only, never nudged or prefetched
    knowledge_ok: bool = False     # may be suggested on the knowledge route (game rules, no live state)


def _either(subjects: Iterable[str], verbs: Iterable[str]) -> tuple[str, ...]:
    return tuple(f"{s} {v}" for s in subjects for v in verbs)


# Order matters only for the order tools are named in the hint.
INTENTS: tuple[Intent, ...] = (
    Intent("enemy", (("get_visible_enemies", "the question is about enemies, so check which enemies are visible"),),
           terms=("enem*", "attack*", "threat*", "defend*", "dusman*", "saldir*", "rakip*"),
           phrases=("i can see",)),
    Intent("counter", ((SEARCH_TOOL, "the question is about counters or unit strengths, so look up the game rules"),),
           terms=("counter*", "effective*", "strong*", "weak*", "karsi", "etkili*"),
           phrases=("help against", "good against"), knowledge_ok=True),
    Intent("own_army", (("get_army_status", "the question is about your own army, so check it"),),
           terms=("defend*", "ordum*", "birimlerim*", "pasif*", "passive", "stance", "stances", "durus*"),
           phrases=("my army", "my forces", "my units", "move my", "attack now",
                    *_either(("should i", "can i", "could i"),
                             ("attack", "defend", "fight", "push", "hold", "retreat")))),
    Intent("afford", (("get_player_resources", "the question is about affordability, so check your resources"),
                      ("estimate_plan_cost", "the question is about affordability, so estimate the plan cost")),
           terms=("afford*", "cost", "costs"),
           phrases=_either(("can i",), ("train", "build", "buy", "research"))),
    # hint-only: the question names technology or the economy; never nudged, never prefetched
    Intent("tech", (("get_technology_status", "the question is about research, so check your technology"),),
           terms=("research*", "technolog*", "tech", "techs", "upgrade*", "advance*", "age", "arastir*",
                  "teknoloji*", "cag*"), required=False),
    Intent("economy", (("get_player_resources", "the question is about your economy, so check your resources"),
                       ("get_base_status", "the question is about your economy, so check your buildings")),
           terms=("population", "pop", "house*", "economy", "expand*", "production", "resource*", "nufus*",
                  "ekonomi*", "kaynak*"), required=False),
    Intent("strategy", (("get_strategic_situation", "the question is about what to do next, so check the game phase "
                                                    "and the legal actions"),),
           terms=("strateg*", "next", "priorit*", "phase", "advantage", "raid*", "siradaki", "oncelik*"),
           phrases=("what should i do", "what now", "what do i do", "ne yapmaliyim"), required=False),
    Intent("named_tech", ((SEARCH_TOOL, "the question names a technology, so look up what it does"),),
           required=False),  # matched by GameData tech names (see match_intents)
    Intent("rules", ((SEARCH_TOOL, "this is a game-rules question, so look it up"),),
           required=False, knowledge_ok=True),  # matched by route, not by words (see plan_tools)
)

# Counter questions in a live match are about the units on the map ("would spearmen help against cavalry?").
_IMPLIES = {"counter": ("enemy",)}
_WORD = re.compile(r"[a-z0-9]+")
# Tech names from GameData ("Should I get Iron Weapons?"): the tech state and what the tech does.
_TECH_PHRASES = tuple(t.replace("_", " ") for t in TECH_IDS)


def fold(text: str) -> str:
    """Lower case ASCII: Turkish letters and accents folded ("Düşman" -> "dusman", "İ" -> "i")."""
    t = (text or "").replace("ı", "i").replace("İ", "i")
    return unicodedata.normalize("NFKD", t).encode("ascii", "ignore").decode().lower()


def words(text: str) -> list[str]:
    return _WORD.findall(fold(text))


def _matches(intent: Intent, toks: list[str], joined: str) -> bool:
    for term in intent.terms:
        if term.endswith("*"):
            if any(w.startswith(term[:-1]) for w in toks):
                return True
        elif term in toks:
            return True
    return any(f" {p} " in joined for p in intent.phrases)


def match_intents(question: str, route: str) -> list[Intent]:
    toks = words(question)
    joined = " " + " ".join(toks) + " "
    hit = {i.name for i in INTENTS if _matches(i, toks, joined)}
    if any(f" {p} " in joined for p in _TECH_PHRASES):
        hit.update(("tech", "named_tech"))
    for name in list(hit):
        hit.update(_IMPLIES.get(name, ()))
    if route == KNOWLEDGE:
        hit.add("rules")
    else:
        hit.discard("rules")
    return [i for i in INTENTS if i.name in hit and (route != KNOWLEDGE or i.knowledge_ok)]


@dataclass(frozen=True)
class ToolPlan:
    hinted: tuple[tuple[str, str], ...]    # (tool, why) in hint order, each tool once
    required: tuple[tuple[str, str], ...]  # subset of hinted that is nudged if skipped
    prefetch: tuple[str, ...]              # required tools that take no arguments

    def missing(self, called: set[str]) -> list[tuple[str, str]]:
        """Required tools the model has not called yet."""
        return [(t, why) for t, why in self.required if t not in called]

    def hint(self, skip: Iterable[str] = ()) -> str:
        """One line naming the likely tools ('' when none). `skip`: already fetched."""
        rest = [(t, why) for t, why in self.hinted if t not in set(skip)]
        if not rest:
            return ""
        return "\nTools this question likely needs: " + ", ".join(f"{t} ({why})" for t, why in rest) + "."


def takes_no_arguments(schema: dict[str, Any]) -> bool:
    """A tool can run without the model when its schema requires nothing."""
    params = schema.get("function", {}).get("parameters") or {}
    return not params.get("required")


def plan_tools(question: str, route: str, schemas: list[dict[str, Any]] | set[str]) -> ToolPlan:
    """Tools for this question, limited to tools that exist. `schemas`: OpenAI tool schemas (or just names; then
    nothing counts as argument-free and nothing is prefetched)."""
    if isinstance(schemas, (set, frozenset)):
        available, no_args = set(schemas), set()
    else:
        available = {s["function"]["name"] for s in schemas}
        no_args = {s["function"]["name"] for s in schemas if takes_no_arguments(s)}
    hinted: dict[str, str] = {}
    required: dict[str, str] = {}
    for intent in match_intents(question, route):
        for tool, why in intent.tools:
            if tool not in available:
                continue
            hinted.setdefault(tool, why)
            if intent.required:
                required.setdefault(tool, why)
    prefetch = tuple(t for t in required if t in no_args)
    return ToolPlan(tuple(hinted.items()), tuple(required.items()), prefetch)
