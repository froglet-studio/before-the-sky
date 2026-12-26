"""Step 3: draw each true code with our random walk (the one refine_set.score uses, 40M points) in the picture's window and compare with
their picture (grey > 0) at 1024 px. Bar: median strict F1 >= 0.90.   python3 calibrate.py <data dir> <out json>"""
import os
os.environ["OMP_NUM_THREADS"] = "1"
import sys, json, time
from multiprocessing import Pool
import numpy as np
import pub, af_bench as AF
D = sys.argv[1]
def one(k):
    t0 = time.time(); r, p = pub.rows_gt(D, k); m = pub.to_maps(r); win = pub.window(m); o = pub.draw(m, win, 1024); a = pub.picture(D, k, 0, True)
    f1, iou = AF.strict(a, o); print("cal", k, len(r), round(f1, 3), round(time.time() - t0), "s", flush=True)
    return dict(name=f"fdb_{k}", N=len(r), f1=f1, iou=iou, window=list(win), cover_theirs=float(a.mean()), cover_ours=float(o.mean()))
if __name__ == "__main__":
    with Pool(4) as P: res = P.map(one, pub.K_ALL, chunksize=1)
    f = [x["f1"] for x in res]; out = dict(median_f1=float(np.median(f)), mean_f1=float(np.mean(f)), min_f1=float(np.min(f)), bar=0.90, passed=bool(np.median(f) >= 0.90), rows=res)
    json.dump(out, open(sys.argv[2], "w"), indent=0); print("median", out["median_f1"], "mean", out["mean_f1"], "min", out["min_f1"], "passed", out["passed"])
