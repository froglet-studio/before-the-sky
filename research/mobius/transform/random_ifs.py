"""Held-out test of the inverse transform: random iterated function systems it has never seen.

The eleven classics were used while the method was built, so they prove little. Here the maps are drawn at random (fixed seed,
drawn once, never tuned on) and the transform must return maps whose attractor matches the picture.

  sim     random similarity maps (zoom-and-turn, or mirror): the class the transform searches
  affine  random general affine maps (squash): outside the class, expected to fail; run to state the limit in numbers

Scores: the transform's own match (F1 with one pixel of tolerance on the 512 grid), and strict F1 and IoU with no tolerance."""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, io, json, base64, time, math
import numpy as np
from multiprocessing import Pool
from PIL import Image
import transform as T
PARTS = "random_parts"

def draw_style(n, i):
    """A harder group in the style of the sampler the published benchmarks cite (Anderson and Farrell 2022), rebuilt from memory, not their files:
    n maps whose singular values satisfy sum(s1 + 2 s2) = alpha, alpha uniform in [(5 + n) / 2, (6 + n) / 2], s2 <= s1 <= 1; rotations either side,
    random sign flips, shifts uniform in [-1, 1]^2. Maps may be nearly singular or nearly the identity along one direction."""
    rng = np.random.default_rng(7000 + 100 * n + i); alpha = rng.uniform((5 + n) / 2, (6 + n) / 2)
    while True:
        s1 = rng.uniform(0.05, 1, n); s2 = rng.uniform(0, 1, n) * s1; f = alpha / (s1 + 2 * s2).sum(); s1, s2 = s1 * f, s2 * f
        if s1.max() < 0.98: break
    maps = []
    for k in range(n):
        a, b = 2 * np.pi * rng.random(2); R = lambda t: np.array([[np.cos(t), -np.sin(t)], [np.sin(t), np.cos(t)]]); L = R(a) @ np.diag([s1[k], s2[k]]) @ R(b) @ np.diag(rng.choice([-1.0, 1.0], 2)); t = rng.uniform(-1, 1, 2)
        qv = np.linalg.solve(np.eye(2) - L, t); A = complex(L[0, 0] + L[1, 1], L[1, 0] - L[0, 1]) / 2; B = complex(L[0, 0] - L[1, 1], L[1, 0] + L[0, 1]) / 2; maps.append((complex(qv[0], qv[1]), A, B))
    return maps

def draw(kind, i):
    if kind.startswith("style"): return draw_style(int(kind[5:]), i)
    rng = np.random.default_rng(1000 * (1 if kind == "sim" else 2) + i); n = int(rng.integers(2, 6))
    while True:
        q = rng.uniform(-1, 1, n) + 1j * rng.uniform(-1, 1, n)
        if n == 1 or min(abs(q[a] - q[b]) for a in range(n) for b in range(a)) >= 0.3: break
    maps = []
    for k in range(n):
        if kind == "sim":
            c = rng.uniform(0.3, 0.7) * np.exp(2j * np.pi * rng.random()); mirror = rng.random() < 0.3
            maps.append((complex(q[k]), 0j if mirror else complex(c), complex(c) if mirror else 0j))
        else:   # singular values s1 >= s2 in [0.3, 0.7], random rotations either side, random handedness
            s1, s2 = sorted(rng.uniform(0.3, 0.7, 2))[::-1]; a, b = 2 * np.pi * rng.random(2); flip = rng.random() < 0.3
            A = (s1 + s2) / 2 * np.exp(1j * a); B = (s1 - s2) / 2 * np.exp(1j * b)
            maps.append((complex(q[k]), complex(B if flip else A), complex(A if flip else B)))
    return maps

def unpng(s): return np.array(Image.open(io.BytesIO(base64.b64decode(s))).convert("L"))[::-1] > 127

def job(arg):
    kind, i = arg; f = f"{PARTS}/{kind}_{i:03d}.json"
    if os.path.exists(f): return json.load(open(f))
    maps = draw(kind, i); t0 = time.time()
    r = T.analyse(T.pic_from_maps(maps, seed=i), f"{kind} {i}", maps, seed=i + 1, verbose=False)
    L = [np.array([[(m[1] + m[2]).real, (m[2] - m[1]).imag], [(m[1] + m[2]).imag, (m[1] - m[2]).real]]) for m in maps]; sv = [np.linalg.svd(l, compute_uv=False).tolist() for l in L]
    a, b = unpng(r["orig_png"]), unpng(r["inv_png"]); inter = (a & b).sum(); p = inter / max(b.sum(), 1); rc = inter / max(a.sum(), 1)
    dim = None
    try:
        from scipy.optimize import brentq
        zs = [max(abs(abs(m[1]) ** 2 - abs(m[2]) ** 2) ** 0.5, 1e-6) for m in maps]; dim = float(brentq(lambda d: sum(z ** d for z in zs) - 1, 0.01, 20))
    except Exception: pass
    out = dict(kind=kind, i=i, n_true=len(maps), n_found=len(r["maps"]), f1=r["f1"], strict_f1=float(2 * p * rc / max(p + rc, 1e-12)), iou=float(inter / max((a | b).sum(), 1)),
               cover=float(a.mean()), dim=dim, singular=sv, coverage=r["coverage"], contained=r["contained"], seconds_signature=r.get("seconds_signature"), seconds_fit=r.get("seconds_fit"), seconds=round(time.time() - t0, 1), truth=[[m[0].real, m[0].imag, m[1].real, m[1].imag, m[2].real, m[2].imag] for m in maps], found=r["maps"],
               orig_png=r["orig_png"], inv_png=r["inv_png"])
    json.dump(out, open(f, "w")); print(kind, i, "maps", len(maps), "found", out["n_found"], "match", round(out["f1"], 3), "strict", round(out["strict_f1"], 3), "iou", round(out["iou"], 3), "dim", None if dim is None else round(dim, 2), out["seconds"], "s", flush=True)
    return out

if __name__ == "__main__":
    # usage: random_ifs.py <parts dir> <out json> kind:count ...   e.g.  random_parts_v3 random_ifs_v3.json affine:40 sim:20 style3:8 style10:8
    PARTS = sys.argv[1]; os.makedirs(PARTS, exist_ok=True); groups = [(a.split(":")[0], int(a.split(":")[1])) for a in sys.argv[3:]]
    with Pool(4) as p: res = p.map(job, [(k, i) for k, n in groups for i in range(n)], chunksize=1)
    json.dump([{k: v for k, v in r.items() if not k.endswith("png")} for r in res], open(sys.argv[2], "w"))
    for kind in [k for k, n in groups]:
        x = [r for r in res if r["kind"] == kind]
        if x: print(kind, len(x), "median match", round(float(np.median([r["f1"] for r in x])), 3), "mean", round(float(np.mean([r["f1"] for r in x])), 3), ">=0.95:", sum(r["f1"] >= 0.95 for r in x), "strict F1 mean", round(float(np.mean([r["strict_f1"] for r in x])), 3), "IoU mean", round(float(np.mean([r["iou"] for r in x])), 3), "median s", float(np.median([r["seconds"] for r in x])))
