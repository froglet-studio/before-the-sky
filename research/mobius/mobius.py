"""Möbius maps as eigen data, and the limit sets of groups of them.

A Möbius map z -> (a z + b) / (c z + d) is the 2x2 complex matrix M = [[a, b], [c, d]] acting on C^2 projectively.
An eigenvector (z, 1) of M is a fixed point z of the map. With eigenvalues l1, l2 the multiplier k = l1 / l2 says
what the map does near its fixed points: conjugated so the fixed points sit at 0 and infinity, M is z -> k z.
    |k| = 1            elliptic: a rotation about both fixed points
    k real positive    hyperbolic: a pure scaling from one fixed point into the other
    otherwise          loxodromic: a spiral
    one fixed point    parabolic (k = 1, a repeated eigenvector)
So a non-parabolic map is exactly (p, q, k): repelling fixed point, attracting fixed point, multiplier. Six real
numbers, the dimension of PSL(2, C). from_eigen builds M from them; eigen() recovers them.
"""
import cmath
import math

import numpy as np


# ------------------------------------------------------------------ one map
def norm(M):
    """Scale to det 1 (PSL2C)."""
    return M / np.sqrt(np.linalg.det(M) + 0j)


def apply(M, z):
    a, b, c, d = M[..., 0, 0], M[..., 0, 1], M[..., 1, 0], M[..., 1, 1]
    return (a * z + b) / (c * z + d)


def from_eigen(p, q, k):
    """The map fixing p (repelling when |k| > 1 ... here: z - q = k (w - q) near q) with multiplier k at q.
    w = M z satisfies (w - q)/(w - p) = k (z - q)/(z - p). Finite p != q."""
    S = np.array([[1, -q], [1, -p]], complex)  # z -> (z - q)/(z - p)
    D = np.array([[cmath.sqrt(k), 0], [0, 1 / cmath.sqrt(k)]], complex)
    return norm(np.linalg.inv(S) @ D @ S)


def eigen(M):
    """(fixed points from the eigenvectors, multiplier k at the second). Via numpy's eigensolver, on purpose:
    the fixed points ARE the eigenvectors, and calibrate.py checks this against the closed form."""
    w, V = np.linalg.eig(M)
    fps = [V[0, i] / V[1, i] if abs(V[1, i]) > 1e-14 else complex("inf") for i in range(2)]
    return fps, w[0] / w[1]


def fixed_points_closed(M):
    a, b, c, d = M[0, 0], M[0, 1], M[1, 0], M[1, 1]
    if abs(c) < 1e-14:
        return [b / (d - a) if abs(d - a) > 1e-14 else complex("inf"), complex("inf")]
    disc = cmath.sqrt((a - d) ** 2 + 4 * b * c)
    return [((a - d) + disc) / (2 * c), ((a - d) - disc) / (2 * c)]


def kind(M, tol=1e-9):
    t = np.trace(norm(M))
    if abs(t.imag) < tol:
        if abs(abs(t.real) - 2) < tol:
            return "parabolic"
        return "elliptic" if abs(t.real) < 2 else "hyperbolic"
    return "loxodromic"


def flow(p, q, k, t):
    """The one-parameter flow through the map (p, q, k): M^t, built from the eigen data. Orbits are loxodromes."""
    return from_eigen(p, q, k ** t)


# ------------------------------------------------------------------ limit sets of groups
def group_gens(a, b):
    """[a, b, A, B] with A = a^-1, B = b^-1 (Indra's Pearls order: inverse of gen i is gen (i + 2) % 4)."""
    return np.array([a, b, np.linalg.inv(a), np.linalg.inv(b)])


def grandma(ta, tb, plus=True):
    """Grandma's two-generator recipe (Mumford, Series, Wright, Indra's Pearls p. 229): a group with
    tr a = ta, tr b = tb and tr aba^-1b^-1 = -2 (the commutator parabolic)."""
    tab = (ta * tb + (1 if plus else -1) * cmath.sqrt(ta * ta * tb * tb - 4 * ta * ta - 4 * tb * tb)) / 2
    z0 = (tab - 2) * tb / (tb * tab - 2 * ta + 2j * tab)
    a = np.array([[ta / 2, (ta * tab - 2 * tb + 4j) / ((2 * tab + 4) * z0)],
                  [(ta * tab - 2 * tb - 4j) * z0 / (2 * tab - 4), ta / 2]], complex)
    b = np.array([[(tb - 2j) / 2, tb / 2], [tb / 2, (tb + 2j) / 2]], complex)
    return a, b


def limit_points(gens, eps=1e-3, max_leaves=4_000_000, max_depth=150):
    """Points of the limit set by breadth-first search over reduced words (no g g^-1), Indra's Pearls style:
    a word w ending in generator i is a leaf once the image of i's attracting fixed point under w moves less than
    eps when w is extended (its local scale |w'| is small); the leaf contributes w(fixed point of each cyclic
    word ending in i). Returns complex array."""
    n = len(gens)
    # attracting fixed point of each generator (where its orbit goes)
    fix = []
    for g in gens:
        fps, k = eigen(g)
        fix.append(fps[1] if abs(k) < 1 else fps[0])  # k is the multiplier at fps[1]: attracting there when |k| < 1
    fix = np.array(fix)
    W = gens.copy()
    last = np.arange(n)
    out = []
    for depth in range(max_depth):
        z = fix[last]
        cz = W[:, 1, 0] * z + W[:, 1, 1]
        scale = 1.0 / np.maximum(np.abs(cz) ** 2, 1e-300)  # |w'(z)| for det-1 w
        done = scale < eps
        if np.any(done):
            out.append(apply(W[done], z[done]))
        W, last = W[~done], last[~done]
        if len(W) == 0:
            break
        # extend: w -> w g_j for j != inverse(last)
        nxt = []
        nl = []
        for j in range(n):
            ok = last != (j + n // 2) % n
            if np.any(ok):
                nxt.append(W[ok] @ gens[j])
                nl.append(np.full(ok.sum(), j))
        W = np.concatenate(nxt)
        last = np.concatenate(nl)
        if len(W) > max_leaves:
            # keep going on a random subset: biases density, not support
            rng = np.random.default_rng(depth)
            keep = rng.choice(len(W), max_leaves, replace=False)
            W, last = W[keep], last[keep]
    pts = np.concatenate(out) if out else np.zeros(0, complex)
    return pts[np.isfinite(pts)]


def box_dimension(pts, lo=None, hi=None, scales=None):
    """Slope of log N(boxes) against log(1/size) over a range of box sizes (sizes relative to the set's extent)."""
    pts = pts[np.isfinite(pts)]
    x, y = pts.real, pts.imag
    ext = max(np.ptp(x), np.ptp(y))
    x = (x - x.min()) / ext
    y = (y - y.min()) / ext
    scales = scales or [2 ** -s for s in np.arange(3, 9.01, 0.5)]
    counts = []
    for s in scales:
        ix = np.floor(x / s).astype(np.int64)
        iy = np.floor(y / s).astype(np.int64)
        counts.append(len(np.unique(ix * 1_000_003 + iy)))
    lx = np.log(1 / np.array(scales))
    ly = np.log(np.array(counts))
    slope = np.polyfit(lx, ly, 1)[0]
    return float(slope), list(zip(scales, counts))


# ------------------------------------------------------------------ Apollonian packing: circle counting
def apollonian_curvatures(rmin=1e-4, max_circles=20_000_000):
    """Curvatures of the circles of the (-1, 2, 2, 3) Apollonian packing with radius >= rmin, by Descartes'
    theorem k4 = 2(k1 + k2 + k3) - k_old. Boyd: N(r) ~ C r^-delta, delta = 1.30568673 (McMullen 1998)."""
    kmax = 1 / rmin
    out = [-1.0, 2.0, 2.0, 3.0]
    # each quadruple (a, b, c, d) with d the newest; children replace one of a, b, c
    stack = [(-1.0, 2.0, 2.0, 3.0)]
    # the first generation: replace each of the four in the root
    q = (-1.0, 2.0, 2.0, 3.0)
    stack = []
    for i in range(4):
        others = [q[j] for j in range(4) if j != i]
        new = 2 * sum(others) - q[i]
        if new <= kmax:
            out.append(new)
            stack.append((others[0], others[1], others[2], new))
    while stack:
        a, b, c, d = stack.pop()
        for old, (x, y) in ((a, (b, c)), (b, (a, c)), (c, (a, b))):
            new = 2 * (x + y + d) - old
            if new <= kmax:
                out.append(new)
                stack.append((x, y, d, new))
        if len(out) > max_circles:
            break
    return np.array(out)


def limit_curve(gens, eps=1e-4, max_pts=400_000, max_depth=80):
    """Limit points in curve order: depth-first, children of a word ending in l taken as l+1, l, l-1 (mod 4),
    the Indra's Pearls order that walks a quasi-Fuchsian limit set around the curve."""
    fix = []
    for g in gens:
        fps, k = eigen(g)
        fix.append(fps[1] if abs(k) < 1 else fps[0])
    out = []
    stack = [(gens[i], i, 0) for i in (3, 2, 1, 0)]
    while stack and len(out) < max_pts:
        W, l, dep = stack.pop()
        z = fix[l]
        cz = W[1, 0] * z + W[1, 1]
        if 1 / abs(cz) ** 2 < eps or dep >= max_depth:
            out.append((W[0, 0] * z + W[0, 1]) / cz)
            continue
        for j in ((l + 3) % 4, l, (l + 1) % 4):  # pushed in reverse so l+1 pops first
            stack.append((W @ gens[j], j, dep + 1))
    return np.array(out)
