import json, sys, numpy as np
from multiprocessing import Pool
import transform as T

NAMES = ["Cantor dust", "Sierpinski triangle", "Sierpinski carpet", "Vicsek fractal", "Koch curve", "Koch snowflake", "Heighway dragon",
         "Twin dragon", "Lévy C curve", "Pentaflake", "Golden dragon", "Barnsley fern", "Fractal tree"]
def blobs(seed=0):  # control: not a fractal
    rng = np.random.default_rng(seed); n = T.RES; y, x = np.mgrid[0:n, 0:n]; occ = np.zeros((n, n), bool)
    for _ in range(40):
        cx, cy, r = rng.uniform(0.15, 0.85) * n, rng.uniform(0.15, 0.85) * n, rng.uniform(0.01, 0.07) * n
        occ |= (x - cx) ** 2 + (y - cy) ** 2 < r * r
    iy, ix = np.nonzero(occ); s = rng.choice(len(iy), 400000, replace=False)
    return T.Pic(occ, 0.0, 0.0, 1.0, (ix[s] + rng.random(len(s))) / n + 1j * (iy[s] + rng.random(len(s))) / n)
SEED = int(sys.argv[1]) if len(sys.argv) > 1 else 0
def job(nm):
    if nm == "Control: random discs": return nm, T.analyse(blobs(SEED), nm, [], seed=SEED + 1, verbose=True)
    maps = T.load_maps(nm); return nm, T.analyse(T.pic_from_maps(maps, seed=SEED), nm, maps, seed=SEED + 1, verbose=True)
if __name__ == "__main__":
    with Pool(4) as p: res = dict(p.map(job, NAMES + ["Control: random discs"]))
    json.dump(res, open("results.json" if SEED == 0 else f"results_seed{SEED}.json", "w"), separators=(",", ":"))
    print({k: v["f1"] for k, v in res.items()})
