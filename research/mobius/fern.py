"""A fern with one leaf made bigger: can the self-similar / self-dissimilar split filter the big leaf out?

Barnsley's fern is four affine maps. The first, f1(z) = k z + 1.6i with k = 0.85 - 0.04i, is a similarity, so a
Möbius map (repelling fixed point at infinity, attracting fixed point at the fern's tip, multiplier k). It carries
the fern onto itself minus its lowest pair of leaves: every leaf pair is the image of the one below it. So, away
from the bottom pair, the fern is invariant under f1, and the split of decompose.py applies with this one map.

A leaf is found from the chaos game's address: a point made by f1^j f2 (...) lies on left leaf j, f1^j f3 (...) on
right leaf j. The edited fern scales one leaf by 1.5 about its attachment to the stem (the image of f2(0) or f3(0)).

The fern is drawn straight into the band's own grid (points_band), so an unedited fern is exactly invariant there.
Two filters:
    linear   P = mean of the M turns (the orthogonal projection). The big leaf's excess shows at its own turn with
             weight 1 - 1/M and leaks as a faint ghost, -1/M, onto every other turn.
    median   the median of the M turns: not linear, so not a projection, but a ghost-free self-similar part when
             only one turn is edited.
Scores: the share of the dissimilar energy that lies on the edited leaf's own turn (localisation), and whether the
turn with the most dissimilar energy is the edited one (detection), over every leaf in the band, left and right.

    python3 fern.py         -> results/fern.json (and pictures for the page)
"""
import base64
import io
import json
import math

import numpy as np
from PIL import Image

import decompose as d

K = 0.85 - 0.04j
MAPS = [
    lambda z: K * z + 1.6j,
    lambda z: (0.2 * z.real - 0.26 * z.imag) + 1j * (0.23 * z.real + 0.22 * z.imag + 1.6),
    lambda z: (-0.15 * z.real + 0.28 * z.imag) + 1j * (0.26 * z.real + 0.24 * z.imag + 0.44),
    lambda z: 0 * z.real + 1j * (0.16 * z.imag),
]
PROB = np.array([0.85, 0.07, 0.07, 0.01])
TIP = 1.6j / (1 - K)


def chaos(n, seed=0):
    """n fern points (vectorised over many walkers) with each point's leaf address (side 2 or 3, count of f1s
    applied after it; side 0 = stem or not yet on a leaf)."""
    rng = np.random.default_rng(seed)
    W = 4000
    z = np.zeros(W, complex)
    side = np.zeros(W, int)
    cnt = np.zeros(W, int)
    out_z, out_s, out_c = [], [], []
    steps = n // W + 40
    for t in range(steps):
        m = rng.choice(4, size=W, p=PROB)
        nz = np.empty_like(z)
        for i in range(4):
            sel = m == i
            nz[sel] = MAPS[i](z[sel])
        z = nz
        cnt = np.where(m == 0, cnt + 1, 0)
        side = np.where(m == 0, side, np.where(m == 1, 2, np.where(m == 2, 3, 0)))
        if t >= 40:
            out_z.append(z.copy())
            out_s.append(side.copy())
            out_c.append(cnt.copy())
    return np.concatenate(out_z), np.concatenate(out_s), np.concatenate(out_c)


def enlarge(z, side, cnt, which, j, s=1.5):
    """Scale leaf (which, j) by s about where it meets the stem."""
    z = z.copy()
    sel = (side == which) & (cnt == j)
    base = MAPS[which - 1](np.array([0j]))[0]  # f2(0) or f3(0): the leaf's foot on leaf pair 0
    y = (z[sel] - TIP) / K ** j + TIP  # f1^-j
    y = base + s * (y - base)
    z[sel] = (y - TIP) * K ** j + TIP  # f1^j
    return z


def split_band(z, M, u0):
    F = d.points_band(z, None, TIP, K, M, u0)
    return F


def filters(F, M):
    lin = d.project(F, M)
    turns = F.reshape(M, d.NU, d.NV)
    med = np.tile(np.median(turns, axis=0), (M, 1))
    return {"linear": (lin, F - lin), "median": (med, F - med)}


def turn_energy(D, M):
    return (D.reshape(M, d.NU, d.NV) ** 2).sum(axis=(1, 2))


def to_png(Zb, V, lo, hi, px=220, ext=(-2.8, 3.0, -0.3, 10.3)):
    """Draw band values back in the plane: positive warm, negative cool, zero dark."""
    x0, x1, y0, y1 = ext
    W = px
    H = int(px * (y1 - y0) / (x1 - x0))
    img = np.zeros((H, W, 3))
    img[...] = (10, 12, 14)
    x = ((Zb.real - x0) / (x1 - x0) * (W - 1)).round().astype(int).ravel()
    y = ((Zb.imag - y0) / (y1 - y0) * (H - 1)).round().astype(int).ravel()
    v = V.ravel()
    ok = (x >= 0) & (y >= 0) & (x < W) & (y < H) & (v != 0)
    t = np.clip(v / max(abs(lo), abs(hi), 1e-12), -1, 1)
    col = np.where(t[:, None] > 0, np.array([236, 235, 230]) * t[:, None] + np.array([10, 12, 14]) * (1 - t[:, None]),
                   np.array([79, 193, 198]) * (-t[:, None]) + np.array([10, 12, 14]) * (1 + t[:, None]))
    # strongest value wins a pixel
    order = np.argsort(np.abs(t[ok]))
    img[y[ok][order], x[ok][order]] = col[ok][order]
    buf = io.BytesIO()
    Image.fromarray(img[::-1].astype(np.uint8)).save(buf, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def leaf_png(z, px=220, ext=(-2.8, 3.0, -0.3, 10.3), hi=None):
    x0, x1, y0, y1 = ext
    W, H = px, int(px * (y1 - y0) / (x1 - x0))
    img = np.zeros((H, W, 3))
    img[...] = (10, 12, 14)
    x = ((z.real - x0) / (x1 - x0) * (W - 1)).round().astype(int)
    y = ((z.imag - y0) / (y1 - y0) * (H - 1)).round().astype(int)
    ok = (x >= 0) & (y >= 0) & (x < W) & (y < H)
    img[y[ok], x[ok]] = (143, 214, 148)
    if hi is not None:
        okh = ok & hi
        img[y[okh], x[okh]] = (255, 107, 74)
    buf = io.BytesIO()
    Image.fromarray(img[::-1].astype(np.uint8)).save(buf, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def main():
    d.NU, d.NV = 24, 512
    M = 8
    z, side, cnt = chaos(3_000_000)
    a = -math.log(abs(K))
    # the band: its outer turn starts just above the lowest leaf pair (leaf 0 lies outside it)
    r_out = abs(MAPS[0](np.array([0j]))[0] - TIP)  # distance from the tip to the stem point of leaf pair 1
    u0 = math.log(r_out) - a * M
    R = {"M": M, "band_turns": M}
    F0 = split_band(z, M, u0)
    for nm, (S, D) in filters(F0, M).items():
        R[f"plain_{nm}_dissimilar_share"] = float((D ** 2).sum() / ((F0 - F0.mean()) ** 2).sum())
    # each leaf's own cells in the band (where its points fall, before or after the edit)
    leaves = [(w, j) for w in (2, 3) for j in range(1, M)]
    base_mask = {L: d.points_band(z[(side == L[0]) & (cnt == L[1])], None, TIP, K, M, u0) > 0 for L in leaves}
    trials = []
    for L in leaves:
        which, j = L
        ze = enlarge(z, side, cnt, which, j)
        Fe = split_band(ze, M, u0)
        sel = (side == which) & (cnt == j)
        own = base_mask[L] | (d.points_band(ze[sel], None, TIP, K, M, u0) > 0)
        if own.sum() == 0:
            continue
        row = {"side": "left" if which == 2 else "right", "leaf": j, "cells": int(own.sum())}
        for nm, (S, D) in filters(Fe, M).items():
            e = D ** 2
            row[f"{nm}_on_leaf"] = float(e[own].sum() / e.sum())
            # detection: the leaf whose own cells hold the most dissimilar energy per cell
            score = {L2: e[base_mask[L2]].sum() / max(base_mask[L2].sum(), 1) for L2 in leaves if base_mask[L2].sum() > 0}
            row[f"{nm}_found"] = max(score, key=score.get) == L
        trials.append(row)
        print(json.dumps(row), flush=True)
    R["trials"] = trials
    for nm in ("linear", "median"):
        R[f"{nm}_found_rate"] = float(np.mean([t[f"{nm}_found"] for t in trials]))
        R[f"{nm}_on_leaf_median"] = float(np.median([t[f"{nm}_on_leaf"] for t in trials]))
    # a random leaf (away from the band's ends) for the pictures
    rng = np.random.default_rng(7)
    which, j = int(rng.choice([2, 3])), int(rng.integers(2, M - 2))
    ze = enlarge(z, side, cnt, which, j)
    Fe = split_band(ze, M, u0)
    Zb = d.band(None, TIP, K, M, u0)
    # centre each band sample on its cell (points_band bins by floor)
    Zb = d.band(None, TIP, K, M, u0 + a / d.NU / 2)
    Zb = Zb * np.exp(1j * np.pi / d.NV)  # half a cell around (no shear correction needed for drawing)
    fl = filters(Fe, M)
    pics = {"fern": leaf_png(ze[::3], hi=((side == which) & (cnt == j))[::3]),
            "band": to_png(Zb, Fe, 0, 1),
            "lin_sim": to_png(Zb, fl["linear"][0], 0, 1), "lin_dis": to_png(Zb, fl["linear"][1], -1, 1),
            "med_sim": to_png(Zb, fl["median"][0], 0, 1), "med_dis": to_png(Zb, fl["median"][1], -1, 1)}
    R["picture_leaf"] = {"side": "left" if which == 2 else "right", "leaf": j}
    R["pics"] = pics
    json.dump(R, open("results/fern.json", "w"))
    print({k: v for k, v in R.items() if k not in ("trials", "pics")})


if __name__ == "__main__":
    main()
