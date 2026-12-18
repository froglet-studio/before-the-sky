"""Signature, then a short local search: does reading the maps off the signature give a search a start that a random start cannot match?

Three arms on each picture, scored the same way (strict F1 and IoU on the 512 grid, the maps drawn by the same long random walk that drew the picture):
  signature   the maps transform.py returns, as they are
  random      a covariance-matrix evolution search (CMA-ES) over ten maps from a random start: the 'evolutionary' baseline of the literature
  both        the same search, same budget, started from the signature's maps (free slots filled with products of them, which change nothing)
The search sees the picture only through a 128-cell occupancy grid compared at three blurs. It is not told how many maps the picture has.

  python3 refine_set.py <parts dir> [evals]      every af_*.json in the folder that has no refine result yet"""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, time, math, warnings
warnings.filterwarnings("ignore")
import numpy as np
from multiprocessing import Pool
from scipy.ndimage import gaussian_filter
import cma
import transform as T, af_bench as AF

K = 10; G = 128; W = 8000; BURN = 30; TAKE = 30; SIG = (1.5, 4.0); SMAX = 0.985

def norm_maps(pic, maps):
    """(q, A, B) in the picture's plane -> rows (t.re, t.im, A.re, A.im, B.re, B.im) in the frame's own coordinates, where the frame is [-1, 1]^2."""
    h = pic.side / 2; c = complex(pic.x0 + h, pic.y0 + h); out = []
    for q, A, B in maps: t = q - A * q - B * np.conj(q); out.append([((t + A * c + B * np.conj(c) - c) / h).real, ((t + A * c + B * np.conj(c) - c) / h).imag, A.real, A.imag, B.real, B.imag])
    return np.array(out)
def plane_maps(pic, x):
    h = pic.side / 2; c = complex(pic.x0 + h, pic.y0 + h); out = []
    for r in clamp(np.asarray(x).reshape(-1, 6)):
        t, A, B = complex(r[0], r[1]), complex(r[2], r[3]), complex(r[4], r[5]); tp = t * h + c - A * c - B * np.conj(c); out.append(AF.fixed((tp, A, B)))
    return out
def clamp(M):
    M = M.copy(); s = np.hypot(M[:, 2], M[:, 3]) + np.hypot(M[:, 4], M[:, 5]); f = np.minimum(1.0, SMAX / np.maximum(s, 1e-9)); M[:, 2:] *= f[:, None]; return M
def compose(a, b):
    t1, A1, B1 = complex(a[0], a[1]), complex(a[2], a[3]), complex(a[4], a[5]); t2, A2, B2 = complex(b[0], b[1]), complex(b[2], b[3]), complex(b[4], b[5])
    t = t1 + A1 * t2 + B1 * np.conj(t2); A = A1 * A2 + B1 * np.conj(B2); B = A1 * B2 + B1 * np.conj(A2); return [t.real, t.imag, A.real, A.imag, B.real, B.imag]

class Loss:
    def __init__(self, pic, seed):
        lev = int(round(math.log2(pic.any[0].shape[0] / G))); self.T = pic.any[lev].astype(np.float32); self.Tb = [gaussian_filter(self.T, s) for s in SIG]; self.Tn = [float((b ** 2).sum()) for b in self.Tb]
        rng = np.random.default_rng(seed); self.U = rng.random((BURN + TAKE, W)); self.z0 = rng.uniform(-1, 1, W) + 1j * rng.uniform(-1, 1, W); self.evals = 0
    def occ(self, x):
        M = clamp(np.asarray(x).reshape(-1, 6)); t = M[:, 0] + 1j * M[:, 1]; A = M[:, 2] + 1j * M[:, 3]; B = M[:, 4] + 1j * M[:, 5]
        w = np.sqrt(np.abs(np.abs(A) ** 2 - np.abs(B) ** 2) + 0.01); cum = np.cumsum(w / w.sum()); z = self.z0.copy(); pts = []
        for s in range(BURN + TAKE):
            i = np.minimum(np.searchsorted(cum, self.U[s]), len(M) - 1); z = t[i] + A[i] * z + B[i] * np.conj(z)
            if s >= BURN: pts.append(z)
        z = np.concatenate(pts); ix = np.floor((z.real + 1) / 2 * G).astype(np.int64); iy = np.floor((z.imag + 1) / 2 * G).astype(np.int64); ok = (ix >= 0) & (ix < G) & (iy >= 0) & (iy < G)
        O = np.zeros(G * G, np.float32); O[iy[ok] * G + ix[ok]] = 1.0; return O.reshape(G, G), 1.0 - ok.mean()
    def __call__(self, x):
        self.evals += 1; O, out = self.occ(x); return float(sum(((gaussian_filter(O, s) - b) ** 2).sum() / n for s, b, n in zip(SIG, self.Tb, self.Tn)) + 0.5 * out)

def random_start(rng):
    """Ten maps from the benchmark's own sampler, fixed points spread over the frame."""
    maps = AF.draw_af(K, int(rng.integers(1 << 30))); out = []
    for q, A, B in maps: q = complex(*rng.uniform(-0.7, 0.7, 2)); t = q - A * q - B * np.conj(q); out.append([t.real, t.imag, A.real, A.imag, B.real, B.imag])
    return np.array(out)
def signature_start(rows, rng):
    rows = [list(r) for r in rows][:K]; base = list(rows); pairs = [(i, j) for i in range(len(base)) for j in range(len(base))]; rng.shuffle(pairs)
    for i, j in pairs:
        if len(rows) >= K: break
        rows.append(compose(base[i], base[j]))
    while len(rows) < K: rows.append(list(base[len(rows) % len(base)]))
    return np.array(rows)
def search(loss, x0, sigma0, evals, seed):
    es = cma.CMAEvolutionStrategy(np.asarray(x0).ravel(), sigma0, dict(maxfevals=evals, verbose=-9, seed=seed, tolfun=0, tolx=0, tolstagnation=10 ** 9)); 
    while not es.stop(): X = es.ask(); es.tell(X, [loss(x) for x in X])
    return es.result.xbest, float(es.result.fbest)
GRIDS = (512, 1024, 2048, 4096)   # the full view at 1, 2, 4 and 8 times zoom: the published benchmark also scores zoomed views, up to 8 times
def score(pic, maps, seed=12345, walkers=40000, steps=1000):
    """Strict F1 and IoU with no tolerance at each grid, both sides drawn by the same long random walk in the same frame (as the published benchmark
    draws both). Returns {grid: [F1, IoU]}; "zoom" is the mean over the four grids."""
    R = pic.any[0].shape[0]; o = np.zeros(R * R, bool)
    if maps:
        rng = np.random.default_rng(seed)
        for z in T.chaos(maps, walkers, steps, 40, rng):
            ix = np.floor((z.real - pic.x0) / pic.side * R).astype(np.int64); iy = np.floor((z.imag - pic.y0) / pic.side * R).astype(np.int64); ok = (ix >= 0) & (ix < R) & (iy >= 0) & (iy < R); o[iy[ok] * R + ix[ok]] = True
    o = o.reshape(R, R); out = {}
    for g in GRIDS: k = R // g; out[str(g)] = list(AF.strict(pic.any[int(round(math.log2(k)))], o.reshape(g, k, g, k).any((1, 3))))
    out["zoom"] = [float(np.mean([out[str(g)][i] for g in GRIDS])) for i in (0, 1)]; return out
def job(arg):
    f, evals = arg; d = json.load(open(f)); out = f.replace(".json", ".refine.json")
    if os.path.exists(out): return
    print("start", f, flush=True); maps = [(complex(m[0], m[1]), complex(m[2], m[3]), complex(m[4], m[5])) for m in d["truth"]]; found = [(complex(m[0], m[1]), complex(m[2], m[3]), complex(m[4], m[5])) for m in d["found"]]
    pic = T.pic_from_maps(maps, seed=d["seed"]); rng = np.random.default_rng(d["seed"] + 77); loss = Loss(pic, d["seed"] + 5); res = dict(n=d["n"], seed=d["seed"], evals=evals, n_found=len(found))
    res["truth"] = score(pic, maps); res["signature"] = score(pic, found); res["loss_truth"] = loss(norm_maps(pic, maps)); t0 = time.time()
    x, fb = search(loss, random_start(rng), 0.2, evals, d["seed"] + 1); res["random"] = score(pic, plane_maps(pic, x)); res["loss_random"] = fb; res["random_maps"] = np.asarray(x).reshape(-1, 6).tolist(); res["seconds_random"] = round(time.time() - t0, 1); t0 = time.time()
    if found: x, fb = search(loss, signature_start(norm_maps(pic, found), rng), 0.03, evals, d["seed"] + 2); res["both"] = score(pic, plane_maps(pic, x)); res["loss_both"] = fb; res["both_maps"] = np.asarray(x).reshape(-1, 6).tolist()
    else: res["both"] = res["random"]; res["loss_both"] = res["loss_random"]   # nothing to start from: the search is the random one
    res["seconds_both"] = round(time.time() - t0, 1); res["seconds_signature"] = d["seconds"]; json.dump(res, open(out, "w")); sh = lambda k: [round(res[k]["512"][0], 3), round(res[k]["zoom"][0], 3)]
    print("done", f, "N", d["n"], "found", len(found), "F1 at 512 and with zoom: truth", sh("truth"), "signature", sh("signature"), "random", sh("random"), "both", sh("both"), res["seconds_random"], res["seconds_both"], "s", flush=True)

if __name__ == "__main__":
    parts = sys.argv[1]; evals = int(sys.argv[2]) if len(sys.argv) > 2 else 20000; fs = sorted(os.path.join(parts, f) for f in os.listdir(parts) if f.startswith("af_") and f.endswith(".json") and ".refine" not in f)
    with Pool(4) as p: p.map(job, [(f, evals) for f in fs], chunksize=1)
