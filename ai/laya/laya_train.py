"""Train the Laya encoder (self-supervised, no labels) -> ai/laya/laya.pt.

Run from ai/:  .venv/Scripts/python -m laya.laya_train [--n 20000] [--epochs 40] [--seed 7]
Retrain only when the state shape (agent.semantic.FEATURE_NAMES) changes; teaching never needs it.
"""
from __future__ import annotations

import argparse
import time
from pathlib import Path

import torch

from agent.semantic import FEATURE_NAMES, features

from . import states
from .encoder import EMB_DIM, FEATURE_HASH, HIDDEN, Encoder, augment, sigreg

HERE = Path(__file__).resolve().parent
DEFAULT_OUT = HERE / "laya.pt"


def train(n: int = 20000, epochs: int = 40, seed: int = 7, batch: int = 256, lam: float = 0.05, noise: float = 0.15, drop: float = 0.15,
          out: Path = DEFAULT_OUT, log=print) -> dict:
    t0 = time.perf_counter()
    torch.manual_seed(seed)
    torch.set_num_threads(max(1, min(4, torch.get_num_threads())))
    rows = [features(s) for s in states.generate(n, seed=seed)]
    x = torch.tensor(rows, dtype=torch.float32)
    mean, std = x.mean(0), x.std(0).clamp_min(1e-3)
    xn = (x - mean) / std
    t_gen = time.perf_counter() - t0

    enc = Encoder(x.shape[1])
    pred = torch.nn.Sequential(torch.nn.Linear(EMB_DIM, EMB_DIM), torch.nn.GELU(), torch.nn.Linear(EMB_DIM, EMB_DIM))
    opt = torch.optim.AdamW(list(enc.parameters()) + list(pred.parameters()), lr=2e-3, weight_decay=1e-4)
    sched = torch.optim.lr_scheduler.CosineAnnealingLR(opt, T_max=epochs)
    last = {}
    for ep in range(epochs):
        perm = torch.randperm(len(xn))
        tot_p = tot_s = 0.0
        steps = 0
        for i in range(0, len(xn) - batch + 1, batch):
            xb = xn[perm[i:i + batch]]
            z1, z2 = enc(augment(xb, noise, drop)), enc(augment(xb, noise, drop))
            l_pred = 0.5 * ((pred(z1) - z2) ** 2).mean() + 0.5 * ((pred(z2) - z1) ** 2).mean()
            l_sig = 0.5 * (sigreg(z1) + sigreg(z2))
            loss = (1 - lam) * l_pred + lam * l_sig
            opt.zero_grad()
            loss.backward()
            opt.step()
            tot_p += l_pred.item()
            tot_s += l_sig.item()
            steps += 1
        sched.step()
        last = {"epoch": ep + 1, "pred": round(tot_p / steps, 4), "sigreg": round(tot_s / steps, 4)}
        if ep % 10 == 0 or ep == epochs - 1:
            log(f"epoch {ep + 1}/{epochs}  pred {last['pred']}  sigreg {last['sigreg']}")

    secs = round(time.perf_counter() - t0, 1)
    meta = {"n_states": n, "epochs": epochs, "seed": seed, "noise": noise, "drop": drop, "lam": lam, "train_s": secs, "gen_s": round(t_gen, 1),
            "params": sum(p.numel() for p in enc.parameters()), "final": last}
    torch.save({"state_dict": enc.state_dict(), "mean": mean.tolist(), "std": std.tolist(),
                "feature_names": list(FEATURE_NAMES), "feature_hash": FEATURE_HASH, "hidden": HIDDEN,
                "emb": EMB_DIM, "zmin": xn.min(0).values.tolist(), "zmax": xn.max(0).values.tolist(), "meta": meta}, out)
    log(f"saved {out} ({out.stat().st_size // 1024} KB, {meta['params']} params) in {secs} s")
    return meta


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--n", type=int, default=20000, help="generated training states")
    ap.add_argument("--epochs", type=int, default=40)
    ap.add_argument("--seed", type=int, default=7)
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT)
    a = ap.parse_args()
    train(a.n, a.epochs, a.seed, out=a.out)


if __name__ == "__main__":
    main()
