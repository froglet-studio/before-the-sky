"""The Mandelbrot set's self-similar and self-dissimilar parts, at Misiurewicz points.

Mandelbrot is not self-similar under one map everywhere. At a Misiurewicz parameter c0 (0's orbit lands on a
repelling cycle) Tan Lei (1990) proved that M near c0 looks more and more like the Julia set of c0, and that zooming
in by the cycle's multiplier rho maps the picture to itself in the limit. So the Möbius map g(z) = c0 + (z - c0)/rho
(fixed points c0 and infinity, multiplier 1/rho) is an asymptotic symmetry of M at c0, and nothing says how fast the
picture converges. This measures it: in g's band (turns of the spiral about c0, each turn a zoom by |rho|), the share
of energy that is self-dissimilar between consecutive turns, as a function of depth.

The picture must be invariant under an exact similarity if M were exactly self-similar, so it is the distance
estimate scaled by the distance to c0: T(c) = exp(-dist(c, M) / (0.02 |c - c0|)), a dendrite drawn with a thickness
proportional to its scale. Escape-time sampling is done directly at the band's points (no pixels).

Controls: the same band with the multiplier turned by 0.3 rad, and a band about a nearby point that is not
Misiurewicz.

    python3 mandel.py          -> results/mandel.json (and pictures)
"""
import base64
import io
import json
import math

import numpy as np
from PIL import Image

import decompose as d

THICK = 0.02


def orbit(c, n):
    z = 0j
    out = []
    for _ in range(n):
        z = z * z + c
        out.append(z)
    return out


def misiurewicz(m, p, guess, iters=60):
    """Newton on f_c^(m+p)(0) - f_c^m(0) = 0 from a guess; returns c and the cycle multiplier, after checking that
    the orbit really is preperiodic with exactly that preperiod and period and the cycle repels."""
    c = complex(guess)
    for _ in range(iters):
        z, dz = 0j, 0j
        zs, dzs = [], []
        for _k in range(m + p):
            dz = 2 * z * dz + 1
            z = z * z + c
            zs.append(z)
            dzs.append(dz)
        F = zs[m + p - 1] - zs[m - 1]
        dF = dzs[m + p - 1] - dzs[m - 1]
        if dF == 0:
            return None
        step = F / dF
        c -= step
        if abs(step) < 1e-15:
            break
    o = orbit(c, m + 3 * p)
    if abs(o[m + p - 1] - o[m - 1]) > 1e-10:
        return None
    for q in range(1, p):  # exact period p
        if abs(o[m + q - 1] - o[m - 1]) < 1e-8:
            return None
    if m > 1 and abs(o[m + p - 2] - o[m - 2]) < 1e-8:  # exact preperiod m
        return None
    rho = 1
    for k in range(p):
        rho *= 2 * o[m - 1 + k]
    if abs(rho) <= 1.0001:
        return None
    return c, rho


def field(C, c0, maxit=6000):
    """exp(-DE / (THICK |c - c0|)) at each parameter c, vectorised; points that never escape count as in M."""
    z = np.zeros_like(C)
    dz = np.zeros_like(C)
    alive = np.ones(C.shape, bool)
    de = np.zeros(C.shape)
    for _ in range(maxit):
        dz[alive] = 2 * z[alive] * dz[alive] + 1
        z[alive] = z[alive] ** 2 + C[alive]
        esc = alive & (np.abs(z) > 1e6)
        if esc.any():
            az = np.abs(z[esc])
            de[esc] = 0.5 * az * np.log(az) / np.abs(dz[esc])
            alive &= ~esc
        if not alive.any():
            break
    return np.exp(-de / (THICK * np.abs(C - c0)))


def turn_dissimilarity(F, turns):
    """For each consecutive pair of turns, the share of their (mean-removed) energy that is self-dissimilar under g:
    the two-turn split P = mean of the two, I - P = half their difference."""
    T = F.reshape(turns, d.NU, d.NV)
    out = []
    for t in range(turns - 1):
        A, B = T[t] - T[t].mean(), T[t + 1] - T[t + 1].mean()
        dis = 0.5 * np.sum((A - B) ** 2)
        tot = np.sum(A * A) + np.sum(B * B)
        out.append(float(dis / tot) if tot > 1e-9 * A.size else None)  # None: no structure in these turns
    return out  # index 0 = outermost pair... see band(): u grows outward, so row 0 is the innermost turn


def strip_png(F, turns, lo=0, hi=1, signed=False):
    """The band unrolled: each turn a tile (u across, around-angle down), innermost on the right."""
    T = F.reshape(turns, d.NU, d.NV)[::-1]
    A = np.concatenate([t.T for t in T], axis=1)  # NV x (NU * turns)
    if signed:
        t = np.clip(A / max(abs(A).max(), 1e-12), -1, 1)
        rgb = np.where(t[..., None] > 0, np.array([236, 235, 230]) * t[..., None] + np.array([10, 12, 14]) * (1 - t[..., None]),
                       np.array([79, 193, 198]) * (-t[..., None]) + np.array([10, 12, 14]) * (1 + t[..., None]))
    else:
        t = np.clip((A - lo) / (hi - lo), 0, 1)
        rgb = np.array([10, 12, 14]) + (np.array([236, 235, 230]) - np.array([10, 12, 14])) * t[..., None]
    im = Image.fromarray(rgb.astype(np.uint8)).resize((A.shape[1] * 2, A.shape[0] // 2), Image.NEAREST)
    buf = io.BytesIO()
    im.save(buf, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def zoom_png(c0, r, px=220):
    y, x = np.mgrid[0:px, 0:px] / (px - 1) * 2 - 1
    C = c0 + r * (x + 1j * y)
    F = field(C, c0 + 1e-30, 3000)
    # plain picture: the distance estimate against the zoom's own scale
    t = np.clip(F, 0, 1)
    rgb = np.array([10, 12, 14]) + (np.array([236, 235, 230]) - np.array([10, 12, 14])) * t[..., None]
    buf = io.BytesIO()
    Image.fromarray(rgb[::-1].astype(np.uint8)).save(buf, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def main():
    d.NU, d.NV = 48, 384
    turns = 7
    seeds = [(1, 2, 0.0 + 1j), (2, 1, -2.0), (3, 1, -1.54), (2, 2, -0.1 + 0.95j), (3, 1, -0.2 + 1.1j), (2, 1, 0.3 + 0.6j),
             (3, 2, -0.77 + 0.14j), (4, 1, 0.35 + 0.1j), (3, 1, -1.8 + 0.0j)]
    pts = []
    for m, p, g in seeds:
        r = misiurewicz(m, p, g)
        if r is None:
            continue
        c0, rho = r
        if any(abs(c0 - q["c0"]) < 1e-9 for q in pts):
            continue
        pts.append({"m": m, "p": p, "c0": c0, "rho": rho})
    print("Misiurewicz points:", [(q["m"], q["p"], round(q["c0"].real, 6), round(q["c0"].imag, 6), round(abs(q["rho"]), 3)) for q in pts])
    R = {"turns": turns, "thick": THICK, "points": []}
    for q in pts:
        c0, rho = q["c0"], q["rho"]
        k = 1 / rho
        a = math.log(abs(rho))
        r_out = 0.05
        u0 = math.log(r_out) - a * turns
        rows = {}
        for label, kk, cc in (("true", k, c0), ("turned", k * np.exp(0.3j), c0), ("off-point", k, c0 + 3e-3 * (1 + 1j))):
            Z = d.band(None, cc, kk, turns, u0)
            F = field(Z, cc)
            rows[label] = turn_dissimilarity(F, turns)
            if label == "true":
                Ftrue = F
        rec = {"m": q["m"], "p": q["p"], "c0": [c0.real, c0.imag], "rho": [abs(rho), float(np.angle(rho))], "dis": rows}
        # decay rate: fit log(dissimilarity) against depth over the pairs (row 0 = innermost pair: reverse to outer->inner)
        dd = np.array([x if x is not None else 0.0 for x in rows["true"][::-1]])
        ok = dd > 1e-12
        if ok.sum() >= 3:
            slope = np.polyfit(np.arange(len(dd))[ok], np.log(dd[ok]), 1)[0]
            rec["decay_per_turn"] = float(math.exp(slope))
        rec["predicted_per_turn"] = float(1 / abs(rho))
        # deep limit: the dissimilar energy should fall by |rho|^2 a turn (Tan Lei's error is O(r) in amplitude)
        t0 = rows["true"]
        rec["inner_ratio"] = float(t0[1] / t0[0]) if t0[0] and t0[1] else None
        rec["predicted_ratio"] = float(abs(rho) ** 2)
        if not R["points"] or abs(c0 - 1j) < 1e-9:
            M = turns
            S = np.tile(Ftrue.reshape(M, d.NU, d.NV).mean(axis=0), (M, 1))
            rec["pics"] = {"band": strip_png(Ftrue, turns), "dis": strip_png(Ftrue - S, turns, signed=True),
                           "zoom": zoom_png(c0, 0.05)}
        R["points"].append(rec)
        print(json.dumps({k2: v for k2, v in rec.items() if k2 != "pics"}), flush=True)
    json.dump(R, open("results/mandel.json", "w"))


if __name__ == "__main__":
    main()
