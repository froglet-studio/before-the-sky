"""The whole Mandelbrot set written in the atom basis of its spiral point c0 = i (rho = 4 + 4i).

Chart: s = turns inward = ln(R0/|c - c0|)/ln|rho|, t = (arg(c - c0) + arg(rho) s)/2pi. g(c) = c0 + (c - c0)/rho is s -> s + 1.
Picture: v = 1 inside, else exp(-DE / (k |c - c0|)): the boundary glow, scale invariant, so the limit pattern repeats."""
import json, sys, math
import numpy as np

C0 = 1j; RHO = 4 + 4j; R0 = 3.0; M = 8; NS = 128 * M // 2; NT = 1024; K_GLOW = 0.012
L = math.log(abs(RHO)); TW = math.atan2(RHO.imag, RHO.real)

def field(c, maxit=3000):
    z = np.zeros_like(c); dz = np.zeros_like(c); alive = np.ones(c.shape, bool); de = np.full(c.shape, np.nan)
    for it in range(maxit):
        if not alive.any(): break
        za, dza, ca = z[alive], dz[alive], c[alive]
        dza = 2 * za * dza + 1; za = za * za + ca
        z[alive] = za; dz[alive] = dza
        esc = np.abs(za) > 1e10
        if esc.any():
            idx = np.flatnonzero(alive)[esc]; zz = za[esc]
            de[idx] = np.abs(zz) * np.log(np.abs(zz)) / np.abs(dza[esc])
            alive[idx] = False
    r = np.abs(c - C0)
    v = np.where(np.isnan(de), 1.0, np.exp(-np.nan_to_num(de) / (K_GLOW * r)))
    return v

def chart_points(s, t):
    r = R0 * np.exp(-s * L); th = 2 * np.pi * t - TW * s
    return C0 + r * np.exp(1j * th)

def grid(ns=NS, nt=NT, M_=M, s0=0.0):
    s = s0 + (np.arange(ns) + 0.5) / ns * M_; t = (np.arange(nt) + 0.5) / nt
    S, T = np.meshgrid(s, t, indexing="ij")
    c = chart_points(S, T).ravel(); out = np.empty(c.shape)
    for i in range(0, len(c), 65536): out[i:i+65536] = field(c[i:i+65536])
    return out.reshape(ns, nt)

if __name__ == "__main__":
    G = grid(); np.save("grid.npy", G)
    F = np.fft.fft2(G) / G.size  # atoms exp(2 pi i (n s/M + l t)), n over the band, l around
    n = np.fft.fftfreq(NS, 1 / NS).astype(int)[:, None] * np.ones((1, NT), int)
    l = np.fft.fftfreq(NT, 1 / NT).astype(int)[None, :] * np.ones((NS, 1), int)
    E = np.abs(F) ** 2; tot = E.sum()
    ss = (n % M == 0)
    print("energy self-similar %.4f  (mean %.3f)" % (E[ss].sum() / tot, abs(F[0, 0])))
    # per-turn dissimilar share: split by turn in the s direction
    P = np.mean([np.roll(G, k * (NS // M), 0) for k in range(M)], 0)  # projection onto self-similar
    D = G - P
    for k in range(M):
        sl = slice(k * NS // M, (k + 1) * NS // M); g = G[sl] - G[sl].mean()
        print("turn", k, "dissimilar share %.3f" % ((D[sl] ** 2).sum() / max((g ** 2).sum(), 1e-12)))
    order = np.argsort(-E.ravel())
    errs = {}
    for K in [10, 30, 100, 300, 1000, 3000, 10000, 30000]:
        keep = np.zeros(E.size, bool); keep[order[:K]] = True
        R = np.real(np.fft.ifft2(np.where(keep.reshape(E.shape), F, 0) * G.size))
        errs[K] = float(np.sqrt(((R - G) ** 2).mean() / ((G - G.mean()) ** 2).mean()))
        print("K", K, "rel err %.3f" % errs[K])
    KMAX = 30000; top = order[:KMAX]
    co = [[int(n.ravel()[i]), int(l.ravel()[i]), float("%.4g" % F.ravel()[i].real), float("%.4g" % F.ravel()[i].imag)] for i in top]
    json.dump(dict(c0=[0, 1], rho=[4, 4], R0=R0, M=M, NS=NS, NT=NT, glow=K_GLOW, errs=errs,
                   ss_energy=float(E[ss].sum() / tot), coef=co), open("mset_atoms.json", "w"), separators=(",", ":"))
