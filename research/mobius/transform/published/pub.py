"""Reading the published benchmark (Djeacoumar and others 2025) for our method and scorer.

Their files (fetch.sh downloads them; nothing of theirs is kept in this repository):
  full/ifs/fdb_K.png          the input picture, 1024 x 1024 grey (stored as RGB), the shape centred with 25% padding:
                              its longer side fills the middle 75% (pixels 128 to 895)
  full/ifs_codes/fdb_K.json   the true code: ifs_m (N 2x2 matrices), ifs_t (N shifts), ifs_p (probabilities)
  opt/ours/fdb_K.pth          their method's output: a pickled list of 10 maps, each M = U diag(sigmoid(s)) V^T, b = tanh(l)
                              (U, V from QR of the raw au, av); read without torch and without running pickled code (safepth.py)
  opt/evol_pcov/fdb_K.json    their evolutionary baseline's output (ifs_m, ifs_t)
The benchmark is K = 0..99 (fdb_104, 233, 234 are extra pictures; 104 has no probabilities).
A map row is [a, b, c, d, e, f]: x' = a x + b y + e, y' = c x + d y + f."""
import os, sys, json, math
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
import transform as T, af_bench as AF
import safepth

FILL = 0.75   # their pictures: longer side of the point cloud's box = 75% of the picture
K_ALL = list(range(100))

def rows_gt(D, k):
    c = json.load(open(f"{D}/full/ifs_codes/fdb_{k}.json")); M = np.array(c["ifs_m"]); t = np.array(c["ifs_t"])
    return [[*M[i].ravel(), *t[i]] for i in range(len(M))], list(c.get("ifs_p", []))

def rows_evol(D, k):
    c = json.load(open(f"{D}/opt/evol_pcov/fdb_{k}.json")); M = np.array(c["ifs_m"]); t = np.array(c["ifs_t"]); return [[*M[i].ravel(), *t[i]] for i in range(len(M))]

def qfix(a):
    Q, R = np.linalg.qr(a); s = np.sign(np.diag(R)); s[s == 0] = 1; return Q * s[None, :]   # Gram-Schmidt on the columns (R with a positive diagonal)

def rows_theirs(D, k, variant=("cols", "sig", "tanh")):
    o = safepth.load(f"{D}/opt/ours/fdb_{k}.pth"); out = []
    for f in o["contractive_functions"]:
        st = f.state if isinstance(f.state, dict) else f.__dict__; ll = st["_modules"]["ll"]; ls = ll.state if isinstance(ll.state, dict) else ll.__dict__
        g = lambda n: safepth.tensor(ls[n]) if safepth.tensor(ls[n]) is not None else safepth.tensor(ls["_parameters"][n])
        au, av, ps, lb = (np.asarray(g(n), float) for n in ("au", "av", "psigmas", "lbias"))
        if ls.get("flip"): raise ValueError("flip set")
        cols, sg, th = variant
        U = qfix(au) if cols == "cols" else qfix(au.T).T; V = qfix(av) if cols == "cols" else qfix(av.T).T
        S = 1 / (1 + np.exp(-ps)) if sg == "sig" else ps; b = np.tanh(lb) if th == "tanh" else lb
        M = U @ np.diag(S) @ V.T; out.append([*M.ravel(), *b])
    return out

def to_maps(rows):
    """[a, b, c, d, e, f] -> (fixed point q, A, B), z -> q + A (z - q) + B conj(z - q), the form transform.py uses."""
    out = []
    for a, b, c, d, e, f in rows:
        A = complex(a + d, c - b) / 2; B = complex(a - d, c + b) / 2
        if abs(A) + abs(B) >= 1: continue          # largest singular value >= 1: no attractor (dropped and counted by the caller)
        out.append(AF.fixed((complex(e, f), A, B)))
    return out

def cloud(maps, seed=1, walkers=20000, steps=400):
    rng = np.random.default_rng(seed); return np.concatenate(list(T.chaos(maps, walkers, steps, 40, rng)))

def window(maps, seed=1):
    """Their frame: the point cloud's box, centred, its longer side 75% of the picture. Returns (x0, y0, side)."""
    z = cloud(maps, seed); cx, cy = (z.real.min() + z.real.max()) / 2, (z.imag.min() + z.imag.max()) / 2
    side = max(np.ptp(z.real), np.ptp(z.imag)) / FILL; return cx - side / 2, cy - side / 2, side

def renorm(maps, win, seed=1):
    """Move maps by a uniform scale and shift so their own cloud sits in the frame `win` as their renderer puts it (25% padding)."""
    x0, y0, side = window(maps, seed); X0, Y0, S = win; s = S / side
    # z -> s (z - c0) + c1 with c0 = (x0, y0), c1 = (X0, Y0): conjugate each map
    c0, c1 = complex(x0, y0), complex(X0, Y0); out = []
    for q, A, B in maps: out.append((s * (q - c0) + c1, A, B))   # a map conjugated by a similarity of positive scale and no turn keeps A and B; its fixed point moves
    return out

def picture(D, k, thr, flip):
    g = np.array(Image.open(f"{D}/full/ifs/fdb_{k}.png").convert("L")); occ = g > thr
    return occ[::-1] if flip else occ      # rows from the bottom (y up), as Pic expects

def draw(maps, win, R, seed=12345, walkers=40000, steps=1000):
    x0, y0, side = win; o = np.zeros(R * R, bool); rng = np.random.default_rng(seed)
    for z in T.chaos(maps, walkers, steps, 40, rng):
        ix = np.floor((z.real - x0) / side * R).astype(np.int64); iy = np.floor((z.imag - y0) / side * R).astype(np.int64); ok = (ix >= 0) & (ix < R) & (iy >= 0) & (iy < R); o[iy[ok] * R + ix[ok]] = True
    return o.reshape(R, R)

def pic_from_occ(occ, win, seed=0, npts=200000):
    """The 4096 Pic the method expects from a 1024 occupancy: each pixel a 4 x 4 block; sample points uniform in the occupied cells."""
    big = np.kron(occ, np.ones((4, 4), bool)); x0, y0, side = win; R = big.shape[0]; rng = np.random.default_rng(seed)
    iy, ix = np.nonzero(big); sel = rng.integers(0, len(iy), npts)
    pts = (x0 + (ix[sel] + rng.random(npts)) / R * side) + 1j * (y0 + (iy[sel] + rng.random(npts)) / R * side)
    return T.Pic(big, x0, y0, side, pts)

def pic_from_draw(occ4096, win):
    x0, y0, side = win; return T.Pic(occ4096, x0, y0, side, np.zeros(1, complex))
