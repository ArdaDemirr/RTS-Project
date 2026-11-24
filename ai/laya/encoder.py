"""Laya encoder: a small MLP (semantic.features() -> 32-d embedding) trained self-supervised, LeJEPA style.

No labels: two augmented views of the same game state must predict each other's embedding (predictor head), and
SIGReg (sketched isotropic Gaussian regularization: random 1-D projections of the batch embeddings are pushed towards
N(0,1) with the Epps-Pulley characteristic-function test) prevents collapse. The encoder only learns which game
states are similar; the decisions come from the move book (memory.py), so teaching never changes these weights.
"""
from __future__ import annotations

import hashlib
from pathlib import Path
from typing import Any

import torch
from torch import nn

from agent.semantic import FEATURE_NAMES

EMB_DIM = 32
HIDDEN = 128
FEATURE_HASH = hashlib.sha1(",".join(FEATURE_NAMES).encode()).hexdigest()[:10]


class Encoder(nn.Module):
    def __init__(self, d_in: int, hidden: int = HIDDEN, emb: int = EMB_DIM):
        super().__init__()
        self.net = nn.Sequential(nn.Linear(d_in, hidden), nn.GELU(), nn.Linear(hidden, hidden), nn.GELU(),
                                 nn.Linear(hidden, emb))

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        return self.net(x)


def sigreg(z: torch.Tensor, n_dirs: int = 64, n_t: int = 17) -> torch.Tensor:
    """Epps-Pulley statistic of random 1-D projections vs N(0,1), averaged over directions."""
    d = torch.randn(z.shape[1], n_dirs, device=z.device)
    d = d / d.norm(dim=0, keepdim=True)
    p = z @ d                                            # B x M
    t = torch.linspace(-3, 3, n_t, device=z.device)      # T
    tp = p.unsqueeze(-1) * t                             # B x M x T
    ecf_re, ecf_im = tp.cos().mean(0), tp.sin().mean(0)  # M x T
    target = torch.exp(-0.5 * t ** 2)
    w = torch.exp(-0.5 * t ** 2)
    err = (ecf_re - target) ** 2 + ecf_im ** 2
    return torch.trapezoid(err * w, t, dim=-1).mean() * z.shape[0]


def augment(x: torch.Tensor, noise: float = 0.15, drop: float = 0.15) -> torch.Tensor:
    keep = (torch.rand_like(x) > drop).float()
    return (x + noise * torch.randn_like(x)) * keep


class LayaEncoder:
    """Loaded laya.pt: normalisation + MLP. embed() takes raw feature rows (list of lists)."""

    def __init__(self, path: Path):
        ck = torch.load(path, map_location="cpu", weights_only=False)
        if ck.get("feature_hash") != FEATURE_HASH:
            raise RuntimeError(f"{path.name} was trained on another feature layout; run python -m laya.laya_train")
        self.meta: dict[str, Any] = ck.get("meta", {})
        self.mean = torch.tensor(ck["mean"])
        self.std = torch.tensor(ck["std"])
        self.model = Encoder(len(ck["mean"]), ck.get("hidden", HIDDEN), ck.get("emb", EMB_DIM))
        self.model.load_state_dict(ck["state_dict"])
        self.model.eval()
        n = len(ck["mean"])
        self.zmin = torch.tensor(ck.get("zmin", [-1e9] * n))
        self.zmax = torch.tensor(ck.get("zmax", [1e9] * n))

    def range_excess(self, row: list[float]) -> float:
        """How far the state lies outside the feature range seen in training (0 = inside; 1 = one full range out).
        A purely directional (cosine) similarity cannot see 'the same, but 20x bigger', so novelty includes this."""
        z = (torch.tensor(row, dtype=torch.float32) - self.mean) / self.std
        span = (self.zmax - self.zmin).clamp_min(1e-3)
        out = torch.maximum(z - self.zmax, self.zmin - z).clamp_min(0) / span
        return float(out.max())

    @torch.no_grad()
    def embed(self, rows: list[list[float]]) -> torch.Tensor:
        """Unit-length embeddings (cosine similarity = dot product)."""
        x = (torch.tensor(rows, dtype=torch.float32) - self.mean) / self.std
        z = self.model(x)
        return z / z.norm(dim=1, keepdim=True).clamp_min(1e-8)
