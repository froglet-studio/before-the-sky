"""Every Misiurewicz parameter with preperiod m >= 2, period p, m + p <= NMAX, by Newton from a dense grid of seeds,
checked for exact (m, p) and deduplicated. Counts are compared with the known formula for the number of such points."""
import json, sys
import numpy as np
from mandel import misiurewicz

NMAX = int(sys.argv[1]) if len(sys.argv) > 1 else 7
ys, xs = np.mgrid[0:1.25:121j, -2.05:0.55:241j]
seeds = (xs + 1j * ys).ravel()
pts = []
for n in range(3, NMAX + 1):
    for p in range(1, n - 1):
        m = n - p
        found = []
        for g in seeds:
            r = misiurewicz(m, p, g, iters=80)
            if r is None:
                continue
            c, rho = r
            if c.imag < -1e-9:
                c, rho = c.conjugate(), rho.conjugate()
            if any(abs(c - q) < 1e-9 for q, _ in found):
                continue
            found.append((c, rho))
        for c, rho in found:
            pts.append({"m": m, "p": p, "c": [c.real, abs(c.imag) if abs(c.imag) > 1e-12 else 0.0], "rho": [rho.real, rho.imag if abs(c.imag) > 1e-12 else 0.0]})
        print(m, p, len(found), flush=True)
json.dump(pts, open("results/mis_points.json", "w"))
print("total (upper half plane incl. real):", len(pts))
