"""Framing sensitivity: their renderer fits the cloud's box. If that box were set by rare outlying points, a min/max box would shrink their
shape. Here theirs and ours are renormalised with a robust box (0.05 to 99.95 percent of the cloud on each axis) instead of min/max, both
sides alike, and scored by the same scorer.   python3 sensitivity.py <data dir> <runs dir> <out json>"""
import os
os.environ["OMP_NUM_THREADS"] = "1"
import sys, json
from multiprocessing import Pool
import numpy as np
import pub, refine_set as RS
D, RUNS = sys.argv[1], sys.argv[2]
def robust_renorm(maps, win, lo=0.05, hi=99.95):
    z = pub.cloud(maps); x0, x1 = np.percentile(z.real, [lo, hi]); y0, y1 = np.percentile(z.imag, [lo, hi]); side = max(x1 - x0, y1 - y0) / pub.FILL
    c0 = complex((x0 + x1) / 2 - side / 2, (y0 + y1) / 2 - side / 2); X0, Y0, S = win; s = S / side
    return [(s * (q - c0) + complex(X0, Y0), A, B) for q, A, B in maps]
def one(k):
    r, _ = pub.rows_gt(D, k); gt = pub.to_maps(r); win = pub.window(gt); ref = pub.pic_from_draw(pub.draw(gt, win, 4096, seed=777), win)
    th = pub.to_maps(pub.rows_theirs(D, k)); ours = pub.to_maps(json.load(open(f"{RUNS}/fdb_{k}.json"))["ours"])
    o = dict(name=f"fdb_{k}", N=len(r), theirs_robust=RS.score(ref, robust_renorm(th, win)), ours_robust=RS.score(ref, robust_renorm(ours, win)))
    print("sens", k, round(o["theirs_robust"]["zoom"][0], 3), round(o["ours_robust"]["zoom"][0], 3), flush=True); return o
if __name__ == "__main__":
    with Pool(4) as P: rows = P.map(one, pub.K_ALL, chunksize=1)
    json.dump(rows, open(sys.argv[3], "w"))
    t = np.array([r["theirs_robust"]["zoom"] for r in rows]); o = np.array([r["ours_robust"]["zoom"] for r in rows]); d = o[:, 0] - t[:, 0]
    rng = np.random.default_rng(1); b = d[rng.integers(0, 100, (10000, 100))].mean(1)
    print("theirs robust", t.mean(0).round(4), "ours robust", o.mean(0).round(4), "diff", round(d.mean(), 4), np.percentile(b, [2.5, 97.5]).round(4), "wins", (d > 0).sum(), "losses", (d < 0).sum())
