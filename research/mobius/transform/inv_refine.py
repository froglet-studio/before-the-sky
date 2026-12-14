"""Tighten a Möbius map found by the scans, by asking that it send the whole picture into itself."""
import json, math, numpy as np
from scipy.optimize import minimize
import transform as T, inversion as I

def mob(x, z):
    q = complex(x[0], x[1]); p = complex(x[2], x[3]); k = math.exp(x[4]) * np.exp(1j * x[5]); w = k * (z - q) / (z - p); return (q - p * w) / (1 - w)
if __name__ == "__main__":
    R = json.load(open("inversion.json")); name = "Apollonian gasket"
    P = json.load(open(T.GEN + "/presets.json"))[name]; maps = [(complex(*m["q"]), complex(*m["p"]), complex(*m["A"])) for m in P["maps"]]
    pic = I.mob_pic(maps); rng = np.random.default_rng(0); pts = pic.pts[np.isfinite(pic.pts)]; small = pts[rng.choice(len(pts), 4000, replace=False)]; mid = pts[rng.choice(len(pts), 30000, replace=False)]
    out = []
    for r in R[name]["rows"]:
        x = np.array([*r["q_found"], *r["p_found"], math.log(r["k_found"][0]), math.radians(r["k_found"][1])]); d = abs(complex(*r["q_found"]) - complex(*r["p_found"]))
        prec = lambda y, lev, pp: float(pic.look(pic.any[lev], mob(y, pp)).mean())
        p0 = prec(x, 2, mid)
        for lev in (5, 4, 3, 2):
            sx = np.vstack([x] + [x + v for v in np.diag([0.004 * pic.side, 0.004 * pic.side, 0.15 * d, 0.15 * d, 0.05, 0.05]) * (1 if lev >= 4 else 0.3)])
            x = minimize(lambda y: -prec(y, lev, small), x, method="Nelder-Mead", options=dict(initial_simplex=sx, maxiter=400, xatol=1e-6, fatol=1e-5)).x
        qt, pt, kt = complex(*r["q"]), complex(*r["p"]), r["k"]
        row = dict(q_err=abs(complex(x[0], x[1]) - qt) / pic.side, p_err=abs(complex(x[2], x[3]) - pt) / abs(qt - pt), k=[math.exp(x[4]), math.degrees(x[5]) % 360], k_true=kt, precision_before=p0, precision_after=prec(x, 2, mid),
                   precision_truth=prec([qt.real, qt.imag, pt.real, pt.imag, math.log(kt[0]), math.radians(kt[1])], 2, mid), p_err_before=r["p_err"])
        out.append(row); print({k: (np.round(v, 4).tolist() if not isinstance(v, float) else round(v, 4)) for k, v in row.items()}, flush=True)
    json.dump(out, open("inv_refine.json", "w"))
