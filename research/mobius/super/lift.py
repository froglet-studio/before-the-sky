"""Is there one super transform? Part 3: the reversible lift.

Shifts, zoom and turn (the motions every class shares) do not commute, so they have no common eigenvectors. What replaces the eigenbasis is the lift
over the group: W f(b, s, t) = <f, atom shifted to b, zoomed by s, turned by t>, four numbers for a picture of two. With windows that sum to one in
the frequency plane it is exactly reversible (a tight frame; the 2-D wavelet transform on the similitude group, in discrete form a steerable pyramid).
Checked here: exact inversion on a fractal, a photograph and noise; a squashed family is complete by itself too, so squash adds redundancy, not
completeness; summed over every squash with the group's own measure it diverges (the squash number lives on the hyperbolic disc, of infinite area);
a motion of the picture moves the lift's coefficients (shift and quarter turn exactly), and a fractal's lift repeats along its scale axis."""
import json, math
import numpy as np
out = {}
N = 512; PER = 2; T = 16   # scales an octave, directions
fy, fx = np.meshgrid(np.fft.fftfreq(N), np.fft.fftfreq(N), indexing="ij")
def windows(mu=0j):
    """Windows in the frequency plane for the family squashed by mu: w_j(|k'|) v_t(arg k'), k' = M^T k. Their squares sum to one."""
    kx = (1 + mu.real) * fx + mu.imag * fy; ky = mu.imag * fx + (1 - mu.real) * fy; rho = np.hypot(kx, ky); phi = np.arctan2(ky, kx)
    lo, hi = 4.0 / N, 0.25; J = int(round(PER * math.log2(hi / lo))) + 1; tt = PER * np.log2(np.maximum(rho, 1e-12) / lo)   # scale index, 0 .. J - 1
    rad = [np.where(np.abs(tt - j) < 1, np.cos(np.pi / 2 * (tt - j)), 0.0) for j in range(J)]
    low = np.where(tt <= 0, 1.0, 0.0); high = np.where(tt >= J - 1, 1.0, 0.0); rad[0] = np.where(tt <= 0, 0.0, rad[0]); rad[-1] = np.where(tt >= J - 1, 0.0, rad[-1])
    s = (phi[None] - (2 * np.pi * np.arange(T) / T)[:, None, None] + np.pi) % (2 * np.pi) - np.pi; ang = np.where(np.abs(s) < 2 * np.pi / T, np.cos(np.pi / 2 * s / (2 * np.pi / T)), 0.0)
    return rad, ang, low, high
def lift(f, win):
    rad, ang, low, high = win; F = np.fft.fft2(f); return dict(W=np.array([[np.fft.ifft2(F * r * a) for a in ang] for r in rad]), low=np.fft.ifft2(F * low), high=np.fft.ifft2(F * high))
def unlift(L, win):
    rad, ang, low, high = win; F = np.fft.fft2(L["low"]) * low + np.fft.fft2(L["high"]) * high
    for j, r in enumerate(rad):
        for t, a in enumerate(ang): F = F + np.fft.fft2(L["W"][j, t]) * r * a
    return np.fft.ifft2(F).real
# ---------- pictures ----------
def sierpinski(n=N, m=32, side=448):
    rng = np.random.default_rng(0); c = np.array([[m, m], [m + side, m], [m, m + side]], float); z = np.full((400000, 2), float(m))
    for _ in range(40): z = (z + c[rng.integers(0, 3, len(z))]) / 2
    im = np.zeros((n, n)); im[np.clip(z[:, 1].astype(int), 0, n - 1), np.clip(z[:, 0].astype(int), 0, n - 1)] = 1; return im
import skimage.data
pics = {"a fractal (Sierpinski triangle)": sierpinski(), "a photograph": skimage.data.camera().astype(float) / 255, "noise": np.random.default_rng(1).standard_normal((N, N))}
win0 = windows(); rad, ang, low, high = win0
out["frame"] = dict(scales=len(rad), directions=T, numbers_per_pixel=len(rad) * T * 2 + 2, partition_error=float(np.abs(sum(r ** 2 for r in rad)[None] * 0 + sum((r[None] * ang) ** 2 for r in rad).sum(0) + low ** 2 + high ** 2 - 1).max()))
out["inverse"] = {k: float(np.abs(unlift(lift(f, win0), win0) - f).max() / np.abs(f).max()) for k, f in pics.items()}
# ---------- squash: each squashed family is complete by itself ----------
out["squash_alone"] = {}
for mu in (0.3 + 0j, 0.2 + 0.3j, -0.4j):
    w = windows(mu); out["squash_alone"][f"{mu.real:+.1f}{mu.imag:+.1f}i"] = float(max(np.abs(unlift(lift(f, w), w) - f).max() / np.abs(f).max() for f in pics.values()))
# ---------- the group's own measure on the squash number: the hyperbolic disc ----------
rng = np.random.default_rng(2); n = 20000000; h = rng.standard_normal((n, 4)) * 1.5; a, b, c, d = h.T; det = a * d - b * c; A = ((a + d) + 1j * (c - b)) / 2; B = ((a - d) + 1j * (c + b)) / 2
ok = (det > 0) & (np.abs(A) > 1) & (np.abs(A) < 2); wgt = np.exp((h[ok] ** 2).sum(1) / (2 * 1.5 ** 2)) / det[ok] ** 2; r = np.abs(B[ok] / A[ok]); edges = [0, 0.3, 0.6, 0.8, 0.9]
got = np.array([wgt[(r >= lo) & (r < hi)].sum() for lo, hi in zip(edges[:-1], edges[1:])]); pred = np.array([1 / (2 * (1 - hi * hi)) - 1 / (2 * (1 - lo * lo)) for lo, hi in zip(edges[:-1], edges[1:])])
out["haar"] = dict(bins=edges, measured=[float(x) for x in got / got[0]], hyperbolic=[float(x) for x in pred / pred[0]], worst=float(np.abs(got / got[0] / (pred / pred[0]) - 1).max()),
                   area_up_to={str(c): float(math.pi * c * c / (1 - c * c)) for c in (0.4, 0.8, 0.95, 0.99, 0.999)})
# ---------- a motion of the picture moves the lift's coefficients ----------
f = pics["a photograph"]; L = lift(f, win0); cov = {}
g = np.roll(f, (37, -91), (0, 1)); Lg_ = lift(g, win0); cov["shift"] = float(np.abs(Lg_["W"] - np.roll(L["W"], (37, -91), (2, 3))).max() / np.abs(L["W"]).max())
ii = (-np.arange(N)) % N; g = f.T[:, ii] if False else f[ii][:, :].T   # g(y, x) = f(-x, y): a quarter turn about pixel (0, 0)
Lg_ = lift(g, win0); best = None
for sh in (T // 4, -T // 4):
    for rot in (lambda w: w[..., ii, :].swapaxes(-1, -2), lambda w: w[..., :, ii].swapaxes(-1, -2)):
        e = float(np.abs(Lg_["W"] - np.roll(rot(L["W"]), sh, 1)).max() / np.abs(L["W"]).max()); best = e if best is None else min(best, e)
cov["quarter turn"] = best
# Parseval: <f, g> from the coefficients
g = np.roll(f, (5, 9), (0, 1)); L2 = lift(g, win0); cov["inner product from the lift"] = float(abs((f * g).sum() - (np.vdot(L2["W"], L["W"]) + np.vdot(L2["low"], L["low"]) + np.vdot(L2["high"], L["high"])).real) / (f * f).sum())
out["covariance"] = cov
# ---------- a fractal's lift repeats along the scale axis: zoom 1/2 about the corner (32, 32) is one octave = PER scale steps ----------
def repeat(f, m=32, shift=PER):
    W = np.abs(lift(f, win0)["W"]); u = np.arange(0, (N - m) // 2); res = []
    for j in range(2, len(rad) - shift - 1):
        a = W[j][:, m + 2 * u][:, :, m + 2 * u]; b = W[j + shift][:, m + u][:, :, m + u]; res.append(float(np.corrcoef(a.ravel(), b.ravel())[0, 1]))
    return res
out["repeat"] = {k: dict(by_scale=repeat(f), mean=float(np.mean(repeat(f))), wrong_step=float(np.mean(repeat(f, shift=PER + 1))), wrong_corner=float(np.mean(repeat(f, m=96)))) for k, f in pics.items()}
# ---------- pictures for the page: the fractal, and its lift at three scales an octave apart (amplitude, summed over direction) ----------
import base64, io
from PIL import Image
def png(a, size=256):
    a = np.asarray(a, float); a = a / a.max(); im = Image.fromarray((255 * a ** 0.6).astype(np.uint8)).resize((size, size), Image.BILINEAR); b = io.BytesIO(); im.save(b, "PNG", optimize=True); return base64.b64encode(b.getvalue()).decode()
Wf = np.abs(lift(pics["a fractal (Sierpinski triangle)"], win0)["W"]); js = [3, 3 + PER, 3 + 2 * PER]
out["figs"] = dict(picture=png(pics["a fractal (Sierpinski triangle)"]), scales=[dict(j=j, wavelength=float(1 / ((4.0 / N) * 2 ** (j / PER))), png=png(Wf[j].sum(0))) for j in js])
json.dump(out, open("lift.json", "w"), indent=1); out.pop("figs"); print(json.dumps(out, indent=1))
