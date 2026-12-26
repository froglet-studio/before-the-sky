"""Step 5: ONE scorer for everything. Reference = the true code drawn by our random walk (40M points, seed 777) in the picture's window at
4096; every arm is drawn by refine_set.score's walk (seed 12345) in the same window; strict F1 and IoU (no tolerance) at 512, 1024, 2048, 4096,
"zoom" = their mean. Arms: ceiling (true code, second draw), theirs (their method, renormalised into the window as their renderer does),
evol (their evolutionary baseline, same), ours (as it comes out, already in the window), ours_renorm (ours put through the same
renormalisation as theirs: a sensitivity row).   python3 score.py <data dir> <runs dir> <out json> [only-theirs]"""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, time
from multiprocessing import Pool
import numpy as np
import pub, refine_set as RS
D, RUNS = sys.argv[1], sys.argv[2]; ONLY_THEIRS = len(sys.argv) > 4

def one(k):
    t0 = time.time(); r, _ = pub.rows_gt(D, k); gt = pub.to_maps(r); win = pub.window(gt)
    ref = pub.pic_from_draw(pub.draw(gt, win, 4096, seed=777), win)
    th_rows = pub.rows_theirs(D, k); th = pub.to_maps(th_rows); ev_rows = pub.rows_evol(D, k); ev = pub.to_maps(ev_rows)
    out = dict(name=f"fdb_{k}", N=len(r), dropped_theirs=len(th_rows) - len(th), dropped_evol=len(ev_rows) - len(ev))
    out["ceiling"] = RS.score(ref, gt); out["theirs"] = RS.score(ref, pub.renorm(th, win)); out["evol"] = RS.score(ref, pub.renorm(ev, win)) if ev else None
    if not ONLY_THEIRS:
        d = json.load(open(f"{RUNS}/fdb_{k}.json")); ours = pub.to_maps(d["ours"]); out["dropped_ours"] = len(d["ours"]) - len(ours)
        out["ours"] = RS.score(ref, ours); out["ours_renorm"] = RS.score(ref, pub.renorm(ours, win))
        for f in ("n_found", "start", "seconds", "seconds_signature", "seconds_search"): out[f] = d[f]
    print("scored", k, {a: round(out[a]["zoom"][0], 3) for a in ("ceiling", "theirs", "evol", "ours", "ours_renorm") if out.get(a)}, round(time.time() - t0), "s", flush=True); return out

if __name__ == "__main__":
    with Pool(int(os.environ.get("WORKERS", "4"))) as P: rows = P.map(one, pub.K_ALL, chunksize=1)
    json.dump(rows, open(sys.argv[3], "w"))
