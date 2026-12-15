"""Two-basis compression: Fourier peaks for the periodic part, fractal maps for the self-similar part, each handing its remainder to the other.

A picture is N x N grey values. Three ways to write it, compared by how many numbers each needs for the same error:
  fourier : the K largest Fourier coefficients (3 numbers each: where, and a complex amplitude)
  haar    : the K largest Haar wavelet coefficients (2 numbers each: where, and an amplitude)
  two     : the mean (1), Fourier peaks that stand out of the spectrum around them (3 each), a fractal layer found by the
            fractal transform on what the peaks leave (4 numbers a map: fixed point, zoom, turn; 1 amplitude), and then the
            largest Fourier coefficients of what is still left (3 each).
Error is the squared error as a share of the picture's energy about its mean."""
import sys, math, json, time
import numpy as np
from scipy.ndimage import median_filter, label, binary_dilation
from scipy.optimize import minimize
sys.path.insert(0, "../transform")
import transform as T

N = 512; SS = 8; KAPPA = 30.0

# ---------- drawing the set fixed by maps, as a fill fraction per pixel ----------
def render(maps, nf=N * SS, pool=SS, frame=(0.0, 0.0, 1.0), leaf=0.6, chunk=400000):
    """Fill fraction on an (nf/pool)^2 grid of the attractor of maps (q, A, B), by descending words until a copy is under a fine pixel."""
    x0, y0, side = frame; px = side / nf
    q = np.array([m[0] for m in maps]); A = np.array([m[1] for m in maps]); B = np.array([m[2] for m in maps]); t = q - A * q - B * np.conj(q)
    if np.any(np.abs(A) + np.abs(B) >= 0.999): return np.zeros((nf // pool, nf // pool), np.float32)
    if crowded(maps): return render_iter(maps, nf, pool, frame)
    rng = np.random.default_rng(0); z = np.concatenate(list(T.chaos(maps, 400, 60, 30, rng))); diam = 1.05 * max(np.ptp(z.real), np.ptp(z.imag), 1e-9)
    out = np.zeros(nf * nf, bool); stack = [(np.ones(1, complex), np.zeros(1, complex), np.zeros(1, complex))]
    while stack:
        a, b, c = stack.pop()
        lf = (np.abs(a) + np.abs(b)) * diam <= leaf * px
        if lf.any():
            w = a[lf, None] * q + b[lf, None] * np.conj(q) + c[lf, None]
            ix = np.floor((w.real - x0) / px).astype(np.int64).ravel(); iy = np.floor((w.imag - y0) / px).astype(np.int64).ravel()
            ok = (ix >= 0) & (ix < nf) & (iy >= 0) & (iy < nf); out[iy[ok] * nf + ix[ok]] = True
        a, b, c = a[~lf], b[~lf], c[~lf]
        if not len(a): continue
        a2 = (a[:, None] * A + b[:, None] * np.conj(B)).ravel(); b2 = (a[:, None] * B + b[:, None] * np.conj(A)).ravel(); c2 = (a[:, None] * t + b[:, None] * np.conj(t) + c[:, None]).ravel()
        # drop words whose copy lies wholly outside the frame
        r = (np.abs(a2) + np.abs(b2)) * diam; cx = (a2 * z.mean() + b2 * np.conj(z.mean()) + c2)
        keep = (cx.real + r > x0) & (cx.real - r < x0 + side) & (cx.imag + r > y0) & (cx.imag - r < y0 + side); a2, b2, c2 = a2[keep], b2[keep], c2[keep]
        for s in range(0, len(a2), chunk): stack.append((a2[s:s + chunk], b2[s:s + chunk], c2[s:s + chunk]))
    n = nf // pool; return out.reshape(n, pool, n, pool).mean((1, 3), dtype=np.float32)

def crowded(maps):
    """Maps whose copies overlap many times over (the transform returns such sets for solid shapes: a generator plus its products, or zooms
    near 0.82). Descending words then visits the same place again and again: the count of words grows like (1/pixel)^D with D well above 2."""
    return sum((abs(m[1]) + abs(m[2])) ** 2 for m in maps) > 1.5

def render_iter(maps, nf, pool, frame=(0.0, 0.0, 1.0), iters=80):
    """The same picture by iterating the whole frame through the maps until it stops changing; its cost does not depend on how much the copies overlap."""
    x0, y0, side = frame; n = min(nf, 2048); cell = side / n; X = np.ones((n, n), bool); sub = np.array([0.25, 0.75])
    for _ in range(iters):
        iy, ix = np.nonzero(X)
        if not len(iy): break
        z = np.concatenate([(x0 + (ix + a) * cell) + 1j * (y0 + (iy + b) * cell) for a in sub for b in sub]); Y = np.zeros((n, n), bool)
        for q, A, B in maps:
            w = q + A * (z - q) + B * np.conj(z - q); jx = np.floor((w.real - x0) / cell).astype(np.int64); jy = np.floor((w.imag - y0) / cell).astype(np.int64)
            ok = (jx >= 0) & (jx < n) & (jy >= 0) & (jy < n); Y[jy[ok], jx[ok]] = True
        if (Y == X).all(): break
        X = Y
    m = nf // pool; f = n // m; return X.reshape(m, f, m, f).mean((1, 3), dtype=np.float32)

def place(maps, frac=0.8, centre=0.5 + 0.5j):
    """Move a preset's maps so its attractor sits in the unit picture, filling frac of the side."""
    rng = np.random.default_rng(0); z = np.concatenate(list(T.chaos(maps, 2000, 200, 40, rng)))
    c0 = complex((z.real.min() + z.real.max()) / 2, (z.imag.min() + z.imag.max()) / 2); s = frac / max(np.ptp(z.real), np.ptp(z.imag))
    return [(centre + s * (q - c0), A, B) for q, A, B in maps]

# ---------- Fourier ----------
def fourier(R):
    """rfft2 of R with each conjugate pair counted once: returns F, the energy of each kept pair (0 for duplicates and the mean)."""
    F = np.fft.rfft2(R); n = R.shape[0]; E = np.abs(F) ** 2 / n ** 4 * 2  # energy per pixel carried by the pair
    for col in (0, n // 2):
        E[:, col] /= 2; E[n // 2 + 1:, col] = 0  # a column that holds both partners: count the pair once (rows 1..n/2-1), self-conjugate entries once
        E[1:n // 2, col] *= 2
    E[0, 0] = 0; return F, E

def fourier_keep(F, idx):
    """The picture made of the chosen pairs (flat indices into the rfft2 layout)."""
    n = F.shape[0]; G = np.zeros_like(F); iy, ix = np.unravel_index(idx, F.shape); G[iy, ix] = F[iy, ix]
    for col in (0, n // 2):
        s = ix == col; G[(-iy[s]) % n, col] = F[(-iy[s]) % n, col]
    return np.fft.irfft2(G, s=(n, n))

_RAD = {}
def radius(n):
    if n not in _RAD:
        ky = np.fft.fftfreq(n, 1 / n)[:, None]; kx = np.arange(n // 2 + 1)[None, :]; r = np.rint(np.hypot(kx, ky)).astype(np.int64); r[r < 4] = 3; _RAD[n] = r
    return _RAD[n]

def peaks(R, kappa=KAPPA, floor=2e-4, q=0.9):
    """Fourier coefficients that stand out of the spectrum at their own wavelength: KAPPA times the 90th percentile over the ring of equal |k|.
    A fractal's spectrum is broad, so on a ring its strongest coefficients are a few times its 90th percentile; a wave stands far above it.
    The step stops by itself when nothing stands out: that is the diminishing return. (The median as the level let a solid fractal's
    low frequencies through: 70% of a twin dragon's energy was taken as 'peaks'.)"""
    F, E = fourier(R); r = radius(R.shape[0]).ravel(); e = E.ravel(); live = e > 0; order = np.argsort(r[live], kind="stable"); rs = r[live][order]; es = e[live][order]
    cut = np.r_[0, np.nonzero(np.diff(rs))[0] + 1, len(rs)]; lev = np.zeros(r.max() + 1)
    for a, b in zip(cut[:-1], cut[1:]): lev[rs[a]] = np.quantile(es[a:b], q)
    idx = np.nonzero(live & (e > kappa * np.maximum(lev[r], 1e-30)) & (e > floor * e.sum()))[0]; idx = idx[np.argsort(-e[idx])]
    return F, E, idx

# ---------- Haar ----------
def haar(R):
    c = R.astype(np.float64).copy(); n = R.shape[0]
    while n > 1:
        a = c[:n, :n]; p = (a[0::2] + a[1::2]) / math.sqrt(2); m = (a[0::2] - a[1::2]) / math.sqrt(2); a = np.vstack([p, m])
        p = (a[:, 0::2] + a[:, 1::2]) / math.sqrt(2); m = (a[:, 0::2] - a[:, 1::2]) / math.sqrt(2); c[:n, :n] = np.hstack([p, m]); n //= 2
    return c

def curve_from_energies(e, total, per, start=0, budgets=None):
    """Error share after the k largest terms, k = 0..: returns (numbers, error) arrays."""
    e = np.sort(e.ravel())[::-1]; e = e[e > 0][:60000]; err = np.maximum(total - np.cumsum(e), 0) / total
    return start + per * np.arange(1, len(e) + 1), err

# ---------- the fractal layer ----------
def make_pic(mask, rng):
    occ = np.kron(mask, np.ones((SS, SS), bool)); iy, ix = np.nonzero(mask); s = rng.choice(len(iy), 400000)
    pts = (ix[s] + rng.random(len(s))) / N + 1j * (iy[s] + rng.random(len(s))) / N
    pic = T.Pic(occ, 0.0, 0.0, 1.0, pts)
    # a point is only known to one picture pixel, so "lands inside the picture" allows one pixel of slack
    wide = T.dilate(mask); lev3 = int(math.log2(SS)); pic.any = []
    for l in range(T.NLEV):
        if l <= lev3: pic.any.append(np.kron(wide, np.ones((SS >> l, SS >> l), bool)))
        else: f = 1 << (l - lev3); pic.any.append(wide.reshape(N // f, f, N // f, f).any((1, 3)))
    return pic

def threshold(R):
    """Background level plus 5 background sigmas (or 6% of the range). The background is the tallest peak of the histogram and its
    spread is read from the left side of that peak, which the fractal (it only adds) does not touch. Works while the background is the
    largest single population of pixels; ripples left by waves or by Fourier peaks count as background spread."""
    lo, top = np.percentile(R, [0.5, 99.8]); h, edges = np.histogram(R, bins=400, range=(lo, top)); h = np.convolve(h, np.ones(5) / 5, mode="same")
    m = int(np.argmax(h)); j = m
    while j > 0 and h[j] > 0.5 * h[m]: j -= 1
    mode = 0.5 * (edges[m] + edges[m + 1]); sig = max((m - j) * (edges[1] - edges[0]) / 1.1774, 1e-6)
    return mode + max(5 * sig, 0.06 * (top - mode))

def pooled(R, n):
    f = R.shape[0] // n; return R if f == 1 else R.reshape(n, f, n, f).mean((1, 3))

def explain(R, maps, nf=N * SS, pool=SS, leaf=0.6):
    """Best amplitude for the attractor of maps against R (both about their means): returns energy removed per pixel, amplitude, layer."""
    L = render(maps, nf, pool, leaf=leaf); L0 = L - L.mean()
    if L0.shape != R.shape: R = pooled(R, L0.shape[0])
    d = float((L0 * L0).mean())
    if d < 1e-9: return 0.0, 0.0, L0
    a = float((R * L0).mean()) / d; return a * a * d if a > 0 else 0.0, a, L0

def polish(R, maps, verbose=False):
    """Tighten each map against the grey picture itself (fixed point, zoom and turn) to remove the most energy. Coarse to fine: the pictures
    are compared at 128, then 256, then 512 pixels, because at full detail a thin fractal off by one pixel matches nothing and gives no slope."""
    par = [[m[0].real, m[0].imag, math.log(abs(m[1]) + abs(m[2])), float(np.angle(m[1] if abs(m[1]) > 0 else m[2])), abs(m[2]) > 0] for m in maps]
    def build(par): return [(complex(p[0], p[1]), 0j if p[4] else math.exp(p[2]) * np.exp(1j * p[3]), math.exp(p[2]) * np.exp(1j * p[3]) if p[4] else 0j) for p in par]
    t0 = time.time(); render(build(par), 2048, 4, leaf=0.9); fine = 2048 if time.time() - t0 < 0.5 else 1024; px = 1.0 / N
    its = 40 if fine == 2048 else 28; stages = [(512, 128, 1.5, 0.01, its), (1024, 256, 0.8, 0.005, its), (fine, 512, 0.3, 0.002, its)]
    if fine == 2048: stages += [(2048, 512, 0.1, 0.0006, 50), (4096, 512, 0.04, 0.0002, 50)]  # thin sets draw fast and need their maps to a few hundredths of a pixel
    for st, (nf, out, step, zs, its) in enumerate(stages):
        Rp = pooled(R, out); pool = nf // out; lf = 0.6 if nf == 4096 else 0.9; best = explain(Rp, build(par), nf, pool, lf)[0]
        for i in range(len(par)):
            def f(y):
                p = [list(q) for q in par]; p[i][:4] = y
                if y[2] > math.log(0.9): return 0.0
                return -explain(Rp, build(p), nf, pool, lf)[0]
            x = np.array(par[i][:4]); d0 = np.diag([step * px, step * px, zs, zs])
            r = minimize(f, x, method="Nelder-Mead", options=dict(initial_simplex=np.vstack([x] + [x + d for d in d0]), maxiter=its, xatol=1e-7, fatol=1e-10))
            if -r.fun > best: best = -r.fun; par[i][:4] = list(r.x)
        if verbose: print("   polish stage", st, "explains", round(best, 5), "compared at", out, round(time.time() - t0, 1), "s", flush=True)
    return build(par)

def one_layer(R, mask, seed, verbose, do_polish):
    rng = np.random.default_rng(seed); res = T.analyse(make_pic(mask, rng), "layer", [], seed=seed + 1, verbose=False, squash=False)  # the layer fit below handles zoom-and-turn maps only
    maps = [(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for m in res["maps"]]
    if not maps: return None
    gain0, a0, L0 = explain(R, maps)
    if verbose: print(f"   maps {len(maps)} coverage {res['coverage']} set match {res['f1']} explains {gain0:.5f} of {float((R * R).mean()):.5f} before polish", flush=True)
    found = list(maps)
    if do_polish and res["coverage"] >= 0.9 and gain0 > 0 and not crowded(maps): maps = polish(R, maps, verbose=verbose)  # a crowded set is too slow to fit
    gain, a, L = explain(R, maps)
    if gain < gain0: maps, gain, a, L = found, gain0, a0, L0
    return dict(maps=maps, gain=gain, amp=a, layer=a * L, numbers=4 * len(maps) + 1, coverage=res["coverage"], set_match=res["f1"], gain_before_polish=gain0)

def fractal_step(R, seed=0, verbose=False, do_polish=True):
    """Offer a fractal layer for R: threshold, fractal transform, inverse, polish. If the whole remainder is not one fractal, try its separate pieces."""
    mask = R > threshold(R)
    if not 0.002 < mask.mean() < 0.85: return None
    off = one_layer(R, mask, seed, verbose, do_polish)
    if off is not None and off["coverage"] >= 0.9: off["pieces"] = 1; return off
    # pieces: connected parts of the mask (joined across gaps of 6 pixels), the three largest that each hold 5% of it
    wide = binary_dilation(mask, iterations=6); lab, n = label(wide); sizes = np.bincount(lab[mask], minlength=n + 1); sizes[0] = 0
    parts = [i for i in np.argsort(-sizes)[:3] if sizes[i] >= 0.05 * mask.sum()]
    if len(parts) < 2: return off
    offs = []
    for j, i in enumerate(parts):
        o = one_layer(R, mask & (lab == i), seed + 10 + j, verbose, do_polish)
        if o is not None and o["coverage"] >= 0.9 and o["gain"] > 0: offs.append(o)
    if not offs: return off
    tot = dict(maps=[m for o in offs for m in o["maps"]], gain=None, amp=[o["amp"] for o in offs], layer=sum(o["layer"] for o in offs), numbers=sum(o["numbers"] for o in offs),
               coverage=min(o["coverage"] for o in offs), set_match=min(o["set_match"] for o in offs), gain_before_polish=sum(o["gain_before_polish"] for o in offs), pieces=len(offs), piece_maps=[o["maps"] for o in offs])
    tot["gain"] = float((R * R).mean() - ((R - tot["layer"]) ** 2).mean())
    return tot if off is None or tot["gain"] > off["gain"] else off

# ---------- the codec ----------
def rival(R, numbers):
    """What the same count of numbers buys as Fourier coefficients of the same remainder (energy per pixel)."""
    return float(np.sort(fourier(R)[1].ravel())[::-1][:max(1, numbers // 3)].sum())

def encode(I, seed=0, verbose=False, max_layers=2):
    """Hand-off. Both orders are measured for the first layer (Fourier peaks then maps; maps then Fourier peaks) and the one whose fractal
    layer removes more is kept. After each fractal layer the Fourier peaks are found again without it. The rest goes to plain Fourier."""
    I0 = I - I.mean(); total = float((I0 * I0).mean()); log = []
    def P_of(R):
        F, E, pk = peaks(R); return (fourier_keep(F, pk) if len(pk) else np.zeros_like(R)), pk
    P, pk = P_of(I0); log.append(dict(step="fourier peaks", n=int(len(pk)), err=float(((I0 - P) ** 2).mean() / total)))
    layers = []; Lsum = np.zeros_like(I0); order = None
    for it in range(max_layers):
        R = I0 - P - Lsum
        if it == 0:
            a = fractal_step(R, seed, verbose, do_polish=False); b = fractal_step(I0, seed, verbose, do_polish=False) if len(pk) else None
            ga = a["gain"] if a else 0.0; gb = b["gain"] if b else 0.0
            log.append(dict(step="both orders", fourier_first=ga / total, fractal_first=gb / total))
            if max(ga, gb) <= 0: log.append(dict(step="fractal offer", accepted=False, why="no maps in either order")); break
            order = "fourier first" if ga >= gb else "fractal first"
            if order == "fractal first": R = I0
        off = fractal_step(R, seed, verbose, do_polish=True)
        if off is None: log.append(dict(step="fractal offer", accepted=False, why="no maps")); break
        rv = rival(R, off["numbers"]); ok = off["gain"] > rv
        log.append(dict(step="fractal offer", accepted=bool(ok), maps=len(off["maps"]), pieces=off.get("pieces", 1), numbers=off["numbers"], gain=off["gain"] / total, rival=rv / total, coverage=off["coverage"]))
        if verbose: print("  ", log[-1], flush=True)
        if not ok: break
        layers.append(off); Lsum = Lsum + off["layer"]
        P, pk = P_of(I0 - Lsum); log.append(dict(step="fourier peaks again", n=int(len(pk)), err=float(((I0 - P - Lsum) ** 2).mean() / total)))
    head = 1 + 3 * len(pk) + sum(l["numbers"] for l in layers); R = I0 - P - Lsum; err_head = float((R * R).mean() / total)
    nums_f, err_f = curve_from_energies(fourier(R)[1], total, 3, head); err_f = err_f - (1 - err_head)
    return dict(total=total, head=head, err_head=err_head, peaks=int(len(pk)), layers=layers, order=order, P=P, L=Lsum, curve=(np.concatenate([[head], nums_f]), np.concatenate([[err_head], np.maximum(err_f, 0)])), log=log)

def baselines(I):
    I0 = I - I.mean(); total = float((I0 * I0).mean()); E = fourier(I0)[1]; nf, ef = curve_from_energies(E, total, 3, 1)
    h = haar(I0) ** 2 / I0.size; nh, eh = curve_from_energies(h, total, 2, 1)
    return (nf, ef), (nh, eh)

def best_of(two, fourier):
    """At each count of numbers the encoder can send whichever of the two-basis code and plain Fourier is better (one flag says which)."""
    n = np.union1d(two[0], fourier[0]); e2 = np.interp(n, two[0], two[1], left=1.0); ef = np.interp(n, fourier[0], fourier[1], left=1.0)
    e2[n < two[0][0]] = 1.0; return n, np.minimum(e2, ef)

def numbers_for(curve, target):
    n, e = curve; i = np.nonzero(e <= target)[0]; return int(n[i[0]]) if len(i) else None

def periodic(rng, waves=6):
    P = np.zeros((N, N)); y, x = np.mgrid[0:N, 0:N] / N; ks = []
    while len(ks) < waves:
        kx, ky = rng.integers(-60, 61, 2)
        if 4 <= math.hypot(kx, ky) <= 60 and (kx, ky) not in ks and (-kx, -ky) not in ks: ks.append((int(kx), int(ky)))
    for kx, ky in ks: P += rng.uniform(0.5, 1.0) * np.cos(2 * np.pi * (kx * x + ky * y) + rng.uniform(0, 2 * np.pi))
    return P / P.std(), ks

def mixture(fill, ratio, seed=0, noise=0.005):
    """fill (a fractal's fill fraction, amplitude 1) + six waves whose energy is ratio times the fractal's + noise holding 0.5% of the energy
    (so no code can go below 0.5% error, and 5%, 2% and 1% are all reachable)."""
    rng = np.random.default_rng(seed); P, ks = periodic(rng); P = P * math.sqrt(ratio * fill.var()) if fill is not None else P * ratio
    base = fill if fill is not None else np.zeros((N, N)); sig = math.sqrt(noise * (base.var() + P.var()))
    return base + P + sig * rng.standard_normal((N, N)), dict(fractal=fill, periodic=P, waves=ks, sigma=sig)

if __name__ == "__main__":
    name = sys.argv[1] if len(sys.argv) > 1 else "Sierpinski triangle"; ratio = float(sys.argv[2]) if len(sys.argv) > 2 else 4.0
    t0 = time.time(); maps = place(T.load_maps(name)); I, tr = mixture(render(maps), ratio); print("made", round(time.time() - t0, 1), "s", flush=True)
    (nf, ef), (nh, eh) = baselines(I)
    for tgt in (0.2, 0.05, 0.02): print("target", tgt, "fourier", numbers_for((nf, ef), tgt), "haar", numbers_for((nh, eh), tgt))
    enc = encode(I, verbose=True)
    for l in enc["log"]: print(l)
    print("head", enc["head"], "err", round(enc["err_head"], 4), [numbers_for(enc["curve"], t) for t in (0.2, 0.05, 0.02)], "time", round(time.time() - t0, 1))
