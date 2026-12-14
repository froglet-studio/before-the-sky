"""A fractal transform and its inverse (similarity part: scaling, rotation, translation, mirror).

Forward (the signature): for every point q of the picture and every map z -> q + A (z - q) (and mirror map
z -> q + B conj(z - q)), how well does the picture near q repeat under that map? In log-polar coordinates about q the
map is a shift (ln 1/|A| along, arg A around), so one FFT correlation per q gives every A at once. The result is a
function on the space of maps (q, A): four real numbers, lifted from the plane's two.
Inverse: peaks -> candidate maps -> keep those that send the whole picture into itself -> the fewest that cover it
(the collage) -> the attractor of those maps is the rebuilt picture."""
import json, math, sys, time, base64, io
import numpy as np
from scipy.optimize import minimize

GEN = "../generator"
RES = 4096; NU = 56; NT = 128; DU = math.log(2) / 16; KMIN = 5; KMAX = 41; NLEV = 9

def load_maps(name):
    P = json.load(open(GEN + "/presets.json"))[name]
    return [(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for m in P["maps"]]

def chaos(maps, n_walk, steps, burn, rng):
    q = np.array([m[0] for m in maps]); A = np.array([m[1] for m in maps]); B = np.array([m[2] for m in maps])
    w = np.maximum(np.abs(np.abs(A) ** 2 - np.abs(B) ** 2), 1e-3); cum = np.cumsum(w / w.sum())
    z = rng.standard_normal(n_walk) * 0.1 + 0j
    for s in range(steps):
        i = np.minimum(np.searchsorted(cum, rng.random(n_walk)), len(maps) - 1)
        d = z - q[i]; z = q[i] + A[i] * d + B[i] * np.conj(d)
        if s >= burn: yield z

class Pic:
    """A picture: occupancy raster with mean and any pyramids, its frame, and a sample of its points."""
    def __init__(self, occ, x0, y0, side, pts):
        self.x0, self.y0, self.side, self.pts = x0, y0, side, pts
        self.mean = [occ.astype(np.float32)]
        for _ in range(NLEV - 1):
            a = self.mean[-1]; n = a.shape[0] // 2; self.mean.append(a.reshape(n, 2, n, 2).mean((1, 3)))
        self.any = [(a > 0) for a in self.mean]
    def look(self, L, z):
        n = L.shape[0]; ix = np.floor((z.real - self.x0) / self.side * n).astype(np.int64); iy = np.floor((z.imag - self.y0) / self.side * n).astype(np.int64)
        ok = (ix >= 0) & (ix < n) & (iy >= 0) & (iy < n); out = np.zeros(z.shape, np.float32); out[ok] = L[iy[ok], ix[ok]]; return out

def pic_from_maps(maps, seed=0, walkers=40000, steps=1000):
    rng = np.random.default_rng(seed)
    z = np.concatenate(list(chaos(maps, 2000, 200, 40, rng)))
    cx, cy = (z.real.min() + z.real.max()) / 2, (z.imag.min() + z.imag.max()) / 2
    side = 1.25 * max(z.real.max() - z.real.min(), z.imag.max() - z.imag.min()); x0, y0 = cx - side / 2, cy - side / 2
    occ = np.zeros(RES * RES, bool); keep = []
    for s, z in enumerate(chaos(maps, walkers, steps, 40, rng)):
        ix = np.floor((z.real - x0) / side * RES).astype(np.int64); iy = np.floor((z.imag - y0) / side * RES).astype(np.int64)
        ok = (ix >= 0) & (ix < RES) & (iy >= 0) & (iy < RES); occ[iy[ok] * RES + ix[ok]] = True
        if s % 96 == 0: keep.append(z[:20000].copy())
    return Pic(occ.reshape(RES, RES), x0, y0, side, np.concatenate(keep))

def charts(pic, q):
    """Log-polar chart about each q: [Q, NU, NT], ring 0 outermost; each ring centred and scaled to unit norm."""
    px = pic.side / RES; r_out = 0.24 * pic.side; th = np.exp(2j * np.pi * np.arange(NT) / NT)
    C = np.zeros((len(q), NU, NT), np.float32)
    for j in range(NU):
        r = r_out * math.exp(-j * DU); lam = min(max(math.log2(max(r * 2 * np.pi / NT / px, 1e-9)), 0), NLEV - 1.001); l0 = int(lam); t = lam - l0
        z = q[:, None] + r * th[None, :]
        C[:, j] = (1 - t) * pic.look(pic.mean[l0], z) + t * pic.look(pic.mean[l0 + 1], z)
    m = C.mean(-1, keepdims=True); c = C - m; nrm = np.sqrt((c ** 2).sum(-1, keepdims=True))
    valid = (nrm[..., 0] > 0.05 * np.sqrt(NT) * np.maximum(m[..., 0], 1e-6)) & (m[..., 0] > 1e-5)
    return np.where(valid[..., None], c / np.maximum(nrm, 1e-12), 0), valid

def signature(pic, q, block=1500):
    """S[q, k, a]: conformal maps |A| = exp(-k DU), arg A = 2 pi a / NT; Sm the same for mirror maps (axis angle)."""
    S = np.zeros((len(q), KMAX + 1, NT), np.float32); Sm = np.zeros_like(S)
    for b in range(0, len(q), block):
        p, valid = charts(pic, q[b:b + block]); P = np.fft.rfft(p, axis=-1); v = valid.astype(np.float32)
        for k in range(KMIN, KMAX + 1):
            npair = (v[:, :NU - k] * v[:, k:]).sum(1); w = np.where(npair >= 8, 1 / np.maximum(npair, 1), 0)[:, None]
            S[b:b + block, k] = np.fft.irfft((np.conj(P[:, :NU - k]) * P[:, k:]).sum(1), NT, axis=-1) * w
            Sm[b:b + block, k] = np.fft.irfft((P[:, :NU - k] * P[:, k:]).sum(1), NT, axis=-1) * w
    return S, Sm

def peaks(S, ntop=3):
    S = S.copy(); Q = S.shape[0]; out = []; ar = np.arange(Q)
    for _ in range(ntop):
        flat = S.reshape(Q, -1); i = flat.argmax(1); k, a = np.unravel_index(i, S.shape[1:]); out.append((k, a, flat[ar, i].copy()))
        for dk in range(-3, 4):
            for da in range(-6, 7):
                S[ar, np.clip(k + dk, 0, S.shape[1] - 1), (a + da) % NT] = -1
    return out

def apply(x, mirror, z):
    q = complex(x[0], x[1]); c = math.exp(x[2]) * np.exp(1j * x[3]); d = z - q
    return q + c * (np.conj(d) if mirror else d)

def precision(pic, x, mirror, lev, pts):
    return float(pic.look(pic.any[lev], apply(x, mirror, pts)).mean())

def refine(pic, x0, mirror, pts):
    cell = pic.side / 128; x0 = np.array(x0, float); lo = x0 - [1.5 * cell, 1.5 * cell, 0.1, 0.12]; hi = x0 + [1.5 * cell, 1.5 * cell, 0.1, 0.12]; hi[2] = min(hi[2], math.log(0.82))
    x = x0
    for lev in (6, 5, 3, 2, 1):
        f = lambda y: 1.0 if np.any(y < lo) or np.any(y > hi) else -precision(pic, y, mirror, lev, pts)
        simplex = np.vstack([x] + [x + d for d in np.diag([cell / 2, cell / 2, 0.03, 0.03]) * (1 if lev >= 5 else 0.4 if lev >= 2 else 0.15)])
        x = minimize(f, x, method="Nelder-Mead", options=dict(initial_simplex=simplex, maxiter=140, xatol=1e-5, fatol=1e-4)).x
    return x

def cells(pic, z, lev=4):
    n = pic.any[lev].shape[0]; ix = np.floor((z.real - pic.x0) / pic.side * n).astype(np.int64); iy = np.floor((z.imag - pic.y0) / pic.side * n).astype(np.int64)
    ok = (ix >= 0) & (ix < n) & (iy >= 0) & (iy < n); m = np.zeros((n, n), bool); m[iy[ok], ix[ok]] = True; return m

def dilate(m):
    d = m.copy(); d[1:] |= m[:-1]; d[:-1] |= m[1:]; d[:, 1:] |= m[:, :-1]; d[:, :-1] |= m[:, 1:]
    d[1:, 1:] |= m[:-1, :-1]; d[:-1, :-1] |= m[1:, 1:]; d[1:, :-1] |= m[:-1, 1:]; d[:-1, 1:] |= m[1:, :-1]; return d

def f1(a, b):
    if not a.any() or not b.any(): return 0.0
    p = (a & dilate(b)).sum() / a.sum(); r = (b & dilate(a)).sum() / b.sum(); return float(2 * p * r / max(p + r, 1e-12))

def png(m):
    from PIL import Image
    im = Image.fromarray((m[::-1] * 255).astype(np.uint8)); bio = io.BytesIO(); im.save(bio, "PNG", optimize=True); return base64.b64encode(bio.getvalue()).decode()

def attractor(pic, maps, n=512, iters=48):
    """The inverse transform: the set fixed by the maps, by iterating the whole frame (no random walk, so thin parts are not missed)."""
    X = np.ones((n, n), bool); sub = np.array([0.25, 0.75]); cell = pic.side / n
    for _ in range(iters):
        iy, ix = np.nonzero(X)
        if not len(iy): break
        z = np.concatenate([(pic.x0 + (ix + a) * cell) + 1j * (pic.y0 + (iy + b) * cell) for a in sub for b in sub])
        Y = np.zeros((n, n), bool)
        for q, A, B in maps:
            w = q + A * (z - q) + B * np.conj(z - q); jx = np.floor((w.real - pic.x0) / cell).astype(np.int64); jy = np.floor((w.imag - pic.y0) / cell).astype(np.int64)
            ok = (jx >= 0) & (jx < n) & (jy >= 0) & (jy < n); Y[jy[ok], jx[ok]] = True
        if (Y == X).all(): break
        X = Y
    return X.reshape(n // 2, 2, n // 2, 2).any((1, 3))

def analyse(pic, name, truth=None, seed=1, verbose=True, debug=False):
    t0 = time.time(); rng = np.random.default_rng(seed)
    # candidate fixed points: occupied cells of the 128 grid (centroid of the occupancy in each), at most 4000
    n = 128; occ = pic.mean[5]; iy, ix = np.nonzero(occ > 0)
    if len(iy) > 4000: sel = rng.choice(len(iy), 4000, replace=False); iy, ix = iy[sel], ix[sel]
    q = (pic.x0 + (ix + 0.5) / n * pic.side) + 1j * (pic.y0 + (iy + 0.5) / n * pic.side)
    S, Sm = signature(pic, q)
    cand = []
    for mirror, X in ((False, S), (True, Sm)):
        for k, a, s in peaks(X):
            for i in np.nonzero(s >= 0.45)[0]: cand.append((float(s[i]), mirror, q[i], int(k[i]), int(a[i])))
    cand.sort(key=lambda c: -c[0])
    small = pic.pts[rng.choice(len(pic.pts), 3000, replace=False)]; mid = pic.pts[rng.choice(len(pic.pts), 20000, replace=False)]
    # shortlist: of the 4000 strongest peaks, those that roughly send the picture into itself, larger maps first
    seen = set(); pre = []
    for s, mirror, qq, k, a in cand[:4000]:
        key = (mirror, int((qq.real - pic.x0) / pic.side * 64), int((qq.imag - pic.y0) / pic.side * 64), k // 2, a // 3)
        if key in seen: continue
        seen.add(key); x = [qq.real, qq.imag, -k * DU, 2 * np.pi * a / NT]
        if precision(pic, x, mirror, 6, small) >= 0.9: pre.append((s, mirror, x))  # a peak is only known to a grid cell, a 4% zoom bin and a 3 degree bin: test it that loosely
    byscale = sorted(pre, key=lambda c: -c[2][2])[:200]; ids = {id(c) for c in byscale}
    short = byscale + [c for c in pre if id(c) not in ids][:200]  # the 200 largest maps and the 200 strongest other peaks
    good = []
    def consider(s, mirror, x):
        x = refine(pic, x, mirror, small); p = precision(pic, x, mirror, 2, mid)
        if p >= 0.97 and not any(m == mirror and abs(y[2] - x[2]) < 0.03 and abs(np.exp(1j * y[3]) - np.exp(1j * x[3])) < 0.04 and abs(complex(y[0] - x[0], y[1] - x[1])) < 0.01 * pic.side for _, m, y, _ in good):
            good.append((s, mirror, x, p)); return True
        return False
    for s, mirror, x in short: consider(s, mirror, x)
    # collage: fewest maps whose images cover the picture
    big = pic.pts[rng.choice(len(pic.pts), min(len(pic.pts), 200000), replace=False)]; F = pic.any[4]; nF = F.sum()
    image = lambda m, x: dilate(cells(pic, apply(x, m, big))) & F
    cov = [image(m, x) for _, m, x, _ in good]
    def greedy():
        covered = np.zeros_like(F); chosen = []
        while len(chosen) < 14 and cov:
            gains = [(c & ~covered).sum() / nF for c in cov]; i = int(np.argmax(gains))
            if gains[i] < 0.003: break
            chosen.append(i); covered |= cov[i]
            if covered.sum() / nF >= 0.998: break
        return covered, chosen
    covered, chosen = greedy(); rounds = []
    # residual pass: whatever is still uncovered, look again among the unrefined peaks for maps that would cover it
    done = {id(c) for c in short}; F5 = pic.any[5]
    for rnd in range(3):
        if covered.sum() / nF >= 0.995: break
        unc5 = (F & ~covered).reshape(128, 2, 128, 2).any((1, 3)); rest = [c for c in pre if id(c) not in done]
        if not rest or not unc5.any(): break
        gain = [(cells(pic, apply(c[2], c[1], small), 5) & unc5).sum() for c in rest]; order = np.argsort(gain)[::-1][:80]; added = 0
        for i in order:
            if gain[i] == 0: break
            done.add(id(rest[i]))
            if consider(*rest[i]): cov.append(image(good[-1][1], good[-1][2])); added += 1
        before = float(covered.sum() / nF); covered, chosen = greedy(); rounds.append([before, float(covered.sum() / nF), added])
        if not added: break
    sel = [good[i] for i in chosen]
    maps = [(complex(x[0], x[1]), 0j if m else math.exp(x[2]) * np.exp(1j * x[3]), math.exp(x[2]) * np.exp(1j * x[3]) if m else 0j) for _, m, x, _ in sel]
    score = 0.0; rec = np.zeros_like(F)
    if maps: rec = attractor(pic, maps); score = f1(rec, F)
    res = dict(name=name, f1=round(score, 4), coverage=round(float(covered.sum() / nF), 4), candidates=len(cand), shortlisted=len(short), contained=len(good), residual_rounds=rounds,
               contained_maps=[[bool(m), round(math.exp(x[2]), 4), round(math.degrees(x[3]) % 360, 2), round(x[0], 4), round(x[1], 4)] for _, m, x, _ in good],
               maps=[dict(q=[m[0].real, m[0].imag], A=[m[1].real, m[1].imag], B=[m[2].real, m[2].imag], scale=abs(m[1]) + abs(m[2]),
                          angle=math.degrees(np.angle(m[1] if abs(m[1]) else m[2])), mirror=bool(abs(m[2]) > 0), precision=round(s[3], 4), peak=round(s[0], 3)) for m, s in zip(maps, sel)],
               truth=[dict(q=[t[0].real, t[0].imag], A=[t[1].real, t[1].imag], B=[t[2].real, t[2].imag]) for t in (truth or [])],
               frame=[pic.x0, pic.y0, pic.side], seconds=round(time.time() - t0, 1))
    # the signature plots
    res["amp_A"] = np.round(S.max(0)[KMIN:], 3).tolist(); res["amp_B"] = np.round(Sm.max(0)[KMIN:], 3).tolist()
    best = np.maximum(S.max((1, 2)), Sm.max((1, 2))); res["amp_q"] = [[round(float(a.real), 4), round(float(a.imag), 4), round(float(b), 3)] for a, b in zip(q, best)]
    res["orig_png"] = png(F); res["inv_png"] = png(rec)
    if debug:
        res["debug"] = dict(cand=[(m, [qq.real, qq.imag, -k * DU, 2 * np.pi * a / NT]) for s, m, qq, k, a in cand], pre=[(m, x) for s, m, x in pre],
                            short=[(m, x) for s, m, x in short], good=[(m, x) for s, m, x, p in good], sel=[(m, x) for s, m, x, p in sel])
    if verbose:
        print(f"{name}: F1 {score:.3f} coverage {res['coverage']:.3f} maps {len(maps)} (true {len(truth or [])}) cand {len(cand)} short {len(short)} contained {len(good)} in {res['seconds']}s")
        for m in res["maps"]: print(f"   {'mirror' if m['mirror'] else 'conf  '} scale {m['scale']:.4f} angle {m['angle']:7.2f} q ({m['q'][0]:.4f}, {m['q'][1]:.4f}) precision {m['precision']} peak {m['peak']}")
    return res

if __name__ == "__main__":
    names = sys.argv[1:]
    out = {}
    for nm in names:
        maps = load_maps(nm); pic = pic_from_maps(maps); out[nm] = analyse(pic, nm, maps)
    json.dump(out, open("out_" + names[0].replace(" ", "_") + ".json", "w"))
