"""The bimodal dial, and recovering eigen data from a fractal alone.

DIAL. Start at a Fuchsian group (traces 3, 3, 3: its limit set is an exact circle, dimension 1) and turn one
multiplier off the real line: ta = 3 + i s. The limit set stays a Jordan curve (quasi-Fuchsian) but wrinkles. For each
s: box dimension, and the largest departure from the best-fit circle relative to its radius. The design rule wants
every shape either exact (s = 0, a circle: perfect geometry) or strikingly fractal; the dial says where the uncanny
band (a circle with a faint wobble) sits.

INVERSE. Draw a quasi-Fuchsian group at random (ta, tb near 3 with imaginary parts up to 0.5), move it by a random
similarity, and keep only its limit points. From those points alone, fit the 8 numbers (ta, tb, a complex scale and a
complex shift) by Nelder-Mead on the chamfer distance, from 6 starts. Success: chamfer under 1% of the curve's RMS
radius. Then read the generators' eigen data (fixed points, multipliers) off the fitted group and compare with the
truth, and count how many Fourier numbers the same curve needs for the same chamfer.

    python3 dial.py dial        -> results/dial.json
    python3 dial.py inverse N   -> results/inverse.json
"""
import json
import math
import os
import sys
import time

import numpy as np

import curves as cv
import mobius as mb

C = np.array([[0, 1], [1, -10]], complex)
Ci = np.linalg.inv(C)


def group(ta, tb):
    a, b = mb.grandma(complex(ta), complex(tb), plus=False)
    return mb.norm(a), mb.norm(b)


def points(ta, tb, eps, max_leaves=2_000_000, max_depth=150):
    a, b = group(ta, tb)
    P = mb.limit_points(mb.group_gens(mb.norm(C @ a @ Ci), mb.norm(C @ b @ Ci)), eps=eps, max_leaves=max_leaves,
                        max_depth=max_depth)
    return P[np.isfinite(P)]


def circle_dev(P):
    A = np.c_[P.real, P.imag, np.ones(len(P))]
    sol = np.linalg.lstsq(A, -(np.abs(P) ** 2), rcond=None)[0]
    c = -(sol[0] + 1j * sol[1]) / 2
    r = math.sqrt(max(abs(c) ** 2 - sol[2], 1e-12))
    return float(np.max(np.abs(np.abs(P - c) - r)) / r)


def dial():
    R = []
    for s in [0, 0.02, 0.05, 0.1, 0.15, 0.2, 0.3, 0.4, 0.5, 0.6, 0.8, 1.0, 1.2, 1.4, 1.6, 1.8, 1.99, 2.2, 2.4, 2.6, 2.7, 2.8]:
        t = time.time()
        P = points(3 + 1j * s, 3, 1e-6 if s < 1.5 else 1e-5)
        d, _ = mb.box_dimension(P, scales=[2 ** -x for x in np.arange(4, 9.01, 0.5)])
        dev = circle_dev(P)
        R.append({"s": s, "dim": d, "circle_dev": dev, "points": int(len(P))})
        print(json.dumps(R[-1]), round(time.time() - t, 1), flush=True)
    json.dump(R, open("results/dial.json", "w"), indent=1)


def sim(P, sc, sh):
    return P * sc + sh


def inverse(n, regimes=("wobbly", "fractal"), seed=42, tag=""):
    """n targets in each regime: 'wobbly' (Im tr a, Im tr b up to 0.5) and 'fractal' (Im tr a from 1.8 to 2.5)."""
    rng = np.random.default_rng(seed)
    R = []
    for regime in regimes:
        for i in range(n):
            if regime == "wobbly":
                ta = 3 + rng.uniform(-0.3, 0.3) + 1j * rng.uniform(-0.5, 0.5)
            else:
                ta = 3 + rng.uniform(-0.1, 0.1) + 1j * rng.uniform(1.8, 2.5)
            tb = 3 + rng.uniform(-0.3, 0.3) + 1j * rng.uniform(-0.3, 0.3)
            sc = rng.uniform(0.5, 2) * np.exp(1j * rng.uniform(0, 2 * math.pi))
            sh = complex(*rng.normal(0, 1, 2))
            T = sim(points(ta, tb, 1e-5), sc, sh)
            ctr = T.mean()
            rms = math.sqrt(np.mean(np.abs(T - ctr) ** 2))
            Ts = T[rng.choice(len(T), 2000, replace=False)]

            def f(x):
                try:
                    P = points(complex(x[0], x[1]), complex(x[2], x[3]), 1e-3, max_leaves=20_000, max_depth=40)
                except Exception:
                    return 9.0
                if len(P) < 50 or len(P) > 200000 or not np.all(np.isfinite(P)):
                    return 9.0
                P = sim(P, complex(x[4], x[5]), complex(x[6], x[7]))
                if len(P) > 2000:
                    P = P[:: len(P) // 2000 + 1]
                return cv.chamfer(Ts, P) / rms

            t0 = time.time()
            best = (9.0, None)
            for st in range(int(os.environ.get('STARTS', 8))):
                im = rng.uniform(0, 2.6) * rng.choice([-1, 1])
                g = (3 + rng.uniform(-0.3, 0.3), im, 3 + rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3))
                P0 = points(complex(g[0], g[1]), complex(g[2], g[3]), 1e-3)
                if len(P0) < 50 or len(P0) > 200000:
                    continue
                r0 = math.sqrt(np.mean(np.abs(P0 - P0.mean()) ** 2))
                s0 = rms / r0 * np.exp(1j * rng.uniform(0, 2 * math.pi))
                h0 = ctr - s0 * P0.mean()
                x0 = np.array([*g, s0.real, s0.imag, h0.real, h0.imag])
                x, v = cv.nelder_mead(f, x0, int(os.environ.get('NM', 60)), step=0.15)
                x, v = cv.nelder_mead(f, x, int(os.environ.get('NM', 60)) // 2, step=0.02)
                if v < best[0]:
                    best = (v, x)
            v, x = best
            fta, ftb = complex(x[0], x[1]), complex(x[2], x[3])
            kk = lambda g: min(abs(mb.eigen(g)[1]), 1 / abs(mb.eigen(g)[1]))
            # the plainest general codec for the same set: store sample points (2 numbers each)
            need = None
            perm = rng.permutation(len(T))
            for npts in [8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192]:
                if cv.chamfer(Ts, T[perm[:npts]]) / rms <= max(v, 0.002):
                    need = 2 * npts
                    break
            row = {"regime": regime, "i": i, "true": [ta.real, ta.imag, tb.real, tb.imag], "fit": x[:4].tolist(),
                   "chamfer": v, "ok": bool(v < 0.01), "trace_err": abs(fta - ta) + abs(ftb - tb),
                   "true_multipliers": [kk(g) for g in group(ta, tb)], "fit_multipliers": [kk(g) for g in group(fta, ftb)],
                   "points_numbers_for_same_error": need, "seconds": time.time() - t0}
            R.append(row)
            print(json.dumps(row), flush=True)
    json.dump(R, open(f"results/inverse{tag}.json", "w"), indent=1)


if __name__ == "__main__":
    if sys.argv[1] == "dial":
        dial()
    else:
        regs = tuple(sys.argv[3].split(",")) if len(sys.argv) > 3 else ("wobbly", "fractal")
        inverse(int(sys.argv[2]), regs, int(sys.argv[4]) if len(sys.argv) > 4 else 42, sys.argv[5] if len(sys.argv) > 5 else "")
