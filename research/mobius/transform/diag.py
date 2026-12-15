"""Where is each true copy lost? Stages: peak (raw candidates), rough (passes the coarse whole-picture test), shortlist, contained (after tightening), used."""
import json, sys, math, numpy as np
import transform as T
from multiprocessing import Pool
NAMES = ["Cantor dust", "Sierpinski triangle", "Sierpinski carpet", "Vicsek fractal", "Koch curve", "Koch snowflake", "Heighway dragon", "Twin dragon", "Lévy C curve", "Pentaflake", "Golden dragon"]
def job(nm):
    maps = T.load_maps(nm); pic = T.pic_from_maps(maps); res = T.analyse(pic, nm, maps, verbose=False, debug=True); dbg = res["debug"]; cF = pic.pts.mean()
    def near(lst, t):
        tgt = t[0] + t[1] * (cF - t[0]) + t[2] * np.conj(cF - t[0]); s = abs(t[1]) + abs(t[2])
        for mirror, x in lst:
            if abs(x[2] - math.log(s)) < 0.08 and abs(T.apply(x, mirror, np.array([cF]))[0] - tgt) < 0.03 * pic.side: return True
        return False
    rows = [[near(dbg[k], t) for k in ("cand", "pre", "short", "good", "sel")] for t in maps]
    return nm, res["f1"], res["coverage"], rows
if __name__ == "__main__":
    with Pool(4) as p:
        for nm, f1, cov, rows in p.map(job, NAMES):
            print(f"{nm}: match {f1:.3f} coverage {cov:.3f}")
            for i, r in enumerate(rows): print("   true map", i + 1, " peak rough shortlist contained used:", " ".join("yes" if x else "NO " for x in r))
