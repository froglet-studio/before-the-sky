"""Blind map recovery: from the picture around a point alone, find the zoom-and-twist that maps it best onto itself.

In log-polar coordinates w = ln(c - c0) = u + i v any spiral similarity about c0 is a shift (a, phi). For every shift
the self-dissimilar energy between the picture and its shifted copy is E1 + E2 - 2 corr(a, phi); corr over phi for one
a is one FFT. The best shift with a above a floor is the recovered map; it is right when exp(a + i phi) is rho (or a
power of rho, which is the same symmetry group).

    python3 mandel_blind.py recover   -> results/mandel_blind.json
    python3 mandel_blind.py locate    -> results/mandel_locate.json (scan centres near known points)
"""
import json, math, sys
from multiprocessing import Pool
import numpy as np
import mandel_rate as mr

R_IN, R_OUT, NUF, NVF = 1e-7, 1e-2, 1400, 256
A_MIN, A_MAX = 0.12, 5.6


def logpolar(c0, julia=None):
    u = np.linspace(math.log(R_IN), math.log(R_OUT), NUF)
    v = 2 * np.pi * np.arange(NVF) / NVF
    U, V = np.meshgrid(u, v, indexing="ij")
    C = c0 + np.exp(U + 1j * V)
    F = mr.mfield(C, c0) if julia is None else mr.jfield(C, julia, c0)
    return u, F


def landscape(u, F):
    du = u[1] - u[0]
    shifts = np.arange(int(A_MIN / du), int(A_MAX / du))
    G = np.fft.fft(F, axis=1)
    out = np.empty((len(shifts), NVF))
    for i, s in enumerate(shifts):
        A, B = F[:-s], F[s:]
        Ga, Gb = G[:-s], G[s:]
        corr = np.real(np.fft.ifft(np.sum(np.conj(Ga) * Gb, axis=0)))  # corr[j] = sum A(u,v) B(u, v + j)
        e1, e2 = np.sum(A * A), np.sum(B * B)
        mu = 0.5 * (e1 + e2) - corr  # sum of (A - B shifted)^2 / 2
        out[i] = mu / (0.5 * (e1 + e2) - (np.sum(A) * np.sum(B)) / A.size)  # share vs mean-removed energy
    return shifts * du, out


def best(a, L, top=3):
    flat = []
    Lc = L.copy()
    for _ in range(top):
        i, j = np.unravel_index(np.argmin(Lc), Lc.shape)
        flat.append((float(a[i]), float(2 * np.pi * j / NVF), float(Lc[i, j])))
        # suppress a neighbourhood
        di = max(2, int(0.08 / (a[1] - a[0])))
        Lc[max(0, i - di):i + di + 1, :] = np.inf
    return flat


def match(a, phi, rho, kmax=8):
    """Is exp(a + i phi) a power rho^k (k = 1..kmax) of the true multiplier? returns (k, error in log space)."""
    lr = complex(math.log(abs(rho)), math.atan2(rho.imag, rho.real))
    errs = []
    for k in range(1, kmax + 1):
        t = k * lr
        dphi = (phi - t.imag + math.pi) % (2 * math.pi) - math.pi
        errs.append((math.hypot(a - t.real, dphi), k))
    e, k = min(errs)
    return k, e


def recover(pt):
    c0, rho = complex(*pt["c"]), complex(*pt["rho"])
    res = {"m": pt["m"], "p": pt["p"], "c": pt["c"], "rho": [abs(rho), math.atan2(rho.imag, rho.real)]}
    for name, jul in (("mandel", None), ("julia", True)):
        if jul:
            z = 0j
            for _ in range(pt["m"]):
                z = z * z + c0
            u, F = logpolar(z, julia=c0)
        else:
            u, F = logpolar(c0)
        a, L = landscape(u, F)
        b = best(a, L)
        k, e = match(b[0][0], b[0][1], rho)
        res[name] = {"best": b, "k": k, "err": e, "ok": e < 0.05}
    print(json.dumps({x: res[x] for x in ("m", "p", "rho")}), res["mandel"]["ok"], res["mandel"]["k"], round(res["mandel"]["err"], 4),
          res["julia"]["ok"], flush=True)
    return res


def score_at(args):
    c, = args
    u, F = logpolar(c)
    a, L = landscape(u, F)
    i, j = np.unravel_index(np.argmin(L), L.shape)
    return float(L[i, j]), float(a[i]), float(2 * np.pi * j / NVF)


def locate(n=11, half=1e-3):
    global R_IN, NUF
    R_IN, NUF = 1e-5, 700
    pts = json.load(open("results/mis_points.json"))
    out = []
    for target in ((0.0, 1.0), (-0.22815549365396182, 1.1151425080399373)):
        c0 = complex(*target)
        offs = np.linspace(-half, half, n)
        jobs = [(c0 + x + 1j * y,) for y in offs for x in offs]
        with Pool(4) as P:
            S = P.map(score_at, jobs, chunksize=4)
        G = np.array([s[0] for s in S]).reshape(n, n)
        i, j = np.unravel_index(np.argmin(G), G.shape)
        others = np.delete(G.ravel(), i * n + j)
        rec = {"c0": target, "half": half, "n": n, "grid": G.tolist(), "best_offset": [float(offs[j]), float(offs[i])],
               "best": float(G[i, j]), "next_best": float(others.min()), "median": float(np.median(G))}
        print(json.dumps({k: rec[k] for k in ("c0", "best_offset", "best", "next_best", "median")}), flush=True)
        out.append(rec)
    json.dump(out, open("results/mandel_locate.json", "w"))


if __name__ == "__main__":
    pts = json.load(open("results/mis_points.json"))
    if sys.argv[1] == "locate":
        locate()
    elif sys.argv[1] == "recover":
        if abs(math.log(1)) or True:
            pass
        sel = [p for p in pts if A_MIN < math.log(abs(complex(*p["rho"]))) < A_MAX / 2]
        with Pool(4) as P:
            R = P.map(recover, sel, chunksize=1)
        json.dump(R, open("results/mandel_blind.json", "w"))
        for n in ("mandel", "julia"):
            ok = [r[n]["ok"] for r in R]
            k1 = [r[n]["ok"] and r[n]["k"] == 1 for r in R]
            print(n, "recovered", sum(ok), "of", len(R), "| as rho itself", sum(k1))
