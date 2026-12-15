"""Deep zoom by perturbation, for z^d + c at a Misiurewicz point c0 (preperiod m, period p).

The reference orbit Z_n of c0 is exactly preperiodic, so it is stored once (m + p values) and extended periodically:
no high-precision arithmetic is needed. A sample c = c0 + delta follows eps_n = z_n(c) - Z_n with
eps_{n+1} = (Z_n + eps_n)^d - Z_n^d + delta, expanded binomially so tiny eps never cancels against Z. The same for the
Julia set about the cycle point (eta, no delta). Radii down to 1e-30 and beyond are then as cheap as 1e-3.

    python3 deep.py check     -> agreement with the double-precision measurement (bar A)
"""
import json, math, sys
from math import comb
import numpy as np
import decompose as d
from mandel import turn_dissimilarity

THICK = 0.02
GREEN = None  # set to alpha = p ln d / ln|rho| for the Green's-function picture


def orbit_ref(c0, deg, m, p):
    """Z_0 .. Z_{m+p-1}, with Z_0 = 0; the cycle is Z_m .. Z_{m+p-1}."""
    Z = [0j]
    for _ in range(m + p - 1):
        Z.append(Z[-1] ** deg + c0)
    return Z


def zref(Z, n, m, p):
    return Z[n] if n < m + p else Z[m + (n - m) % p]


def poly_step(Zn, e, deg):
    """(Zn + e)^deg - Zn^deg without cancellation."""
    out = np.zeros_like(e)
    ep = np.ones_like(e)
    for j in range(1, deg + 1):
        ep = ep * e
        out += comb(deg, j) * Zn ** (deg - j) * ep
    return out


def deep_field(delta, Z, deg, m, p, julia=False, maxit=40000, R=1e40):
    """Scale-normalised distance-estimate picture at c0 + delta (Mandelbrot), or at cycle point + delta (Julia)."""
    shape = delta.shape
    dl = delta.ravel().copy()
    e = np.zeros_like(dl) if not julia else dl.copy()
    dz = np.zeros_like(dl) if not julia else np.ones_like(dl)
    n0 = 0 if not julia else m  # Julia orbit starts at the cycle point Z_m
    alive = np.ones(dl.shape, bool)
    de = np.zeros(dl.shape)
    lg = np.full(dl.shape, -np.inf)  # log of the Green's function, ln ln|z| - n ln d
    idx = np.arange(dl.size)
    for it in range(maxit):
        n = n0 + it
        Zn = zref(Z, n, m, p)
        Zn1 = zref(Z, n + 1, m, p)
        ea, da = e[idx], dz[idx]
        z = Zn + ea
        da = deg * z ** (deg - 1) * da + (0 if julia else 1)
        ea = poly_step(Zn, ea, deg) + (0 if julia else dl[idx])
        e[idx], dz[idx] = ea, da
        zz = Zn1 + ea
        esc = np.abs(zz) > R
        if esc.any():
            az = np.abs(zz[esc])
            de[idx[esc]] = az * np.log(az) / (deg * np.abs(da[esc]))
            lg[idx[esc]] = np.log(np.log(az)) - (it + 1) * math.log(deg)
            idx = idx[~esc]
        if idx.size == 0:
            break
    if GREEN is not None:  # derivative-free picture: Green's function over its own scaling |delta|^alpha
        alpha = GREEN
        x = lg - alpha * np.log(np.abs(dl))
        x = x - np.median(x[np.isfinite(x)])
        return np.exp(-np.exp(x)).reshape(shape)
    # distance estimate for degree d: |z| ln|z| / |dz| (the factor 1/2 for d = 2 is a constant and cancels in shares)
    return np.exp(-de / (THICK * np.abs(dl))).reshape(shape)


def multiplier(Z, deg, m, p):
    r = 1
    for k in range(p):
        r *= deg * Z[m + k] ** (deg - 1)
    return r


def shares(c0, deg, m, p, r_out, r_in, julia=False, twist=0.0, NU=40, NV=256, transform=None, T=None):
    """Neighbouring-turn dissimilarity from r_out down to r_in; index 0 = innermost pair. transform(delta) -> delta
    lets a coordinate correction be applied before sampling."""
    d.NU, d.NV = NU, NV
    Z = orbit_ref(c0, deg, m, p)
    rho = multiplier(Z, deg, m, p)
    a = math.log(abs(rho))
    T = T or max(3, int(math.floor(math.log(r_out / r_in) / a)))
    k = np.exp(1j * twist) / rho
    u0 = math.log(r_out) - a * T
    D = d.band(None, 0j, k, T, u0)  # delta values
    S = D if transform is None else transform(D)
    F = deep_field(S, Z, deg, m, p, julia=julia)
    # normalise by |D| (the band's own radius), so the picture is drawn in the band's coordinates
    if transform is not None:
        F = F ** (np.abs(S) / np.abs(D))
    return T, rho, turn_dissimilarity(F, T)


def amp_fit(seq, rho, T, r_out, floor=1e-20, rmax=1e-3):
    """amplitude sqrt(share)/r against L = ln(1/r); index 0 = innermost pair."""
    s = np.array([x if x else np.nan for x in seq])
    i = np.arange(len(s)); r = r_out * abs(rho) ** (-(T - 1.0 - i))
    floor = max(floor, 300 * np.nanmin(s))  # adaptive: stay well above this point's own noise plateau
    ok = (s > floor) & ~np.isnan(s) & (r < rmax)
    if ok.sum() < 3:
        return None
    a, L = np.sqrt(s[ok]) / r[ok], np.log(1 / r[ok])
    lin = np.polyfit(L, a, 1)
    return {"a": a.tolist(), "L": L.tolist(), "slope": float(lin[0]), "icpt": float(lin[1]),
            "growth": float((a[0] - a[-1]) / a[-1]),
            "resid_lin": float(np.sqrt(np.mean((np.polyval(lin, L) - a) ** 2)) / np.mean(a)),
            "resid_const": float(np.std(a) / np.mean(a))}


def set_picture(kind, deg, p, rho):
    global GREEN
    GREEN = p * math.log(deg) / math.log(abs(rho)) if kind == "green" else None


def deep_point(args):
    pt, deg, r_in, tmax, kind = args
    c0 = complex(*pt["c"]); m, p = pt["m"], pt["p"]
    Z = orbit_ref(c0, deg, m, p); rho = multiplier(Z, deg, m, p)
    set_picture(kind, deg, p, rho)
    T = int(min(tmax, max(3, math.floor(math.log(1e-2 / r_in) / math.log(abs(rho))))))
    rec = {"m": m, "p": p, "c": pt["c"], "deg": deg, "rho": [rho.real, rho.imag], "T": T}
    for name, jul in (("mandel", False), ("julia", True)):
        _, _, s = shares(c0, deg, m, p, 1e-2, None, julia=jul, NU=24, NV=192, T=T)
        rec[name] = s
        rec[name + "_fit"] = amp_fit(s, rho, T, 1e-2)
    return rec


def run_deep(pts, deg, out, r_in=1e-30, tmax=60, kind=None):
    from multiprocessing import Pool
    with Pool(4) as P:
        R = P.map(deep_point, [(p, deg, r_in, tmax, kind) for p in pts], chunksize=1)
    json.dump(R, open(out, "w"))
    for name in ("mandel", "julia"):
        F = [r[name + "_fit"] for r in R if r[name + "_fit"]]
        g = np.array([f["growth"] for f in F])
        print(deg, name, "n", len(F), "growth median", round(float(np.median(g)), 3), "share growing >10%", round(float(np.mean(g > 0.1)), 2),
              "resid lin", round(float(np.median([f["resid_lin"] for f in F])), 3), "const", round(float(np.median([f["resid_const"] for f in F])), 3))
    return R


if __name__ == "__main__":
    if sys.argv[1] == "check":
        pts = json.load(open("results/mandel_rate.json"))["points"]
        worst = 0
        for pt in pts[:12]:
            c0 = complex(*pt["c"])
            T0 = pt["turns"]
            rho = abs(complex(*pt["rho"]))
            r_in = 1e-2 / rho ** T0
            T, _, sm = shares(c0, 2, pt["m"], pt["p"], 1e-2, r_in, T=T0)
            ok = [(a, b) for a, b in zip(sm, pt["mandel"]) if a and b and b > 1e-9]
            err = max(abs(a / b - 1) for a, b in ok) if ok else None
            worst = max(worst, err or 0)
            print(pt["m"], pt["p"], T, T0, "max rel diff vs double", None if err is None else round(err, 4), flush=True)
        print("worst", worst)
    elif sys.argv[1] == "deep":
        pts = json.load(open("results/mis_points.json"))
        run_deep(pts, 2, "results/deep_rate.json")


def drho_dc(c0, deg, m, p, h=1e-7):
    """Derivative of the continued cycle's multiplier with respect to c."""
    Z = orbit_ref(c0, deg, m, p)
    def mult(c):
        z = Z[m]
        for _ in range(80):
            w, dw = z, 1
            for _k in range(p):
                dw *= deg * w ** (deg - 1); w = w ** deg + c
            step = (w - z) / (dw - 1); z -= step
            if abs(step) < 1e-17:
                break
        r, w = 1, z
        for _k in range(p):
            r *= deg * w ** (deg - 1); w = w ** deg + c
        return r
    return (mult(c0 + h) - mult(c0 - h)) / (2 * h), mult(c0)


def corrected_shares(c0, deg, m, p, T, sign=1.0, NU=24, NV=192):
    """Sample M at delta = delta' exp(-sign k delta' rho'/rho), k = ln(1/|delta'|)/ln|rho|: the predicted drift undone.
    The distance estimate is carried into delta' coordinates by the map's local stretch."""
    d.NU, d.NV = NU, NV
    Z = orbit_ref(c0, deg, m, p); rho = multiplier(Z, deg, m, p)
    dr, _ = drho_dc(c0, deg, m, p)
    a = math.log(abs(rho))
    u0 = math.log(1e-2) - a * T
    D = d.band(None, 0j, 1 / rho, T, u0)
    k = np.log(1 / np.abs(D)) / a
    X = -sign * k * D * dr / rho
    S = D * np.exp(X)
    J = np.abs(np.exp(X) * (1 + X))
    FS = deep_field(S, Z, deg, m, p)
    if GREEN is not None:
        x = np.log(-np.log(np.clip(FS, 1e-300, 1 - 1e-16))) + GREEN * (np.log(np.abs(S)) - np.log(np.abs(D)))
        F = np.exp(-np.exp(x))
    else:
        de = -np.log(np.clip(FS, 1e-300, 1)) * THICK * np.abs(S)
        F = np.exp(-(de / J) / (THICK * np.abs(D)))
    return turn_dissimilarity(F, T), rho, dr


def corr_point(args):
    pt, deg, T = args[:3]
    kind = args[3] if len(args) > 3 else None
    c0 = complex(*pt["c"]); m, p = pt["m"], pt["p"]
    set_picture(kind, deg, p, multiplier(orbit_ref(c0, deg, m, p), deg, m, p))
    rec = {"m": m, "p": p, "c": pt["c"], "T": T}
    for name, sg in (("corrected", 1.0), ("wrong_sign", -1.0)):
        s, rho, dr = corrected_shares(c0, deg, m, p, T, sign=sg)
        rec[name] = s; rec[name + "_fit"] = amp_fit(s, rho, T, 1e-2)
    rec["drho"] = [dr.real, dr.imag]
    return rec


def run_corr(rate_file, deg, out, kind=None):
    from multiprocessing import Pool
    R = json.load(open(rate_file))
    with Pool(4) as P:
        C = P.map(corr_point, [({"c": r["c"], "m": r["m"], "p": r["p"]}, deg, r["T"], kind) for r in R], chunksize=1)
    json.dump(C, open(out, "w"))
    g = {k: [] for k in ("raw", "corrected", "wrong_sign", "julia")}
    for r, c in zip(R, C):
        if not (r["mandel_fit"] and c["corrected_fit"] and c["wrong_sign_fit"] and r["julia_fit"]):
            continue
        g["raw"].append(r["mandel_fit"]["growth"]); g["corrected"].append(c["corrected_fit"]["growth"])
        g["wrong_sign"].append(c["wrong_sign_fit"]["growth"]); g["julia"].append(r["julia_fit"]["growth"])
    for k, v in g.items():
        v = np.array(v)
        print(deg, k, "n", len(v), "growth median", round(float(np.median(v)), 3), "share under 15%", round(float(np.mean(np.abs(v) < 0.15)), 2))
    return C


def mis_newton(deg, m, p, guess, iters=80):
    c = complex(guess)
    for _ in range(iters):
        z, dz = 0j, 0j
        zs, dzs = [], []
        for _k in range(m + p):
            dz = deg * z ** (deg - 1) * dz + 1
            z = z ** deg + c
            zs.append(z); dzs.append(dz)
        F = zs[m + p - 1] - zs[m - 1]; dF = dzs[m + p - 1] - dzs[m - 1]
        if dF == 0 or not np.isfinite(abs(F)):
            return None
        step = F / dF; c -= step
        if abs(step) < 1e-15:
            break
    Z = orbit_ref(c, deg, m, p)
    z = 0j; o = []
    for _ in range(m + 2 * p):
        z = z ** deg + c; o.append(z)
    if not all(np.isfinite(abs(x)) for x in o) or abs(o[m + p - 1] - o[m - 1]) > 1e-10:
        return None
    if any(abs(o[m + q - 1] - o[m - 1]) < 1e-8 for q in range(1, p)):
        return None
    if m > 1 and abs(o[m + p - 2] - o[m - 2]) < 1e-8:
        return None
    rho = multiplier(Z, deg, m, p)
    if abs(rho) <= 1.0001 or abs(c) < 1e-9:
        return None
    return c, rho


def enumerate_deg(deg, nmax):
    ys, xs = np.mgrid[-1.6:1.6:121j, -1.6:1.6:121j]
    seeds = (xs + 1j * ys).ravel()
    pts = []
    for n in range(3, nmax + 1):
        for p in range(1, n - 1):
            m = n - p
            found = []
            for g in seeds:
                try:
                    r = mis_newton(deg, m, p, g)
                except (OverflowError, ZeroDivisionError):
                    r = None
                if r is None:
                    continue
                c, rho = r
                # keep one representative per symmetry class: arg c in [0, pi/(deg-1)] (the set has (deg-1)-fold symmetry and conjugation)
                if any(abs(c - q) < 1e-9 for q, _ in found):
                    continue
                found.append((c, rho))
            sector = [(c, rho) for c, rho in found if -1e-9 <= math.atan2(c.imag, c.real) <= math.pi / (deg - 1) + 1e-9]
            for c, rho in sector:
                pts.append({"m": m, "p": p, "c": [c.real, c.imag], "rho": [rho.real, rho.imag]})
            print(deg, m, p, len(found), len(sector), flush=True)
    return pts
