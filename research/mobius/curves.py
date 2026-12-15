"""Outlines from single-map eigen primitives: loxodromic arcs against Fourier and simpler splines.

The flow of one Möbius map with fixed points p, q carries a point along a loxodrome: in the coordinate
S(z) = (z - q)/(z - p) it is S(z0) e^(t log k), a log spiral. Its special cases are the circle arc (k real, through
p and q) and the straight line. A closed outline is a chain of such arcs between knots: each piece costs its knot
(2 numbers) and its two fixed points (4 numbers); k is fixed by the knots, up to a whole number of turns.

Compared at an equal count of numbers B:
    fourier     the B/2 lowest complex Fourier coefficients of the outline traced at constant speed
    polyline    B/2 knots joined by straight lines
    arcs        B/3 knots joined by circle arcs (1 bulge number each)
    lox         B/6 knots joined by loxodromic arcs (4 eigen numbers each)
Knots follow one rule for every spline: the sharpest corners first, then halving the longest piece. Error: symmetric mean distance
(chamfer) between dense samples, relative to the outline's RMS radius.

Targets: 30 creatures (the eigen body-plan corpus, 3 seeds of 10 plans), 6 shells (a log spiral whorl section, the
real growth law), 6 coastlines (the zero contour of Landfall crops), 6 quasi-Fuchsian limit curves (fractal curves
made by two Möbius maps).

    python3 curves.py            -> results/curves.json
"""
import json
import math
import sys

import numpy as np

import mobius as mb


def resample(P, n):
    """Closed polyline P (complex) -> n points at equal arc length."""
    Q = np.concatenate([P, P[:1]])
    seg = np.abs(np.diff(Q))
    s = np.concatenate([[0], np.cumsum(seg)])
    t = np.linspace(0, s[-1], n, endpoint=False)
    return np.interp(t, s, Q.real) + 1j * np.interp(t, s, Q.imag)


def normalise(P):
    P = P - P.mean()
    return P / math.sqrt(np.mean(np.abs(P) ** 2))


def chamfer(A, B):
    """Symmetric mean nearest distance between two dense point sets (complex)."""
    d = np.abs(A[:, None] - B[None, :])
    return 0.5 * (d.min(axis=1).mean() + d.min(axis=0).mean())


# ------------------------------------------------------------------ codecs
def fourier(P, B, m=1024):
    """Keep the B/2 lowest complex harmonics (0, +1, -1, +2, ...)."""
    P = resample(P, m)
    F = np.fft.fft(P)
    nk = max(B // 2, 1)
    order = [0]
    k = 1
    while len(order) < nk:
        order += [k, -k]
        k += 1
    G = np.zeros_like(F)
    for o in order[:nk]:
        G[o % m] = F[o % m]
    return np.fft.ifft(G)


def knots(P, n, m=1024):
    """n knots, the same rule for every spline: first the sharpest corners (turning over a short window above 35
    degrees, at most n/2 of them, kept 8 samples apart), then the longest remaining piece is halved until n."""
    Pm = resample(P, m)
    d = np.diff(np.concatenate([Pm, Pm[:1]]))
    turn = np.angle(np.roll(d, -3) / np.roll(d, 3))  # turning across +-3 samples
    order = np.argsort(-np.abs(turn))
    idx = []
    for i in order:
        if abs(turn[i]) < math.radians(35) or len(idx) >= n // 2:
            break
        if all(min(abs(i - j), m - abs(i - j)) > 8 for j in idx):
            idx.append(int(i))
    if not idx:
        idx = [0]
    while len(idx) < n:
        idx.sort()
        gaps = [((idx[(k + 1) % len(idx)] - idx[k]) % m or m, k) for k in range(len(idx))]
        g, k = max(gaps)
        idx.append((idx[k] + g // 2) % m)
    idx.sort()
    return Pm, np.array(idx)


def polyline(P, B):
    Pm, idx = knots(P, max(B // 2, 3))
    K = Pm[idx]
    return resample(K, 1024)


def arc_points(a, b, bulge, n=48):
    """Circle arc from a to b; bulge = signed sagitta / half chord (0 = straight)."""
    if abs(bulge) < 1e-6:
        return a + (b - a) * np.linspace(0, 1, n)
    th = 4 * math.atan(bulge)  # included angle
    c = b - a
    # centre: perpendicular bisector at distance from midpoint
    mid = (a + b) / 2
    h = abs(c) / 2 / math.tan(th / 2)
    ctr = mid + 1j * c / abs(c) * h
    r0 = a - ctr
    return ctr + r0 * np.exp(-1j * th * np.linspace(0, 1, n))


def lox_points(a, b, u, q, n=48, turns=0, seg=None):
    """Loxodromic arc from a to b about fixed points p = 1/u and q (u = 0: p at infinity, a log spiral about q)."""
    if abs(u) < 1e-12:
        Sa, Sb = a - q, b - q
    else:
        p = 1 / u
        Sa, Sb = (a - q) / (a - p), (b - q) / (b - p)
    if seg is not None:  # whole turns: follow the target sub-arc's own winding in the S coordinate
        Ss = (seg - q) if abs(u) < 1e-12 else (seg - q) / (seg - 1 / u)
        tot = np.sum(np.angle(Ss[1:] / Ss[:-1]))
        turns = round((tot - np.angle(Sb / Sa)) / (2 * math.pi))
    L = np.log(Sb / Sa) + 2j * math.pi * turns
    S = Sa * np.exp(L * np.linspace(0, 1, n))
    if abs(u) < 1e-12:
        return S + q
    p = 1 / u
    return (q - S * p) / (1 - S)  # invert S: z = (q - S p)/(1 - S)


def fit_piece(seg, make, x0s, iters=60):
    """Least-squares fit of one piece's free numbers to the target sub-arc seg (one-sided + reverse chamfer),
    by Nelder-Mead from several starts (numpy only)."""
    best = (1e9, None)

    def f(x):
        try:
            C = make(x)
        except (ZeroDivisionError, FloatingPointError, ValueError):
            return 1e9
        if not np.all(np.isfinite(C)):
            return 1e9
        return chamfer(seg, C)

    for x0 in x0s:
        x, v = nelder_mead(f, np.array(x0, float), iters)
        if v < best[0]:
            best = (v, x)
    return best


def nelder_mead(f, x0, iters, step=0.15):
    n = len(x0)
    S = [x0] + [x0 + step * np.eye(n)[i] * max(1.0, abs(x0[i])) for i in range(n)]
    V = [f(s) for s in S]
    for _ in range(iters * n):
        o = np.argsort(V)
        S = [S[i] for i in o]
        V = [V[i] for i in o]
        c = np.mean(S[:-1], axis=0)
        xr = c + (c - S[-1])
        vr = f(xr)
        if vr < V[0]:
            xe = c + 2 * (c - S[-1])
            ve = f(xe)
            S[-1], V[-1] = (xe, ve) if ve < vr else (xr, vr)
        elif vr < V[-2]:
            S[-1], V[-1] = xr, vr
        else:
            xc = c + 0.5 * (S[-1] - c)
            vc = f(xc)
            if vc < V[-1]:
                S[-1], V[-1] = xc, vc
            else:
                S = [S[0]] + [S[0] + 0.5 * (s - S[0]) for s in S[1:]]
                V = [V[0]] + [f(s) for s in S[1:]]
    i = int(np.argmin(V))
    return S[i], V[i]


def spline(P, B, kind):
    per = {"arcs": 3, "lox": 6}[kind]
    n = max(B // per, 3)
    Pm, idx = knots(P, n)
    out = []
    params = []
    for i in range(n):
        a, b = Pm[idx[i]], Pm[idx[(i + 1) % n]]
        j0, j1 = idx[i], idx[(i + 1) % n] if i + 1 < n else len(Pm)
        seg = Pm[j0 : j1 + 1] if i + 1 < n else np.concatenate([Pm[j0:], Pm[:1]])
        if kind == "arcs":
            v, x = fit_piece(seg, lambda x: arc_points(a, b, x[0]), [[0.0], [0.3], [-0.3]], iters=40)
            out.append(arc_points(a, b, x[0]))
            params.append(x.tolist())
        else:
            mid = seg[len(seg) // 2]
            # starts: a gentle circle through a and b (p, q off the chord), a spiral about the sub-arc's centre
            ch = b - a
            starts = [[0.0, 0.0, (mid + 1j * ch).real, (mid + 1j * ch).imag],
                      [0.0, 0.0, (mid - 1j * ch).real, (mid - 1j * ch).imag]]
            ctr = seg.mean() + 0.3 * (mid - seg.mean())
            starts.append([0.0, 0.0, ctr.real, ctr.imag])
            c0 = seg.mean()
            starts.append([0.0, 0.0, c0.real, c0.imag])
            pp = 1 / (mid + 2j * ch) if abs(mid + 2j * ch) > 1e-9 else 0
            starts.append([pp.real, pp.imag, (mid - 2j * ch).real, (mid - 2j * ch).imag])

            def make(x):
                return lox_points(a, b, complex(x[0], x[1]), complex(x[2], x[3]), seg=seg)

            lo, hi = seg.real.min() + 1j * seg.imag.min(), seg.real.max() + 1j * seg.imag.max()
            for fx in (0.2, 0.5, 0.8):
                for fy in (0.2, 0.5, 0.8):
                    g = lo.real + fx * (hi.real - lo.real) + 1j * (lo.imag + fy * (hi.imag - lo.imag))
                    starts.append([0.0, 0.0, g.real, g.imag])
            v, x = fit_piece(seg, make, starts, iters=40)
            out.append(make(x))
            params.append(x.tolist())
    return np.concatenate(out), params


# ------------------------------------------------------------------ targets
def creatures():
    data = json.load(open("results/creatures.json"))
    return [(d["name"], normalise(np.array([complex(x, y) for x, y in d["pts"]]))) for d in data]


def shells():
    """A whorl section: the outer log spiral r = e^(b theta) for 3 turns, closed by the aperture and the inner
    whorl, i.e. the outline of a coiled shell (Raup's law: each turn is the last scaled by W = e^(2 pi b))."""
    out = []
    for i, W in enumerate([1.6, 2.0, 2.5, 3.2, 4.0, 5.5]):
        b = math.log(W) / (2 * math.pi)
        th = np.linspace(0, 3 * 2 * math.pi, 900)
        outer = np.exp((b + 0.0j * 0 + 1j) * th)
        inner = np.exp((b + 1j) * th[::-1]) * (1 / W) ** 0.5  # the previous whorl seen through the aperture
        out.append((f"shell/W{W}", normalise(resample(np.concatenate([outer, inner]), 1024))))
    return out


def coastlines():
    import targets as T
    out = []
    for s in (1, 2, 7):
        H = T.make_terrain(s, 256)
        for j, (ox, oy) in enumerate(((40, 60), (130, 20))):
            C = H[oy : oy + 96, ox : ox + 96]
            lev = np.median(C)
            out.append((f"coast/{s}.{j}", normalise(resample(contour(C, lev), 1024))))
    return out


def contour(F, lev):
    """The longest closed contour of F at lev (marching squares, padded so contours close at the edge)."""
    F = np.pad(F, 1, constant_values=F.min() - 1)
    import collections
    n, m = F.shape
    segs = []
    for i in range(n - 1):
        for j in range(m - 1):
            v = [F[i, j], F[i, j + 1], F[i + 1, j + 1], F[i + 1, j]]
            cs = [(j, i), (j + 1, i), (j + 1, i + 1), (j, i + 1)]
            pts = []
            for e in range(4):
                a, b = v[e], v[(e + 1) % 4]
                if (a > lev) != (b > lev):
                    t = (lev - a) / (b - a)
                    (x0, y0), (x1, y1) = cs[e], cs[(e + 1) % 4]
                    pts.append(complex(round(x0 + t * (x1 - x0), 9), round(y0 + t * (y1 - y0), 9)))
            if len(pts) == 2:
                segs.append(tuple(pts))
            elif len(pts) == 4:
                segs += [(pts[0], pts[1]), (pts[2], pts[3])]
    adj = collections.defaultdict(list)
    for a, b in segs:
        adj[a].append(b)
        adj[b].append(a)
    seen = set()
    best = []
    for s in list(adj):
        if s in seen:
            continue
        loop = [s]
        seen.add(s)
        prev, cur = None, s
        while True:
            nx = [x for x in adj[cur] if x != prev and x not in seen]
            if not nx:
                break
            prev, cur = cur, nx[0]
            seen.add(cur)
            loop.append(cur)
        if len(loop) > len(best):
            best = loop
    return np.array(best)


def limit_curves():
    """Quasi-Fuchsian limit sets (Jordan curves) from Grandma's recipe with traces near the Fuchsian line, ordered
    along the curve by angle about the centroid after a Möbius normalisation (they are star-shaped here)."""
    out = []
    for i, (ta, tb) in enumerate([(3 + 0.2j, 3), (3 + 0.4j, 3), (3 + 0.3j, 3 - 0.3j), (3.3 + 0.4j, 3), (3, 2.8 + 0.5j),
                                  (3 + 0.6j, 3 + 0.2j)]):
        pts = qf_points(ta, tb)
        if pts is None:
            continue
        out.append((f"limit/{i}", pts))
    return out


def qf_points(ta, tb, eps=1e-5):
    a, b = mb.grandma(complex(ta), complex(tb), plus=False)
    C = np.array([[0, 1], [1, -10]], complex)
    G = mb.group_gens(mb.norm(C @ a @ np.linalg.inv(C)), mb.norm(C @ b @ np.linalg.inv(C)))
    P = mb.limit_points(G, eps=eps, max_leaves=400_000)
    P = P[np.isfinite(P)]
    if len(P) < 500:
        return None
    c = np.median(P.real) + 1j * np.median(P.imag)
    ang = np.angle(P - c)
    P = P[np.argsort(ang)]
    return normalise(resample(P, 1024))


def main():
    budgets = [12, 24, 48, 96]
    sets = {"creatures": creatures(), "shells": shells(), "coastlines": coastlines()}
    if "--limit" in sys.argv:
        sets["limit"] = limit_curves()
    R = {}
    for sname, items in sets.items():
        for name, P in items:
            Pd = resample(P, 1024)
            row = {}
            for B in budgets:
                row[f"fourier@{B}"] = chamfer(Pd, resample(fourier(P, B), 1024))
                row[f"polyline@{B}"] = chamfer(Pd, resample(polyline(P, B), 1024))
                C, _ = spline(P, B, "arcs")
                row[f"arcs@{B}"] = chamfer(Pd, resample(C, 1024))
                C, _ = spline(P, B, "lox")
                row[f"lox@{B}"] = chamfer(Pd, resample(C, 1024))
            R[name] = {"set": sname, **row}
            print(name, {k: round(v, 4) for k, v in row.items()}, flush=True)
    json.dump(R, open("results/curves.json", "w"), indent=1)


if __name__ == "__main__":
    main()
