"""Tool-calling agent loop -> schema-valid ActionPlan + explanation + trace + evidence."""
from __future__ import annotations

import ast
import asyncio
import json
import logging
import re
import time
from dataclasses import dataclass, field
from typing import Any

from jsonschema import Draft202012Validator

from .config import ACTION_PLAN_SCHEMA_PATH, BUILDING_IDS, TECH_IDS, UNIT_IDS, ZONES
from .llm.base import LLMReply, ToolCall
from .mcp_client import ToolExecutor, ToolResult
from .router import KNOWLEDGE, LIVE_STATE

log = logging.getLogger("agent.loop")

MAX_STEPS = 6            # tool-calling rounds (LLM turns that request tools)
MAX_CALLS_PER_STEP = 4   # extra calls in one turn are refused
TOOL_RESULT_CHARS = 2500  # truncate tool output fed back to the model
SEARCH_TOOL = "search_game_knowledge"

PLAN_SCHEMA = json.loads(ACTION_PLAN_SCHEMA_PATH.read_text(encoding="utf-8"))
_validator = Draft202012Validator(PLAN_SCHEMA)
_ACTION_KEYS = set(PLAN_SCHEMA["properties"]["actions"]["items"]["properties"])

SYSTEM_PROMPT = f"""You are the AI Commander, a strategy advisor for ONE player in the RTS game Emberfront.
Rules:
- Get facts only from tools. Call only the tools the question needs. Never invent numbers.
- You only see what the tools return. Never guess hidden enemy units or their positions.
- For rules, stats and counters use search_game_knowledge and cite its source_id in your reasons.
  Cite only source_ids that search_game_knowledge returned.
- If a tool fails or data is missing, say that confidence is limited.
When you are done, reply with ONLY this JSON (no other text):
{{"summary": "...", "confidence": 0.0-1.0, "actions": [{{"action_type": "TRAIN_UNIT", "unit_type": "spearman", "count": 2, "reason": "..."}}], "explanation": "2-3 sentences for the player"}}
action_type is TRAIN_UNIT (unit_type, count), BUILD (building_type, target_zone), MOVE_GROUP (target_zone, optional unit_type) or RESEARCH (tech_id). actions may be empty.
Units: {", ".join(sorted(UNIT_IDS))}. Buildings: {", ".join(sorted(BUILDING_IDS))}. Techs: {", ".join(sorted(TECH_IDS))}.
Zones: {", ".join(sorted(ZONES))}."""

ROUTE_HINTS = {
    KNOWLEDGE: "Hint: this is a game-knowledge question. search_game_knowledge is usually enough; "
               "live-state tools are not needed unless the question is about this match.",
    LIVE_STATE: "Hint: this needs the current match state. Check the facts the question depends on "
                "(for example visible enemies, resources, army, technology), look up counters with "
                "search_game_knowledge, and check affordability with estimate_plan_cost before recommending.",
}

EMPTY_PLAN = {"summary": "No valid plan could be produced.", "confidence": 0.0, "actions": []}

# Coverage check (evaluation/results/summary.md): llama3.1:8b often answered combat questions without looking at the
# visible enemies or the counter rules. Hint first: the likely tools are named in the first user message. Nudge as
# fallback: if the model still skipped one, it is asked once to call it before answering. The model makes the call.
COVERAGE = [
    ("get_visible_enemies", re.compile(r"\b(enem\w*|attack\w*|threat\w*|defend\w*|cavalry|i can see|"
                                       r"d[uü][sş]man\w*|sald[ıi]r\w*|rakip\w*)", re.I),
     "the question is about enemies, so check which enemies are visible"),
    (SEARCH_TOOL, re.compile(r"\b(counter\w*|effective|strong\w*|weak\w*|help against|good against|"
                             r"kar[sş][ıi]\b|etkili)", re.I),
     "the question is about counters or unit strengths, so look up the game rules"),
    ("get_army_status", re.compile(r"\b(my army|my forces|my units|move my|ordum\w*|birimlerim\w*|"
                                  r"(should|can|could) i (attack|defend|fight|push|hold|retreat)|attack now|"
                                  r"defend\w*)", re.I),
     "the question is about your own army, so check it"),
    ("get_player_resources", re.compile(r"\b(afford\w*|costs?|can i (train|build|buy|research))\b", re.I),
     "the question is about affordability, so check your resources"),
    ("estimate_plan_cost", re.compile(r"\b(afford\w*|costs?|can i (train|build|buy|research))\b", re.I),
     "the question is about affordability, so estimate the plan cost"),
]


def coverage_missing(question: str, called: set[str], names: set[str],
                     route: str = LIVE_STATE) -> list[tuple[str, str]]:
    """Tools the question clearly needs but the model never called (only tools that exist).
    On the knowledge route only search_game_knowledge is ever suggested (no live-state tools)."""
    return [(tool, why) for tool, rx, why in COVERAGE
            if tool in names and tool not in called and rx.search(question)
            and (route != KNOWLEDGE or tool == SEARCH_TOOL)]


def coverage_hint(question: str, names: set[str], route: str, skip: set[str] = frozenset()) -> str:
    """One line naming the tools the question likely needs ('' when nothing matches). `skip`: already fetched."""
    missing = coverage_missing(question, set(skip), names, route)
    if not missing:
        return ""
    return "\nTools this question likely needs: " + ", ".join(f"{t} ({why})" for t, why in missing) + "."


# Prefetch (latency): every LLM round trip costs ~1-2 s with llama3.1:8b, and a coverage nudge costs a whole extra
# final answer. Hinted tools that are read-only and take no arguments are therefore run before the
# first LLM turn and their results are put into the question message. Tools that need arguments the model must choose
# (search_game_knowledge query, estimate_plan_cost items) and any further checks stay real LLM tool calls.
# Prefetched calls are marked origin="prefetch" in the tool trace so evaluation can count LLM-chosen calls apart.
PREFETCH_TOOLS = {"get_player_resources", "get_army_status", "get_visible_enemies", "get_technology_status",
                  "get_base_status", "get_recent_events"}


def prefetch_plan(question: str, names: set[str], route: str) -> list[str]:
    """Hinted tools that are safe to run before the first LLM turn (read-only, no arguments)."""
    return [t for t, _ in coverage_missing(question, set(), names, route) if t in PREFETCH_TOOLS]


@dataclass
class AgentResult:
    plan: dict[str, Any]
    explanation: str
    tool_trace: list[dict[str, Any]] = field(default_factory=list)
    evidence: list[dict[str, Any]] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)
    llm: str = ""
    plan_valid: bool = False  # True when the LLM itself produced a schema-valid plan
    llm_calls: int = 0


# ---------------------------------------------------------------- parsing helpers

def extract_json(text: str | None) -> tuple[dict[str, Any] | None, str]:
    """Find the ActionPlan JSON object in model text (tolerates code fences / prose).
    Returns (obj, prose_outside_json)."""
    if not text:
        return None, ""
    t = re.sub(r"```(?:json)?", "", text, flags=re.I)
    dec = json.JSONDecoder()
    best: tuple[dict, int, int] | None = None
    for m in re.finditer(r"\{", t):
        try:
            obj, end = dec.raw_decode(t, m.start())
        except ValueError:
            continue
        if isinstance(obj, dict) and ("actions" in obj or "summary" in obj):
            best = (obj, m.start(), end)
            break
        if isinstance(obj, dict) and best is None:
            best = (obj, m.start(), end)
    if best is None:
        return None, t.strip()
    obj, s, e = best
    return obj, (t[:s] + " " + t[e:]).strip()


def normalize_plan(obj: dict[str, Any]) -> dict[str, Any]:
    """Light, lossless-ish cleanup for small models before strict schema validation."""
    out = {k: obj[k] for k in ("summary", "confidence", "actions") if k in obj}
    if isinstance(out.get("summary"), str):
        out["summary"] = out["summary"][:400]
    c = out.get("confidence")
    if isinstance(c, str):
        try:
            c = float(c.strip().rstrip("%")) / (100 if "%" in c else 1)
        except ValueError:
            pass
    if isinstance(c, (int, float)) and not isinstance(c, bool):
        out["confidence"] = max(0.0, min(1.0, float(c)))
    acts = out.get("actions")
    if isinstance(acts, list):
        clean = []
        for a in acts:
            if not isinstance(a, dict):
                clean.append(a)
                continue
            b = {k: v for k, v in a.items() if k in _ACTION_KEYS and v not in (None, "")}
            if isinstance(b.get("action_type"), str):
                b["action_type"] = b["action_type"].strip().upper()
            for k in ("unit_type", "building_type", "tech_id", "target_zone"):
                if isinstance(b.get(k), str):
                    b[k] = b[k].strip().lower().replace(" ", "_")
            if isinstance(b.get("count"), (str, float)):
                try:
                    b["count"] = int(float(b["count"]))
                except ValueError:
                    pass
            if isinstance(b.get("reason"), str):
                b["reason"] = b["reason"][:250]
            clean.append(b)
        out["actions"] = clean
    return out


def validate_plan(plan: Any) -> str | None:
    """None if valid, else a short error message."""
    errors = sorted(_validator.iter_errors(plan), key=lambda e: list(e.path))
    if not errors:
        return None
    e = errors[0]
    where = "/".join(str(p) for p in e.path) or "(root)"
    return f"{where}: {e.message}"[:300]


def semantic_filter(plan: dict[str, Any]) -> list[str]:
    """Drop actions that reference unknown ids or miss their required field. Returns warnings."""
    warnings, kept = [], []
    for a in plan["actions"]:
        t = a["action_type"]
        bad = None
        if t == "TRAIN_UNIT" and a.get("unit_type") not in UNIT_IDS:
            bad = f"unknown unit '{a.get('unit_type')}'"
        elif t == "BUILD" and a.get("building_type") not in BUILDING_IDS:
            bad = f"unknown building '{a.get('building_type')}'"
        elif t == "RESEARCH" and a.get("tech_id") not in TECH_IDS:
            bad = f"unknown tech '{a.get('tech_id')}'"
        elif t == "MOVE_GROUP" and a.get("target_zone") not in ZONES:
            bad = f"unknown zone '{a.get('target_zone')}'"
        elif "target_zone" in a and a["target_zone"] not in ZONES:
            bad = f"unknown zone '{a['target_zone']}'"
        elif "unit_type" in a and t == "MOVE_GROUP" and a["unit_type"] not in UNIT_IDS:
            bad = f"unknown unit '{a['unit_type']}'"
        if bad:
            warnings.append(f"Dropped {t} action: {bad}")
        else:
            kept.append(a)
    plan["actions"] = kept
    return warnings


def result_count(data: Any) -> int:
    if data is None:
        return 0
    if isinstance(data, list):
        return len(data)
    if isinstance(data, dict):
        lists = [v for v in data.values() if isinstance(v, list)]
        return len(lists[0]) if len(lists) == 1 else len(data)
    return 1


def collect_evidence(data: Any, into: dict[str, float]) -> None:
    """Find {source_id, score} pairs anywhere in a search_game_knowledge result."""
    if isinstance(data, dict):
        sid = data.get("source_id")
        if isinstance(sid, str):
            score = data.get("score", 0.0)
            score = float(score) if isinstance(score, (int, float)) else 0.0
            into[sid] = max(into.get(sid, 0.0), round(score, 4))
        for v in data.values():
            if isinstance(v, (dict, list)):
                collect_evidence(v, into)
    elif isinstance(data, list):
        for v in data:
            collect_evidence(v, into)


def inline_tool_calls(text: str | None, names: set[str]) -> list[ToolCall]:
    """llama3.1 via Ollama sometimes writes the tool call as JSON text instead of tool_calls."""
    obj, _ = extract_json(text)
    if not obj or obj.get("name") not in names or "summary" in obj:
        return []
    args = obj.get("parameters", obj.get("arguments", {}))
    if isinstance(args, str):
        try:
            args = json.loads(args)
        except ValueError:
            args = {}
    return [ToolCall(id="call_inline_0", name=obj["name"], arguments=args if isinstance(args, dict) else {})]


def short_explanation(text: str, limit_sentences: int = 3) -> str:
    text = " ".join((text or "").split())
    parts = re.split(r"(?<=[.!?])\s+", text)
    return " ".join(parts[:limit_sentences])[:600].strip()


# ---------------------------------------------------------------- the loop

def coerce_args(args: dict[str, Any]) -> dict[str, Any]:
    """llama3.1 sometimes sends a list/object argument as a string, either JSON or a Python literal
    ("[{'kind': 'unit', ...}]"). Turn such strings back into the list/dict; anything else is left as it is."""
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


async def _timed_call(tools: ToolExecutor, names: set[str], name: str, args: dict[str, Any]) -> tuple[ToolResult, int]:
    t0 = time.perf_counter()
    if name not in names:
        result = ToolResult(False, None, f"unknown tool '{name}'")
    else:
        try:
            result = await tools.call(name, args)
        except Exception as e:  # noqa: BLE001
            result = ToolResult(False, None, f"{type(e).__name__}: {e}"[:300])
    return result, int((time.perf_counter() - t0) * 1000)


async def run_agent(question: str, route: str, llm, tools: ToolExecutor,
                    max_steps: int = MAX_STEPS, prefetch: bool = False) -> AgentResult:
    """Raises LLMUnavailable if no provider answers (gateway -> 503).
    prefetch=True runs the hinted argument-free tools before the first LLM turn (see PREFETCH_TOOLS)."""
    res = AgentResult(plan=dict(EMPTY_PLAN), explanation="")
    tool_failed: list[str] = []
    evidence: dict[str, float] = {}

    try:
        schemas = await tools.list_tools()
    except Exception as e:  # noqa: BLE001
        log.warning("list_tools failed: %s", e)
        schemas = []
        res.warnings.append("Game tools are unavailable; confidence is limited.")
    names = {s["function"]["name"] for s in schemas}

    pre = prefetch_plan(question, names, route) if prefetch else []
    cache: dict[str, str] = {}  # tool name -> payload of an argument-free call already made in this request

    def record(name: str, args: dict[str, Any], result: ToolResult, ms: int, extra: dict[str, Any]) -> str:
        """Trace + evidence for one tool result; returns the payload for the model."""
        res.tool_trace.append({"tool": name, "args": args, "duration_ms": ms,
                               "status": "OK" if result.ok else "ERROR",
                               "result_count": result_count(result.data) if result.ok else 0, **extra})
        if result.ok:
            if name == SEARCH_TOOL:
                collect_evidence(result.data, evidence)
            return json.dumps(result.data, ensure_ascii=False, default=str)[:TOOL_RESULT_CHARS]
        tool_failed.append(name)
        return json.dumps({"error": result.error, "note": "Tool failed. Say confidence is limited."})

    user = (f"Question: {question}\n{ROUTE_HINTS.get(route, ROUTE_HINTS[LIVE_STATE])}"
            + coverage_hint(question, names, route, skip=set(pre)))
    if pre:
        # The prefetched results go INSIDE the user message, not as tool messages after it: Ollama's llama3.1
        # template shows the tool schemas only when a user message is the last message. With tool messages after
        # the question the model never saw estimate_plan_cost's `items` schema and guessed flat arguments.
        # (MCPConnection serializes calls with a lock, so gather() here runs them one after another; each takes
        # ~5-10 ms, so that costs nothing noticeable.)
        done = await asyncio.gather(*(_timed_call(tools, names, n, {}) for n in pre))
        user += (f"\nAlready fetched for you (do not call these again): {', '.join(pre)}. Results:")
        for name, (result, ms) in zip(pre, done):
            payload = record(name, {}, result, ms, {"origin": "prefetch"})
            if result.ok:
                cache[name] = payload
            user += f"\n{name}: {payload}"
        user += "\nCall any other tool you still need, then reply with ONLY the final JSON; every action needs a reason."
    messages: list[dict[str, Any]] = [{"role": "system", "content": SYSTEM_PROMPT},
                                      {"role": "user", "content": user}]

    async def ask(msgs, with_tools: bool) -> LLMReply:
        reply = await llm.chat(msgs, schemas if (with_tools and schemas) else None)
        res.llm_calls += 1
        res.llm = reply.provider or getattr(llm, "name", "")
        return reply

    final_text: str | None = None
    nudged = False
    for _step in range(max_steps):
        reply = await ask(messages, True)
        calls = reply.tool_calls or inline_tool_calls(reply.content, names)
        answer = None
        if not calls:
            answer = reply.content
        else:
            # llama3.1 quirk: the final plan arrives as the arguments of a tool call.
            plan_args = next((tc.arguments for tc in calls if {"summary", "actions"} <= set(tc.arguments)), None)
            if plan_args is not None:
                answer = json.dumps(plan_args)
        if answer is not None:
            missing = [] if nudged else coverage_missing(question, {t["tool"] for t in res.tool_trace}, names, route)
            if not missing:
                final_text = answer
                break
            nudged = True
            messages.append({"role": "assistant", "content": answer or ""})
            messages.append({"role": "user", "content": "Before answering, call "
                             + "; ".join(f"{t} ({why})" for t, why in missing)
                             + ". Then reply with ONLY the final JSON."})
            continue
        messages.append(LLMReply(content=reply.content if reply.tool_calls else "", tool_calls=calls).as_message())
        for i, tc in enumerate(calls):
            if i >= MAX_CALLS_PER_STEP:
                messages.append({"role": "tool", "tool_call_id": tc.id,
                                 "content": json.dumps({"error": "too many tool calls in one step; skipped"})})
                continue
            if not tc.arguments and tc.name in cache:
                # the model asked again for data it already has in this request: same snapshot, same answer
                payload = cache[tc.name]
                res.tool_trace.append({"tool": tc.name, "args": {}, "duration_ms": 0, "status": "OK",
                                       "result_count": next(t["result_count"] for t in res.tool_trace
                                                            if t["tool"] == tc.name), "cached": True})
            else:
                tc.arguments = coerce_args(tc.arguments)
                result, ms = await _timed_call(tools, names, tc.name, tc.arguments)
                payload = record(tc.name, tc.arguments, result, ms, {})
            messages.append({"role": "tool", "tool_call_id": tc.id, "content": payload})
    else:
        res.warnings.append(f"Tool step limit reached ({max_steps}); answer forced.")
        messages.append({"role": "user", "content": "Tool limit reached. Reply now with ONLY the final JSON."})
        final_text = (await ask(messages, False)).content

    # ---- parse + validate, one repair attempt
    plan, prose, err = _parse(final_text)
    if err is not None:
        messages.append({"role": "assistant", "content": final_text or ""})
        messages.append({"role": "user", "content": f"Your JSON is invalid: {err}. Reply with ONLY the corrected "
                                                    "JSON object with summary, confidence, actions, explanation."})
        final_text = (await ask(messages, False)).content
        plan, prose, err = _parse(final_text)

    if err is not None:
        res.plan = dict(EMPTY_PLAN)
        res.plan_valid = False
        res.warnings.append(f"The model did not return a valid ActionPlan ({err}); showing an empty plan.")
        res.explanation = "I could not produce a valid plan for this question. Please try asking again."
    else:
        res.plan_valid = True
        res.warnings.extend(semantic_filter(plan))
        if route == KNOWLEDGE:
            plan["actions"] = []  # knowledge answers explain; they do not order anything
        res.plan = plan
        res.explanation = short_explanation(prose) if len(prose) > 30 else short_explanation(plan["summary"])

    # ---- evidence quality -> confidence
    if tool_failed:
        res.warnings.append(f"Some game data could not be read ({', '.join(sorted(set(tool_failed)))}); "
                            "confidence is limited.")
        res.plan["confidence"] = min(res.plan["confidence"], 0.5)
    state_ok = any(t["status"] == "OK" and t["tool"] != SEARCH_TOOL for t in res.tool_trace)
    if route == LIVE_STATE and res.plan_valid and not state_ok:
        res.warnings.append("No live game data was used; confidence is limited.")
        res.plan["confidence"] = min(res.plan["confidence"], 0.4)
    if res.plan_valid:
        cited = _cited_sources(res.plan)
        unknown = sorted(c for c in cited if c not in evidence)
        if unknown:
            res.warnings.append(f"Plan cites sources that were not retrieved ({', '.join(unknown)}); "
                                "confidence is limited.")
            res.plan["confidence"] = min(res.plan["confidence"], 0.5)
        state_tools = {t["tool"] for t in res.tool_trace if t["status"] == "OK" and t["tool"] != SEARCH_TOOL}
        if route == LIVE_STATE and len(state_tools) == 1:
            res.plan["confidence"] = min(res.plan["confidence"], 0.6)  # one data source only
    res.evidence = [{"source_id": k, "score": v} for k, v in sorted(evidence.items(), key=lambda kv: -kv[1])]
    return res


_SRC_RE = re.compile(r"\b(?:unit|tech|rule|building)_[a-z0-9_]+\b|source_id\W{0,3}([A-Za-z0-9_]+)")


def _cited_sources(plan: dict[str, Any]) -> set[str]:
    texts = [plan.get("summary", "")] + [a.get("reason", "") for a in plan.get("actions", [])]
    out = set()
    for t in texts:
        for m in _SRC_RE.finditer(t or ""):
            out.add(m.group(1) or m.group(0))
    return out


def _parse(text: str | None) -> tuple[dict[str, Any] | None, str, str | None]:
    obj, prose = extract_json(text)
    if obj is None:
        return None, prose, "no JSON object found"
    explanation = obj.get("explanation") if isinstance(obj.get("explanation"), str) else ""
    plan = normalize_plan(obj)
    err = validate_plan(plan)
    if err is not None:
        return None, prose, err
    return plan, explanation or prose, None
