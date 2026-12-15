"""The published benchmark's sampler, rebuilt from its paper, and the signature run on it.

Djeacoumar and others (2025) test on 100 random IFS "following Anderson and Farrell (2022)", N drawn from {3, 10}. Their pictures sit on a host this
environment cannot reach, so the sampler is rebuilt here from Anderson and Farrell's Algorithms 1 and 2 (read from the paper, not from memory):
  alpha ~ U((5 + N) / 2, (6 + N) / 2); singular values by Algorithm 1 so that sum(s1 + 2 s2) = alpha exactly, 0 <= s2 <= s1 <= 1;
  A = R(theta) diag(s1, s2) R(phi) diag(d1, d2), theta, phi ~ U(-pi, pi), d ~ {-1, +1}; shifts ~ U(-1, 1)^2 (the bound is not given in the paper);
  walk probabilities proportional to |det A|; the picture's frame is the bounding box of the points (here with a quarter margin).
Not their pictures and not their scorer: a like-for-like claim still needs their files.

  python3 af_bench.py sig <parts dir> <seed base> <count per N>     the frozen signature (transform.py) on N = 3 and N = 10"""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, time, math
import numpy as np
from multiprocessing import Pool
import io, base64
from PIL import Image
import transform as T
def unpng(s): return np.array(Image.open(io.BytesIO(base64.b64decode(s))).convert("L"))[::-1] > 127

def sample_svs(n, alpha, rng):
    bl, bu = alpha - 3 * n + 3, alpha; out = []
    for k in range(n - 1):
        s1 = rng.uniform(max(0.0, bl / 3), min(1.0, bu)); bl -= s1; bu -= s1
        s2 = rng.uniform(max(0.0, bl / 2), min(s1, bu / 2)); bl = bl - 2 * s2 + 3; bu -= 2 * s2; out.append((s1, s2))
    s2 = rng.uniform(max(0.0, (bu - 1) / 2), bu / 3); out.append((bu - 2 * s2, s2)); return out

def draw_af(n, seed):
    rng = np.random.default_rng(seed)
    while True:
        alpha = rng.uniform((5 + n) / 2, (6 + n) / 2); sv = sample_svs(n, alpha, rng); maps = []
        for s1, s2 in sv:
            th, ph = rng.uniform(-np.pi, np.pi, 2); R = lambda t: np.array([[np.cos(t), -np.sin(t)], [np.sin(t), np.cos(t)]]); L = R(th) @ np.diag([s1, s2]) @ R(ph) @ np.diag(rng.choice([-1.0, 1.0], 2)); t = rng.uniform(-1, 1, 2)
            A = complex(L[0, 0] + L[1, 1], L[1, 0] - L[0, 1]) / 2; B = complex(L[0, 0] - L[1, 1], L[1, 0] + L[0, 1]) / 2; maps.append((complex(t[0], t[1]), A, B))   # here as (shift, A, B): z -> shift + A z + B conj z
        if max(s1 for s1, s2 in sv) < 0.995: break   # a map with a singular value of 1 has no attractor to draw; drawn again (rare)
    return [fixed(m) for m in maps]

def fixed(m):
    """(shift, A, B) -> (fixed point q, A, B), the form transform.py uses."""
    t, A, B = m; M = np.array([[1 - A.real - B.real, A.imag - B.imag], [-A.imag - B.imag, 1 - A.real + B.real]]); q = np.linalg.solve(M, [t.real, t.imag]); return (complex(q[0], q[1]), A, B)

def strict(a, b):
    inter = (a & b).sum(); p = inter / max(b.sum(), 1); r = inter / max(a.sum(), 1); return float(2 * p * r / max(p + r, 1e-12)), float(inter / max((a | b).sum(), 1))

def job_sig(arg):
    parts, n, seed = arg; f = f"{parts}/af_{n}_{seed}.json"
    if os.path.exists(f): return
    print("start", n, seed, flush=True); maps = draw_af(n, seed); t0 = time.time(); pic = T.pic_from_maps(maps, seed=seed); r = T.analyse(pic, f"af {n} {seed}", maps, seed=seed + 1, verbose=False)
    found = [(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for m in r["maps"]]
    a, b = unpng(r["orig_png"]), unpng(r["inv_png"]); f1, iou = strict(a, b)   # the 512 grid, no tolerance, as in random_ifs.py
    json.dump(dict(n=n, seed=seed, truth=[[m[0].real, m[0].imag, m[1].real, m[1].imag, m[2].real, m[2].imag] for m in maps], found=[[m[0].real, m[0].imag, m[1].real, m[1].imag, m[2].real, m[2].imag] for m in found],
                   sig_f1=f1, sig_iou=iou, sig_match=r["f1"], seconds=round(time.time() - t0, 1), cover=float(a.mean())), open(f, "w"))
    print("done", n, seed, "found", len(found), "strict F1", None if f1 is None else round(f1, 3), "match", round(r["f1"], 3), round(time.time() - t0), "s", flush=True)

if __name__ == "__main__":
    if sys.argv[1] == "sig":
        parts, base, cnt = sys.argv[2], int(sys.argv[3]), int(sys.argv[4]); os.makedirs(parts, exist_ok=True)
        with Pool(4) as p: p.map(job_sig, [(parts, n, base + i) for i in range(cnt) for n in (3, 10)], chunksize=1)
