"""Gateway degrades gracefully when torch is not installed."""
import builtins
import json
import sys
from pathlib import Path

from gateway import app as gw

from .test_app import AUTH, client  # noqa: F401  (fixture)

FIX = Path(__file__).resolve().parents[2] / "fixtures"


def test_laya_503_without_torch(client, monkeypatch):  # noqa: F811
    real = builtins.__import__

    def fake(name, *a, **k):
        if name == "torch" or name.startswith("torch.") or name.startswith("laya"):
            raise ImportError("No module named 'torch'")
        return real(name, *a, **k)

    for m in [m for m in sys.modules if m == "laya" or m.startswith("laya.")]:
        monkeypatch.delitem(sys.modules, m)
    monkeypatch.setattr(builtins, "__import__", fake)
    monkeypatch.setattr(gw, "_laya_warned", False)
    assert gw.get_laya() is None
    assert gw._laya_warned and "torch not installed" in gw._laya_reason
    gw.app.dependency_overrides[gw.get_laya] = lambda: None
    try:
        r = client.post("/v1/laya", headers=AUTH, json={"match_id": "m", "snapshot": json.loads((FIX / "enemy_army_destroyed.json").read_text(encoding="utf-8"))})
    finally:
        gw.app.dependency_overrides.pop(gw.get_laya, None)
    assert r.status_code == 503
    assert "laya unavailable: torch not installed" in r.json()["detail"]
