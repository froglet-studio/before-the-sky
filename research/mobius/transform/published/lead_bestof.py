"""A rule written on 15 December AFTER seeing ten cross-check pictures, so it is a follow-up, not the frozen method:
of several candidate map sets for a picture, keep the one whose drawing fits the INPUT picture best (strict F1 at the
input's own 1024 px; no parameter, and nothing but the input is used).  The signature alone is all or nothing, and
the 128-cell search blurs a signature that was already right; this rule keeps whichever is better.

  python3 lead_bestof.py <gt_codes.json> <out codes.json> candidate=source[@key] ...   (sources as in lead_score.py)
The input picture here is the lead's stand-in (our 1024 px drawing of the true code, seed 9100 + k; the scoring
reference is a different drawing).  Writes entries {name, N, qab, chose, fit: {candidate: F1}}."""
import os, sys
os.environ["OMP_NUM_THREADS"] = "1"
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import json, glob
import numpy as np
from multiprocessing import Pool
import lead_arms as L, lead_soft as SO, lead_score as S


def job(arg):
    gt, cands = arg; k = int(gt["name"].split("_")[1])
    pic = SO.occ(L.to_qab(gt["maps"]), gt["window"], L.SEED0 + k); fit = {}
    for name, maps in cands.items(): fit[name] = SO.f1iou(pic, SO.occ(maps, gt["window"], 4242))[0] if maps else 0.0
    best = max(fit, key=fit.get); m = cands[best]
    print(gt["name"], gt["N"], best, {n: round(v, 3) for n, v in fit.items()}, flush=True)
    return dict(name=gt["name"], N=gt["N"], chose=best, fit=fit, qab=[[q.real, q.imag, A.real, A.imag, B.real, B.imag] for q, A, B in m])


if __name__ == "__main__":
    gts = json.load(open(sys.argv[1])); per = S.load_sets(sys.argv[3:], gts); n = len(sys.argv) - 3
    with Pool(int(os.environ.get("POOL", "4"))) as p: res = p.map(job, [(g, per[g["name"]]) for g in gts if len(per[g["name"]]) == n], chunksize=1)
    json.dump(res, open(sys.argv[2], "w")); print({n: sum(r["chose"] == n for r in res) for n in {r["chose"] for r in res}})
