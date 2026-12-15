"""The Mandelbrot set in the atom basis of c0 = i: self-similar atoms (the limit turn) + dissimilar atoms (outer turns)."""
import json, base64, math
import numpy as np, expand as e

PT = 256; NT = 2048; MD = 4   # samples per turn, around, turns carried by the dissimilar band
def rel(a, b): return float(((a - b) ** 2).mean() / ((b - b.mean()) ** 2).mean())

G = e.grid(ns=16 * PT, nt=NT, M_=16)  # 16 turns: radius 3 down to 2.6e-12
T = [G[k * PT:(k + 1) * PT] for k in range(16)]
# check, bar set before running: the limit from turns 4-7 predicts turns 8-15 within 1%; control: wrong twist
lim47 = np.mean(T[4:8], 0)
held = [rel(lim47, T[k]) for k in range(8, 16)]
tw0 = e.TW; e.TW = -tw0; Gw = e.grid(ns=8 * PT, nt=NT, M_=8, s0=4.0); e.TW = tw0
Tw = [Gw[k * PT:(k + 1) * PT] for k in range(8)]
ctrl = [rel(np.mean(Tw[0:4], 0), Tw[k]) for k in range(4, 8)]
print("held-out limit error, turns 8-15:", [round(x, 5) for x in held], " wrong-twist control:", [round(x, 3) for x in ctrl])

S = np.mean(T[4:16], 0)                     # the limit turn
Dp = G[:MD * PT] - np.tile(S, (MD, 1))      # what the outer turns add
print("dissimilar share by turn:", [round(rel(T[k], np.tile(S, (1, 1))) if False else float(((T[k] - S) ** 2).mean() / ((T[k] - T[k].mean()) ** 2).mean()), 4) for k in range(8)])
FS = np.fft.fft2(S) / S.size; FD = np.fft.fft2(Dp) / Dp.size
def top(F, K):
    E = np.abs(F).ravel(); o = np.argsort(-E)[:K]; ns, nt = F.shape
    n = np.fft.fftfreq(ns, 1 / ns).astype(int); l = np.fft.fftfreq(nt, 1 / nt).astype(int)
    ii, jj = np.unravel_index(o, F.shape)
    return np.stack([n[ii], l[jj]], 1).astype(np.int16), np.stack([F.ravel()[o].real, F.ravel()[o].imag], 1).astype(np.float32), o
def err_curve(F, X, Ks):
    E = np.abs(F).ravel(); o = np.argsort(-E); out = {}
    for K in Ks:
        keep = np.zeros(E.size, bool); keep[o[:K]] = True
        R = np.real(np.fft.ifft2(np.where(keep.reshape(F.shape), F, 0) * F.size)); out[K] = round(rel(R, X), 4)
    return out
Ks = [100, 300, 1000, 3000, 10000, 30000, 60000]
eS = err_curve(FS, S, Ks); print("self-similar turn: rel err by atoms", eS)
eFull = {}
Gb = G[:MD * PT]
for K in Ks:
    ES = np.abs(FS).ravel(); ED = np.abs(FD).ravel()
    # split K between the two sets in proportion to the energy they carry at the same threshold: pick the K largest overall (scaled by band size)
    wS = np.abs(FS).ravel() * math.sqrt(S.size * MD); wD = np.abs(FD).ravel() * math.sqrt(Dp.size)
    allw = np.concatenate([wS, wD]); o = np.argsort(-allw)[:K]
    kS = np.zeros(ES.size, bool); kS[o[o < ES.size]] = True; kD = np.zeros(ED.size, bool); kD[o[o >= ES.size] - ES.size] = True
    RS = np.real(np.fft.ifft2(np.where(kS.reshape(FS.shape), FS, 0) * FS.size)); RD = np.real(np.fft.ifft2(np.where(kD.reshape(FD.shape), FD, 0) * FD.size))
    eFull[K] = (round(rel(np.tile(RS, (MD, 1)) + RD, Gb), 4), int(kS.sum()), int(kD.sum()))
print("whole set (outer 4 turns): rel err by atoms (err, self-similar, dissimilar):", eFull)
KS, KD = 10000, 20000
nS, cS, _ = top(FS, KS); nD, cD, _ = top(FD, KD)
b64 = lambda a: base64.b64encode(a.tobytes()).decode()
json.dump(dict(c0=[0, 1], rho=[4, 4], R0=e.R0, PT=PT, NT=NT, MD=MD, glow=e.K_GLOW, held=held, ctrl=ctrl, errS=eS, errAll={str(k): v for k, v in eFull.items()},
               S=dict(n=b64(nS), c=b64(cS), K=KS), D=dict(n=b64(nD), c=b64(cD), K=KD)), open("mset_atoms.json", "w"), separators=(",", ":"))
import os; print("json", os.path.getsize("mset_atoms.json"))
