"""How much does the verdict depend on how strict the scorer is?  Their paper does not say how F1 is binarised, and
their own optimised codes score lower under our strict scorer than their published number.  This scores every arm
under a family of scorers, from strict to lenient, on the full view against a 1024 px drawing of the true code:

  g1024 g512 g256 g128   strict F1 and IoU on that grid (a cell is on if any point falls in it)
  t1 t2 t4               F1 at 1024 with a tolerance of that many pixels (a drawn pixel is right if a true pixel lies
                         within the tolerance, and the other way round)
  d1 d2                  both pictures thickened by that many pixels (as a splatted rendering would), then strict F1, IoU

  python3 lead_soft.py <gt_codes.json> <cache dir> arm=source[@key][:their|:renorm] ...   (arms as in lead_score.py)
One file a picture and arm in the cache, so new arms can be added later.  lead_soft_table.py prints the table."""
import os, sys
os.environ["OMP_NUM_THREADS"] = "1"
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import json, glob
import numpy as np
from multiprocessing import Pool
from scipy import ndimage as ndi
import transform as T, lead_arms as L, lead_score as S

R = 1024


def occ(maps, win, seed):
    x0, y0, side = win; o = np.zeros(R * R, bool)
    if maps:
        for z in T.chaos(maps, 40000, 1000, 40, np.random.default_rng(seed)):
            ix = np.floor((z.real - x0) / side * R).astype(np.int64); iy = np.floor((z.imag - y0) / side * R).astype(np.int64)
            ok = (ix >= 0) & (ix < R) & (iy >= 0) & (iy < R); o[iy[ok] * R + ix[ok]] = True
    return o.reshape(R, R)


def f1iou(a, b):
    tp = float((a & b).sum()); fp = float((b & ~a).sum()); fn = float((a & ~b).sum())
    return [2 * tp / max(2 * tp + fp + fn, 1), tp / max(tp + fp + fn, 1)]


def variants(ref, o):
    out = {}
    for g in (1024, 512, 256, 128):
        k = R // g; out[f"g{g}"] = f1iou(ref.reshape(g, k, g, k).any((1, 3)), o.reshape(g, k, g, k).any((1, 3)))
    for t in (1, 2, 4):
        dr = ndi.maximum_filter(ref, 2 * t + 1); do = ndi.maximum_filter(o, 2 * t + 1)
        p = (o & dr).sum() / max(o.sum(), 1); r = (ref & do).sum() / max(ref.sum(), 1); out[f"t{t}"] = [float(2 * p * r / max(p + r, 1e-12)), None]
        if t <= 2: out[f"d{t}"] = f1iou(dr, do)
    return out


def job(arg):
    gt, sets, cache = arg; k = int(gt["name"].split("_")[1]); ref = None; sets = dict(ceiling=L.to_qab(gt["maps"]), **sets)
    for name, maps in sets.items():
        f = os.path.join(cache, f"{name}__{gt['name']}.json")
        if os.path.exists(f): continue
        if ref is None: ref = occ(L.to_qab(gt["maps"]), gt["window"], 5000 + k)
        json.dump(dict(name=gt["name"], N=gt["N"], arm=name, v=variants(ref, occ(maps, gt["window"], 12345))), open(f, "w"))
    print(gt["name"], flush=True)


if __name__ == "__main__":
    gts = json.load(open(sys.argv[1])); cache = sys.argv[2]; os.makedirs(cache, exist_ok=True); per = S.load_sets(sys.argv[3:], gts)
    with Pool(int(os.environ.get("POOL", "2"))) as p: p.map(job, [(g, per[g["name"]], cache) for g in gts], chunksize=1)
