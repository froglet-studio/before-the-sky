"""Conformal and affine: the orthogonal split of a linear map, and eigenvalue 1 shared by many maps.

1. Any real-linear map of the plane is L(z) = A z + B conj(z). The maps z -> A z (rotate and scale: conformal) and
   z -> B conj(z) (reflect and stretch: anti-conformal) are each a 2-dimensional subspace of the 4-dimensional space of
   2x2 real matrices, and they are orthogonal in the Frobenius inner product. So every affine map is a conformal part
   plus an anti-conformal part, and the ratio mu = B/A (the Beltrami coefficient) says how far it is from conformal.
   Möbius maps are conformal everywhere (mu = 0). Length-preserving maps (isometries) are not the complement; they are
   the conformal maps with |A| = 1.
2. One map at a time, the self-similar split works for affine maps too: a map with two real eigenvalues is a
   translation in log coordinates along its eigen-axes, and one with complex eigenvalues is a similarity in disguise.
3. Eigenvalue 1 for several maps at once (Möbius, affine or mixed) is the eigenvalue-1 eigenvector of the transfer
   (Hutchinson) operator T mu = sum_k p_k (f_k)_* mu. Its fixed point is the fractal's own measure; the other
   eigenvectors (|lambda| < 1) are the ways a picture can fail to be invariant, decaying under T. Here T is built on a
   grid (Ulam's method) for Barnsley's fern, whose four maps are one similarity and three affine maps.

    python3 affine.py      -> results/affine.json
"""
import json, math
import numpy as np

FERN = [(0.85, 0.04, -0.04, 0.85, 0.0, 1.6, 0.85), (0.2, -0.26, 0.23, 0.22, 0.0, 1.6, 0.07),
        (-0.15, 0.28, 0.26, 0.24, 0.0, 0.44, 0.07), (0.0, 0.0, 0.0, 0.16, 0.0, 0.0, 0.01)]


def beltrami(a, b, c, d):
    """x' = a x + b y, y' = c x + d y as A z + B conj z."""
    A = complex((a + d) / 2, (c - b) / 2)
    B = complex((a - d) / 2, (c + b) / 2)
    return A, B


def orthogonality():
    rng = np.random.default_rng(0)
    worst, recon = 0.0, 0.0
    for _ in range(1000):
        Mx = rng.standard_normal((2, 2))
        A, B = beltrami(Mx[0, 0], Mx[0, 1], Mx[1, 0], Mx[1, 1])
        Cm = np.array([[A.real, -A.imag], [A.imag, A.real]])
        Am = np.array([[B.real, B.imag], [B.imag, -B.real]])
        worst = max(worst, abs(np.sum(Cm * Am)))
        recon = max(recon, np.abs(Cm + Am - Mx).max())
    return worst, recon


def ulam(n=192, samples=6, seed=0):
    """Transfer operator on an n x n grid over the fern's box: column j = where cell j's mass goes."""
    x0, x1, y0, y1 = -2.4, 2.8, -0.1, 10.1
    hx, hy = (x1 - x0) / n, (y1 - y0) / n
    rng = np.random.default_rng(seed)
    rows, cols, vals = [], [], []
    J = np.arange(n * n)
    cx, cy = x0 + (J % n + 0.5) * hx, y0 + (J // n + 0.5) * hy
    for s in range(samples * samples):
        ox, oy = (s % samples + rng.random(J.size)) / samples - 0.5, (s // samples + rng.random(J.size)) / samples - 0.5
        X, Y = cx + ox * hx, cy + oy * hy
        for a, b, c, d, e, f, p in FERN:
            Xn, Yn = a * X + b * Y + e, c * X + d * Y + f
            ix, iy = np.floor((Xn - x0) / hx).astype(int), np.floor((Yn - y0) / hy).astype(int)
            ok = (ix >= 0) & (ix < n) & (iy >= 0) & (iy < n)
            rows.append(iy[ok] * n + ix[ok]); cols.append(J[ok]); vals.append(np.full(ok.sum(), p / samples ** 2))
    rows, cols, vals = np.concatenate(rows), np.concatenate(cols), np.concatenate(vals)
    def T(v):
        out = np.zeros(n * n)
        np.add.at(out, rows, vals * v[cols])
        return out
    return T, (x0, x1, y0, y1, n)


def chaos_hist(box, npts=4_000_000, edit=None, seed=1):
    x0, x1, y0, y1, n = box
    rng = np.random.default_rng(seed)
    P = np.array([f[6] for f in FERN]); Pc = np.cumsum(P)
    # many walkers in parallel
    K = 20000
    X, Y = np.zeros(K), np.zeros(K)
    side = np.zeros(K, int); cnt = np.zeros(K, int)
    H = np.zeros((n, n))
    for it in range(npts // K + 30):
        r = rng.random(K); k = np.searchsorted(Pc, r)
        a, b, c, d, e, f = (np.array([FERN[i][j] for i in range(4)])[k] for j in range(6))
        X, Y = a * X + b * Y + e, c * X + d * Y + f
        # leaf address: trailing count of f1 after the last f2/f3
        cnt = np.where(k == 0, cnt + 1, 0); side = np.where(k == 0, side, np.where((k == 1) | (k == 2), k, 0))
        if it < 30:
            continue
        Xe, Ye = X, Y
        if edit is not None:
            w, j, s = edit
            sel = (side == w) & (cnt == j)
            # enlarge the leaf about its foot: the image of f(0) under f1^j, where f is f2 or f3
            foot = np.array([0.0, FERN[w][5]])
            for _ in range(j):
                foot = np.array([0.85 * foot[0] + 0.04 * foot[1], -0.04 * foot[0] + 0.85 * foot[1] + 1.6])
            Xe = np.where(sel, foot[0] + s * (X - foot[0]), X); Ye = np.where(sel, foot[1] + s * (Y - foot[1]), Y)
        ix = np.floor((Xe - x0) / (x1 - x0) * n).astype(int); iy = np.floor((Ye - y0) / (y1 - y0) * n).astype(int)
        ok = (ix >= 0) & (ix < n) & (iy >= 0) & (iy < n)
        np.add.at(H, (iy[ok], ix[ok]), 1)
    return (H / H.sum()).ravel()


def arnoldi(T, v0, k):
    N = v0.size
    Q = np.zeros((N, k + 1)); Hm = np.zeros((k + 1, k))
    Q[:, 0] = v0 / np.linalg.norm(v0)
    for j in range(k):
        w = T(Q[:, j])
        for i in range(j + 1):
            Hm[i, j] = Q[:, i] @ w; w -= Hm[i, j] * Q[:, i]
        Hm[j + 1, j] = np.linalg.norm(w)
        if Hm[j + 1, j] < 1e-14:
            break
        Q[:, j + 1] = w / Hm[j + 1, j]
    return np.linalg.eigvals(Hm[:k, :k])


def main():
    R = {}
    w, r = orthogonality()
    R["orthogonality"] = {"max_inner_product": w, "max_reconstruction_error": r}
    maps = []
    for a, b, c, d, e, f, p in FERN:
        A, B = beltrami(a, b, c, d)
        maps.append({"A": [A.real, A.imag], "B": [B.real, B.imag], "mu": abs(B) / abs(A) if abs(A) else None,
                     "conformal_share": abs(A) ** 2 / (abs(A) ** 2 + abs(B) ** 2)})
    R["fern_maps"] = maps
    T, box = ulam()
    n = box[4]
    # eigenvalue 1: power iteration from uniform
    v = np.ones(n * n) / (n * n)
    for it in range(400):
        v2 = T(v); v2 /= v2.sum()
        dv = np.abs(v2 - v).sum(); v = v2
        if dv < 1e-12:
            break
    lam1 = T(v).sum() / v.sum()
    H = chaos_hist(box)
    corr = float(np.corrcoef(v, H)[0, 1])
    tv = float(0.5 * np.abs(v - H).sum())
    R["eigen1"] = {"iterations": it + 1, "eigenvalue": float(lam1), "corr_with_chaos_game": corr, "total_variation": tv}
    ev = arnoldi(T, np.random.default_rng(3).standard_normal(n * n), 40)
    ev = ev[np.argsort(-np.abs(ev))]
    R["spectrum_top"] = [[float(x.real), float(x.imag)] for x in ev[:12]]
    # edited fern: how far from eigenvalue 1, and where
    leaves = [(w_, j) for w_ in (1, 2) for j in range(1, 7)]
    trials = []
    Hb = H
    for w_, j in leaves:
        He = chaos_hist(box, npts=2_000_000, edit=(w_, j, 1.5), seed=2)
        res = T(He) - He
        base = T(Hb) - Hb
        # the leaf's own cells: where the edited and original leaf lie
        Hl = chaos_hist(box, npts=400_000, edit=None, seed=5)  # placeholder overwritten below
        trials.append((w_, j, He, res, base))
    # leaf masks from the chaos game addresses
    x0, x1, y0, y1, _ = box
    rng = np.random.default_rng(9)
    out = []
    for (w_, j, He, res, base) in trials:
        # mask: cells where He differs from H by more than noise (the edited leaf and the original leaf)
        diff = np.abs(He - Hb)
        thr = np.percentile(diff, 99.0)
        mask = diff > thr
        e = res ** 2
        out.append({"side": "left" if w_ == 1 else "right", "leaf": j, "residual_norm": float(np.abs(res).sum()),
                    "baseline_residual": float(np.abs(base).sum()), "residual_on_edit": float(e[mask].sum() / e.sum())})
        print(out[-1], flush=True)
    R["edited"] = out
    print(json.dumps({k: v for k, v in R.items() if k != "edited"}, indent=1))
    json.dump(R, open("results/affine.json", "w"))


if __name__ == "__main__":
    main()
