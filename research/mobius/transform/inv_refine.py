"""Tighten a Möbius map found by the scans, by asking that it send the whole picture into itself."""
import json, math, numpy as np
from scipy.optimize import minimize
import transform as T, inversion as I

def word_picture(maps, frame, n=2048, cap=4000000, keep=256):
    """The set left unchanged by Möbius maps (q, p, k), drawn without a random walk: every word of maps until its image is a cell."""
    x0, y0, side = frame; G = []
    for q, p, k in maps: G.append(np.array([[q - p * k, p * k * q - p * q], [1 - k, k * q - p]]))
    G = np.array(G); Q = np.array([m[0] for m in maps]); W = G.copy(); out = np.zeros((n, n), bool); px = side / n
    for depth in range(400):
        if not len(W): break
        Z = (W[:, 0, 0, None] * Q + W[:, 0, 1, None]) / (W[:, 1, 0, None] * Q + W[:, 1, 1, None])  # images of the fixed points
        ext = np.maximum(Z.real.max(1) - Z.real.min(1), Z.imag.max(1) - Z.imag.min(1)); leaf = ~(ext > 0.6 * px) | ~np.isfinite(ext)
        z = Z[leaf].ravel(); z = z[np.isfinite(z)]; ix = np.floor((z.real - x0) / px).astype(np.int64); iy = np.floor((z.imag - y0) / px).astype(np.int64); ok = (ix >= 0) & (ix < n) & (iy >= 0) & (iy < n); out[iy[ok], ix[ok]] = True
        W = W[~leaf]
        if len(W) * len(G) > cap: W = W[:cap // len(G)]
        W = np.einsum("nij,mjk->nmik", W, G).reshape(-1, 2, 2); W /= np.sqrt(W[:, 0, 0] * W[:, 1, 1] - W[:, 0, 1] * W[:, 1, 0])[:, None, None]
    # drawn 8 times finer than it is scored: a leaf is the image of the three fixed points, and in a thin cusp the copy reaches further than they do
    f = n // keep; return out.reshape(keep, f, keep, f).any((1, 3))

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
        row["x"] = [float(v) for v in x]
    frame = [pic.x0, pic.y0, pic.side]
    found = [(complex(o["x"][0], o["x"][1]), complex(o["x"][2], o["x"][3]), math.exp(o["x"][4]) * np.exp(1j * o["x"][5])) for o in out]
    a = word_picture(maps, frame); b = word_picture(found, frame); match = T.f1(b, a); print("rebuild match at 256", match)
    a5 = word_picture(maps, frame, keep=512); b5 = word_picture(found, frame, keep=512); match5 = T.f1(b5, a5); print("rebuild match at 512", match5)
    json.dump(dict(rows=out, match=match, match_fine=match5, orig_png=T.png(a5), inv_png=T.png(b5)), open("inv_refine.json", "w"))
