"""Which law does the deviation follow? Amplitude a = sqrt(dissimilar share) / r against L = ln(1/r):
Julia (Koenigs, a theorem) should give a constant (O(r)); the proposed Mandelbrot mechanism (the cycle's multiplier
drifts with c, compounded over ln(1/r)/ln|rho| turns) gives a growing linearly in L, with slope proportional to
kappa = |rho'(c0)| / (|rho| ln|rho|).

    python3 mandel_law.py      (reads results/mandel_rate.json) -> results/mandel_law.json
"""
import json, math
import numpy as np

FLOOR, RMAX = 1e-10, 1e-3


def cycle_multiplier(c, z0, p):
    z = complex(z0)
    for _ in range(60):
        w, dw = z, 1
        for _k in range(p):
            dw *= 2 * w
            w = w * w + c
        step = (w - z) / (dw - 1)
        z -= step
        if abs(step) < 1e-16:
            break
    rho, w = 1, z
    for _k in range(p):
        rho *= 2 * w
        w = w * w + c
    return rho


def drho(pt):
    c0 = complex(*pt["c"])
    z = 0j
    for _ in range(pt["m"]):
        z = z * z + c0
    h = 1e-7
    r0 = cycle_multiplier(c0, z, pt["p"])
    return (cycle_multiplier(c0 + h, z, pt["p"]) - cycle_multiplier(c0 - h, z, pt["p"])) / (2 * h), r0


def fit(p, key):
    rho = abs(complex(*p["rho"])); T = p["turns"]
    s = np.array([x if x else np.nan for x in p[key]])
    i = np.arange(len(s)); r = 1e-2 * rho ** (-(T - 1.0 - i))
    ok = (s > FLOOR) & ~np.isnan(s) & (r < RMAX)
    if ok.sum() < 3:
        return None
    a, L = np.sqrt(s[ok]) / r[ok], np.log(1 / r[ok])
    lin = np.polyfit(L, a, 1)
    resid_lin = np.sqrt(np.mean((np.polyval(lin, L) - a) ** 2)) / np.mean(a)
    resid_const = np.std(a) / np.mean(a)
    return {"slope": float(lin[0]), "icpt": float(lin[1]), "rel_change": float((a[0] - a[-1]) / a.mean()),
            "resid_lin": float(resid_lin), "resid_const": float(resid_const), "n": int(ok.sum()), "a": a.tolist(), "L": L.tolist()}


if __name__ == "__main__":
    D = json.load(open("results/mandel_rate.json"))["points"]
    out = []
    for p in D:
        dr, r0 = drho(p)
        rho = complex(*p["rho"])
        assert abs(abs(r0) - abs(rho)) < 1e-6 * abs(rho), (r0, rho)
        kappa = abs(dr) / (abs(rho) * math.log(abs(rho)))
        out.append({"m": p["m"], "p": p["p"], "c": p["c"], "rho": abs(rho), "kappa": kappa, "mandel": fit(p, "mandel"), "julia": fit(p, "julia")})
    json.dump(out, open("results/mandel_law.json", "w"))
    for key in ("mandel", "julia"):
        F = [o[key] for o in out if o[key]]
        g = np.array([f["rel_change"] for f in F])
        print(key, "n", len(F), "a grows inward (rel change inner vs outer) median", round(float(np.median(g)), 3),
              "share growing", round(float(np.mean(g > 0.05)), 2), "| lin-fit resid median", round(float(np.median([f["resid_lin"] for f in F])), 3),
              "const resid median", round(float(np.median([f["resid_const"] for f in F])), 3))
    from scipy.stats import spearmanr  # noqa
