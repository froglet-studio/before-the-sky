"""The two-basis code against real compression standards, in bytes.

The head of the code (mean, Fourier peaks, fractal layers) is packed into a real byte string and decoded from those bytes alone.
What the head leaves is coded by a standard codec X, giving 'head + X'. That is compared with X alone at equal PSNR, for
X in JPEG, JPEG 2000, WebP, AVIF and JPEG XL. Pictures are 512 x 512, 8 bits, grey."""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import io, sys, json, math, time, struct
import numpy as np
from PIL import Image
from scipy.interpolate import PchipInterpolator
import imagecodecs as ic
import hybrid as H

N = H.N
def _pil(a, fmt, **kw):
    b = io.BytesIO(); Image.fromarray(a).save(b, fmt, **kw); return b.getvalue()
_dec = lambda by: np.array(Image.open(io.BytesIO(by)).convert("L"))
CODECS = {
    "JPEG": ([5, 10, 15, 20, 30, 40, 50, 60, 70, 80, 90, 95], lambda a, q: _pil(a, "JPEG", quality=q, optimize=True), _dec),
    "JPEG 2000": ([200, 120, 80, 50, 30, 20, 12, 8, 5, 3, 2], lambda a, r: _pil(a, "JPEG2000", quality_mode="rates", quality_layers=[r], irreversible=True), _dec),
    "WebP": ([5, 10, 20, 30, 40, 50, 60, 70, 80, 90, 95], lambda a, q: _pil(a, "WEBP", quality=q, method=6), _dec),
    "AVIF": ([10, 20, 30, 40, 50, 60, 70, 80, 90, 95], lambda a, q: _pil(a, "AVIF", quality=q, speed=4), _dec),
    "JPEG XL": ([15, 10, 7, 5, 3.5, 2.5, 1.8, 1.2, 0.8, 0.5, 0.3], lambda a, d: ic.jpegxl_encode(a, distance=d, effort=7), lambda by: ic.jpegxl_decode(by)),
}
def psnr(x, ref):
    m = float(np.mean((x.astype(np.float64) - ref.astype(np.float64)) ** 2)); return 99.0 if m <= 0 else 10 * math.log10(255.0 ** 2 / m)

def rd_alone(img8, name):
    ps, enc, dec = CODECS[name]; out = []
    for p in ps: by = enc(img8, p); out.append((len(by), psnr(dec(by), img8)))
    return sorted(out)

def rd_with_head(img8, head, head_bytes, name):
    """head + X: X codes what the head leaves; the decoder adds the head back.
    What is left is moved into 0..255 by an offset, and by a scale only if its range is wider than 255 (3 more bytes), so nothing is clipped."""
    ps, enc, dec = CODECS[name]; r = img8.astype(np.float64) - head; lo, hi = float(r.min()), float(r.max()); sc = max(1.0, (hi - lo) / 255.0); off = float(np.rint(-lo / sc))
    res = np.clip(np.rint(r / sc + off), 0, 255).astype(np.uint8); out = []
    for p in ps: by = enc(res, p); rec = np.clip(np.rint(head + (dec(by).astype(np.float64) - off) * sc), 0, 255); out.append((head_bytes + 3 + len(by), psnr(rec, img8)))
    return sorted(out)

def bytes_at(curve, target):
    """Bytes a curve needs for a PSNR (log-bytes interpolated in PSNR); None if it never gets there."""
    c = sorted(set((round(p, 4), b) for b, p in curve)); p = np.array([x[0] for x in c]); b = np.array([x[1] for x in c], float)
    keep = np.r_[True, np.diff(np.maximum.accumulate(p)) > 0] & (b >= np.maximum.accumulate(b)); p, b = p[keep], b[keep]
    if target > p[-1]: return None
    if target <= p[0]: return float(b[0])
    return float(10 ** np.interp(target, p, np.log10(b)))

def bd_rate(test, ref):
    """Bjontegaard rate difference of test against ref over the PSNR range both cover: -0.2 = 20% fewer bytes at equal PSNR."""
    def prep(c):
        c = sorted(set((round(p, 4), b) for b, p in c)); p = np.array([x[0] for x in c]); b = np.log10(np.array([x[1] for x in c], float))
        keep = np.r_[True, np.diff(p) > 1e-6]; return p[keep], b[keep]
    pt, bt = prep(test); pr, br = prep(ref); lo, hi = max(pt[0], pr[0]), min(pt[-1], pr[-1])
    if hi - lo < 1.0 or len(pt) < 3 or len(pr) < 3: return None
    it = PchipInterpolator(pt, bt).integrate(lo, hi); ir = PchipInterpolator(pr, br).integrate(lo, hi); return float(10 ** ((it - ir) / (hi - lo)) - 1), [float(lo), float(hi)]

# ---------- the head as bytes ----------
class Bits:
    def __init__(self, data=b""): self.v = int.from_bytes(data, "big") if data else 0; self.n = 8 * len(data); self.pos = 0
    def put(self, x, k): assert 0 <= x < (1 << k), (x, k); self.v = (self.v << k) | int(x); self.n += k
    def get(self, k): self.pos += k; return (self.v >> (self.n - self.pos)) & ((1 << k) - 1)
    def bytes(self): pad = (-self.n) % 8; return ((self.v << pad).to_bytes((self.n + pad) // 8, "big"))
QB = 16  # bits for each number of a map
def q_map(m):
    qq, A, B = m; c = A if abs(A) > 0 else B; f = lambda x, lo, hi: int(min(max(round((x - lo) / (hi - lo) * (1 << QB)), 0), (1 << QB) - 1))
    return (f(qq.real, -0.5, 1.5), f(qq.imag, -0.5, 1.5), f(abs(c), 0, 1), f(np.angle(c) % (2 * np.pi), 0, 2 * np.pi), int(abs(B) > 0))
def dq_map(t):
    g = lambda i, lo, hi: lo + i / (1 << QB) * (hi - lo); c = g(t[2], 0, 1) * np.exp(1j * g(t[3], 0, 2 * np.pi)); return (complex(g(t[0], -0.5, 1.5), g(t[1], -0.5, 1.5)), 0j if t[4] else c, c if t[4] else 0j)
_cache = {}
def layer_of(qmaps):
    """The zero-mean fractal layer of quantised maps (drawn once per set; the decoder draws exactly what the encoder drew)."""
    key = tuple(qmaps)
    if key not in _cache: L = H.render([dq_map(t) for t in qmaps]).astype(np.float64); _cache[key] = L - L.mean()
    return _cache[key]

def pack(mean, pieces, peaks):
    """pieces: list of (amplitude in grey levels, [quantised maps]); peaks: list of (ky, kx, re, im) with re, im per pixel in grey levels."""
    w = Bits(); w.put(int(min(max(round(mean * 256), 0), 65535)), 16); w.put(len(pieces), 4)
    for amp, qm in pieces:
        w.put(len(qm), 5); w.put(int(min(max(round(amp * 64), 0), 65535)), 16)
        for t in qm:
            for x in t[:4]: w.put(x, QB)
            w.put(t[4], 1)
    w.put(len(peaks), 12)
    if peaks:
        sc = max(max(abs(p[2]), abs(p[3])) for p in peaks); sc16 = int(min(max(math.ceil(math.log2(max(sc, 1e-9)) * 1024) + 32768, 0), 65535)); w.put(sc16, 16); sc = 2.0 ** ((sc16 - 32768) / 1024)   # the scale on a log grid, rounded up
        qz = lambda x: int(min(max(round(x / sc * 2047), -2047), 2047)) + 2048
        for ky, kx, re, im in peaks:
            w.put(ky, 9); w.put(kx, 9); w.put(qz(re), 12); w.put(qz(im), 12)
    return w.bytes()

def unpack(data):
    """The head picture (float grey levels) from the bytes alone."""
    r = Bits(data); mean = r.get(16) / 256; head = np.full((N, N), mean)
    for _ in range(r.get(4)):
        n = r.get(5); amp = r.get(16) / 64; qm = [tuple(r.get(QB) for _ in range(4)) + (r.get(1),) for _ in range(n)]; head = head + amp * layer_of(qm)
    n = r.get(12)
    if n:
        sc = 2.0 ** ((r.get(16) - 32768) / 1024); F = np.zeros((N, N // 2 + 1), complex)
        for _ in range(n):
            ky = r.get(9); kx = r.get(9); re = (r.get(12) - 2048) / 2047 * sc; im = (r.get(12) - 2048) / 2047 * sc; F[ky, kx] = complex(re, im) * N * N
            if kx in (0, N // 2): F[(-ky) % N, kx] = np.conj(F[ky, kx])
        head = head + np.fft.irfft2(F, s=(N, N))
    return head

def make_head(img8, piece_maps, use_peaks=True):
    """Encode: quantise the maps, fit one amplitude a piece to the 8-bit picture, find the Fourier peaks of what is left, pack."""
    I = img8.astype(np.float64); mean = I.mean(); I0 = I - mean; pieces = []
    if piece_maps:
        qms = [[q_map(m) for m in pm] for pm in piece_maps]; Ls = [layer_of(q).ravel() for q in qms]
        amps = np.linalg.lstsq(np.array(Ls).T, I0.ravel(), rcond=None)[0]; pieces = [(float(max(a, 0)), q) for a, q in zip(amps, qms)]
    Lsum = sum((round(a * 64) / 64) * layer_of(q) for a, q in pieces) if pieces else 0.0
    peaks = []
    if use_peaks:
        F, E, idx = H.peaks(I0 - Lsum); idx = idx[:4000]; iy, ix = np.unravel_index(idx, F.shape)
        peaks = [(int(a), int(b), float(F[a, b].real) / (N * N), float(F[a, b].imag) / (N * N)) for a, b in zip(iy, ix)]
    data = pack(mean, pieces, peaks); return data, unpack(data), dict(maps=sum(len(q) for _, q in pieces), pieces=len(pieces), peaks=len(peaks))

def to8(I):
    lo, hi = float(I.min()), float(I.max()); return np.clip(np.rint((I - lo) / (hi - lo) * 255), 0, 255).astype(np.uint8)

def evaluate(img8, data, head, info, label):
    """Every codec alone, and head + codec. Returns the curves, the bytes each codec needs at the head's own PSNR, and BD-rates."""
    hp = psnr(np.clip(np.rint(head), 0, 255), img8); out = dict(label=label, head_bytes=len(data), head_psnr=hp, info=info, alone={}, with_head={}, at_head={}, bd={})
    for name in CODECS:
        a = rd_alone(img8, name); out["alone"][name] = a
        out["at_head"][name] = bytes_at(a, hp)
        if len(data) > 3:
            w = rd_with_head(img8, head, len(data), name); out["with_head"][name] = w; bd = bd_rate(w, a); out["bd"][name] = bd
    return out
