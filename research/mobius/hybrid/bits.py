"""Numbers are not bits. How many bits does each number of a map need before the drawn fractal moves by 1% of its energy?"""
import os
os.environ["OMP_NUM_THREADS"] = "1"
import json, math, numpy as np, hybrid as H, transform as T
out = {}
for name in ["Sierpinski triangle", "Twin dragon", "Pentaflake", "Sierpinski carpet"]:
    maps = H.place(T.load_maps(name)); L = H.render(maps); L0 = L - L.mean(); e0 = float((L0 * L0).mean()); row = {}
    for b in range(8, 19):
        q = 2.0 ** -b; mq = []
        for qq, A, B in maps:
            c = A if abs(A) > 0 else B; s = round(abs(c) / q) * q; a = round(np.angle(c) / (2 * np.pi * q)) * 2 * np.pi * q; c2 = s * np.exp(1j * a)
            mq.append((complex(round(qq.real / q) * q, round(qq.imag / q) * q), c2 if abs(A) > 0 else 0j, 0j if abs(A) > 0 else c2))
        Lq = H.render(mq); row[b] = float(((Lq - L) ** 2).mean() / e0)
    need = next((b for b in range(8, 19) if all(row[c] <= 0.01 for c in range(b, 19))), None)
    out[name] = dict(error_by_bits=row, bits_for_1pct=need, maps=len(maps)); print(name, need, {b: round(v, 4) for b, v in row.items()}, flush=True)
json.dump(out, open("bits.json", "w"), indent=0)
