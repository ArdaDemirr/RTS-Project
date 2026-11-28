"""One validation layer for what the model sends: tool arguments and plan ids.

Small local models often have the right intent in the wrong shape ("Spearmen", "Age II", a flat
["spearman", 5] list, a JSON string instead of a list). This module maps such near-misses onto the canonical
form using the GameData id lists from config.py. It never invents: anything it cannot map is passed on unchanged,
so the tool (UNKNOWN_DEF_ID) or semantic_filter (dropped action) still rejects it.
"""
from __future__ import annotations

import ast
import difflib
import json
import re
from typing import Any, Iterable

from .config import ALL_BUILDING_IDS, BUILDING_IDS, TECH_IDS, UNIT_IDS, ZONES

ALL_IDS = frozenset(UNIT_IDS | ALL_BUILDING_IDS | TECH_IDS)
PLAN_IDS = frozenset(UNIT_IDS | BUILDING_IDS | TECH_IDS)  # what an ActionPlan may train/build/research
KIND_OF = {**{u: "unit" for u in UNIT_IDS}, **{b: "building" for b in ALL_BUILDING_IDS},
           **{t: "tech" for t in TECH_IDS}}
_ROMAN = {"i": "1", "ii": "2", "iii": "3", "iv": "4", "v": "5", "one": "1", "two": "2", "three": "3",
          "four": "4", "five": "5"}
_CLOSE_CUTOFF = 0.85  # difflib ratio: catches typos ("spearmna"), not other ids ("horse" vs "house" is 0.8)


def _variants(key: str) -> list[str]:
    """Singular forms of a snake_case key, last word only ("horse_archers" -> "horse_archer")."""
    head, _, last = key.rpartition("_")
    pre = f"{head}_" if head else ""
    out = [key]
    if last.endswith("men"):
        out.append(pre + last[:-3] + "man")
    if last.endswith("ies"):
        out.append(pre + last[:-3] + "y")
    if last.endswith("es"):
        out.append(pre + last[:-2])
    if last.endswith("s"):
        out.append(pre + last[:-1])
    return out


def canonical_key(text: str) -> str:
    """'Horse Archers' -> 'horse_archers', 'Age II' -> 'age_2', 'north-east' -> 'north_east'."""
    parts = re.findall(r"[a-z0-9]+", text.strip().lower())
    return "_".join(_ROMAN.get(p, p) if i else p for i, p in enumerate(parts))


def _turkish_id(value: str) -> str | None:
    """The id whose whole Turkish UI name or alias (rag.names_tr) the value is, ignoring case, '_' and accents."""
    try:
        from rag.names_tr import mentions
    except ImportError:  # pragma: no cover
        return None
    text = value.replace("_", " ").strip()
    found = mentions(text)
    if len(found) == 1 and found[0][0] == 0 and found[0][1] >= len(text):
        return found[0][2]
    return None


def resolve_id(value: Any, allowed: Iterable[str]) -> Any:
    """Map a near-miss id onto one of `allowed`; unmappable values come back unchanged."""
    if not isinstance(value, str):
        return value
    allowed = allowed if isinstance(allowed, (set, frozenset, dict)) else set(allowed)
    if value in allowed:
        return value
    key = canonical_key(value)
    key = re.sub(r"^(unit|building|tech)_", "", key) if key not in allowed else key  # a KB source_id ("tech_fletching")
    for v in _variants(key):
        if v in allowed:
            return v
    tr = _turkish_id(value)  # the model wrote the Turkish UI name ("ev", "kışla", "ok_tüyleme")
    if tr in allowed:
        return tr
    close = difflib.get_close_matches(key, sorted(allowed), n=1, cutoff=_CLOSE_CUTOFF)
    return close[0] if close else value


# ---------------------------------------------------------------- tool arguments

def parse_string_values(args: dict[str, Any]) -> dict[str, Any]:
    """A list/object argument sent as a string, either JSON or a Python literal ("[{'id': 'archer'}]"), is parsed
    back. Never evaluated: ast.literal_eval only accepts literals."""
    out = {}
    for k, v in args.items():
        if isinstance(v, str) and v.strip()[:1] in ("[", "{"):
            try:
                v = json.loads(v)
            except ValueError:
                try:
                    lit = ast.literal_eval(v.strip())
                    if isinstance(lit, (list, dict)):
                        v = lit
                except (ValueError, SyntaxError, MemoryError, RecursionError):
                    pass
        out[k] = v
    return out


_FLAT_KEYS = ("unit_type", "building_type", "tech_id")
_QUERY_ALIASES = ("query", "q", "text", "question", "topic", "keywords", "ids", "id", "search")


def _is_count(x: Any) -> bool:
    return isinstance(x, int) and not isinstance(x, bool)


def _plan_item(el: Any) -> dict[str, Any] | None:
    """One cost item in any shape the model sends -> {id, count[, kind]} (None: not an item)."""
    if isinstance(el, str):
        el = {"id": el}
    elif isinstance(el, (list, tuple)):
        strs = [x for x in el if isinstance(x, str)]
        ids = [x for x in strs if resolve_id(x, ALL_IDS) in ALL_IDS]
        nums = [x for x in el if _is_count(x)]
        if len(ids) != 1:
            return None
        el = {"id": ids[0], **({"count": nums[0]} if nums else {})}
    if not isinstance(el, dict):
        return None
    item = dict(el)
    if "id" not in item:
        flat = next((k for k in _FLAT_KEYS if isinstance(item.get(k), str)), None)
        if flat is None:
            return item  # unreadable: the tool reports it
        item = {"id": item[flat], **({"count": item["count"]} if "count" in item else {})}
    item["id"] = resolve_id(item["id"], ALL_IDS)
    if isinstance(item.get("count"), (str, float)):
        try:
            item["count"] = int(float(item["count"]))
        except ValueError:
            pass
    if isinstance(item["id"], str) and item["id"] in KIND_OF:
        item["kind"] = KIND_OF[item["id"]]  # ids are unique across units/buildings/techs: the id decides the kind
    return item


def _cost_args(args: dict[str, Any]) -> dict[str, Any]:
    raw = args.get("items")
    if raw is None and any(isinstance(args.get(k), str) for k in _FLAT_KEYS):
        raw = [args]  # the whole call is one flat item ({"unit_type": "archer", "count": 3})
    if isinstance(raw, dict):
        raw = [raw]
    if not isinstance(raw, list):
        return args
    items, i = [], 0
    while i < len(raw):  # flat pairs: ["spearman", 5, "archer", 2]
        el, nxt = raw[i], raw[i + 1] if i + 1 < len(raw) else None
        if isinstance(el, str) and _is_count(nxt):
            item = _plan_item({"id": el, "count": nxt})
            i += 2
        else:
            item = _plan_item(el)
            i += 1
        if item is not None:
            items.append(item)
    return {"items": items or raw}


def _search_args(args: dict[str, Any]) -> dict[str, Any]:
    for key in _QUERY_ALIASES:
        v = args.get(key)
        if isinstance(v, list):
            v = " ".join(str(x) for x in v)
        if isinstance(v, str) and v.strip():
            return {**args, "query": v.strip().replace("_", " ")[:300]}
    return args


_CANONICALIZE = {"estimate_plan_cost": _cost_args, "search_game_knowledge": _search_args}


def validate_tool_args(name: str, args: Any, schema: dict[str, Any] | None = None) -> dict[str, Any]:
    """Model arguments -> the tool's declared shape. `schema`: the tool's OpenAI schema as shown to the model;
    arguments it does not declare are dropped (when it declares any)."""
    args = parse_string_values(args if isinstance(args, dict) else {})
    fix = _CANONICALIZE.get(name)
    if fix is not None:
        args = fix(args)
    props = ((schema or {}).get("function", {}).get("parameters") or {}).get("properties")
    if props:
        args = {k: v for k, v in args.items() if k in props}
    return args


# ---------------------------------------------------------------- plan ids

PLAN_ID_FIELDS = {"unit_type": UNIT_IDS, "building_type": ALL_BUILDING_IDS, "tech_id": TECH_IDS, "target_zone": ZONES}


def resolve_plan_ids(action: dict[str, Any]) -> dict[str, Any]:
    """Map near-miss ids in one plan action onto GameData ids (semantic_filter still drops what stays unknown)."""
    return {k: resolve_id(v, PLAN_ID_FIELDS[k]) if k in PLAN_ID_FIELDS else v for k, v in action.items()}
