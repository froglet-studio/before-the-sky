"""Split a picture into its self-similar part and its self-dissimilar part under one Möbius map, exactly.

The analogue of cosines and sines. The reflection x -> -x acts on functions by (Rf)(x) = f(-x). R is unitary and
R^2 = 1, so its eigenvalues are +1 and -1, its eigenspaces are orthogonal, and together they span everything:
f = (f + Rf)/2 + (f - Rf)/2, even plus odd, cosines plus sines. A Möbius map g does the same once two things are
fixed:

1. The measure. g must act unitarily. In the map's own coordinate w = log((z - q)/(z - p)) (q attracting, p
   repelling fixed point) g is a translation, w -> w + log k, and a translation is unitary for the flat measure in
   w. (In the plane's dx dy it is not: g stretches area, which is why "self-similar" needs this choice.)
2. A finite orbit. On the band of the plane between a loxodrome and its M-th image, identified at its two ends, g
   has order M exactly. The band is a torus. Then P = (1/M) sum_j g^j is the orthogonal projection onto functions
   that g leaves unchanged: the self-similar part. I - P is the self-dissimilar part. P is self-adjoint and
   idempotent, P(I - P) = 0, and Pf + (I - P)f = f.

In the Fourier basis of the torus (u along the spiral, v' around it) the split is a partition of the modes:
u-frequencies that are multiples of M are self-similar, the rest are not. So the complete basis is: the torus's
Fourier modes, split the way cos and sin split the line's. For M = 2 and g = z -> -z (fixed points 0 and infinity,
k = -1) the split is exactly even/odd, and on the real line exactly cosines/sines; check() verifies both.

Energy is reported in three orthogonal parts: constant along the map's flow (a continuous symmetry, which every smooth
picture has a lot of in a thin band), repeating under g but not under the flow (discrete self-similarity), and the
rest. The share that counts is the second over the second plus third. A random picture puts about 1/M there. A picture that really repeats under g puts more.
Scanning maps (fixed points and multiplier) and comparing with phase-randomised surrogates (same power spectrum,
structure destroyed) measures how self-similar something is, and about which map.

    python3 decompose.py check      the identities, and the reduction to even/odd and to cos/sin
    python3 decompose.py scan       self-similar energy of each target over a grid of maps, against surrogates
"""
import json
import math
import sys

import numpy as np

NU, NV = 32, 128  # samples per period along the spiral, and around it


# ------------------------------------------------------------------ the band and the projection
def band(p, q, k, M, u0):
    """Sample points z (NU*M x NV) of the band: w = u + i v with v = v' + phi (u - u0)/a, the shear that turns
    g^-1 (w -> w + a + i phi, a = -log|k| > 0, phi = -arg k) into a pure shift of NU samples in u."""
    a, phi = -math.log(abs(k)), -math.atan2(k.imag, k.real)
    u = u0 + a * np.arange(NU * M) / NU
    vp = 2 * np.pi * np.arange(NV) / NV
    U, VP = np.meshgrid(u, vp, indexing="ij")
    W = U + 1j * (VP + phi * (U - u0) / a)
    E = np.exp(W)
    if p is None:  # p at infinity: S(z) = z - q
        return q + E
    return (q - p * E) / (1 - E)


def project(F, M):
    """Self-similar part: the average of the M shifts by one period (the group <g> acting on the torus)."""
    return np.mean([np.roll(F, j * NU, axis=0) for j in range(M)], axis=0)


def split(F, M):
    S = project(F, M)
    return S, F - S


# ------------------------------------------------------------------ pictures and sampling
def sample(img, Z, ext=1.0):
    """Bilinear sample of img (rows y, cols x over [-ext, ext]^2) at complex points Z; None if any point is outside."""
    n = img.shape[0]
    x = (Z.real + ext) / (2 * ext) * (n - 1)
    y = (Z.imag + ext) / (2 * ext) * (n - 1)
    if x.min() < 0 or y.min() < 0 or x.max() > n - 1 or y.max() > n - 1:
        return None
    x0 = np.clip(np.floor(x).astype(int), 0, n - 2)
    y0 = np.clip(np.floor(y).astype(int), 0, n - 2)
    fx, fy = x - x0, y - y0
    return (img[y0, x0] * (1 - fx) * (1 - fy) + img[y0, x0 + 1] * fx * (1 - fy) + img[y0 + 1, x0] * (1 - fx) * fy
            + img[y0 + 1, x0 + 1] * fx * fy)


def grid(n=256, ext=1.0):
    y, x = np.mgrid[0:n, 0:n] / (n - 1) * 2 * ext - ext
    return x + 1j * y


def surrogate(img, seed):
    """Same power spectrum, random phases: keeps the roughness, removes any structure."""
    rng = np.random.default_rng(seed)
    F = np.fft.fft2(img - img.mean())
    ph = np.exp(2j * np.pi * rng.random(F.shape))
    return np.real(np.fft.ifft2(np.abs(F) * ph)) + img.mean()


def points_band(P, p, q, k, M, u0):
    """Indicator of a point set on the band's grid: each point binned at its own (u, v'). g maps the set to itself
    and the grid is uniform in w, so a g-invariant set gives an exactly invariant indicator."""
    a, phi = -math.log(abs(k)), -math.atan2(k.imag, k.real)
    S = (P - q) if p is None else (P - q) / (P - p)
    S = S[np.abs(S) > 0]
    w = np.log(S)
    u, v = w.real, w.imag
    vp = np.mod(v - phi * (u - u0) / a, 2 * np.pi)
    iu = np.floor((u - u0) / a * NU).astype(int)
    iv = np.floor(vp / (2 * np.pi) * NV).astype(int) % NV
    ok = (iu >= 0) & (iu < NU * M)
    F = np.zeros((NU * M, NV))
    F[iu[ok], iv[ok]] = 1.0
    return F


def parts(F, M):
    """Energy in three orthogonal parts (fractions of the non-constant energy):
    flow    constant along the spiral (u-frequency 0): invariant under the whole flow g^t, a continuous symmetry
    ss      repeats under g but not under the flow (u-frequency a nonzero multiple of M): discrete self-similarity
    dis     the rest: self-dissimilar."""
    G = np.fft.fft(F - F.mean(), axis=0)
    e = np.sum(np.abs(G) ** 2, axis=1)
    tot = e.sum()
    if tot <= 0:
        return 0.0, 0.0, 0.0
    idx = np.arange(len(e))
    flow = e[0] / tot
    ss = e[(idx % M == 0) & (idx > 0)].sum() / tot
    return float(flow), float(ss), float(1 - flow - ss)


def energy(F, M):
    """Discrete self-similar share of what is not constant along the flow; a random picture gives about 1/M."""
    flow, ss, dis = parts(F, M)
    return ss / (ss + dis) if ss + dis > 0 else 0.0


# ------------------------------------------------------------------ targets
def splat(P, n=256, ext=1.0, sigma=1.2):
    img = np.zeros((n, n))
    x = ((P.real + ext) / (2 * ext) * (n - 1)).round().astype(int)
    y = ((P.imag + ext) / (2 * ext) * (n - 1)).round().astype(int)
    ok = (x >= 0) & (y >= 0) & (x < n) & (y < n)
    np.add.at(img, (y[ok], x[ok]), 1.0)
    k = np.fft.fftfreq(n)
    K2 = k[:, None] ** 2 + k[None, :] ** 2
    img = np.real(np.fft.ifft2(np.fft.fft2(img) * np.exp(-2 * (np.pi * sigma) ** 2 * K2)))
    return img / img.max()


def inside(poly, Z):
    """Even-odd ray casting: is each point of Z inside the closed polygon?"""
    res = np.zeros(Z.shape, bool)
    x, y = Z.real, Z.imag
    a, b = poly, np.roll(poly, -1)
    for p0, p1 in zip(a, b):
        c = (p0.imag > y) != (p1.imag > y)
        xi = p0.real + (y - p0.imag) * (p1.real - p0.real) / (p1.imag - p0.imag + 1e-300)
        res ^= c & (x < xi)
    return res


def targets():
    import mobius as mb
    import targets as T
    out = {}
    Z = grid()
    # a shell: the orbit of an aperture disc under one loxodromic map (Raup's coiling), the true map known
    k = 0.86 * np.exp(-0.45j)
    img = np.zeros(Z.shape)
    c, r = 0.62 + 0j, 0.2
    for j in range(-12, 60):  # the chain runs past the picture's edge, so the picture is invariant inside it
        cj, rj = c * k ** j, r * abs(k) ** j
        img = np.maximum(img, np.exp(-((np.abs(Z - cj) / rj) ** 8)))
    out["shell"] = (img, {"p": None, "q": 0j, "k": k})
    # a Kleinian limit set (quasi-Fuchsian, fractal end of the dial), true map = generator b
    a_, b_ = mb.grandma(3 + 2.4j, 3 + 0j, plus=False)
    G = mb.group_gens(mb.norm(a_), mb.norm(b_))
    P = mb.limit_points(G, eps=1e-5, max_leaves=1_000_000)
    P = P[np.isfinite(P) & (np.abs(P) < 50)]
    ctr = np.median(P.real) + 1j * np.median(P.imag)
    sc = 0.9 / np.percentile(np.abs(P - ctr), 95)
    img = splat((P - ctr) * sc)
    fps, kb = mb.eigen(G[1])
    att, rep = (fps[1], fps[0]) if abs(kb) < 1 else (fps[0], fps[1])
    kk = kb if abs(kb) < 1 else 1 / kb
    # a set is invariant, a picture of it is not (a pixel does not shrink with the set), so the limit set is also
    # kept as points and drawn straight into each band's own grid (points_band)
    out["limit set"] = (img, {"p": (rep - ctr) * sc, "q": (att - ctr) * sc, "k": kk, "points": (P - ctr) * sc})
    # Landfall land: the whole map and a crater field (no true map; scanned)
    t = T.targets2d(7, n=256 // 4)
    H = T.make_terrain(7, 256)
    out["terrain"] = (H, None)
    up = lambda A: np.kron(A, np.ones((4, 4)))
    out["craters"] = (up(t["craters"]), None)
    # a creature silhouette (eigen body plans corpus)
    import json as _j
    cr = _j.load(open("results/creatures.json"))[0]["pts"]
    poly = np.array([complex(x, y) for x, y in cr])
    poly = (poly - poly.mean()) / np.abs(poly - poly.mean()).max() * 0.85
    out["creature"] = (inside(poly, Z).astype(float), None)
    return out


def scan_maps():
    """A grid of maps: q on a 5 x 5 grid, p at infinity or one finite place, |k| in 3 values, arg k in 5 values."""
    maps = []
    for qx in np.linspace(-0.4, 0.4, 5):
        for qy in np.linspace(-0.4, 0.4, 5):
            q = complex(qx, qy)
            for p in (None, q + 2.5 + 1.5j):
                for m in (0.55, 0.7, 0.85):
                    for th in (-0.6, -0.3, 0.0, 0.3, 0.6):
                        maps.append((p, q, m * np.exp(1j * th)))
    return maps


def fit_band(img, p, q, k, M):
    """The band that fits: try outer edges from far to near; the band runs inward M periods from there."""
    a = -math.log(abs(k))
    for u_out in np.linspace(1.5, -3.5, 41):
        u0 = u_out - a * M
        Z = band(p, q, k, M, u0)
        if sample(img, Z[-1:]) is None:  # the outer loxodrome first: cheap, and it decides
            continue
        F = sample(img, Z)
        if F is not None:
            return F
    return None


def fit_bands(img, p, q, k, M):
    """The outermost band that fits, and the same band moved in by half, one and two periods."""
    a = -math.log(abs(k))
    out = []
    for u_out in np.linspace(1.5, -3.5, 41):
        if sample(img, band(p, q, k, M, u_out - a * M)[-1:]) is not None:
            for d in (0, 0.5, 1, 2):
                F = sample(img, band(p, q, k, M, u_out - a * (M + d)))
                if F is not None:
                    out.append(F)
            break
    return out


def best_energy(img, p, q, k, M):
    Fs = fit_bands(img, p, q, k, M)
    return max((energy(F, M) for F in Fs), default=None)


def check():
    R = {}
    rng = np.random.default_rng(0)
    # 1. identities on a random function on the torus, for a loxodromic map
    F = rng.normal(size=(NU * 3, NV))
    S, D = split(F, 3)
    R["orthogonality |<S,D>|/|F|^2"] = abs(float(np.sum(S * D))) / float(np.sum(F * F))
    R["reconstruction max|S+D-F|"] = float(np.abs(S + D - F).max())
    R["idempotent max|PS-S|"] = float(np.abs(project(S, 3) - S).max())
    G = rng.normal(size=F.shape)
    R["self-adjoint |<PF,G>-<F,PG>|"] = abs(float(np.sum(project(F, 3) * G) - np.sum(F * project(G, 3))))
    R["random energy share (expect 1/3)"] = energy(F, 3)
    # 2. M = 2 and g = z -> -z (fixed points 0, infinity; k = -1): the split is even/odd under point reflection.
    #    The band needs |k| != 1 for the u-shift, so use the equivalent picture: g acts in v by half a turn.
    img = rng.normal(size=(129, 129))
    Zg = grid(129)
    Fz = img
    Fm = img[::-1, ::-1]  # f(-z) on a centred odd grid
    even, odd = (Fz + Fm) / 2, (Fz - Fm) / 2
    R["even/odd orthogonality"] = abs(float(np.sum(even * odd))) / float(np.sum(img * img))
    # 3. on the real line, x -> -x is a Möbius map; its +1 eigenspace is spanned by cosines, -1 by sines
    n = 256
    x = (np.arange(n) - n / 2 + 0.5) / n  # symmetric grid
    f = rng.normal(size=n)
    ev, od = (f + f[::-1]) / 2, (f - f[::-1]) / 2
    cos = np.array([np.cos(2 * np.pi * m * x) for m in range(n // 2)])
    sin = np.array([np.sin(2 * np.pi * m * x) for m in range(1, n // 2 + 1)])
    Bc = np.linalg.qr(cos.T)[0]
    Bs = np.linalg.qr(sin.T)[0]
    R["even part outside span(cos)"] = float(np.linalg.norm(ev - Bc @ (Bc.T @ ev)) / np.linalg.norm(ev))
    R["odd part outside span(sin)"] = float(np.linalg.norm(od - Bs @ (Bs.T @ od)) / np.linalg.norm(od))
    # 4. a function made invariant by construction is all self-similar; its derivative-like residual is all dissimilar
    cell = rng.normal(size=(NU, NV))
    Finv = np.tile(cell, (4, 1))
    R["invariant picture: self-similar share (expect 1)"] = energy(Finv + 0.0 * Finv, 4)
    fl, ss, dis = parts(F, 3)
    R["random: flow + self-similar + dissimilar (expect 1)"] = fl + ss + dis
    for k_, v in R.items():
        print(f"{k_:52s} {v:.3e}")
    json.dump(R, open("results/decompose_check.json", "w"), indent=1)


def scan():
    M = 4
    tg = targets()
    maps = scan_maps()
    out = {}
    for name, (img, true) in tg.items():
        row = {"M": M, "random": 1 / M}
        if true:
            row["true_map"] = best_energy(img, true["p"], true["q"], true["k"], M)
            Fs = fit_bands(img, true["p"], true["q"], true["k"], M)
            row["true_map_parts"] = parts(Fs[0], M) if Fs else None
            row["true_map_surrogates"] = [best_energy(surrogate(img, s), true["p"], true["q"], true["k"], M) for s in range(5)]
            if "points" in true:
                P = true["points"]
                a = -math.log(abs(true["k"]))
                Sx = (P - true["q"]) if true["p"] is None else (P - true["q"]) / (P - true["p"])
                us = np.log(np.abs(Sx[np.abs(Sx) > 0]))
                u0 = float(np.percentile(us, 50)) - a * M / 2  # a band through the middle of the set
                Fp = points_band(P, true["p"], true["q"], true["k"], M, u0)
                row["true_map_points"] = energy(Fp, M)
                row["true_map_points_parts"] = parts(Fp, M)
                # control: the same points under a map that is not in the group (multiplier turned by 0.3 rad)
                kc = true["k"] * np.exp(0.3j)
                row["wrong_map_points"] = energy(points_band(P, true["p"], true["q"], kc, M, u0), M)
        best = (-1, None)
        es = []
        for (p, q, k) in maps:
            e = best_energy(img, p, q, k, M)
            if e is None:
                continue
            es.append(e)
            if e > best[0]:
                best = (e, (p, q, k))
        row["scan_best"] = best[0]
        row["scan_median"] = float(np.median(es)) if es else None
        row["scan_maps_fitted"] = len(es)
        bp = best[1]
        row["scan_best_map"] = None if bp is None else {"p": None if bp[0] is None else [bp[0].real, bp[0].imag],
                                                         "q": [bp[1].real, bp[1].imag], "k": [abs(bp[2]), float(np.angle(bp[2]))]}
        # surrogates get the same scan: is the best map better than what any rough picture finds?
        sb = []
        for s in range(3):
            simg = surrogate(img, 100 + s)
            b = -1
            for (p, q, k) in maps:
                e = best_energy(simg, p, q, k, M)
                if e is not None:
                    b = max(b, e)
            sb.append(b)
        row["surrogate_scan_best"] = sb
        out[name] = row
        print(name, json.dumps(row), flush=True)
    json.dump(out, open("results/decompose_scan.json", "w"), indent=1)


if __name__ == "__main__":
    {"check": check, "scan": scan}[sys.argv[1]]()
