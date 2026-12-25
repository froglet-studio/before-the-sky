"""A sharper last pass for the recipe (sharp_bars.json): the search under the benchmark's placement, at the picture's own pixels.

What the per-picture numbers showed: where the published maps do well the recipe is 0.01 to 0.03 behind, most in the
full view. Its last pass compares 256-cell grids blurred by 1.5 and 4 cells. Two things separate that from the judge:
  resolution   the benchmark scores 1,024 pixels (and zooms of them)
  coverage     the benchmark draws 50 million points and turns a pixel on if any point lands in it, so the image of a
               low-weight map is drawn in full; the loss draws 0.2 to 0.6 million points with the same weights
               (|det| + 0.01) and hardly sees those images, nor the box they stretch
SLoss is lead2.FLoss with both made adjustable: any grid, and a walk whose map choice mixes the benchmark's weights
with equal weights (mix = 0 is FLoss's walk). The support of the attractor does not depend on the weights, so a mixed
walk draws the same set, only more evenly. bench_occ draws a candidate as the benchmark's renderer does (its own first
batch's box, then 50 million points, any point turns a pixel on) and is the yardstick the loss's drawing is checked on.

  python3 sharp.py fidelity <codes.json> <src dir> <out.json> [count=8]          how well each loss drawing matches the judge's
  python3 sharp.py polish <codes.json> <src dir> <dst dir> <evals> <sigma> <G> <W> <take> <mix> [blurs=1.5,4]
  python3 sharp.py permap <codes.json> <src dir> <dst dir> <evals per map> <sigma> <G> <W> <take> <mix> [sweeps=1]
  python3 sharp.py jpolish <codes.json> <src dir> <dst dir> <evals> <sigma> <steps drawn> <draws> [blur=1.5,4] [permap]     the judge's drawing in the loss"""
import os, sys, json, time, math
import numpy as np
from multiprocessing import Pool
from scipy.ndimage import gaussian_filter
import lead2 as Z
from lead2 import RS

def walk_mix(M, U, burn, mix):
    """lead2.walk with the map drawn from (1 - mix) * the benchmark's weights + mix * equal weights."""
    t, A, B = Z.parts(M); w = np.abs(np.abs(A) ** 2 - np.abs(B) ** 2) + 0.01; p = (1 - mix) * w / w.sum() + mix / len(t); cum = np.cumsum(p / p.sum()); n = len(t) - 1
    a = 1 - A; q = (np.conj(a) * t + B * np.conj(t)) / (np.abs(a) ** 2 - np.abs(B) ** 2)
    z = q[np.minimum(np.searchsorted(cum, U[0]), n)]; pts = []
    for s in range(1, len(U)):
        i = np.minimum(np.searchsorted(cum, U[s]), n); z = t[i] + A[i] * z + B[i] * np.conj(z)
        if s > burn: pts.append(z)
    return np.concatenate(pts)

class SLoss:
    """FLoss at any grid, with the mixed walk. Same value as lead2.FLoss when mix = 0 and sig = RS.SIG."""
    def __init__(self, pic, seed, G=512, W=32000, burn=10, take=40, mix=0.5, sig=RS.SIG):
        R = pic.any[0].shape[0]; lev = int(round(math.log2(R / G))); self.G = G; self.burn = burn; self.mix = mix; self.sig = sig
        self.T = pic.any[lev].astype(np.float32); self.Tb = [gaussian_filter(self.T, s) for s in sig]; self.Tn = [float((b ** 2).sum()) for b in self.Tb]
        self.tc, self.te = Z.box(pic.any[2]); self.U = np.random.default_rng(seed).random((1 + burn + take, W), dtype=np.float32); self.evals = 0
    def occ(self, x):
        return Z.raster(Z.place(walk_mix(x, self.U, self.burn, self.mix), self.tc, self.te), self.G)
    def __call__(self, x):
        self.evals += 1; O = self.occ(x); return float(sum(((gaussian_filter(O, s) - b) ** 2).sum() / n for s, b, n in zip(self.sig, self.Tb, self.Tn)))

def bench_occ(x, tc, te, G=1024, seed=4242, W=25000, steps=2000):
    """The candidate as the benchmark draws it: 25,000 walkers from uniform starts in [-5, 5]^2, the box of steps 51 to
    249 places the code, then W * steps points (50 million by default) are drawn; a pixel is on if any point lands in it."""
    t, A, B = Z.parts(x); w = np.abs(np.abs(A) ** 2 - np.abs(B) ** 2) + 0.01; cum = np.cumsum(w / w.sum()); n = len(t) - 1; rng = np.random.default_rng(seed)
    z = rng.uniform(-5, 5, W) + 1j * rng.uniform(-5, 5, W); lo = [np.inf, np.inf]; hi = [-np.inf, -np.inf]; O = np.zeros(G * G, bool)
    for s in range(250 + steps):
        i = np.minimum(np.searchsorted(cum, rng.random(W)), n); z = t[i] + A[i] * z + B[i] * np.conj(z)
        if 51 <= s < 250: lo = [min(lo[0], z.real.min()), min(lo[1], z.imag.min())]; hi = [max(hi[0], z.real.max()), max(hi[1], z.imag.max())]
        if s == 250: c = complex((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2); ext = max(hi[0] - lo[0], hi[1] - lo[1])
        if s >= 250:
            p = (z - c) * (te / ext) + tc; ix = np.floor((p.real + 1) / 2 * G).astype(np.int64); iy = np.floor((p.imag + 1) / 2 * G).astype(np.int64); ok = (ix >= 0) & (ix < G) & (iy >= 0) & (iy < G); O[iy[ok] * G + ix[ok]] = True
    return O.reshape(G, G), ext

f1 = lambda a, b: 2 * float((a & b).sum()) / max(float(a.sum() + b.sum()), 1.0)

def judge_lib():
    """judge_draw.c as a shared library: JUDGE_SO if set, else built once beside the system's temporary files."""
    import ctypes, hashlib, subprocess, tempfile
    src = os.path.join(Z.HERE, "judge_draw.c"); so = os.environ.get("JUDGE_SO") or os.path.join(tempfile.gettempdir(), "judge_draw_" + hashlib.sha256(open(src, "rb").read()).hexdigest()[:12] + ".so")
    if not os.path.exists(so): subprocess.check_call(["cc", "-O2", "-ffp-contract=off", "-fPIC", "-shared", "-o", so + f".{os.getpid()}", src, "-lm"]); os.replace(so + f".{os.getpid()}", so)
    lib = ctypes.CDLL(so); P = ctypes.POINTER; lib.judge_draw.restype = ctypes.c_long
    lib.judge_draw.argtypes = [P(ctypes.c_double), ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_uint64, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_int, P(ctypes.c_uint8), P(ctypes.c_double)]
    lib.collage.restype = ctypes.c_long; lib.collage.argtypes = [P(ctypes.c_double), ctypes.c_int, P(ctypes.c_double), ctypes.c_long, ctypes.c_int, P(ctypes.c_uint8)]
    lib.attr_draw.restype = ctypes.c_long; lib.attr_draw.argtypes = [P(ctypes.c_double), ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_uint64, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_int, P(ctypes.c_uint8), P(ctypes.c_double)]
    lib.exact_box.restype = ctypes.c_int; lib.exact_box.argtypes = [P(ctypes.c_double), ctypes.c_int, ctypes.c_int, P(ctypes.c_double)]
    lib.attr_draw_box.restype = ctypes.c_long; lib.attr_draw_box.argtypes = [P(ctypes.c_double), ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_uint64, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_int, P(ctypes.c_uint8), P(ctypes.c_double)]
    lib.box_walk.restype = ctypes.c_int; lib.box_walk.argtypes = [P(ctypes.c_double), ctypes.c_int, ctypes.c_int, ctypes.c_uint64, P(ctypes.c_double), P(ctypes.c_int), P(ctypes.c_int)]
    lib.walker_path.restype = ctypes.c_int; lib.walker_path.argtypes = [P(ctypes.c_double), ctypes.c_int, ctypes.c_uint64, ctypes.c_int, ctypes.c_int, P(ctypes.c_int), P(ctypes.c_double)]
    D = P(ctypes.c_double); lib.walk_splat.restype = ctypes.c_int; lib.walk_splat.argtypes = [D, ctypes.c_int, D, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_int, P(ctypes.c_uint8), D, D, D]
    lib.walk_back.restype = None; lib.walk_back.argtypes = [D, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_double, ctypes.c_int, P(ctypes.c_uint8), D, D, D, D, D, D, D]
    lib.both_on.restype = ctypes.c_long; lib.both_on.argtypes = [P(ctypes.c_uint8), P(ctypes.c_uint8), ctypes.c_long]; return lib

def code_rows(x):
    """Frame rows (t, A, B) -> [a, b, c, d, e, f] rows, clamped as every loss here clamps them."""
    t, A, B = Z.parts(x); return np.ascontiguousarray(np.stack([A.real + B.real, -A.imag + B.imag, A.imag + B.imag, A.real - B.real, t.real, t.imag], 1), dtype=np.float64)

class JLoss:
    """1 - F1 at the input picture's own 1,024 pixels, the candidate drawn the benchmark's way (judge_draw.c): its own
    first-batch box laid onto the input's box, `steps` drawn steps of 25,000 walkers, a pixel on if any point lands in
    it. The same random numbers for every candidate, so the loss is a fixed function of the maps. With `sig`, the
    frozen search's blurred squared difference on that drawing instead (to tell the drawing from the measure)."""
    def __init__(self, pic, seed, steps=400, walkers=25000, G=1024, sig=None):
        import ctypes
        self.ct = ctypes; self.lib = judge_lib(); self.G = G; self.steps = steps; self.walkers = walkers; self.seed = seed; self.sig = sig; R = pic.any[0].shape[0]; lev = int(round(math.log2(R / G)))
        self.T = np.ascontiguousarray(pic.any[lev] > 0, dtype=np.uint8); self.nT = int(self.T.sum()); self.tc, self.te = Z.box(pic.any[2]); self.O = np.zeros((G, G), np.uint8); self.ext = ctypes.c_double(0); self.evals = 0
        if sig: self.Tb = [gaussian_filter(self.T.astype(np.float32), s) for s in sig]; self.Tn = [float((b ** 2).sum()) for b in self.Tb]
    def occ(self, x, steps=None, seed=None):
        M = code_rows(x); c = self.ct; P = c.POINTER
        on = self.lib.judge_draw(M.ctypes.data_as(P(c.c_double)), len(M), self.walkers, steps or self.steps, self.seed if seed is None else seed, self.tc.real, self.tc.imag, self.te, self.G, self.O.ctypes.data_as(P(c.c_uint8)), c.byref(self.ext))
        return self.O, on
    def f1(self, x, **kw):
        O, on = self.occ(x, **kw); c = self.ct; P = c.POINTER
        if on <= 0: return 0.0
        return 2.0 * self.lib.both_on(O.ctypes.data_as(P(c.c_uint8)), self.T.ctypes.data_as(P(c.c_uint8)), O.size) / (on + self.nT)
    def __call__(self, x):
        self.evals += 1
        if not self.sig: return 1.0 - self.f1(x)
        O, on = self.occ(x); Of = O.astype(np.float32); return float(sum(((gaussian_filter(Of, s) - b) ** 2).sum() / n for s, b, n in zip(self.sig, self.Tb, self.Tn)))

def job_fidelity(arg):
    code, src = arg; k, pic = Z.picture(code); x = Z.read(src, code, pic)
    if x is None: return None
    tc, te = Z.box(pic.any[2]); ref, ext = bench_occ(x, tc, te); tgt = pic.any[2] > 0; row = dict(name=code["name"], N=code["N"], judge_fit=f1(ref, tgt), judge_cells=int(ref.sum()), target_cells=int(tgt.sum()))
    for name, (W, take, mix) in dict(w64_m0=(64000, 40, 0.0), w64_m25=(64000, 40, 0.25), w64_m50=(64000, 40, 0.5), w64_m100=(64000, 40, 1.0), w16_m0=(16000, 40, 0.0), w16_m50=(16000, 40, 0.5)).items():
        L = SLoss(pic, 50000 + k, G=1024, W=W, take=take, mix=mix); O = L.occ(x) > 0; z = walk_mix(x, L.U, L.burn, mix); z = z[np.isfinite(z)]
        row[name] = dict(match=f1(O, ref), cells=int(O.sum()), ext_ratio=float(max(np.ptp(z.real), np.ptp(z.imag)) / ext), fit=f1(O, tgt))
    print(code["name"], "N", code["N"], "judge fit", round(row["judge_fit"], 3), {n: (round(v["match"], 3), round(v["ext_ratio"], 3)) for n, v in row.items() if isinstance(v, dict)}, flush=True)
    return row

def job_polish(arg):
    code, src, dst, evals, sigma, G, W, take, mix, sig = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    loss = SLoss(pic, 60000 + k, G=G, W=W, take=take, mix=mix, sig=sig); l0 = loss(x0); x, fb = RS.search(loss, x0, sigma, evals, 61000 + k)
    if fb > l0: x, fb = x0, l0
    res = dict(name=code["name"], N=code["N"], x=np.asarray(x).reshape(-1, 6).tolist(), loss0=l0, loss=fb, evals=evals, G=G, W=W, take=take, mix=mix, sig=list(sig), seconds=round(time.time() - t0, 1))
    json.dump(res, open(out, "w")); print("polish", code["name"], "N", code["N"], "loss", round(l0, 4), "->", round(fb, 4), res["seconds"], "s", flush=True)

class CLoss:
    """1 - F1 between the input picture and its collage under the candidate (every on pixel sent through every map),
    at the input's 1,024 pixels. Exact and cheap. A map near the identity makes any collage perfect, so the candidate
    may not leave a box of half-width `trust` around its start (a steep penalty outside), and whoever uses this loss
    checks the result with the judge's drawing."""
    def __init__(self, pic, x0, G=1024, trust=0.06):
        import ctypes
        self.ct = ctypes; self.lib = judge_lib(); self.G = G; R = pic.any[0].shape[0]; lev = int(round(math.log2(R / G))); self.T = np.ascontiguousarray(pic.any[lev] > 0, dtype=np.uint8); self.nT = int(self.T.sum())
        iy, ix = np.nonzero(self.T); self.P = np.ascontiguousarray(np.stack([(ix + 0.5) / G * 2 - 1, (iy + 0.5) / G * 2 - 1], 1), dtype=np.float64); self.O = np.zeros((G, G), np.uint8); self.x0 = np.array(x0, float).ravel(); self.trust = trust; self.evals = 0
    def f1(self, x):
        M = code_rows(x); c = self.ct; P = c.POINTER; on = self.lib.collage(M.ctypes.data_as(P(c.c_double)), len(M), self.P.ctypes.data_as(P(c.c_double)), len(self.P), self.G, self.O.ctypes.data_as(P(c.c_uint8)))
        return 2.0 * self.lib.both_on(self.O.ctypes.data_as(P(c.c_uint8)), self.T.ctypes.data_as(P(c.c_uint8)), self.O.size) / max(on + self.nT, 1)
    def __call__(self, x):
        self.evals += 1; out = np.maximum(np.abs(np.asarray(x, float).ravel() - self.x0) - self.trust, 0).sum(); return 1.0 - self.f1(x) + 10.0 * out

def job_cpolish(arg):
    """A pass under the collage loss, kept only if the judge's drawing (three draws, 10 million points each) is not worse for it."""
    code, src, dst, evals, sigma, trust = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    x0 = np.array(x0, float).reshape(-1, 6); loss = CLoss(pic, x0, trust=trust); c0 = loss(x0); y, cf = RS.search(loss, x0, sigma, evals, 83000 + k); y = np.asarray(y, float).reshape(-1, 6)
    judge = JAvg(pic, 84000 + k, 400, 3); j0 = judge(x0); j1 = judge(y); kept = bool(cf < c0 and j1 <= j0); x = y if kept else x0
    sec = time.time() - t0; res = dict(name=code["name"], N=code["N"], x=x.tolist(), collage0=c0, collage=cf, judge0=j0, judge=j1, kept=kept, evals=loss.evals, trust=trust, seconds=round(sec, 1), check0=fresh_fit(pic, x0), check=fresh_fit(pic, x), check_unguarded=fresh_fit(pic, y))
    json.dump(res, open(out, "w")); print("cpolish", code["name"], "N", code["N"], "collage", round(c0, 4), "->", round(cf, 4), "judge", round(j0, 4), "->", round(j1, 4), "kept" if kept else "REVERTED", "fresh drawing", round(res["check0"], 3), "->", round(res["check"], 3), f"(unguarded {res['check_unguarded']:.3f})", res["seconds"], "s", flush=True)

class QLoss:
    """lead2.FLoss with the drawing done in C (judge_draw.c: attr_draw), so the same loss costs a fraction: the attractor
    from W walkers and `take` steps, placed by its own box onto the input's, on a G-cell grid, compared with the input
    at Gaussian blurs `sig` (in cells) by normalised squared difference. Its own random numbers, fixed for the search."""
    def __init__(self, pic, seed, G=256, W=16000, burn=10, take=40, sig=RS.SIG):
        import ctypes
        self.ct = ctypes; self.lib = judge_lib(); self.G = G; self.W = W; self.burn = burn; self.take = take; self.seed = seed; self.sig = sig; R = pic.any[0].shape[0]; lev = int(round(math.log2(R / G)))
        self.T = pic.any[lev].astype(np.float32); self.Tb = [gaussian_filter(self.T, s) for s in sig]; self.Tn = [float((b ** 2).sum()) for b in self.Tb]; self.tc, self.te = Z.box(pic.any[2])
        self.O = np.zeros((G, G), np.uint8); self.buf = np.zeros(2 * W * take, np.float64); self.evals = 0
    def occ(self, x, seed=None):
        M = code_rows(x); c = self.ct; P = c.POINTER
        self.lib.attr_draw(M.ctypes.data_as(P(c.c_double)), len(M), self.W, self.burn, self.take, self.seed if seed is None else seed, self.tc.real, self.tc.imag, self.te, self.G, self.O.ctypes.data_as(P(c.c_uint8)), self.buf.ctypes.data_as(P(c.c_double))); return self.O
    def __call__(self, x, seed=None):
        self.evals += 1; O = self.occ(x, seed).astype(np.float32); return float(sum(((gaussian_filter(O, s) - b) ** 2).sum() / n for s, b, n in zip(self.sig, self.Tb, self.Tn)))

def exact_box(rows, iters=4000):
    """The attractor's exact bounding box (x0, x1, y0, y1) of benchmark rows, by judge_draw.c exact_box; None if it does not settle."""
    import ctypes
    M = np.ascontiguousarray(rows, dtype=np.float64); b = np.zeros(4); it = judge_lib().exact_box(M.ctypes.data_as(ctypes.POINTER(ctypes.c_double)), len(M), iters, b.ctypes.data_as(ctypes.POINTER(ctypes.c_double)))
    return b if it >= 0 and np.all(np.isfinite(b)) else None

class XLoss(QLoss):
    """QLoss with the candidate placed by its attractor's EXACT box in place of its own cloud's box. A map set that
    throws rare far points is then drawn small against the input every time, where a sampled box would mostly miss
    them: so the search is pushed to sets whose box does not move from one drawing to the next."""
    def occ(self, x, seed=None):
        M = code_rows(x); c = self.ct; P = c.POINTER; b = exact_box(M)
        if b is None: self.O[:] = 0; return self.O
        self.lib.attr_draw_box(M.ctypes.data_as(P(c.c_double)), len(M), self.W, self.burn, self.take, self.seed if seed is None else seed, self.tc.real, self.tc.imag, self.te, self.G, self.O.ctypes.data_as(P(c.c_uint8)), b.ctypes.data_as(P(c.c_double))); return self.O

def search_redraw(loss, x0, sigma, evals, seed, popsize=None):
    """CMA-ES in which every generation is scored on a new drawing (the same one for all its candidates), so the search
    cannot fit the accidents of one drawing. Returns the mean of the final distribution, not the best sample: a best
    sample is the luckiest one on its own drawing."""
    import cma
    opts = dict(maxfevals=evals, verbose=-9, seed=seed, tolfun=0, tolx=0, tolstagnation=10 ** 9, tolflatfitness=10 ** 9)
    if popsize: opts["popsize"] = popsize
    es = cma.CMAEvolutionStrategy(np.asarray(x0, float).ravel(), sigma, opts); gen = 0
    while not es.stop():
        X = es.ask(); s = seed * 1000003 + gen; es.tell(X, [loss(v, s) for v in X]); gen += 1
    return np.asarray(es.result.xfavorite, float).reshape(-1, 6), gen

def job_rpolish(arg):
    """The recipe's own kind of pass, redrawn every generation (search_redraw) with the fast drawing; kept only if two
    full benchmark-style drawings (random numbers the search never used) are not worse."""
    code, src, dst, evals, sigma, G, W, take, sig, pop, exact = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    x0 = np.array(x0, float).reshape(-1, 6); loss = (XLoss if exact else QLoss)(pic, 90000 + k, G=G, W=W, take=take, sig=sig); y, gens = search_redraw(loss, x0, sigma, evals, 91000 + k, pop)
    fresh = [97000 + 13 * k + d for d in range(4)]; l0 = float(np.mean([loss(x0, s) for s in fresh])); l1 = float(np.mean([loss(y, s) for s in fresh]))
    judge = JAvg(pic, 87000 + k, 2000, 2); j0 = judge(x0); j1 = judge(y); kept = bool(j1 <= j0); x = y if kept else x0
    sec = time.time() - t0; bx = lambda v: (lambda b: float(max(b[1] - b[0], b[3] - b[2])) if b is not None else float("nan"))(exact_box(code_rows(v)))
    res = dict(name=code["name"], N=code["N"], x=x.tolist(), y=y.tolist(), loss0=l0, loss=l1, judge0=j0, judge=j1, kept=kept, evals=evals, generations=gens, exact=bool(exact), exact_extent0=bx(x0), exact_extent=bx(y), G=G, W=W, take=take, sig=list(sig), seconds=round(sec, 1), check0=fresh_fit(pic, x0), check=fresh_fit(pic, x), check_unguarded=fresh_fit(pic, y))
    json.dump(res, open(out, "w")); print("rpolish", code["name"], "N", code["N"], "loss on fresh drawings", round(l0, 4), "->", round(l1, 4), "judge", round(j0, 4), "->", round(j1, 4), "kept" if kept else "REVERTED", "fresh drawing", round(res["check0"], 3), "->", round(res["check"], 3), f"(unguarded {res['check_unguarded']:.3f})", res["seconds"], "s", flush=True)

def job_qpolish(arg):
    """More of the recipe's own kind of pass, with the fast drawing: CMA-ES under QLoss; kept only if two full benchmark-style drawings are not worse."""
    code, src, dst, evals, sigma, G, W, take, sig = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    x0 = np.array(x0, float).reshape(-1, 6); loss = QLoss(pic, 88000 + k, G=G, W=W, take=take, sig=sig); l0 = loss(x0); y, lf = RS.search(loss, x0, sigma, evals, 89000 + k); y = np.asarray(y, float).reshape(-1, 6)
    judge = JAvg(pic, 87000 + k, 2000, 2); j0 = judge(x0); j1 = judge(y); kept = bool(lf < l0 and j1 <= j0); x = y if kept else x0
    sec = time.time() - t0; res = dict(name=code["name"], N=code["N"], x=x.tolist(), y=y.tolist(), loss0=l0, loss=lf, judge0=j0, judge=j1, kept=kept, evals=loss.evals, G=G, W=W, take=take, sig=list(sig), seconds=round(sec, 1), check0=fresh_fit(pic, x0), check=fresh_fit(pic, x), check_unguarded=fresh_fit(pic, y))
    json.dump(res, open(out, "w")); print("qpolish", code["name"], "N", code["N"], "loss", round(l0, 4), "->", round(lf, 4), "judge", round(j0, 4), "->", round(j1, 4), "kept" if kept else "REVERTED", "fresh drawing", round(res["check0"], 3), "->", round(res["check"], 3), f"(unguarded {res['check_unguarded']:.3f})", res["seconds"], "s", flush=True)

class HLoss:
    """The recipe's own last-pass loss (lead2.FLoss: the attractor, placed, on a coarse blurred grid) plus `wc` times the
    collage loss at 1,024 pixels. The attractor term keeps the whole shape honest (a near-identity map smears the
    attractor), the collage term is exact and sharp. Only a code that really generates the picture makes both small."""
    def __init__(self, pic, seed, x0, wc=1.0, G=256, W=16000, take=40):
        self.A = Z.FLoss(pic, seed, G=G, W=W, take=take); self.C = CLoss(pic, x0, trust=1e9); self.wc = wc; self.evals = 0
    def __call__(self, x): self.evals += 1; return self.A(x) + self.wc * (1.0 - self.C.f1(x))

def job_hpolish(arg):
    """A pass under HLoss, kept only if two full benchmark-style drawings (50 million points each) are not worse for it."""
    code, src, dst, evals, sigma, wc, G, W, take = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    x0 = np.array(x0, float).reshape(-1, 6); loss = HLoss(pic, 85000 + k, x0, wc, G, W, take); h0 = loss(x0); a0 = loss.A(x0); c0 = 1 - loss.C.f1(x0)
    y, hf = RS.search(loss, x0, sigma, evals, 86000 + k); y = np.asarray(y, float).reshape(-1, 6); a1 = loss.A(y); c1 = 1 - loss.C.f1(y)
    judge = JAvg(pic, 87000 + k, 2000, 2); j0 = judge(x0); j1 = judge(y); kept = bool(hf < h0 and j1 <= j0); x = y if kept else x0
    sec = time.time() - t0; res = dict(name=code["name"], N=code["N"], x=x.tolist(), y=y.tolist(), attractor0=a0, attractor=a1, collage0=c0, collage=c1, judge0=j0, judge=j1, kept=kept, evals=loss.evals, wc=wc, G=G, seconds=round(sec, 1), check0=fresh_fit(pic, x0), check=fresh_fit(pic, x), check_unguarded=fresh_fit(pic, y))
    json.dump(res, open(out, "w")); print("hpolish", code["name"], "N", code["N"], "attractor", round(a0, 4), "->", round(a1, 4), "collage", round(c0, 4), "->", round(c1, 4), "judge", round(j0, 4), "->", round(j1, 4), "kept" if kept else "REVERTED", "fresh drawing", round(res["check0"], 3), "->", round(res["check"], 3), f"(unguarded {res['check_unguarded']:.3f})", res["seconds"], "s", flush=True)

class JAvg:
    """The mean of JLoss over several draws (different random numbers), so a candidate whose box moves with the draw pays for it."""
    def __init__(self, pic, seed, steps, draws, sig=None): self.L = [JLoss(pic, seed + 7919 * d, steps=steps, sig=sig) for d in range(draws)]; self.evals = 0
    def __call__(self, x): self.evals += 1; return float(np.mean([l(x) for l in self.L]))

def fresh_fit(pic, x, seed=987654321, steps=2000):
    """F1 of a fresh benchmark-style drawing (50 million points, random numbers no loss has used) against the input picture, full view."""
    return JLoss(pic, seed, steps=steps).f1(x) if x is not None else 0.0

def job_read(arg):
    """The pilots' reading: mean F1 over several fresh benchmark-style drawings (full view, random numbers no loss or guard has used) of each arm's maps against the input picture. One drawing is only good to about 0.01."""
    code, arms, draws, key = arg; k, pic = Z.picture(code); J = [JLoss(pic, 555000 + 101 * d + k, steps=2000) for d in range(draws)]; row = dict(name=code["name"], N=code["N"])
    for name, src in arms:
        if src.endswith("@y"): r = json.load(open(os.path.join(src[:-2], code["name"] + ".json"))); x = np.array(r["y"], float).reshape(-1, 6) if r.get("y") else None      # a pass's maps before its guard
        else: x = Z.read(src, code, pic)
        row[name] = float(np.mean([j.f1(x) for j in J])) if x is not None else 0.0
    return row

def prune(x, judge, tol=0.0, least=2):
    """Drop maps one at a time while the judge's own reading (1 - F1 of benchmark-style drawings against the input) does not get worse by more than tol."""
    x = np.array(x, float).reshape(-1, 6); cur = judge(x); dropped = 0
    while len(x) > least:
        tries = [(judge(np.delete(x, i, 0)), i) for i in range(len(x))]; v, i = min(tries)
        if v > cur + tol: break
        x = np.delete(x, i, 0); cur = min(cur, v); dropped += 1
    return x, cur, dropped

def block_redraw(loss, x, sigma, evals_map, sweeps, seed):
    """One map at a time (six numbers, the others held), each by search_redraw; a map's new value is taken only if the loss on fresh drawings fell."""
    x = np.array(x, float).reshape(-1, 6); rng = np.random.default_rng(seed); n = 0
    for sw in range(sweeps):
        for j in rng.permutation(len(x)):
            def one(v, s, j=j):
                y = x.copy(); y[j] = v; return loss(y, s)
            v, g = search_redraw(one, x[j].copy(), sigma, evals_map, seed + 1000 * sw + int(j)); v = v.ravel(); n += 1
            chk = [seed * 7 + 31 * n + d for d in range(3)]; y = x.copy(); y[j] = v
            if np.mean([loss(y, s) for s in chk]) < np.mean([loss(x, s) for s in chk]): x = y
    return x

def job_bpolish(arg):
    """Prune (optional), then all maps together and/or one map at a time, every search redrawn each generation; kept only if two full benchmark-style drawings are not worse than the start's."""
    code, src, dst, plan, G, W, take = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    x0 = np.array(x0, float).reshape(-1, 6); judge = JAvg(pic, 87000 + k, 2000, 2); j0 = judge(x0); y = x0.copy(); log = []; loss = QLoss(pic, 92000 + k, G=G, W=W, take=take)
    for n, step in enumerate(plan.split("+")):
        kind, *v = step.split(":")
        if kind == "prune": y, jv, d = prune(y, JAvg(pic, 93000 + k, 2000, 2), float(v[0]) if v else 0.0); log.append(f"prune -{d}")
        elif kind == "all": y, g = search_redraw(loss, y, float(v[1]), int(v[0]), 94000 + 10 * n + k); log.append(f"all {g} generations")
        elif kind == "map": y = block_redraw(loss, y, float(v[1]), int(v[0]), int(v[2]) if len(v) > 2 else 1, 95000 + 10 * n + k); log.append("map")
    j1 = judge(y); kept = bool(j1 <= j0); x = y if kept else x0; sec = time.time() - t0
    res = dict(name=code["name"], N=code["N"], x=x.tolist(), y=y.tolist(), judge0=j0, judge=j1, kept=kept, plan=plan, log=log, maps=len(y), G=G, W=W, take=take, seconds=round(sec, 1))
    json.dump(res, open(out, "w")); print("bpolish", code["name"], "N", code["N"], plan, log, "maps", len(y), "judge", round(j0, 4), "->", round(j1, 4), "kept" if kept else "REVERTED", res["seconds"], "s", flush=True)

def job_jpolish(arg):
    code, src, dst, evals, sigma, steps, draws, sig, permap = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    loss = JAvg(pic, 80000 + k, steps, draws, sig); x = np.array(x0, float).reshape(-1, 6); l0 = fb = loss(x)
    if not permap:
        y, f = RS.search(loss, x, sigma, evals, 81000 + k)
        if f < fb: x, fb = np.asarray(y, float).reshape(-1, 6), f
    else:
        import cma
        for j in range(len(x)):
            def one(v, j=j):
                y = x.copy(); y[j] = v; return loss(y)
            es = cma.CMAEvolutionStrategy(x[j].copy(), sigma, dict(maxfevals=evals // len(x), verbose=-9, seed=82000 + 100 * k + j, tolfun=0, tolx=0, tolstagnation=10 ** 9))
            while not es.stop():
                X = es.ask(); es.tell(X, [one(v) for v in X])
            if es.result.fbest < fb: fb = float(es.result.fbest); x[j] = es.result.xbest
    sec = time.time() - t0; res = dict(name=code["name"], N=code["N"], x=x.tolist(), loss0=l0, loss=fb, evals=loss.evals, steps=steps, draws=draws, sig=list(sig) if sig else None, permap=bool(permap), seconds=round(sec, 1), check0=fresh_fit(pic, x0), check=fresh_fit(pic, x))
    json.dump(res, open(out, "w")); print("jpolish", code["name"], "N", code["N"], "loss", round(l0, 4), "->", round(fb, 4), "fresh drawing", round(res["check0"], 3), "->", round(res["check"], 3), res["seconds"], "s", flush=True)

def job_permap(arg):
    """One map at a time: CMA-ES over a single map's six numbers with the other nine held, each map in turn."""
    import cma
    code, src, dst, evals, sigma, G, W, take, mix, sweeps = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    loss = SLoss(pic, 60000 + k, G=G, W=W, take=take, mix=mix); x = np.array(x0, float).reshape(-1, 6); l0 = fb = loss(x)
    for sw in range(sweeps):
        for j in range(len(x)):
            def one(v, j=j):
                y = x.copy(); y[j] = v; return loss(y)
            es = cma.CMAEvolutionStrategy(x[j].copy(), sigma, dict(maxfevals=evals, verbose=-9, seed=62000 + 100 * k + 10 * sw + j, tolfun=0, tolx=0, tolstagnation=10 ** 9))
            while not es.stop():
                X = es.ask(); es.tell(X, [one(v) for v in X])
            if es.result.fbest < fb: fb = float(es.result.fbest); x[j] = es.result.xbest
    res = dict(name=code["name"], N=code["N"], x=x.tolist(), loss0=l0, loss=fb, evals=evals * len(x) * sweeps, G=G, W=W, take=take, mix=mix, seconds=round(time.time() - t0, 1))
    json.dump(res, open(out, "w")); print("permap", code["name"], "N", code["N"], "loss", round(l0, 4), "->", round(fb, 4), res["seconds"], "s", flush=True)

if __name__ == "__main__":
    cmd = sys.argv[1]; codes = json.load(open(sys.argv[2])); a = sys.argv[3:]
    with Pool(Z.POOL) as p:
        if cmd == "fidelity":
            n = int(a[2]) if len(a) > 2 else 8; rows = [r for r in p.map(job_fidelity, [(c, a[0]) for c in codes[:n]], chunksize=1) if r]
            keys = [k for k in rows[0] if isinstance(rows[0][k], dict)]; summ = {k: dict(match=float(np.mean([r[k]["match"] for r in rows])), ext_ratio=float(np.mean([r[k]["ext_ratio"] for r in rows])), worst=float(min(r[k]["match"] for r in rows))) for k in keys}
            json.dump(dict(rows=rows, mean=summ), open(a[1], "w"), indent=1); print(json.dumps(summ, indent=1))
        elif cmd == "polish":
            os.makedirs(a[1], exist_ok=True); sig = tuple(float(v) for v in a[8].split(",")) if len(a) > 8 else RS.SIG
            p.map(job_polish, [(c, a[0], a[1], int(a[2]), float(a[3]), int(a[4]), int(a[5]), int(a[6]), float(a[7]), sig) for c in codes], chunksize=1)
        elif cmd == "jpolish":
            os.makedirs(a[1], exist_ok=True); opt = a[6:]; sig = next((tuple(float(v) for v in o[5:].split(",")) for o in opt if o.startswith("blur=")), None)
            p.map(job_jpolish, [(c, a[0], a[1], int(a[2]), float(a[3]), int(a[4]), int(a[5]), sig, "permap" in opt) for c in codes], chunksize=1)
            R = [json.load(open(os.path.join(a[1], c["name"] + ".json"))) for c in codes]; R = [r for r in R if r.get("x")]
            print("fresh drawing against the input, full view:", round(float(np.mean([r["check0"] for r in R])), 4), "->", round(float(np.mean([r["check"] for r in R])), 4), "| up", sum(r["check"] > r["check0"] for r in R), "of", len(R), "| seconds", round(float(np.mean([r["seconds"] for r in R]))))
        elif cmd == "cpolish":
            os.makedirs(a[1], exist_ok=True); p.map(job_cpolish, [(c, a[0], a[1], int(a[2]), float(a[3]), float(a[4]) if len(a) > 4 else 0.06) for c in codes], chunksize=1)
            R = [json.load(open(os.path.join(a[1], c["name"] + ".json"))) for c in codes]; R = [r for r in R if r.get("x")]
            print("fresh drawing against the input, full view:", round(float(np.mean([r["check0"] for r in R])), 4), "->", round(float(np.mean([r["check"] for r in R])), 4), "| kept", sum(r["kept"] for r in R), "of", len(R), "| seconds", round(float(np.mean([r["seconds"] for r in R]))))
        elif cmd == "hpolish":
            os.makedirs(a[1], exist_ok=True); g = lambda i, d, f=float: f(a[i]) if len(a) > i else d
            p.map(job_hpolish, [(c, a[0], a[1], int(a[2]), float(a[3]), g(4, 1.0), g(5, 256, int), g(6, 16000, int), g(7, 40, int)) for c in codes], chunksize=1)
            R = [json.load(open(os.path.join(a[1], c["name"] + ".json"))) for c in codes]; R = [r for r in R if r.get("x")]
            print("fresh drawing against the input, full view:", round(float(np.mean([r["check0"] for r in R])), 4), "->", round(float(np.mean([r["check"] for r in R])), 4), "| unguarded", round(float(np.mean([r["check_unguarded"] for r in R])), 4), "| kept", sum(r["kept"] for r in R), "of", len(R), "| seconds", round(float(np.mean([r["seconds"] for r in R]))))
        elif cmd == "qpolish":
            os.makedirs(a[1], exist_ok=True); g = lambda i, d, f=float: f(a[i]) if len(a) > i else d; sig = tuple(float(v) for v in a[7].split(",")) if len(a) > 7 else RS.SIG
            p.map(job_qpolish, [(c, a[0], a[1], int(a[2]), float(a[3]), g(4, 256, int), g(5, 16000, int), g(6, 40, int), sig) for c in codes], chunksize=1)
            R = [json.load(open(os.path.join(a[1], c["name"] + ".json"))) for c in codes]; R = [r for r in R if r.get("x")]
            print("fresh drawing against the input, full view:", round(float(np.mean([r["check0"] for r in R])), 4), "->", round(float(np.mean([r["check"] for r in R])), 4), "| unguarded", round(float(np.mean([r["check_unguarded"] for r in R])), 4), "| kept", sum(r["kept"] for r in R), "of", len(R), "| seconds", round(float(np.mean([r["seconds"] for r in R]))))
        elif cmd == "rpolish":
            os.makedirs(a[1], exist_ok=True); g = lambda i, d, f=float: f(a[i]) if len(a) > i else d; sig = tuple(float(v) for v in a[7].split(",")) if len(a) > 7 else RS.SIG
            p.map(job_rpolish, [(c, a[0], a[1], int(a[2]), float(a[3]), g(4, 256, int), g(5, 32000, int), g(6, 40, int), sig, g(8, 0, int) or None, "exact" in a[9:]) for c in codes], chunksize=1)
            R = [json.load(open(os.path.join(a[1], c["name"] + ".json"))) for c in codes]; R = [r for r in R if r.get("x")]
            print("fresh drawing against the input, full view:", round(float(np.mean([r["check0"] for r in R])), 4), "->", round(float(np.mean([r["check"] for r in R])), 4), "| unguarded", round(float(np.mean([r["check_unguarded"] for r in R])), 4), "| kept", sum(r["kept"] for r in R), "of", len(R), "| seconds", round(float(np.mean([r["seconds"] for r in R]))))
        elif cmd == "bpolish":
            os.makedirs(a[1], exist_ok=True); g = lambda i, d, f=float: f(a[i]) if len(a) > i else d
            p.map(job_bpolish, [(c, a[0], a[1], a[2], g(3, 256, int), g(4, 32000, int), g(5, 40, int)) for c in codes], chunksize=1)
        elif cmd == "read":
            arms = [tuple(v.split("=", 1)) for v in a[2:]]; rows = p.map(job_read, [(c, arms, int(a[1]), None) for c in codes], chunksize=1); m = {n: float(np.mean([r[n] for r in rows])) for n, _ in arms}; ref = arms[0][0]
            json.dump(dict(what=job_read.__doc__, draws=int(a[1]), rows=rows, mean=m), open(a[0], "w"), indent=1)
            for n, _ in arms: print(f"{n:10s} {m[n]:.4f}  vs {ref} {m[n] - m[ref]:+.4f}  up on {sum(r[n] > r[ref] + 0.003 for r in rows)}, down on {sum(r[n] < r[ref] - 0.003 for r in rows)} of {len(rows)}   " + " ".join(f"{r[n]:.3f}" for r in rows))
        elif cmd == "permap":
            os.makedirs(a[1], exist_ok=True); p.map(job_permap, [(c, a[0], a[1], int(a[2]), float(a[3]), int(a[4]), int(a[5]), int(a[6]), float(a[7]), int(a[8]) if len(a) > 8 else 1) for c in codes], chunksize=1)
