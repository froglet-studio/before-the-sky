"""The last leads on the fractal inverse, tried on fresh practice pictures before one final run on the benchmark.

What the verification showed: the benchmark's scoring first re-places every method's maps by their own point cloud's
box (centred, longer side 75% of the picture). Our search never saw that step. Its loss compares the candidate where
it stands in the picture's frame, so a stray map that throws a few points far away costs it almost nothing, and then
moves and shrinks the whole drawing when the benchmark re-places it. The leads here all follow from that:

  FLoss     the frozen search's loss with the benchmark's placement inside it: the candidate's cloud is placed by its
            own box onto the input picture's box before the two are compared (same blurs, same grid by default)
  polish    a short CMA-ES run under FLoss started at a finished result
  search    the full search under FLoss from the signature's maps or from a random start
  select    of several candidates, keep the one whose drawing, placed the benchmark's way, fits the INPUT picture best
            (F1 at the input's own 1,024 pixels; no parameter; the 15 December rule measured the fit without re-placing)
  export    a results folder as code rows for the benchmark's scoring (../verify/)

A candidate is ten maps as rows (t.re, t.im, A.re, A.im, B.re, B.im) in the picture's frame [-1, 1]^2, as in refine_set.py.
Only the input picture is used; the true code is read to draw that picture and for nothing else.

  python3 lead2.py polish <codes.json> <src dir>[@key] <dst dir> [evals=4000] [sigma=0.02] [G=128] [W=8000] [take=30]
  python3 lead2.py search <codes.json> <both dir> <dst dir> <sig|rand> [evals=12000] [G=128]
  python3 lead2.py select <codes.json> <out.json> <their|picture> name=dir[@key] ...
  python3 lead2.py export <codes.json> <src dir>[@key] <out.json>
<src dir> holds one file a picture: a lead_arms.py result ("maps" or "found", as (q, A, B) in the plane), a run.py result
("ours:rows" or "found:rows", as [a, b, c, d, e, f] in the plane) or one of ours ("x")."""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, time, math, warnings
warnings.filterwarnings("ignore")
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, os.path.dirname(os.path.dirname(HERE)))
import numpy as np
from multiprocessing import Pool
from scipy.ndimage import gaussian_filter
import transform as T, refine_set as RS, lead_arms as L

POOL = int(os.environ.get("POOL", "4"))

def parts(M):
    M = RS.clamp(np.asarray(M, float).reshape(-1, 6)); return M[:, 0] + 1j * M[:, 1], M[:, 2] + 1j * M[:, 3], M[:, 4] + 1j * M[:, 5]

def walk(M, U, burn):
    """Points of the attractor of rows M. Walkers start on the maps' fixed points, which lie on the attractor, so every
    point after them does too; maps are drawn with the benchmark renderer's weights, |det| + 0.01."""
    t, A, B = parts(M); w = np.abs(np.abs(A) ** 2 - np.abs(B) ** 2) + 0.01; cum = np.cumsum(w / w.sum()); n = len(t) - 1
    a = 1 - A; q = (np.conj(a) * t + B * np.conj(t)) / (np.abs(a) ** 2 - np.abs(B) ** 2)
    z = q[np.minimum(np.searchsorted(cum, U[0]), n)]; pts = []
    for s in range(1, len(U)):
        i = np.minimum(np.searchsorted(cum, U[s]), n); z = t[i] + A[i] * z + B[i] * np.conj(z)
        if s > burn: pts.append(z)
    return np.concatenate(pts)

def box(occ):
    """Centre and longer side of the occupied box of a square raster, in frame coordinates (pixel centres)."""
    R = occ.shape[0]; ys = np.nonzero(occ.any(1))[0]; xs = np.nonzero(occ.any(0))[0]; f = lambda i: (i + 0.5) / R * 2 - 1
    x0, x1, y0, y1 = f(xs[0]), f(xs[-1]), f(ys[0]), f(ys[-1]); return complex((x0 + x1) / 2, (y0 + y1) / 2), max(x1 - x0, y1 - y0)

def place(z, tc, te):
    """The benchmark's placement: the cloud's own box, centred, its longer side laid onto the target's."""
    z = z[np.isfinite(z)]
    if len(z) == 0: return None
    ext = max(np.ptp(z.real), np.ptp(z.imag))
    if not np.isfinite(ext) or ext < 1e-9: return None
    return (z - complex((z.real.min() + z.real.max()) / 2, (z.imag.min() + z.imag.max()) / 2)) * (te / ext) + tc

def raster(z, G):
    O = np.zeros(G * G, np.float32)
    if z is not None:
        ix = np.floor((z.real + 1) / 2 * G).astype(np.int64); iy = np.floor((z.imag + 1) / 2 * G).astype(np.int64); ok = (ix >= 0) & (ix < G) & (iy >= 0) & (iy < G); O[iy[ok] * G + ix[ok]] = 1.0
    return O.reshape(G, G)

class FLoss:
    def __init__(self, pic, seed, G=128, W=8000, burn=10, take=30, sig=RS.SIG, placed=True):
        R = pic.any[0].shape[0]; lev = int(round(math.log2(R / G))); self.G = G; self.burn = burn; self.placed = placed
        self.T = pic.any[lev].astype(np.float32); self.Tb = [gaussian_filter(self.T, s) for s in sig]; self.Tn = [float((b ** 2).sum()) for b in self.Tb]; self.sig = sig
        self.tc, self.te = box(pic.any[2]); self.U = np.random.default_rng(seed).random((1 + burn + take, W)); self.evals = 0
    def occ(self, x):
        z = walk(x, self.U, self.burn); return raster(place(z, self.tc, self.te) if self.placed else z, self.G)
    def __call__(self, x):
        self.evals += 1; O = self.occ(x); return float(sum(((gaussian_filter(O, s) - b) ** 2).sum() / n for s, b, n in zip(self.sig, self.Tb, self.Tn)))

def their_cloud(x, seed=4242, W=25000, more=320):
    """The benchmark renderer's own first batch, then more points: 25,000 walkers from uniform starts in [-5, 5]^2, 250
    steps of which the first 51 are dropped; the box of what is kept places the code (model_inference.py). The walkers
    then go on for `more` steps, which are the points drawn. Returns (points, box centre, box longer side)."""
    t, A, B = parts(x); w = np.abs(np.abs(A) ** 2 - np.abs(B) ** 2) + 0.01; cum = np.cumsum(w / w.sum()); n = len(t) - 1; rng = np.random.default_rng(seed)
    z = rng.uniform(-5, 5, W) + 1j * rng.uniform(-5, 5, W); lo = [np.inf, np.inf]; hi = [-np.inf, -np.inf]; pts = []
    for s in range(250 + more):
        i = np.minimum(np.searchsorted(cum, rng.random(W)), n); z = t[i] + A[i] * z + B[i] * np.conj(z)
        if 51 <= s < 250: lo = [min(lo[0], z.real.min()), min(lo[1], z.imag.min())]; hi = [max(hi[0], z.real.max()), max(hi[1], z.imag.max())]
        if s >= 250: pts.append(z)
    return np.concatenate(pts), complex((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2), max(hi[0] - lo[0], hi[1] - lo[1])

def fit(pic, x, placed=True, seed=4242):
    """F1 at the input's own 1,024 pixels between the input picture and the candidate's drawing (8 million points),
    placed as the benchmark's renderer places it when `placed`, else left where it stands in the picture's frame."""
    if x is None or len(x) == 0: return 0.0
    inp = pic.any[2]; tc, te = box(inp); z, c, ext = their_cloud(x, seed)
    if placed: z = (z - c) * (te / ext) + tc if np.isfinite(ext) and ext > 1e-9 else None
    o = raster(z, inp.shape[0]) > 0; tp = float((inp & o).sum()); return 2 * tp / max(float(inp.sum() + o.sum()), 1.0)

def rows_out(x):
    """Frame rows -> benchmark code rows [a, b, c, d, e, f] (x' = a x + b y + e, y' = c x + d y + f); the frame is free, the benchmark re-places."""
    t, A, B = parts(x); return [[float(A[i].real + B[i].real), float(-A[i].imag + B[i].imag), float(A[i].imag + B[i].imag), float(A[i].real - B[i].real), float(t[i].real), float(t[i].imag)] for i in range(len(t))]

def picture(code):
    """The input picture of a code. With LEAD2_PICTURES=<folder of the authors' fdb_K.png> it is their picture file, read as the frozen run read it
    (../run.py: grey above zero, rows flipped to y up, each pixel a 4 x 4 block of the 4096 Pic, in the code's window). Without it, the stand-in
    every arm has used: the true code drawn at 1,024 pixels by our renderer."""
    k = int(code["name"].split("_")[1]); D = os.environ.get("LEAD2_PICTURES")
    if D:
        import pub
        from PIL import Image
        occ = (np.array(Image.open(os.path.join(D, code["name"] + ".png")).convert("L")) > 0)[::-1]; assert occ.shape == (1024, 1024), occ.shape
        return k, pub.pic_from_occ(occ, code["window"], seed=L.SEED0 + k)
    pic, _ = L.picture(code, "rand", L.SEED0 + k); return k, pic

def read(src, code, pic):
    """A candidate from a results folder as frame rows, or None."""
    d, key = (src.split("@") + [None])[:2]; f = os.path.join(d, code["name"] + ".json")
    if not os.path.exists(f): return None
    r = json.load(open(f)); key = key or ("x" if "x" in r else "maps")
    if key == "x": return np.array(r["x"]).reshape(-1, 6) if r.get("x") else None
    if key.endswith(":rows"): m = r.get(key[:-5]); return RS.norm_maps(pic, L.to_qab(m)) if m else None      # run.py's results: [a, b, c, d, e, f] in the plane
    m = r.get(key)
    return RS.norm_maps(pic, [(complex(a[0], a[1]), complex(a[2], a[3]), complex(a[4], a[5])) for a in m]) if m else None

def job_polish(arg):
    code, src, dst, evals, sigma, G, W, take = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = picture(code); x0 = read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    loss = FLoss(pic, 50000 + k, G=G, W=W, take=take); l0 = loss(x0); x, fb = RS.search(loss, x0, sigma, evals, 51000 + k)
    if fb > l0: x, fb = x0, l0
    res = dict(name=code["name"], N=code["N"], x=np.asarray(x).reshape(-1, 6).tolist(), loss0=l0, loss=fb, evals=evals, G=G, seconds=round(time.time() - t0, 1), fit0=fit(pic, x0), fit=fit(pic, x))
    json.dump(res, open(out, "w")); print("polish", code["name"], "N", code["N"], "loss", round(l0, 4), "->", round(fb, 4), "fit", round(res["fit0"], 3), "->", round(res["fit"], 3), res["seconds"], "s", flush=True)

def job_search(arg):
    code, both, dst, start, evals, G = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = picture(code); rng = np.random.default_rng(L.SEED0 + k + 77); loss = FLoss(pic, 50000 + k, G=G); t0 = time.time(); found = read(both + "@found", code, pic) if start == "sig" else None
    if found is not None: x, fb = RS.search(loss, RS.signature_start(found, rng), 0.03, evals, 52000 + k)
    else: x, fb = RS.search(loss, RS.random_start(rng), 0.2, evals, 53000 + k)
    res = dict(name=code["name"], N=code["N"], x=np.asarray(x).reshape(-1, 6).tolist(), loss=fb, evals=evals, G=G, start="signature" if found is not None else "random", seconds=round(time.time() - t0, 1), fit=fit(pic, x))
    json.dump(res, open(out, "w")); print("search", start, code["name"], "N", code["N"], res["start"], "loss", round(fb, 4), "fit", round(res["fit"], 3), res["seconds"], "s", flush=True)

def job_select(arg):
    code, placed, cands = arg; k, pic = picture(code); X = {n: read(s, code, pic) for n, s in cands}; F = {n: fit(pic, x, placed) for n, x in X.items()}; best = max(F, key=F.get)
    print("select", code["name"], "N", code["N"], best, {n: round(v, 3) for n, v in F.items()}, flush=True)
    return dict(name=code["name"], N=code["N"], chose=best, fit=F, maps=rows_out(X[best]) if X[best] is not None else [])

def job_export(arg):
    code, src = arg; k, pic = picture(code); x = read(src, code, pic); return dict(name=code["name"], N=code["N"], maps=rows_out(x) if x is not None else [])

if __name__ == "__main__":
    cmd = sys.argv[1]; codes = json.load(open(sys.argv[2])); a = sys.argv[3:]; num = lambda i, d, f=float: f(a[i]) if len(a) > i else d
    with Pool(POOL) as p:
        if cmd == "polish":
            os.makedirs(a[1], exist_ok=True); p.map(job_polish, [(c, a[0], a[1], int(num(2, 4000)), num(3, 0.02), int(num(4, 128)), int(num(5, 8000)), int(num(6, 30))) for c in codes], chunksize=1)
        elif cmd == "search":
            os.makedirs(a[1], exist_ok=True); p.map(job_search, [(c, a[0], a[1], a[2], int(num(3, 12000)), int(num(4, 128))) for c in codes], chunksize=1)
        elif cmd == "select":
            res = p.map(job_select, [(c, a[1] == "their", [s.split("=", 1) for s in a[2:]]) for c in codes], chunksize=1); json.dump(res, open(a[0], "w"))
            print({n: sum(r["chose"] == n for r in res) for n in sorted({r["chose"] for r in res})})
        elif cmd == "export":
            json.dump(p.map(job_export, [(c, a[0]) for c in codes], chunksize=1), open(a[1], "w"))
