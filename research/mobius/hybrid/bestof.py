"""Best-of code: test every reversible set on a picture and keep the winner (Garrett, Dec 14).

A reversible set here is a chart in which a commuting pair of motions are both shifts, with Fourier in that chart:
  plane     shift x, shift y            the Fourier transform
  polar     zoom, turn about a point    log-polar (Fourier-Mellin)
  loglog    zoom, squash about a point  signed log along two axes
  inv       the two inversions          the plane seen through 1/(z - pole)
For each set the peaks technique is the same: coefficients that stand 30 times above the 90th percentile of their ring (hybrid.peaks). The centre of
a chart is searched (coarse screen on small charts, the best 200 in full by bits saved, then refined). A layer is the sum of its peaks' waves, drawn straight on
the pixels, amplitudes fitted there. Layers are packed to real bytes and decoded from the bytes alone; a standard codec codes what is left.
The composite keeps, for each picture and codec, the smallest of: the codec alone, or a head plus the codec. So it cannot lose by more than the byte
that says which was used, and it wins wherever a set's peaks pay for themselves."""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, math, time
import numpy as np
from scipy.ndimage import map_coordinates, gaussian_filter
from scipy.fft import dctn
import hybrid as H, bench as B
DELTA = 8.0; PEAK_BITS = 44; LAYER_BITS = 58; TOPK = 48
N = H.N; KINDS = ["plane", "polar", "loglog", "inv"]; CAP = 255; HOLE = 24.0; R0 = 8.0   # a log chart starts R0 pixels from its centre (closer in, a few pixels would fill most of the chart)
YY, XX = np.mgrid[0:N, 0:N]; ZP = (XX + 0.5) + 1j * (YY + 0.5)
_e = np.arange(N) + 0.5; EDGE = np.r_[_e + 0.5j, _e + (N - 0.5) * 1j, 0.5 + 1j * _e, (N - 0.5) + 1j * _e]
slog = lambda t: np.sign(t) * np.log(np.maximum(np.abs(t), R0) / R0)
def canon(kind, par):
    """Parameters as the bytes will hold them: centre to 16 bits over [-2048, 2560), angle to 8 bits over a quarter turn."""
    f = lambda x: (min(max(round((x + 2048) / 4608 * 65536), 0), 65535)) / 65536 * 4608 - 2048
    return (f(par[0]), f(par[1]), (round((par[2] % (math.pi / 2)) / (math.pi / 2) * 256) % 256) / 256 * (math.pi / 2) if kind == "loglog" else 0.0)
def raw(kind, par, Z):
    d = Z - complex(par[0], par[1])
    if kind == "plane": return Z.real, Z.imag, np.ones(Z.shape, bool)
    if kind == "polar": r = np.abs(d); return np.log(np.maximum(r, 1e-9)), np.angle(d), r >= R0
    if kind == "loglog": e = d * np.exp(-1j * par[2]); return slog(e.real), slog(e.imag), (np.abs(e.real) >= R0) & (np.abs(e.imag) >= R0)
    r = np.abs(d); w = N / np.where(r > 0, d, 1.0); return w.real, w.imag, r >= HOLE
def unraw(kind, par, a, b):
    q = complex(par[0], par[1])
    if kind == "plane": return a + 1j * b
    if kind == "polar": return q + np.exp(a + 1j * b)
    if kind == "loglog": return q + R0 * (np.sign(a) * np.exp(np.abs(a)) + 1j * np.sign(b) * np.exp(np.abs(b))) * np.exp(1j * par[2])
    w = (a + 1j * b) / N; return q + 1.0 / np.where(np.abs(w) > 1e-12, w, 1e-12)
def box(kind, par):
    """The chart's rectangle: the range of the raw coordinates over the picture (from its edge, and the hole's rim for a pole inside)."""
    if kind == "plane": return 0.0, float(N), 0.0, float(N)
    q = complex(par[0], par[1])
    if kind == "polar": return math.log(R0), math.log(max(np.abs(EDGE - q).max(), 2 * R0)), -math.pi, math.pi
    pts = EDGE
    if kind == "inv" and 0 < q.real < N and 0 < q.imag < N: pts = np.r_[EDGE, q + HOLE * np.exp(2j * np.pi * np.arange(64) / 64)]
    a, b, ok = raw(kind, par, pts); a, b = a[ok], b[ok]; return float(a.min()), float(a.max()) + 1e-9, float(b.min()), float(b.max()) + 1e-9
def uv(kind, par):
    """Chart coordinates of every pixel, each in [0, 1), and which pixels the chart holds."""
    a, b, ok = raw(kind, par, ZP); a0, a1, b0, b1 = box(kind, par); return (a - a0) / (a1 - a0), (b - b0) / (b1 - b0), ok
def chart(I, kind, par, n=N):
    """The picture resampled on the chart's grid (rows v, columns u); cells that fall outside the picture hold the mean of the rest."""
    a0, a1, b0, b1 = box(kind, par); g = (np.arange(n) + 0.5) / n; z = unraw(kind, par, (a0 + g * (a1 - a0))[None, :], (b0 + g * (b1 - b0))[:, None])
    C = map_coordinates(I, [z.imag - 0.5, z.real - 0.5], order=1, mode="constant", cval=np.nan); ok = np.isfinite(C)
    if ok.sum() < 0.05 * n * n: return None
    C = np.where(ok, C - C[ok].mean(), 0.0); return C
def waves(kind, par, pk, sub=1):
    """The cosine and sine wave of each peak on the pixels: columns of a matrix (pixels by 2 peaks)."""
    u, v, ok = uv(kind, par); u, v, ok = u[::sub, ::sub].ravel(), v[::sub, ::sub].ravel(), ok[::sub, ::sub].ravel(); ph = 2 * np.pi * (np.outer(v, [p[0] for p in pk]) + np.outer(u, [p[1] for p in pk]))
    return np.c_[np.cos(ph), np.sin(ph)] * ok[:, None]
def fit(R, kind, par, pk, sub=1):
    """Least squares amplitudes on the pixels. Returns them and the share of R's variance the layer removes."""
    r = R[::sub, ::sub].ravel(); G = 0; g = 0; step = max(1, 4000000 // (2 * len(pk)))
    if sub == 1 and len(r) > step:
        u, v, ok = uv(kind, par); u, v, ok = u.ravel(), v.ravel(), ok.ravel(); ks = np.array([p[0] for p in pk]); kx = np.array([p[1] for p in pk])
        for i in range(0, len(r), step):
            ph = 2 * np.pi * (np.outer(v[i:i + step], ks) + np.outer(u[i:i + step], kx)); A = np.c_[np.cos(ph), np.sin(ph)] * ok[i:i + step, None]; G = G + A.T @ A; g = g + A.T @ r[i:i + step]
    else: A = waves(kind, par, pk, sub); G = A.T @ A; g = A.T @ r
    c = np.linalg.lstsq(G, g, rcond=1e-10)[0]; return c, float((2 * c @ g - c @ G @ c) / (r @ r))
def find_peaks(R, kind, par):
    C = R if kind == "plane" else chart(R, kind, par)
    if C is None: return []
    F, E, idx = H.peaks(C - C.mean()); iy, ix = np.unravel_index(idx[:CAP], F.shape); return [(int(a) if a <= N // 2 else int(a) - N, int(b)) for a, b in zip(iy, ix)]
def rate(R):
    """A stand-in for what a block codec pays for a picture: bits of its 8 x 8 cosine coefficients at a middling step."""
    n = R.shape[0] // 8; c = dctn(R.reshape(n, 8, n, 8).transpose(0, 2, 1, 3), axes=(2, 3), norm="ortho"); return float(np.log2(1.0 + np.abs(c) / DELTA).sum())
def full(R, kind, par, top=32, sub=2):
    """A candidate centre, scored in full: peaks by the rule on the 512 chart, then the bits a block codec saves when their waves are taken out
    (measured on every second pixel). Variance removed is the wrong score: it prefers smooth structure, which a codec codes cheaply already."""
    par = canon(kind, par); pk = find_peaks(R, kind, par)
    if not pk: return 0.0, par, pk
    pk = pk[:top]; A = waves(kind, par, pk, sub); Rs = R[::sub, ::sub]; c = np.linalg.lstsq(A.T @ A, A.T @ Rs.ravel(), rcond=1e-10)[0]
    return rate(Rs) - rate(Rs - (A @ c).reshape(Rs.shape)) - PEAK_BITS * len(pk) / sub ** 2, par, pk
# ---------- coarse screen of centres on small charts ----------
M = 96
_ky = np.fft.fftfreq(M, 1 / M)[:, None]; _kx = np.arange(M // 2 + 1)[None, :]; _ring = np.rint(np.hypot(_kx, _ky)).astype(int).ravel(); _ringn = np.bincount(_ring).astype(float); _use = (_ring >= 3) & (_ring <= M // 2 - 2)
def screen(Rb, kind, pars, batch=128):
    """For many candidate centres at once: how far the strongest few chart coefficients stand above their ring's mean."""
    g = (np.arange(M) + 0.5) / M; out = []
    for s in range(0, len(pars), batch):
        ps = pars[s:s + batch]; Zs = []
        for p in ps:
            a0, a1, b0, b1 = box(kind, p); Zs.append(unraw(kind, p, (a0 + g * (a1 - a0))[None, :], (b0 + g * (b1 - b0))[:, None]))
        Zs = np.array(Zs); C = map_coordinates(Rb, [Zs.imag.ravel() - 0.5, Zs.real.ravel() - 0.5], order=1, mode="constant", cval=np.nan).reshape(len(ps), M, M); ok = np.isfinite(C); cnt = ok.sum((1, 2))
        mean = np.where(ok, C, 0).sum((1, 2)) / np.maximum(cnt, 1); C = np.where(ok, C - mean[:, None, None], 0.0); E = np.abs(np.fft.rfft2(C)).reshape(len(ps), -1) ** 2
        lev = np.array([np.bincount(_ring, e) / _ringn for e in E]); ratio = np.where(_use[None, :], E / np.maximum(lev[:, _ring], 1e-30), 0.0); sc = np.sort(ratio, 1)[:, -4:].sum(1) * (cnt > 0.25 * M * M)
        out.extend(sc.tolist())
    return np.array(out)
def screen_rule(Rb, kind, pars, n=192):
    """A slower screen for the log-log set, whose charts turn a photograph's own straight edges into strong single coefficients: the share of a
    small chart's energy held by coefficients that pass the peak rule itself."""
    out = []
    for p in pars:
        C = chart(Rb, kind, p, n)
        if C is None: out.append(0.0); continue
        F, E, idx = H.peaks(C); out.append(float(E.ravel()[idx].sum() / max(E.sum(), 1e-30)))
    return np.array(out)
def candidates(kind):
    """Centres to screen. The spacing follows the width of the basin measured on planted patterns: a few pixels for a log-polar centre,
    some 30 pixels for a pole outside the picture."""
    if kind == "polar": return [(x, y, 0.0) for x in np.arange(2, N, 4.0) for y in np.arange(2, N, 4.0)]
    if kind == "loglog": return [(x, y, t) for x in np.arange(4, N, 8.0) for y in np.arange(4, N, 8.0) for t in (0.0, math.pi / 4)]   # axes near upright or diagonal; the refinement turns them
    out = [(x, y, 0.0) for x in np.arange(8, N, 16.0) for y in np.arange(8, N, 16.0)]; g = np.arange(-2.2 * N + 16, 3.2 * N, 32.0)
    return out + [(float(x), float(y), 0.0) for x in g for y in g if not (-16 < x < N + 16 and -16 < y < N + 16)]
def search(R, kind, Rb=None, keep=200, verbose=False):
    """The best centre for one set on the picture R (already without its mean). Returns (bits saved by the stand-in, parameters, peaks)."""
    if kind == "plane": return full(R, kind, (0, 0, 0))
    Rb = gaussian_filter(R, 1.5) if Rb is None else Rb; cand = candidates(kind); sc = screen_rule(Rb, kind, cand) if kind == "loglog" else screen(Rb, kind, cand); best = (0.0, None, [])
    for i in np.argsort(-sc)[:keep]:
        r = full(R, kind, cand[i])
        if r[0] > best[0]: best = r
    if best[1] is None: return best
    if kind == "loglog":   # the chart is separable: waves along one axis fix one coordinate of the centre, so each coordinate is also scanned alone
        for _ in range(2):
            for ax in (0, 1):
                for t in np.arange(2, N, 4.0):
                    p = list(best[1]); c = complex(p[0], p[1]) * np.exp(-1j * p[2]); c = complex(t, c.imag) if ax == 0 else complex(c.real, t); c = c * np.exp(1j * p[2])   # move along one of the chart's own axes
                    if not (0 < c.real < N and 0 < c.imag < N): continue
                    r = full(R, kind, (c.real, c.imag, p[2]))
                    if r[0] > best[0] + 1: best = r
    for step in (8.0, 4.0, 2.0, 1.0, 0.5):   # refine the centre, and the axes of a log-log chart
        moves = [(dx * step, dy * step, 0.0) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if dx or dy] + ([(0, 0, s * step * 0.006) for s in (-1, 1)] if kind == "loglog" else [])
        for _ in range(3):
            better = False
            for m in moves:
                p = best[1]; r = full(R, kind, (p[0] + m[0], p[1] + m[1], p[2] + m[2]))
                if r[0] > best[0] + 1: best = r; better = True
            if not better: break
    if verbose: print("   ", kind, "centre", [round(x, 2) for x in best[1]], "peaks", len(best[2]), "saves", round(best[0]), flush=True)
    return best
# ---------- a layer as numbers, and as bytes ----------
def make_layer(R, kind, par, pk):
    """Fit on every pixel; keep a wave only if taking it out saves a block codec more bits than the wave costs to send (variance removed is a poor
    guide: smooth structure is cheap for a codec already); fit again; quantise. Returns (layer description, layer picture, bits saved by the stand-in)."""
    par = canon(kind, par); pk = pk[:TOPK]; base = rate(R)
    for _ in range(2):
        if not pk: return None, None, 0.0
        n = len(pk); A = waves(kind, par, pk); r = R.ravel(); c = np.linalg.lstsq(A.T @ A, A.T @ r, rcond=1e-10)[0]
        keep = [i for i in range(n) if base - rate(R - (A[:, i] * c[i] + A[:, n + i] * c[n + i]).reshape(N, N)) > 2 * PEAK_BITS]
        if len(keep) == n: break
        pk = [pk[i] for i in keep]
    if not pk: return None, None, 0.0
    c, r2 = fit(R, kind, par, pk); n = len(pk); sc = float(np.abs(c).max()); sc16 = int(min(max(math.ceil(math.log2(max(sc, 1e-9)) * 1024) + 32768, 0), 65535)); sc = 2.0 ** ((sc16 - 32768) / 1024)
    q = [int(min(max(round(x / sc * 2047), -2047), 2047)) for x in c]; desc = dict(kind=kind, par=list(par), sc16=sc16, peaks=[(pk[i][0], pk[i][1], q[i], q[n + i]) for i in range(n)]); L = draw(desc)
    return desc, L, base - rate(R - L) - LAYER_BITS - PEAK_BITS * n
def draw(desc):
    sc = 2.0 ** ((desc["sc16"] - 32768) / 1024); pk = desc["peaks"]; c = np.r_[[p[2] for p in pk], [p[3] for p in pk]] / 2047 * sc; L = np.zeros(N * N); step = max(1, 4000000 // (2 * len(pk)))
    u, v, ok = uv(desc["kind"], desc["par"]); u, v, ok = u.ravel(), v.ravel(), ok.ravel(); ks = np.array([p[0] for p in pk]); kx = np.array([p[1] for p in pk])
    for i in range(0, N * N, step):
        ph = 2 * np.pi * (np.outer(v[i:i + step], ks) + np.outer(u[i:i + step], kx)); L[i:i + step] = (np.c_[np.cos(ph), np.sin(ph)] * ok[i:i + step, None]) @ c
    return L.reshape(N, N)
def pack(mean, layers):
    w = B.Bits(); w.put(int(min(max(round(mean * 256), 0), 65535)), 16); w.put(len(layers), 2)
    for d in layers:
        w.put(KINDS.index(d["kind"]), 2); p = d["par"]; w.put(round((p[0] + 2048) / 4608 * 65536) % 65536, 16); w.put(round((p[1] + 2048) / 4608 * 65536) % 65536, 16); w.put(round(p[2] / (math.pi / 2) * 256) % 256, 8)
        w.put(len(d["peaks"]), 8); w.put(d["sc16"], 16)
        for ky, kx, a, b in d["peaks"]: w.put(ky + 512, 10); w.put(kx, 10); w.put(a + 2048, 12); w.put(b + 2048, 12)
    return w.bytes()
def unpack(data):
    """The head picture from the bytes alone."""
    r = B.Bits(data); head = np.full((N, N), r.get(16) / 256)
    for _ in range(r.get(2)):
        kind = KINDS[r.get(2)]; par = [r.get(16) / 65536 * 4608 - 2048, r.get(16) / 65536 * 4608 - 2048, r.get(8) / 256 * (math.pi / 2)]; n = r.get(8); sc16 = r.get(16)
        head = head + draw(dict(kind=kind, par=par, sc16=sc16, peaks=[(r.get(10) - 512, r.get(10), r.get(12) - 2048, r.get(12) - 2048) for _ in range(n)]))
    return head
# ---------- every set on one picture, then the chain that hands the remainder on ----------
def analyse(img8, verbose=False, rounds=3):
    """Each set alone on the picture (its best layer), and the chain: the set whose layer saves the most bits takes its layer out and hands on
    what is left, until no set's layer pays for itself."""
    I = img8.astype(np.float64); mean = round(I.mean() * 256) / 256; R0_ = I - mean; var0 = R0_.var(); singles = {}; t0 = time.time()
    def best_layers(R):
        res = {}
        for kind in KINDS:
            t = time.time(); r2, par, pk = search(R, kind); found = len(pk)
            desc, L, saved = make_layer(R, kind, par, pk) if pk else (None, None, 0.0)
            if verbose: print("   ", kind, "found", found, "kept", 0 if desc is None else len(desc["peaks"]), "saves bits", round(saved), "centre", None if par is None else [round(x, 1) for x in par], round(time.time() - t, 1), "s", flush=True)
            res[kind] = dict(found=found, par=None if par is None else list(par), desc=desc, L=L, saved=saved, removes=0.0 if L is None else float(1 - ((R - L) ** 2).mean() / R.var()))
        return res
    res = best_layers(R0_)
    for kind, v in res.items(): singles[kind] = dict(found=v["found"], par=v["par"], layers=[v["desc"]] if v["desc"] else [], kept=len(v["desc"]["peaks"]) if v["desc"] else 0, saved_bits=v["saved"], removes=v["removes"])
    chain = []; R = R0_.copy(); cur = res; log = []
    for rd in range(rounds):
        if rd > 0: cur = best_layers(R)
        ok = {k: v for k, v in cur.items() if v["desc"] and v["saved"] > 0}
        if not ok: break
        kind = max(ok, key=lambda k: ok[k]["saved"]); v = ok[kind]; chain.append(v["desc"]); R = R - v["L"]; log.append(dict(kind=kind, peaks=len(v["desc"]["peaks"]), saved_bits=v["saved"], removes_of_picture=float(1 - R.var() / var0)))
    return dict(mean=mean, singles=singles, chain=chain, chain_log=log, seconds=round(time.time() - t0, 1))
def curves(img8, mean, layers, alone=None):
    """Head from the bytes alone, then head + codec for every codec. Returns bytes of the head, its PSNR, the curves and BD-rates against the codec alone."""
    data = pack(mean, layers); head = unpack(data); out = dict(bytes=len(data), psnr=B.psnr(np.clip(np.rint(head), 0, 255), img8), with_head={}, bd={})
    for c in B.CODECS:
        w = B.rd_with_head(img8, head, len(data) + 1, c); out["with_head"][c] = w; bd = B.bd_rate(w, alone[c]); out["bd"][c] = None if bd is None else bd[0]
    return out
def best_of(alone, heads, targets=np.arange(28.0, 44.1, 2.0)):
    """The composite against the best standard codec, at equal PSNR: mean ratio of bytes over the targets both reach."""
    rs = []
    for t in targets:
        std = [B.bytes_at(alone[c], t) for c in B.CODECS]; std = [x for x in std if x]
        if not std: continue
        ours = [x + 1 for x in std] + [B.bytes_at(h["with_head"][c], t) for h in heads for c in B.CODECS]; ours = [x for x in ours if x]; rs.append(math.log(min(ours) / min(std)))
    return float(math.exp(np.mean(rs)) - 1) if rs else None
