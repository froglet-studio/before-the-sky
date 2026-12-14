"""The whole Mandelbrot set in the atom basis about a Misiurewicz point c0 (expand2.py generalised).

python3 expand3.py <re c0> <im c0> <re rho> <im rho> <R0> <out.json>"""
import json, base64, math, sys
import numpy as np
from compare import field

PT = 256; NT = 2048; MD = 4; NTURN = 16
c0 = complex(float(sys.argv[1]), float(sys.argv[2])); rho = complex(float(sys.argv[3]), float(sys.argv[4])); R0 = float(sys.argv[5]); OUT = sys.argv[6]
L = math.log(abs(rho)); TW = math.atan2(rho.imag, rho.real)
def rel(a, b): return float(((a - b) ** 2).mean() / ((b - b.mean()) ** 2).mean())
def grid(t0, nturns, tw):
    s = t0 + (np.arange(nturns * PT) + 0.5) / PT; t = (np.arange(NT) + 0.5) / NT
    S, T = np.meshgrid(s, t, indexing="ij"); c = (c0 + R0 * np.exp(-S * L) * np.exp(1j * (2 * np.pi * T - tw * S))).ravel()
    out = np.empty(c.shape)
    for i in range(0, len(c), 131072): out[i:i+131072] = field(c[i:i+131072], c0)
    return out.reshape(nturns * PT, NT)
G = grid(0, NTURN, TW); T = [G[k * PT:(k + 1) * PT] for k in range(NTURN)]
held = [rel(np.mean(T[4:8], 0), T[k]) for k in range(8, 16)]
# control: the wrong map (twist off by a quarter turn, or reversed when there is a twist)
tw_bad = -TW if abs(TW) > 1e-9 else math.pi / 2
Gw = grid(4.0, 8, tw_bad); Tw = [Gw[k * PT:(k + 1) * PT] for k in range(8)]; ctrl = [rel(np.mean(Tw[0:4], 0), Tw[k]) for k in range(4, 8)]
print("held-out", [round(x, 5) for x in held], "control", [round(x, 3) for x in ctrl])
S = np.mean(T[4:16], 0); Dp = G[:MD * PT] - np.tile(S, (MD, 1))
print("dissimilar share by turn", [round(float(((T[k] - S) ** 2).mean() / ((T[k] - T[k].mean()) ** 2).mean()), 4) for k in range(8)])
FS = np.fft.fft2(S) / S.size; FD = np.fft.fft2(Dp) / Dp.size
real = abs(c0.imag) < 1e-12 and abs(rho.imag) < 1e-12
def top(F, K):
    E = np.abs(F).ravel(); o = np.argsort(-E)[:K]; ns, nt = F.shape
    n = np.fft.fftfreq(ns, 1 / ns).astype(int); l = np.fft.fftfreq(nt, 1 / nt).astype(int); ii, jj = np.unravel_index(o, F.shape)
    return np.stack([n[ii], l[jj]], 1).astype(np.int16), np.stack([F.ravel()[o].real, F.ravel()[o].imag], 1).astype(np.float32)
errAll = {}; Gb = G[:MD * PT]
wS = np.abs(FS).ravel() * math.sqrt(S.size * MD); wD = np.abs(FD).ravel() * math.sqrt(Dp.size); allw = np.concatenate([wS, wD]); order = np.argsort(-allw)
for K in [100, 300, 1000, 3000, 10000, 30000]:
    o = order[:K]; kS = np.zeros(wS.size, bool); kS[o[o < wS.size]] = True; kD = np.zeros(wD.size, bool); kD[o[o >= wS.size] - wS.size] = True
    RS = np.real(np.fft.ifft2(np.where(kS.reshape(FS.shape), FS, 0) * FS.size)); RD = np.real(np.fft.ifft2(np.where(kD.reshape(FD.shape), FD, 0) * FD.size))
    errAll[str(K)] = [round(rel(np.tile(RS, (MD, 1)) + RD, Gb), 4), int(kS.sum()), int(kD.sum())]
print("errAll", errAll)
KS, KD = 10000, 20000
nS, cS = top(FS, KS); nD, cD = top(FD, KD)
b64 = lambda a: base64.b64encode(a.tobytes()).decode()
json.dump(dict(c0=[c0.real, c0.imag], rho=[rho.real, rho.imag], R0=R0, PT=PT, NT=NT, MD=MD, glow=0.012, real=real, held=held, ctrl=ctrl, errAll=errAll,
               S=dict(n=b64(nS), c=b64(cS), K=KS), D=dict(n=b64(nD), c=b64(cD), K=KD)), open(OUT, "w"), separators=(",", ":"))
