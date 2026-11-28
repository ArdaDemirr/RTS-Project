"""Emberfront AI Commander HTTP gateway (contract: ai/contracts/README.md).

Run from ai/:  .venv/Scripts/python -m uvicorn gateway.app:app --host 127.0.0.1 --port 8765
"""
from __future__ import annotations

import asyncio
import hashlib
import hmac
import json
import logging
import os
import re
import threading
import time
import uuid
from contextlib import asynccontextmanager
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from fastapi import Depends, FastAPI, Header, HTTPException, Request
from fastapi.responses import JSONResponse
from jsonschema import Draft202012Validator
from pydantic import BaseModel, Field, field_validator

from agent.config import SNAPSHOT_SCHEMA_PATH, env, load_env, resolve_ai_path, runtime_dir
from agent.llm import LLMUnavailable, warm_up
import agent.loop
from agent.llm import openai_compat
from agent.loop import EMPTY_PLAN, AgentResult, question_language
from agent.texts_tr import tr_warnings
from agent.router import (BLOCKED, ENCODED_TEXT, OFF_TOPIC, fixed_answer, fixed_warning, heuristic_route, is_encoded,
                          route_question)
from agent.service import AgentService
from rag import dense
from rag import search as rag_search

load_env()
logging.getLogger("agent").setLevel(logging.INFO)
if not logging.getLogger("agent").handlers and not logging.getLogger().handlers:
    _h = logging.StreamHandler()
    _h.setFormatter(logging.Formatter("%(levelname)s:%(name)s:%(message)s"))
    logging.getLogger("agent").addHandler(_h)
log = logging.getLogger("gateway")

STALE_AFTER_S = 10.0
_snapshot_validator = Draft202012Validator(json.loads(SNAPSHOT_SCHEMA_PATH.read_text(encoding="utf-8")))
_service: AgentService | None = None
_probed = False


def get_service() -> AgentService:
    global _service
    if _service is None:
        _service = AgentService()
    return _service


async def _warmup() -> None:
    """Background task at gateway start (startup is not delayed): load the local model with a request shaped like a
    real question (system prompt + tool schemas) and probe the cloud primary once (see agent.llm.warm_up), so the
    first question is neither a cold start nor waits for the Groq deadline when Groq is unreachable. Then keep
    re-probing the primary (HybridLLM.watch_primary)."""
    try:
        service = get_service()
        tools: list = []
        try:
            tools = await asyncio.wait_for(service.tool_schemas(runtime_dir() / "session_health_probe.json"), 20)
        except Exception as e:  # noqa: BLE001
            log.warning("warm-up without tool schemas: %s", e)
        await warm_up(service.llm, agent.loop.SYSTEM_PROMPT, tools)
        if callable(getattr(service.llm, "watch_primary", None)):
            await service.llm.watch_primary()
    except asyncio.CancelledError:
        raise
    except Exception as e:  # noqa: BLE001
        log.warning("LLM warm-up failed: %s", e)


def _rag_warm() -> None:
    """Embed the KB now (thread body). dense.warm fails soft (returns False without an embedder), and any other
    error is logged here, so the thread never raises."""
    try:
        ids, bodies, _ = rag_search._build()
        if not dense.warm(ids, bodies):
            log.info("RAG warm-up: no embedder, BM25 only")
    except Exception as e:  # noqa: BLE001
        log.warning("RAG warm-up failed: %s", e)


def start_rag_warm() -> threading.Thread | None:
    """Start the KB embedding in a daemon thread so startup is never blocked. Only in auto/hybrid mode
    (bm25 never uses the embedder). Returns the thread (None when skipped)."""
    if dense.mode() == "bm25":
        return None
    t = threading.Thread(target=_rag_warm, name="rag-warm", daemon=True)
    t.start()
    return t


@asynccontextmanager
async def lifespan(_app: FastAPI):
    start_rag_warm()
    if laya_enabled():  # load torch + laya.pt + move book off the request path
        threading.Thread(target=get_laya, name="laya-warm", daemon=True).start()
    warm =asyncio.create_task(_warmup()) if env("GATEWAY_WARMUP", "1") == "1" else None
    yield
    if warm is not None:
        warm.cancel()
    if _service is not None:
        await _service.close()


app = FastAPI(title="Emberfront AI Commander", version="1.0", lifespan=lifespan)


# ---------------------------------------------------------------- helpers

def agent_timeout_s() -> float:
    return float(env("AGENT_TIMEOUT_S", "45"))


def log_path() -> Path:
    return resolve_ai_path(env("GATEWAY_LOG_FILE"), "logs/gateway.jsonl")


def write_log(entry: dict[str, Any]) -> None:
    entry = {"ts": datetime.now(timezone.utc).isoformat(timespec="milliseconds"), **entry}
    try:
        p = log_path()
        p.parent.mkdir(parents=True, exist_ok=True)
        with open(p, "a", encoding="utf-8") as f:
            f.write(json.dumps(entry, ensure_ascii=False) + "\n")
    except OSError as e:  # logging must never break a request
        log.warning("gateway log write failed: %s", e)


openai_compat.event_sink = lambda e: write_log({"event": "llm_rate_limit", **e})  # Groq/Ollama 429 -> event log


def safe_match_id(match_id: str) -> str:
    return re.sub(r"[^A-Za-z0-9_-]", "_", match_id)[:64] or "default"


def write_session(match_id: str, snapshot: dict[str, Any]) -> Path:
    d = runtime_dir()
    d.mkdir(parents=True, exist_ok=True)
    path = d / f"session_{safe_match_id(match_id)}.json"
    tmp = path.with_suffix(f".{uuid.uuid4().hex[:6]}.tmp")
    tmp.write_text(json.dumps(snapshot, ensure_ascii=False), encoding="utf-8")
    os.replace(tmp, path)  # atomic: the MCP server never reads a half-written file
    return path


def require_token(authorization: str | None = Header(default=None)) -> None:
    expected = env("GATEWAY_TOKEN")
    given = ""
    if authorization and authorization.lower().startswith("bearer "):
        given = authorization[7:].strip()
    # An unset GATEWAY_TOKEN refuses everything (fail closed).
    if not expected or not hmac.compare_digest(given.encode(), expected.encode()):
        raise HTTPException(status_code=401, detail="invalid or missing bearer token",
                            headers={"WWW-Authenticate": "Bearer"})


class AskBody(BaseModel):
    match_id: str = Field(min_length=1, max_length=64)
    question: str = Field(min_length=1, max_length=500)
    snapshot: dict[str, Any]

    @field_validator("question")
    @classmethod
    def not_blank(cls, v: str) -> str:
        if not v.strip():  # whitespace only (min_length counts spaces) -> 422, never an LLM call
            raise ValueError("question is empty")
        return v


class LayaBody(BaseModel):
    match_id: str = Field(default="laya", min_length=1, max_length=64)
    question: str | None = Field(default=None, max_length=500)  # same body as /v1/ask; only routed (route field)
    snapshot: dict[str, Any]


class LayaTeachBody(BaseModel):
    match_id: str = Field(default="laya", min_length=1, max_length=64)
    snapshot: dict[str, Any]
    heads: dict[str, str | None]
    note: str = Field(default="", max_length=300)


class DecisionBody(BaseModel):
    match_id: str = Field(min_length=1, max_length=64)
    plan_id: str = Field(min_length=1, max_length=64)
    approved: bool
    reason: str | None = Field(default=None, max_length=500)


def build_envelope(match_id: str, route: str, result: AgentResult, latency_ms: int) -> dict[str, Any]:
    return {
        "plan_id": str(uuid.uuid4()),
        "match_id": match_id,
        "generated_at": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "route": route,
        "llm": result.llm or "none",
        "latency_ms": latency_ms,
        "plan": result.plan,
        "explanation": result.explanation,
        "tool_trace": result.tool_trace,
        "evidence": result.evidence,
        "warnings": result.warnings,
    }


# ---------------------------------------------------------------- endpoints

# fingerprint of the agent loop source: evaluation runs record which agent code answered
AGENT_VERSION = hashlib.sha1(Path(agent.loop.__file__).read_bytes()).hexdigest()[:8]


@app.get("/v1/health")
async def health(service: AgentService = Depends(get_service)) -> dict[str, Any]:
    global _probed
    if not service.mcp_tools and not _probed:
        _probed = True
        try:
            await asyncio.wait_for(service.probe_tools(runtime_dir() / "session_health_probe.json"), 20)
        except Exception as e:  # noqa: BLE001
            log.warning("MCP probe failed: %s", e)
    return {"status": "ok", "llm": service.llm_name, "mcp_tools": service.mcp_tools, "agent_version": AGENT_VERSION}


def check_snapshot(snapshot: dict[str, Any]) -> None:
    errors = sorted(_snapshot_validator.iter_errors(snapshot), key=lambda e: list(e.path))
    if errors:
        detail = [{"loc": ["body", "snapshot", *[str(p) for p in e.path]], "msg": e.message[:200]}
                  for e in errors[:5]]
        raise HTTPException(status_code=422, detail=detail)


# ---------------------------------------------------------------- Laya (fast decision layer, ai/laya)

_laya_warned = False
_laya_reason = "torch or ai/laya/laya.pt missing"


def get_laya():
    """The process-wide Laya (torch + laya.pt + move_book.json); None when unavailable (warned once)."""
    global _laya_warned, _laya_reason
    try:
        from laya.runtime import get_laya as _get
        return _get()
    except Exception as e:  # noqa: BLE001  missing torch / laya.pt must never break /v1/ask
        _laya_reason = "torch not installed (re-run scripts/setup-ai)" if isinstance(e, ImportError) and "torch" in str(e) else str(e)
        if not _laya_warned:
            _laya_warned = True
            log.warning("Laya unavailable: %s. /v1/laya returns 503 and /v1/ask runs without Laya.", _laya_reason)
        return None


def laya_enabled() -> bool:
    return env("LAYA_ENABLED", "1") == "1"


def laya_sidecar(session_file: Path, decision: dict[str, Any] | None) -> None:
    """Neighbor hint for the agent's first message (agent.service.load_situation reads it) when Laya is not confident."""
    from laya.runtime import hint_text
    side = session_file.with_suffix(".laya.txt")
    if decision is not None and not decision["confident"] and decision["neighbors"]:
        side.write_text(hint_text(decision), encoding="utf-8")
    elif side.exists():
        side.unlink()


def laya_route(question: str | None) -> str:
    """"game" | "blocked" | "off_topic" for the Laya card (Unity shows it only for "game"). Same router as /v1/ask;
    blocked / off_topic come from its heuristic patterns only (no model load on this fast path)."""
    r = heuristic_route(question or "") if (question or "").strip() else "game"
    return r if r in (BLOCKED, OFF_TOPIC) else "game"


@app.post("/v1/laya", dependencies=[Depends(require_token)])
async def laya_decide(body: LayaBody, laya=Depends(get_laya)) -> JSONResponse:
    check_snapshot(body.snapshot)
    if laya is None:
        raise HTTPException(status_code=503, detail=f"laya unavailable: {_laya_reason}")
    d = await asyncio.to_thread(laya.decide, body.snapshot)
    out = {k: d[k] for k in ("heads", "reasons", "confidence", "head_confidence", "novelty", "confident", "phase",
                             "plan", "neighbors", "legal", "book_size", "ms")}
    out["route"] = laya_route(body.question)
    write_log({"endpoint": "/v1/laya", "match_id": body.match_id, "status": 200, "heads": d["heads"],
               "confidence": d["confidence"], "novelty": d["novelty"], "confident": d["confident"], "ms": d["ms"]})
    return JSONResponse(out)


@app.post("/v1/laya/teach", dependencies=[Depends(require_token)])
async def laya_teach(body: LayaTeachBody, laya=Depends(get_laya)) -> JSONResponse:
    check_snapshot(body.snapshot)
    if laya is None:
        raise HTTPException(status_code=503, detail=f"laya unavailable: {_laya_reason}")
    from laya.runtime import TeachError
    try:
        r = await asyncio.to_thread(laya.teach, body.snapshot, body.heads, body.note)
    except TeachError as e:
        write_log({"endpoint": "/v1/laya/teach", "match_id": body.match_id, "status": 422, "error": str(e)})
        raise HTTPException(status_code=422, detail=str(e))
    write_log({"endpoint": "/v1/laya/teach", "match_id": body.match_id, "status": 200, "heads": r["example"]["heads"],
               "book_size": r["book_size"]})
    return JSONResponse(r)


@app.post("/v1/ask", dependencies=[Depends(require_token)])
async def ask(body: AskBody, request: Request, service: AgentService = Depends(get_service)) -> JSONResponse:
    t0 = time.perf_counter()
    check_snapshot(body.snapshot)

    pre_warnings: list[str] = []
    age = None
    try:
        age = float(request.headers.get("x-snapshot-age", "") or "nan")
    except ValueError:
        pass
    lang = question_language(body.question)
    stale = age is not None and age == age and age > STALE_AFTER_S
    if stale:
        pre_warnings.append(f"Snapshot is {int(age)} s old; confidence is lowered." if lang == "English"
                            else f"Anlık görüntü {int(age)} sn eski; güven düşürüldü.")
    if body.snapshot.get("match_id") != body.match_id:
        pre_warnings.append("Snapshot match_id differs from request match_id; using the request match_id."
                            if lang == "English" else
                            "Anlık görüntünün match_id değeri istekteki ile farklı; istekteki match_id kullanıldı.")

    route = route_question(body.question)
    log_entry: dict[str, Any] = {"endpoint": "/v1/ask", "match_id": body.match_id,
                                 "question": body.question, "route": route}

    if route in (BLOCKED, OFF_TOPIC):  # fixed short answer in the question's language, no LLM call, no actions
        encoded = route == OFF_TOPIC and is_encoded(body.question)
        summary, text = ENCODED_TEXT.get(lang, ENCODED_TEXT["Turkish"]) if encoded else fixed_answer(route, lang)
        result = AgentResult(plan=dict(EMPTY_PLAN, summary=summary, actions=[]), llm="none", explanation=text,
                             warnings=[fixed_warning(route, lang, encoded)])
    else:
        session_file = write_session(body.match_id, body.snapshot)
        if laya_enabled():  # retrieval by Laya, reasoning by the LLM: neighbors go in when Laya is not confident
            try:
                laya = get_laya()
                decision = await asyncio.to_thread(laya.decide, body.snapshot) if laya else None
                laya_sidecar(session_file, decision)
                if decision is not None:
                    log_entry.update(laya_confident=decision["confident"], laya_confidence=decision["confidence"],
                                     laya_novelty=decision["novelty"])
            except Exception as e:  # noqa: BLE001
                log.warning("Laya hint skipped: %s", e)
        try:
            result = await asyncio.wait_for(service.ask(body.question, route, session_file), agent_timeout_s())
        except asyncio.TimeoutError:
            write_log({**log_entry, "status": 504, "latency_ms": int((time.perf_counter() - t0) * 1000)})
            raise HTTPException(status_code=504, detail=(f"agent timed out after {agent_timeout_s():.0f} s" if lang == "English"
                                                             else f"Ajan {agent_timeout_s():.0f} sn içinde yanıt vermedi"))
        except LLMUnavailable as e:
            write_log({**log_entry, "status": 503, "error": str(e)[:200],
                       "latency_ms": int((time.perf_counter() - t0) * 1000)})
            raise HTTPException(status_code=503, detail="no LLM reachable" if lang == "English" else "Dil modeline ulaşılamıyor")

    result.warnings = pre_warnings + tr_warnings(result.warnings, lang == "Turkish")
    if stale:
        result.plan["confidence"] = round(result.plan["confidence"] * 0.5, 3)
        if route not in (BLOCKED, OFF_TOPIC):  # outdated state: no orders, only words
            result.plan["actions"] = []
            warn = (f"Uyarı: oyun durumu eski ({int(age)} sn), bu yüzden eylem önermiyorum. Lütfen tekrar sor."
                    if lang == "Turkish" else
                    f"Warning: the game state is outdated ({int(age)} s old), so I am not proposing any actions. "
                    "Please ask again.")
            result.explanation = f"{warn} {result.explanation}".strip()

    latency_ms = int((time.perf_counter() - t0) * 1000)
    envelope = build_envelope(body.match_id, route, result, latency_ms)
    write_log({**log_entry, "status": 200, "plan_id": envelope["plan_id"], "llm": envelope["llm"],
               "tools": [t["tool"] for t in result.tool_trace],
               "tool_errors": sum(t["status"] == "ERROR" for t in result.tool_trace),
               "llm_calls": result.llm_calls, "mode": result.mode, "tokens": result.tokens,
               "plan_valid": result.plan_valid,
               "actions": len(result.plan["actions"]), "confidence": result.plan["confidence"],
               "evidence": [e["source_id"] for e in result.evidence],
               "warnings": result.warnings, "latency_ms": latency_ms})
    return JSONResponse(envelope)


@app.post("/v1/decision", dependencies=[Depends(require_token)])
async def decision(body: DecisionBody) -> dict[str, bool]:
    write_log({"endpoint": "/v1/decision", "match_id": body.match_id, "plan_id": body.plan_id,
               "approved": body.approved, "reason": body.reason})
    return {"ok": True}
