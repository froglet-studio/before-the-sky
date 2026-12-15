"""Which centre point writes the whole Mandelbrot set in the fewest basis numbers?

Same procedure for every c0: chart about c0 with the map rho_eff (rho, or rho^2 when rho is negative so the chart has no
twist and keeps the mirror); 148 samples per unit of ln radius, 2048 around; limit turn = mean of the 4 turns after the
outer turns settle (share < 0.2%); dissimilar = outer turns minus the limit. Atoms ranked by chart energy. Error is
measured in the plane, on one Cartesian grid over the whole set, against each point's own picture. Cost is counted
in unique real numbers: conjugate twins once, and for real c0 the mirror twins once too."""
import json, math, sys
import numpy as np

KG = 0.012; NT = 2048; PER_LN = 148
BOX = (-2.15, 0.6, -1.3, 1.3); GX, GY = 440, 416

def field(c, c0, maxit=3000):
    z = np.zeros_like(c); dz = np.zeros_like(c); alive = np.ones(c.shape, bool); de = np.full(c.shape, np.nan)
    for it in range(maxit):
        if not alive.any(): break
        za, dza, ca = z[alive], dz[alive], c[alive]
        dza = 2 * za * dza + 1; za = za * za + ca
        z[alive] = za; dz[alive] = dza
        esc = np.abs(za) > 1e10
        if esc.any():
            idx = np.flatnonzero(alive)[esc]; zz = za[esc]
            de[idx] = np.abs(zz) * np.log(np.abs(zz)) / np.abs(dza[esc]); alive[idx] = False
    r = np.abs(c - c0) + 1e-300
    return np.where(np.isnan(de), 1.0, np.exp(-np.nan_to_num(de) / (KG * r)))

def run(c0, rho):
    rho = complex(rho)
    if rho.real < 0 and abs(rho.imag) < 1e-9: rho = rho * rho
    L = math.log(abs(rho)); TW = math.atan2(rho.imag, rho.real); PT = max(32, round(PER_LN * L))
    xs = np.array([BOX[0], BOX[1]]); ys = np.array([BOX[2], BOX[3]])
    R0 = 1.02 * max(abs(complex(x, y) - c0) for x in xs for y in ys)
    def grid(t0, nturns):
        s = t0 + (np.arange(nturns * PT) + 0.5) / PT; t = (np.arange(NT) + 0.5) / NT
        S, T = np.meshgrid(s, t, indexing="ij"); c = c0 + R0 * np.exp(-S * L) * np.exp(1j * (2 * np.pi * T - TW * S))
        c = c.ravel(); out = np.empty(c.shape)
        for i in range(0, len(c), 131072): out[i:i+131072] = field(c[i:i+131072], c0)
        return out.reshape(nturns * PT, NT)
    # how many outer turns until consecutive turns agree to 0.2%
    nt = max(6, math.ceil(math.log(R0 / 1e-6) / L)); nt = min(nt, 40)
    G = grid(0, nt); T = [G[k * PT:(k + 1) * PT] for k in range(nt)]
    var = lambda a: ((a - a.mean()) ** 2).mean() + 1e-30
    MD = nt - 4
    for k in range(nt - 1):
        if ((T[k] - T[k + 1]) ** 2).mean() / var(T[k]) < 0.002: MD = k + 1; break
    MD = min(MD, nt - 4)
    S = np.mean(T[MD:MD + 4], 0); Dp = G[:MD * PT] - np.tile(S, (MD, 1))
    FS = np.fft.fft2(S) / S.size; FD = np.fft.fft2(Dp) / Dp.size
    w = np.concatenate([np.abs(FS).ravel() * math.sqrt(S.size * MD), np.abs(FD).ravel() * math.sqrt(Dp.size)])
    order = np.argsort(-w)
    nS, nD = FS.size, FD.size
    def idx_nl(i):
        if i < nS: a, b = np.unravel_index(i, FS.shape); n = (a + PT // 2) % PT - PT // 2; return 0, n, (b + NT // 2) % NT - NT // 2
        a, b = np.unravel_index(i - nS, FD.shape); R = MD * PT; return 1, (a + R // 2) % R - R // 2, (b + NT // 2) % NT - NT // 2
    real = abs(c0.imag) < 1e-12 and abs(rho.imag) < 1e-9
    def reals_for(K):
        seen = set()
        for i in order[:K]:
            band, n, l = idx_nl(int(i))
            key = (band, abs(n), abs(l)) if real else (band,) + max((n, l), (-n, -l))
            seen.add(key)
        return 2 * len(seen)
    # plane picture: truth and the rebuild sampled at the same pixels
    X, Y = np.meshgrid(np.linspace(BOX[0], BOX[1], GX), np.linspace(BOX[3], BOX[2], GY)); C = (X + 1j * Y).ravel()
    truth = field(C, c0)
    d = C - c0; r = np.abs(d) + 1e-300; sT = np.log(R0 / r) / L; tt = (np.angle(d) + TW * sT) / (2 * np.pi); tt -= np.floor(tt)
    iS = np.floor((sT % 1) * PT).astype(int) % PT; it = np.floor(tt * NT).astype(int) % NT
    inD = (sT >= 0) & (sT < MD); iD = np.clip(np.floor(sT * PT).astype(int), 0, MD * PT - 1)
    out = []
    vt = ((truth - truth.mean()) ** 2).mean()
    for K in [300, 1000, 3000, 10000, 30000, 100000]:
        keep = np.zeros(w.size, bool); keep[order[:K]] = True
        RS = np.real(np.fft.ifft2(np.where(keep[:nS].reshape(FS.shape), FS, 0) * FS.size))
        RD = np.real(np.fft.ifft2(np.where(keep[nS:].reshape(FD.shape), FD, 0) * FD.size))
        rec = RS[iS, it] + np.where(inD, RD[iD, it], 0)
        out.append((K, reals_for(K), round(float(((rec - truth) ** 2).mean() / vt), 4)))
    return dict(c0=[c0.real, c0.imag], rho=[rho.real, rho.imag], PT=PT, MD=MD, R0=R0, turns_zoom=abs(rho), rows=out)

if __name__ == "__main__":
    P = json.load(open("../out/mis_points.json"))
    pick = {(-2.0, 0.0), (-1.5436890126920764, 0.0), (-1.8392867552141612, 0.0), (-1.9246610631862937, 0.0), (-1.7903274919993457, 0.0),
            (-1.6612392272360128, 0.0), (-1.4303576324513076, 0.0), (-1.713300330462175e-17, 1.0), (-0.10109636384562215, 0.9562865108091416),
            (0.3439069959725681, 0.7006200202350049), (-0.22815549365396182, 1.1151425080399373)}
    res = []
    for p in P:
        if tuple(p["c"]) in pick:
            r = run(complex(*p["c"]), complex(*p["rho"])); res.append(r); print(json.dumps(r), flush=True)
    json.dump(res, open("compare.json", "w"))
