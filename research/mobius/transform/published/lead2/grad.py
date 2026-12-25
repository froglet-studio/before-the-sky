"""A gradient step for the last pass: the searches' own loss, made differentiable, and its exact gradient in the maps.

CMA-ES places ten maps (sixty numbers) well enough to draw the right shape and not well enough to draw it to the
pixel: on a practice picture whose maps came out near true ones, they were off by 12 to 25 pixels of 1,024, and no
further search under any loss here moved the benchmark's reading by more than 0.01. This file gives the same loss a
gradient, so a few hundred steps can do what tens of thousands of evaluations cannot.

The drawing is the searches' (lead2.walk): walkers start on the maps' fixed points, a map is picked at each step with
the benchmark's weights |det| + 0.01, the cloud is placed by its own box onto the input's, as the benchmark places a
code. With the random picks held fixed, every point is a smooth function of the maps:

    z_n = t_i + A_i z_(n-1) + B_i conj(z_(n-1)),   i = the map picked at step n

so the gradient of any function of the points runs back along each walker's path (reverse mode; complex adjoints:
g_(n-1) += conj(A_i) g_n + B_i conj(g_n), dL/dt_i += g_n, dL/dA_i += conj(z_(n-1)) g_n, dL/dB_i += z_(n-1) g_n), and
through the placement. The placement box is the attractor's EXACT box (extremes(): its support function, then
the path of maps that reaches each extreme point), not the cloud's: a rare far point then always costs, and the
gradient pulls it in along the very path that makes it. The picture is made differentiable by counting points into
cells with bilinear weights and taking a cell as on to the degree 1 - exp(-kappa * count): a full cell does not care
where its points are, a cell on the fringe does, which is where the shape is decided. The loss on that picture is the
searches' own: blurred squared difference from the input at the given blurs, normalised.

What is NOT differentiated: which map is picked (the picks are redrawn at every step, with the current weights, so
the descent is stochastic), and the walkers' starting points (ten steps are dropped before any point is drawn).

    python3 grad.py check                                   the gradient against finite differences on a toy set
    python3 grad.py polish <codes.json> <src dir> <dst dir> <plan>
        plan: stages joined by +, each G:W:steps:lr[:blurs][:kappa][:box][:lam][:pre], e.g. 256:16000:300:0.003+512:48000:120:0.0007:::judge:0.5
        box: exact (the attractor's exact box, default) | judge (the box of a benchmark first batch, redrawn each step) | cloud (the drawn cloud's own)
        kappa, pre: a cell is on to the degree 1 - exp(-kappa * count), the count first blurred by `pre` cells. The benchmark draws 50 million
             points and takes a pixel as on if any lands in it, so with N points drawn here kappa = 50 million / N is the benchmark's own rule
        lam: with box judge, the weight of (exact longer side / sampled longer side - 1), which is 0 for a set whose box a drawing always finds
"""
import json, math, os, sys, time
import numpy as np
from multiprocessing import Pool
from scipy.ndimage import gaussian_filter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lead2 as Z
import sharp as S_
RS = Z.RS

def judge_box(x, seed, walkers=25000):
    """The box the benchmark would place these maps by, from its own first batch (judge_draw.c box_walk: 25,000 walkers,
    steps 51 to 249), and the path that made each side: [(maps in the order applied, the point before each, the
    extreme point)] for most +x, most -x, most +y, most -y. x: clamped rows (t, A, B)."""
    import ctypes as c
    lib = S_.judge_lib(); M = S_.code_rows(x); P = c.POINTER; e = np.zeros(4); who = np.zeros(4, np.int32); when = np.zeros(4, np.int32); Mp = M.ctypes.data_as(P(c.c_double))
    lib.box_walk(Mp, len(M), walkers, seed, e.ctypes.data_as(P(c.c_double)), who.ctypes.data_as(P(c.c_int)), when.ctypes.data_as(P(c.c_int)))
    if not np.all(np.isfinite(e)): return None
    t = x[:, 0] + 1j * x[:, 1]; A = x[:, 2] + 1j * x[:, 3]; B = x[:, 4] + 1j * x[:, 5]; out = []
    for j in (1, 0, 3, 2):
        picks = np.zeros(int(when[j]) + 1, np.int32); st = np.zeros(2); lib.walker_path(Mp, len(M), seed, int(who[j]), int(when[j]), picks.ctypes.data_as(P(c.c_int)), st.ctypes.data_as(P(c.c_double)))
        z = complex(st[0], st[1]); zs = []
        for i in picks: zs.append(z); z = t[i] + A[i] * z + B[i] * np.conj(z)
        out.append(([int(i) for i in picks], zs, z))
    return out

def forward(x, picks_u, burn):
    """Paths of the walkers. x: rows (t, A, B) as six reals, already clamped. picks_u: uniforms (steps + 1, W).
    Returns the picks (steps + 1, W) and the points (steps + 1, W), complex; row 0 is the start (a fixed point)."""
    t = x[:, 0] + 1j * x[:, 1]; A = x[:, 2] + 1j * x[:, 3]; B = x[:, 4] + 1j * x[:, 5]
    w = np.abs(np.abs(A) ** 2 - np.abs(B) ** 2) + 0.01; cum = np.cumsum(w / w.sum()); n = len(t) - 1
    idx = np.minimum(np.searchsorted(cum, picks_u), n)
    den = np.abs(1 - A) ** 2 - np.abs(B) ** 2; fix = ((1 - np.conj(A)) * t + B * np.conj(t)) / den        # fixed point of z -> t + A z + B conj z
    z = np.empty(picks_u.shape, complex); z[0] = fix[idx[0]]
    for s in range(1, len(picks_u)):
        i = idx[s]; z[s] = t[i] + A[i] * z[s - 1] + B[i] * np.conj(z[s - 1])
    return idx, z, (t, A, B)

HD = 720
_TH = np.exp(2j * np.pi * np.arange(HD) / HD)

def extremes(t, A, B, reach=1e-7, longest=1500):
    """The attractor's four extreme points (most +x, most -x, most +y, most -y) with no sampling, each as the path
    that reaches it: (maps in the order applied, starting point, the point). The support function h(u) = max over the
    attractor of Re(conj(u) p) obeys h(u) = max_i [Re(conj(u) t_i) + |v_i| h(v_i / |v_i|)], v_i = conj(A_i) u + B_i conj(u);
    it is iterated on HD directions up from the fixed points, and the maximising map is then followed from each of the
    four directions until what is left is below `reach` of the size. None if it does not settle."""
    v = np.conj(A)[:, None] * _TH[None, :] + B[:, None] * np.conj(_TH)[None, :]; r = np.abs(v); q = (np.angle(v) % (2 * np.pi)) / (2 * np.pi) * HD; k = np.minimum(q.astype(np.int64), HD - 1); f = q - k; k1 = (k + 1) % HD
    tu = (np.conj(_TH)[None, :] * t[:, None]).real; den = np.abs(1 - A) ** 2 - np.abs(B) ** 2; fix = ((1 - np.conj(A)) * t + B * np.conj(t)) / den
    h = (np.conj(_TH)[None, :] * fix[:, None]).real.max(0)
    for it in range(6000):
        g = (tu + r * ((1 - f) * h[k] + f * h[k1])).max(0); mv = np.abs(g - h).max(); h = g
        if not np.isfinite(mv) or np.abs(h).max() > 1e9: return None
        if mv < 1e-10 * (np.abs(h).max() + 1e-12): break
    out = []
    for d0 in (0, HD // 2, HD // 4, 3 * HD // 4):
        u = _TH[d0]; path = []; left = 1.0
        while left > reach and len(path) < longest:
            vv = np.conj(A) * u + B * np.conj(u); rr = np.abs(vv); qq = (np.angle(vv) % (2 * np.pi)) / (2 * np.pi) * HD; kk = np.minimum(qq.astype(np.int64), HD - 1); ff = qq - kk
            i = int(np.argmax((np.conj(u) * t).real + rr * ((1 - ff) * h[kk] + ff * h[(kk + 1) % HD]))); path.append(i); left *= rr[i]
            if rr[i] < 1e-12: break
            u = vv[i] / rr[i]
        order = path[::-1]; z = fix[order[0]]; zs = []
        for i in order: zs.append(z); z = t[i] + A[i] * z + B[i] * np.conj(z)
        out.append((order, zs, z))
    return out

class GLoss:
    """The loss and its gradient for one input picture on a G-cell grid."""
    def __init__(self, pic, G=256, W=16000, burn=10, take=40, sig=RS.SIG, kappa=1.0, box="exact", lam=0.0, pre=0.0, fast=True):
        self.pre = pre; self.fast = fast; self.buf = None; self.G = G; self.W = W; self.burn = burn; self.take = take; self.sig = tuple(sig); self.kappa = kappa; self.box = box; self.lam = lam; self.exact = box != "cloud"
        lev = int(round(math.log2(pic.any[0].shape[0] / G))); self.T = pic.any[lev].astype(np.float64)
        self.Tb = [gaussian_filter(self.T, s) for s in self.sig]; self.Tn = [float((b ** 2).sum()) for b in self.Tb]; self.tc, self.te = Z.box(pic.any[2])

    def __call__(self, x, rng, want_grad=True):
        G = self.G; x = RS.clamp(np.asarray(x, float).reshape(-1, 6)); K = len(x); S = self.burn + self.take; W = self.W; zero = np.zeros_like(x)
        t = x[:, 0] + 1j * x[:, 1]; A = x[:, 2] + 1j * x[:, 3]; B = x[:, 4] + 1j * x[:, 5]; U = rng.random((S + 1, W)); fast = self.fast and self.box != "cloud"
        if not fast:
            idx, z, _ = forward(x, U, self.burn); d = z[self.burn + 1:]                                                   # the drawn points (take, W)
            if not np.all(np.isfinite(d)): return float("inf"), zero
        X4 = extremes(t, A, B) if (self.box == "exact" or (self.box == "judge" and self.lam > 0)) else None; E4 = X4 if self.box == "exact" else judge_box(x, int(rng.integers(1 << 62))) if self.box == "judge" else None
        if self.box != "cloud":
            if E4 is None: return float("inf"), zero
            x1, x0, y1, y0 = E4[0][2].real, E4[1][2].real, E4[2][2].imag, E4[3][2].imag
        else: re, im = d.real, d.imag; kx1, kx0, ky1, ky0 = re.argmax(), re.argmin(), im.argmax(), im.argmin(); x1, x0, y1, y0 = re.flat[kx1], re.flat[kx0], im.flat[ky1], im.flat[ky0]
        ex, ey = x1 - x0, y1 - y0; ext = max(ex, ey)
        if not ext > 1e-9: return float("inf"), zero
        c = complex((x0 + x1) / 2, (y0 + y1) / 2); s = self.te / ext
        if fast:                                                                                                          # judge_draw.c walk_splat: the same paths and counts
            import ctypes as ct
            lib = S_.judge_lib(); P = ct.POINTER; D = lambda a: a.ctypes.data_as(P(ct.c_double)); B8 = lambda a: a.ctypes.data_as(P(ct.c_uint8))
            if self.buf is None or self.buf[0].shape[0] != W * (S + 1): self.buf = (np.zeros(W * (S + 1), np.uint8), np.zeros(W * (S + 1)), np.zeros(W * (S + 1)))
            ib, zr, zi = self.buf; C = np.zeros((G, G)); xc = np.ascontiguousarray(x); Uc = np.ascontiguousarray(U)
            if lib.walk_splat(D(xc), K, D(Uc), W, S, self.burn, c.real, c.imag, s, self.tc.real, self.tc.imag, G, B8(ib), D(zr), D(zi), D(C)) != 0: return float("inf"), zero
        else:
            u = (d - c) * s + self.tc; qx = (u.real + 1) / 2 * G - 0.5; qy = (u.imag + 1) / 2 * G - 0.5; ix = np.floor(qx).astype(np.int64); iy = np.floor(qy).astype(np.int64)
            ok = (ix >= 0) & (ix < G - 1) & (iy >= 0) & (iy < G - 1); fx = qx - ix; fy = qy - iy; ixo, iyo, fxo, fyo = ix[ok], iy[ok], fx[ok], fy[ok]; base = iyo * G + ixo
            C = (np.bincount(base, (1 - fxo) * (1 - fyo), G * G) + np.bincount(base + 1, fxo * (1 - fyo), G * G) + np.bincount(base + G, (1 - fxo) * fyo, G * G) + np.bincount(base + G + 1, fxo * fyo, G * G)).reshape(G, G)
        E = np.exp(-self.kappa * (gaussian_filter(C, self.pre) if self.pre > 0 else C)); O = 1 - E; L = 0.0; dO = np.zeros((G, G))
        for sg, Tb, Tn in zip(self.sig, self.Tb, self.Tn):
            r = gaussian_filter(O, sg) - Tb; L += float((r ** 2).sum()) / Tn
            if want_grad: dO += 2 * gaussian_filter(r, sg) / Tn
        pen = None
        if self.box == "judge" and self.lam > 0:                                                                         # the sampled box must be the true box: ratio of the exact longer side to the sampled one, less one
            if X4 is None: return float("inf"), zero
            xx = X4[0][2].real - X4[1][2].real; xy = X4[2][2].imag - X4[3][2].imag; xe = max(xx, xy); L += self.lam * (xe / ext - 1.0); pen = (xx >= xy, self.lam / ext, -self.lam * xe / ext ** 2)
        if not want_grad: return L, None
        H = dO * self.kappa * E; H = np.ascontiguousarray(gaussian_filter(H, self.pre) if self.pre > 0 else H).ravel()
        gt = np.zeros(K, complex); gA = np.zeros(K, complex); gB = np.zeros(K, complex)
        if fast:                                                                                                          # judge_draw.c walk_back: back along every walker's path
            o = [np.zeros(2 * K), np.zeros(2 * K), np.zeros(2 * K), np.zeros(3)]; lib.walk_back(D(xc), K, W, S, self.burn, c.real, c.imag, s, self.tc.real, self.tc.imag, G, B8(ib), D(zr), D(zi), D(H), D(o[0]), D(o[1]), D(o[2]), D(o[3]))
            gt += o[0][0::2] + 1j * o[0][1::2]; gA += o[1][0::2] + 1j * o[1][1::2]; gB += o[2][0::2] + 1j * o[2][1::2]; gc = -s * complex(o[3][0], o[3][1]); gs = float(o[3][2])
        else:
            h00, h10, h01, h11 = H[base], H[base + 1], H[base + G], H[base + G + 1]
            gq = np.zeros(d.shape, complex); gq[ok] = ((1 - fyo) * (h10 - h00) + fyo * (h11 - h01)) + 1j * ((1 - fxo) * (h01 - h00) + fxo * (h11 - h10))
            gu = gq * (G / 2)                                                                                             # dL/du, packed (d/dRe + i d/dIm)
            g = np.zeros(z.shape, complex); gd = g[self.burn + 1:]; gd += s * gu                                          # direct: u = (z - c) s + tc
            gc = -s * gu.sum(); gs = float((gu.real * (d.real - c.real) + gu.imag * (d.imag - c.imag)).sum())
        gext = -gs * s / ext + (pen[2] if pen else 0.0)
        gx1 = 0.5 * gc.real + (gext if ex >= ey else 0.0); gx0 = 0.5 * gc.real - (gext if ex >= ey else 0.0); gy1 = 0.5 * gc.imag + (gext if ey > ex else 0.0); gy0 = 0.5 * gc.imag - (gext if ey > ex else 0.0)
        def along(paths, g4s):                                                                                            # a gradient at the end of a path of maps, back along it
            for (order, zs, _), g4 in zip(paths, g4s):
                g4 = complex(g4)
                if g4 == 0: continue
                for i, zp in zip(order[::-1], zs[::-1]): gt[i] += g4; gA[i] += np.conj(zp) * g4; gB[i] += zp * g4; g4 = np.conj(A[i]) * g4 + B[i] * np.conj(g4)
        if self.box != "cloud": along(E4, (gx1, gx0, 1j * gy1, 1j * gy0))                                                 # the box is four points, each with its own path
        else: gd.real.flat[kx1] += gx1; gd.real.flat[kx0] += gx0; gd.imag.flat[ky1] += gy1; gd.imag.flat[ky0] += gy0     # the box is four of the drawn points
        if pen: along(X4, (pen[1], -pen[1], 0.0, 0.0) if pen[0] else (0.0, 0.0, 1j * pen[1], -1j * pen[1]))
        if not fast:
            for n in range(S, 0, -1):
                gn = g[n]; i = idx[n]; zp = z[n - 1]; a = np.conj(zp) * gn; b = zp * gn
                gt += np.bincount(i, gn.real, K) + 1j * np.bincount(i, gn.imag, K); gA += np.bincount(i, a.real, K) + 1j * np.bincount(i, a.imag, K); gB += np.bincount(i, b.real, K) + 1j * np.bincount(i, b.imag, K)
                g[n - 1] += np.conj(A[i]) * gn + B[i] * np.conj(gn)
        return L, np.stack([gt.real, gt.imag, gA.real, gA.imag, gB.real, gB.imag], 1)

def adam(loss, x, steps, lr, seed, lr_end=0.1, b1=0.9, b2=0.99):
    """Adam with the picks redrawn at every step, the step size falling geometrically to lr * lr_end, and the maps held contracting (RS.clamp)."""
    x = RS.clamp(np.array(x, float).reshape(-1, 6)); m = np.zeros_like(x); v = np.zeros_like(x); rng = np.random.default_rng(seed); hist = []
    for k in range(steps):
        L, g = loss(x, rng)
        if not np.isfinite(L) or not np.all(np.isfinite(g)): break
        m = b1 * m + (1 - b1) * g; v = b2 * v + (1 - b2) * g * g; a = lr * lr_end ** (k / max(steps - 1, 1))
        x = RS.clamp(x - a * (m / (1 - b1 ** (k + 1))) / (np.sqrt(v / (1 - b2 ** (k + 1))) + 1e-12)); hist.append(L)
    return x, hist

def stages(plan):
    out = []
    for st in plan.split("+"):
        p = st.split(":"); out.append(dict(G=int(p[0]), W=int(p[1]), steps=int(p[2]), lr=float(p[3]), sig=tuple(float(v) for v in p[4].split(",")) if len(p) > 4 and p[4] else RS.SIG, kappa=float(p[5]) if len(p) > 5 and p[5] else 1.0, box=p[6] if len(p) > 6 and p[6] else "exact", lam=float(p[7]) if len(p) > 7 and p[7] else 0.0, pre=float(p[8]) if len(p) > 8 else 0.0))
    return out

def job_polish(arg):
    """Gradient polish of a picture's maps by the plan's stages; kept only if two full benchmark-style drawings (random numbers no step used) are not worse than the start's."""
    S = S_
    code, src, dst, plan = arg; out = os.path.join(dst, code["name"] + ".json")
    if os.path.exists(out): return
    k, pic = Z.picture(code); x0 = Z.read(src, code, pic); t0 = time.time()
    if x0 is None: json.dump(dict(name=code["name"], x=None), open(out, "w")); return
    x0 = RS.clamp(np.array(x0, float).reshape(-1, 6)); y = x0.copy(); log = []
    for n, st in enumerate(stages(plan)):
        loss = GLoss(pic, G=st["G"], W=st["W"], sig=st["sig"], kappa=st["kappa"], box=st["box"], lam=st["lam"], pre=st["pre"]); y, h = adam(loss, y, st["steps"], st["lr"], 96000 + 100 * n + k); log.append([round(float(np.mean(h[:10])), 4), round(float(np.mean(h[-10:])), 4), len(h)] if h else [None, None, 0])
    judge = S.JAvg(pic, 87000 + k, 2000, 2); j0 = judge(x0); j1 = judge(y); kept = bool(j1 <= j0); x = y if kept else x0; sec = time.time() - t0
    bx = lambda v: (lambda b: float(max(b[1] - b[0], b[3] - b[2])) if b is not None else float("nan"))(S.exact_box(S.code_rows(v)))
    res = dict(name=code["name"], N=code["N"], x=x.tolist(), y=y.tolist(), judge0=j0, judge=j1, kept=kept, plan=plan, loss=log, exact_extent0=bx(x0), exact_extent=bx(y), seconds=round(sec, 1))
    json.dump(res, open(out, "w")); print("gpolish", code["name"], "N", code["N"], "loss by stage (first 10, last 10, steps)", log, "judge", round(j0, 4), "->", round(j1, 4), "kept" if kept else "REVERTED", "exact box", round(res["exact_extent0"], 2), "->", round(res["exact_extent"], 2), res["seconds"], "s", flush=True)

def check():
    """The gradient against central finite differences with the picks held fixed, on a three-map set and a blank-free target."""
    class P: pass
    rng = np.random.default_rng(5); x = np.array([[0.0, 0.5, 0.45, 0.05, 0.02, 0.0], [-0.5, -0.4, 0.4, -0.1, 0.0, 0.05], [0.5, -0.4, 0.3, 0.1, 0.1, -0.05]])
    idx, z, _ = forward(RS.clamp(x), np.random.default_rng(1).random((60, 20000)), 10); d = z[20:].ravel(); R = 1024; O = np.zeros((R, R), bool)
    e = max(np.ptp(d.real), np.ptp(d.imag)); u = (d - complex((d.real.min() + d.real.max()) / 2, (d.imag.min() + d.imag.max()) / 2)) * (1.5 / e); O[np.clip(((u.imag + 1) / 2 * R).astype(int), 0, R - 1), np.clip(((u.real + 1) / 2 * R).astype(int), 0, R - 1)] = True
    pic = P(); pic.any = [O, O.reshape(512, 2, 512, 2).any((1, 3)), O.reshape(256, 4, 256, 4).any((1, 3))]
    loss = GLoss(pic, G=256, W=4000, take=30); y = x + rng.normal(0, 0.02, x.shape); L, g = loss(y, np.random.default_rng(9)); num = np.zeros_like(y); h = 1e-6
    for i in range(y.size):
        yp = y.copy(); yp.flat[i] += h; ym = y.copy(); ym.flat[i] -= h; num.flat[i] = (loss(yp, np.random.default_rng(9), False)[0] - loss(ym, np.random.default_rng(9), False)[0]) / (2 * h)
    err = np.abs(g - num).max() / np.abs(num).max(); print("exact box: loss", round(L, 5), "largest gradient entry", round(float(np.abs(num).max()), 4), "largest relative error against finite differences", f"{err:.2e}")
    loss = GLoss(pic, G=256, W=4000, take=30, box="judge", lam=0.5); L, g = loss(y, np.random.default_rng(9))
    for i in range(y.size):
        yp = y.copy(); yp.flat[i] += h; ym = y.copy(); ym.flat[i] -= h; num.flat[i] = (loss(yp, np.random.default_rng(9), False)[0] - loss(ym, np.random.default_rng(9), False)[0]) / (2 * h)
    err2 = np.abs(g - num).max() / np.abs(num).max(); print("benchmark's box with the box penalty: loss", round(L, 5), "largest relative error", f"{err2:.2e}")
    slow = GLoss(pic, G=256, W=4000, take=30, box="judge", lam=0.5, fast=False); L2, g2 = slow(y, np.random.default_rng(9)); err3 = max(abs(L - L2) / abs(L2), np.abs(g - g2).max() / np.abs(g2).max())
    print("the C halves against the numpy ones, same picks: largest relative difference", f"{err3:.2e}"); return max(err, err2, err3 * 1e6)

if __name__ == "__main__":
    if sys.argv[1] == "check": sys.exit(0 if check() < 1e-2 else 1)      # the starts and the picks are not differentiated: agreement to a few parts in a thousand
    codes = json.load(open(sys.argv[2])); a = sys.argv[3:]; os.makedirs(a[1], exist_ok=True)
    with Pool(Z.POOL) as p: p.map(job_polish, [(c, a[0], a[1], a[2]) for c in codes], chunksize=1)
    R = [json.load(open(os.path.join(a[1], c["name"] + ".json"))) for c in codes]; R = [r for r in R if r.get("x")]
    print("judge's reading (1 - F1, two drawings):", round(float(np.mean([r["judge0"] for r in R])), 4), "->", round(float(np.mean([min(r["judge"], r["judge0"]) for r in R])), 4), "| unguarded", round(float(np.mean([r["judge"] for r in R])), 4), "| kept", sum(r["kept"] for r in R), "of", len(R), "| seconds", round(float(np.mean([r["seconds"] for r in R]))))
