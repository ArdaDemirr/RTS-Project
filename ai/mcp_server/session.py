"""Session snapshot access. The file is named by env RTS_SESSION_FILE and re-read on every call."""
from __future__ import annotations

import json
import os
from functools import lru_cache
from pathlib import Path

import jsonschema

from .gamedata import AI_DIR

SCHEMA_PATH = AI_DIR / "contracts" / "snapshot.schema.json"


class ToolError(Exception):
    def __init__(self, code: str, message: str):
        super().__init__(message)
        self.code = code
        self.message = message

    def to_dict(self) -> dict:
        return {"error": self.code, "message": self.message}


@lru_cache(maxsize=1)
def _validator() -> jsonschema.Draft202012Validator:
    with open(SCHEMA_PATH, encoding="utf-8") as f:
        return jsonschema.Draft202012Validator(json.load(f))


def load_snapshot() -> dict:
    name = os.environ.get("RTS_SESSION_FILE")
    if not name:
        raise ToolError("NO_SESSION", "RTS_SESSION_FILE is not set")
    path = Path(name)
    if not path.is_absolute() and not path.exists():
        path = AI_DIR / path
    try:
        with open(path, encoding="utf-8-sig") as f:
            data = json.load(f)
    except FileNotFoundError:
        raise ToolError("NO_SESSION", "session file not found")
    except (json.JSONDecodeError, OSError) as e:
        raise ToolError("INVALID_SESSION", f"session file unreadable: {e}")
    errors = sorted(_validator().iter_errors(data), key=lambda e: list(e.path))
    if errors:
        e = errors[0]
        loc = "/".join(str(p) for p in e.path) or "<root>"
        raise ToolError("INVALID_SESSION", f"snapshot invalid at {loc}: {e.message[:200]}")
    return data
