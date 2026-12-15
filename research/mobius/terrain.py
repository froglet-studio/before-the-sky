"""Do Möbius orbit dictionaries rebuild Landfall's land better than the DCT?

A family is G = four generator maps, each given by its eigen data (p repelling fixed point, q attracting, k
multiplier at q), plus three mother shapes. The dictionary is the orbit: every word w of length <= 5 in the
generators (1365 words) pushes each mother forward, atom(z) = psi((w o R)^-1 z), R the root map from the mother's
disk to the map. 3 x 1365 + the constant = 4096 atoms, the same count as the 64 x 64 DCT, so an atom index costs the
same 12 bits in every family. The learned family's 24 + 3 numbers are shared by all maps (like the evolved bases
of PR 204), so per map the cost is K coefficients, as for the DCT.

Controls, same size and mothers:
    affine    the dyadic square IFS (z/2 + corner): a Gaussian-wavelet frame. Isolates what inversion and spiral add.
    random    atoms at random places and scales with the orbit's scale spread: no group structure at all.
Coding: orthogonal matching pursuit with K atoms (the constant always in), error ||x - x_K|| / ||x - mean x|| as in
basis.py. For the DCT, OMP picks the K largest coefficients, so its numbers must match PR 204's baselines (checked).

    python3 terrain.py calib            DCT through this coder vs PR 204's baseline numbers
    python3 terrain.py controls         DCT, affine, random on train and held-out maps
    python3 terrain.py search SEED GENS [--affine]   evolve the generators (eigen data) on the train maps; --affine
                                        keeps every repelling fixed point at infinity (the control search)
    python3 terrain.py free             per-map free Möbius atoms (6 numbers each) at an equal count of numbers
"""
import json
import math
import os
import sys
import time

import numpy as np

import targets as T

N = 64
BUDGETS = (24, 96)
TRAIN, TEST = [1, 2], [7, 8]
DEPTH = 5
OUT = "results"
y_, x_ = np.mgrid[0:N, 0:N] / N
Z = (x_ + 1j * y_).ravel()


def maps(seeds):
    out = []
    for s in seeds:
        for k, v in T.targets2d(s).items():
            out.append((f"{k}/{s}", v.ravel()))
    return out


# ------------------------------------------------------------------ mothers on the w-plane (unit disk scale)
def mother(kind, w, width):
    r2 = (w * np.conj(w)).real / (width * width)
    with np.errstate(all="ignore"):
        if kind == 0:  # bump
            v = np.exp(-r2)
        elif kind == 1:  # crater: a dip with a raised rim (Mexican hat)
            v = (1 - r2) * np.exp(-r2)
        else:  # ridge: an oriented first derivative of the bump (rifts, scarps)
            v = (w.real / width) * np.exp(-r2)
    v[~np.isfinite(v)] = 0.0
    return v


# ------------------------------------------------------------------ maps from eigen data
def from_eigen(p, q, k):
    """2x2 matrix fixing q (multiplier k there) and p; p = None means infinity (an affine spiral about q)."""
    if p is None:
        return np.array([[k, q - k * q], [0, 1]], complex)
    S = np.array([[1, -q], [1, -p]], complex)
    D = np.array([[k, 0], [0, 1]], complex)
    return np.linalg.inv(S) @ D @ S


ROOT = np.array([[0.5, 0.5 + 0.5j], [0, 1]], complex)  # w -> 0.5 w + (0.5 + 0.5i): the mother's disk onto the map


def words(gens, depth=DEPTH):
    Ws = [np.eye(2, dtype=complex)]
    layer = [np.eye(2, dtype=complex)]
    for _ in range(depth):
        layer = [W @ g for W in layer for g in gens]
        Ws += layer
    return np.array(Ws)


def orbit_dictionary(gens, widths, kinds=(0, 1, 2)):
    Ws = words(gens)
    A = np.einsum("nij,jk->nik", Ws, ROOT)  # w o R
    inv = np.linalg.inv(A)
    a, b, c, d = inv[:, 0, 0, None], inv[:, 0, 1, None], inv[:, 1, 0, None], inv[:, 1, 1, None]
    with np.errstate(all="ignore"):
        Wz = (a * Z[None] + b) / (c * Z[None] + d)
    cols = [np.ones((1, N * N))]
    for kd, wd in zip(kinds, widths):
        cols.append(mother(kd, Wz, wd))
    D = np.concatenate(cols).astype(np.float32)
    nrm = np.linalg.norm(D, axis=1, keepdims=True)
    D = np.where(nrm > 1e-9, D / np.maximum(nrm, 1e-12), 0.0)
    return D  # rows are atoms


def dct_dictionary():
    k = np.arange(N)
    C = np.cos(np.pi * (np.arange(N)[:, None] + 0.5) * k[None] / N)
    C /= np.linalg.norm(C, axis=0, keepdims=True)
    D = np.einsum("ia,jb->abij", C, C).reshape(N * N, N * N)  # atom (a, b): rows y, cols x
    return D


AFFINE = [from_eigen(None, q, 0.5) for q in (0, 1, 1j, 1 + 1j)]


def random_dictionary(seed=0, widths=(0.5, 0.5, 0.5)):
    rng = np.random.default_rng(seed)
    Ws = words(AFFINE)
    # the orbit's scales, at random places and orientations
    scales = np.abs(Ws[:, 0, 0])
    gens = []
    n = len(Ws)
    s = scales[rng.permutation(n)]
    ctr = rng.uniform(0, 1, n) + 1j * rng.uniform(0, 1, n)
    rot = np.exp(1j * rng.uniform(0, 2 * np.pi, n))
    M = np.zeros((n, 2, 2), complex)
    M[:, 0, 0] = s * rot
    M[:, 0, 1] = ctr - s * rot * 0.5 * (1 + 1j)  # maps the map's centre to ctr
    M[:, 1, 1] = 1
    A = np.einsum("nij,jk->nik", M, ROOT)
    inv = np.linalg.inv(A)
    a, b, c, d = inv[:, 0, 0, None], inv[:, 0, 1, None], inv[:, 1, 0, None], inv[:, 1, 1, None]
    Wz = (a * Z[None] + b) / (c * Z[None] + d)
    cols = [np.ones((1, N * N))] + [mother(kd, Wz, wd) for kd, wd in zip((0, 1, 2), widths)]
    D = np.concatenate(cols)
    nrm = np.linalg.norm(D, axis=1, keepdims=True)
    return np.where(nrm > 1e-9, D / np.maximum(nrm, 1e-12), 0.0)


# ------------------------------------------------------------------ coding
def omp(D, x, Ks, G=None):
    """Orthogonal matching pursuit over rows of D (unit norm). Atom 0 (the constant) is always first.
    Returns the relative error after each K in Ks, and the chosen atoms."""
    Ks = sorted(Ks)
    xc = x - x.mean()
    den = float(xc @ xc)
    sel = [0]
    Q = (D[0] / np.linalg.norm(D[0]))[None]  # orthonormal basis of the span, by Gram-Schmidt
    r = x - Q[0] * (Q[0] @ x)
    out = {}
    corr = D @ r
    for K in range(2, Ks[-1] + 1):
        c = np.abs(corr)
        c[sel] = -1
        j = int(np.argmax(c))
        v = D[j] - Q.T @ (Q @ D[j])
        v -= Q.T @ (Q @ v)
        nv = np.linalg.norm(v)
        if nv < 1e-10:
            corr[j] = 0
            sel.append(j)
            continue
        v /= nv
        Q = np.vstack([Q, v])
        sel.append(j)
        a = v @ r
        r = r - a * v
        corr = corr - a * (D @ v)
        if K in Ks:
            out[K] = math.sqrt(max(float(r @ r), 0.0) / den) if den > 0 else 0.0
    return [out[K] for K in Ks], sel


def score(D, items, Ks=BUDGETS):
    res = {}
    for name, x in items:
        e, _ = omp(D, x, Ks)
        for K, v in zip(Ks, e):
            res[f"{name}@{K}"] = v
    return float(np.mean(list(res.values()))), res


# ------------------------------------------------------------------ genome: 4 generators as eigen data
def decode(theta):
    """theta: 4 x (Re u, Im u, Re q, Im q, log|k|, arg k) + 3 log widths, u = 1/p (u = 0: p at infinity, the
    affine case). |k| < 1 kept by a sigmoid."""
    gens = []
    for i in range(4):
        rp, ip, rq, iq, lk, ak = theta[6 * i : 6 * i + 6]
        mod = 0.15 + 0.7 / (1 + math.exp(-lk))  # |k| in (0.15, 0.85): contracting, so the orbit tiles finer
        u = complex(rp, ip)
        gens.append(from_eigen(1 / u if abs(u) > 1e-9 else None, complex(rq, iq), mod * complex(math.cos(ak), math.sin(ak))))
    widths = [math.exp(t) for t in theta[24:27]]
    return gens, widths


def affine_theta():
    """The affine control in the genome's terms: p far away, q at the corners, k = 1/2 (approximately: p = 1e3)."""
    th = []
    for q in (0, 1, 1j, 1 + 1j):
        lk = -math.log(0.7 / (0.5 - 0.15) - 1)
        th += [0.0, 0.0, q.real, q.imag, lk, 0.0]
    return np.array(th + [math.log(3.5)] * 3)


def search(seed, gens_max=60, lam=8, lock_affine=False):
    """(1, lam) evolution strategy with step-size adaptation; starts from the affine family pulled in (p finite)."""
    rng = np.random.default_rng(seed)
    train = maps(TRAIN)
    th = affine_theta()
    if seed % 2 == 0:  # even seeds: bring the repelling fixed points in from infinity, randomly
        for i in range(4):
            th[6 * i : 6 * i + 2] = rng.normal(0, 0.6, 2)
    else:  # odd seeds: start exactly at the affine control (u = 0) and let the search pull p in
        pass
    best_f, _ = score(orbit_dictionary(*decode(th)), train)
    sig = np.full(len(th), 0.25)
    log = []
    t0 = time.time()
    for gen in range(gens_max):
        kids = []
        for _ in range(lam):
            z = rng.normal(size=len(th))
            kid = th + sig * z
            if lock_affine:  # the control search: repelling fixed points stay at infinity (no inversion, no spiral centre)
                for i in range(4):
                    kid[6 * i : 6 * i + 2] = 0.0
            try:
                f, _ = score(orbit_dictionary(*decode(kid)), train)
            except (np.linalg.LinAlgError, FloatingPointError, ValueError):
                f = 9.0
            kids.append((f, kid))
        kids.sort(key=lambda t: t[0])
        if kids[0][0] < best_f:
            best_f, th = kids[0]
            sig *= 1.2
        else:
            sig *= 0.85
        log.append({"gen": gen, "best": best_f, "sigma": float(sig.mean()), "t": time.time() - t0})
        print(json.dumps(log[-1]), flush=True)
    return th, best_f, log


def main():
    os.makedirs(OUT, exist_ok=True)
    cmd = sys.argv[1]
    if cmd == "calib":
        base = json.load(open(f"{OUT}/evo_baselines.json"))["dct"]["test_cases"]
        _, res = score(dct_dictionary(), maps(TEST))
        diffs = {k: (res[k], base[k]) for k in res}
        mx = max(abs(a - b) for a, b in diffs.values())
        print("max |this coder - PR 204| over", len(diffs), "cases:", mx)
        json.dump({"max_abs_diff": mx, "cases": diffs}, open(f"{OUT}/terrain_calib.json", "w"), indent=1)
    elif cmd == "controls":
        R = {}
        fams = {"dct": dct_dictionary(), "affine": orbit_dictionary(AFFINE, [3.5] * 3), "random": random_dictionary(0, [3.5] * 3)}  # width tuned on train
        for nm, D in fams.items():
            tr, rtr = score(D, maps(TRAIN))
            te, rte = score(D, maps(TEST))
            R[nm] = {"train": tr, "test": te, "test_cases": rte}
            print(nm, round(tr, 4), round(te, 4), flush=True)
        json.dump(R, open(f"{OUT}/terrain_controls.json", "w"), indent=1)
    elif cmd == "search":
        seed = int(sys.argv[2])
        gens_max = int(sys.argv[3]) if len(sys.argv) > 3 else 60
        lock = "--affine" in sys.argv
        th, f, log = search(seed, gens_max, lock_affine=lock)
        te, rte = score(orbit_dictionary(*decode(th)), maps(TEST))
        gens, widths = decode(th)
        eig = [{"p": [th[6 * i], th[6 * i + 1]], "q": [th[6 * i + 2], th[6 * i + 3]],
                "k": [complex(np.linalg.eigvals(g)[0] / np.linalg.eigvals(g)[1]).__abs__()]} for i, g in enumerate(gens)]
        json.dump({"seed": seed, "theta": th.tolist(), "train": f, "test": te, "test_cases": rte, "widths": widths,
                   "log": log}, open(f"{OUT}/terrain_search_s{seed}{'_affine' if lock else ''}.json", "w"), indent=1)
        print("test", te)


if __name__ == "__main__":
    main()
