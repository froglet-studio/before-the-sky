"""The rate law at scale: for every Misiurewicz point found by mis_enum.py, the self-dissimilar energy between
neighbouring turns of its map, deep in, against |rho|^2. Calibration: the same measurement on the point's own Julia
set about its repelling cycle point z_m, where Koenigs linearisation makes the O(r) error (so |rho|^2) a theorem.

    python3 mandel_rate.py        -> results/mandel_rate.json
"""
import json, math, sys
from multiprocessing import Pool
import numpy as np
import decompose as d
from mandel import turn_dissimilarity, THICK

d.NU, d.NV = 40, 256
R_OUT, R_MIN, TMAX, FLOOR = 1e-2, 1e-8, 10, 1e-10  # below R_MIN double precision in c - c0 adds a noise floor


def mfield(C, c0, maxit=8000):
    z = np.zeros_like(C); dz = np.zeros_like(C); alive = np.ones(C.shape, bool); de = np.zeros(C.shape)
    for _ in range(maxit):
        dz[alive] = 2 * z[alive] * dz[alive] + 1
        z[alive] = z[alive] ** 2 + C[alive]
        esc = alive & (np.abs(z) > 1e6)
        if esc.any():
            az = np.abs(z[esc]); de[esc] = 0.5 * az * np.log(az) / np.abs(dz[esc]); alive &= ~esc
        if not alive.any():
            break
    return np.exp(-de / (THICK * np.abs(C - c0)))


def jfield(Z0, c, zs, maxit=8000):
    z = Z0.copy(); dz = np.ones_like(Z0); alive = np.ones(Z0.shape, bool); de = np.zeros(Z0.shape)
    for _ in range(maxit):
        dz[alive] = 2 * z[alive] * dz[alive]
        z[alive] = z[alive] ** 2 + c
        esc = alive & (np.abs(z) > 1e6)
        if esc.any():
            az = np.abs(z[esc]); de[esc] = 0.5 * az * np.log(az) / np.abs(dz[esc]); alive &= ~esc
        if not alive.any():
            break
    return np.exp(-de / (THICK * np.abs(Z0 - zs)))


def run(pt, twist=0.0):
    c0 = complex(*pt["c"]); rho = complex(*pt["rho"])
    if pt["c"][1] == 0 and abs(rho.imag) < 1e-12:
        rho = complex(rho.real, 0)
    a = math.log(abs(rho))
    T = int(min(TMAX, max(3, math.floor(math.log(R_OUT / R_MIN) / a))))
    k = np.exp(1j * twist) / rho
    u0 = math.log(R_OUT) - a * T
    out = {}
    Zm = d.band(None, c0, k, T, u0)
    out["mandel"] = turn_dissimilarity(mfield(Zm, c0), T)
    z = 0j
    for _ in range(pt["m"]):
        z = z * z + c0
    Zj = d.band(None, z, k, T, u0)
    out["julia"] = turn_dissimilarity(jfield(Zj, c0, z), T)
    return T, out


def deep_ratio(seq):
    """seq[0] = innermost pair. Geometric mean of the two deepest consecutive ratios, outer/inner."""
    ok = [i for i in range(len(seq) - 1) if seq[i] and seq[i + 1] and seq[i] > FLOOR]
    r = [seq[i + 1] / seq[i] for i in ok[:2]]
    return float(np.exp(np.mean(np.log(r)))) if r else None


def work(pt):
    T, o = run(pt)
    rec = dict(pt, turns=T, mandel=o["mandel"], julia=o["julia"], pred=abs(complex(*pt["rho"])) ** 2,
               mratio=deep_ratio(o["mandel"]), jratio=deep_ratio(o["julia"]))
    if pt.get("control"):
        _, oc = run(pt, twist=0.3)
        rec["twisted"] = oc["mandel"]
    print(json.dumps({k: rec[k] for k in ("m", "p", "c", "turns", "pred", "mratio", "jratio")}), flush=True)
    return rec


if __name__ == "__main__":
    pts = json.load(open("results/mis_points.json"))
    for i, p in enumerate(pts):
        p["control"] = i % 5 == 0
    with Pool(4) as pool:
        recs = pool.map(work, pts, chunksize=1)
    json.dump({"R_OUT": R_OUT, "R_MIN": R_MIN, "NU": d.NU, "NV": d.NV, "points": recs}, open("results/mandel_rate.json", "w"))
