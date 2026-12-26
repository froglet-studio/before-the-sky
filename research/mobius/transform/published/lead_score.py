"""Independent re-score, by the lead session, of every set of codes on the published benchmark with ONE scorer:
refine_set.score (strict F1 and IoU, no tolerance, grids 512 to 4096, both sides drawn by the same long random walk
weighted by |det|) against an independent 4096 px drawing of the true code in the picture's window.

  python3 lead_score.py <gt_codes.json> <cache dir> arm=source[@key][:their|:renorm] ...

source  a codes file (a list of entries with "name" and the maps) or a directory of one result file a picture
@key    the entry's field that holds the maps (default "maps", else "qab").  Rows are [a, b, c, d, e, f]
        (x' = a x + b y + e, y' = c x + d y + f) except in lead_arms.py result files and under "qab", where they are
        (fixed point, A, B) as six numbers.
:their  the maps live in the entry's own "window"; move them onto the true window by a uniform scale and shift
:renorm THEIR FRAMING RULE applied to the arm: the arm's own point cloud's box, centred, its longer side 75% of the
        picture, is laid onto the true window.  Their paper places every method this way, so this is the like-for-like
        row; without it an arm is scored where it stands in the picture's frame.
:drop   (before :renorm) leave out maps whose largest stretch is 1 or more; some of their baselines' codes have such
        maps, and whether the walk then settles depends on the rest
"ceiling" (the true code, a second independent drawing) is always added.  One file per arm and picture in the cache,
so arms can be added later; lead_table.py reads the cache."""
import os, sys
os.environ["OMP_NUM_THREADS"] = "1"
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import json, glob, warnings
warnings.filterwarnings("ignore")
import numpy as np
from multiprocessing import Pool
import transform as T, refine_set as RS, lead_arms as L

FILL = 0.75


def qab(rows): return [(complex(*x[0:2]), complex(*x[2:4]), complex(*x[4:6])) for x in rows]


def into(maps, w_from, w_to):
    a = w_to[2] / w_from[2]; b = complex(w_to[0], w_to[1]) - a * complex(w_from[0], w_from[1])
    return [(a * q + b, A, B) for q, A, B in maps]


def own_window(maps, seed=1):
    """Their frame for a set of maps: its point cloud's box, centred, the longer side 75% of the picture."""
    z = np.concatenate(list(T.chaos(maps, 20000, 400, 40, np.random.default_rng(seed)))); z = z[np.isfinite(z)]
    if len(z) == 0: return None
    cx, cy = (z.real.min() + z.real.max()) / 2, (z.imag.min() + z.imag.max()) / 2; side = max(np.ptp(z.real), np.ptp(z.imag)) / FILL
    return (cx - side / 2, cy - side / 2, side) if side > 0 and np.isfinite(side) else None


def load_sets(specs, gts):
    """{picture: {arm: maps in the true window}} for the arm specs of the command line."""
    win = {g["name"]: g["window"] for g in gts}; per = {g["name"]: {} for g in gts}
    for spec in specs:
        name, src = spec.split("=", 1); mode = ""; drop = False
        for m in (":their", ":renorm"):
            if src.endswith(m): mode = m; src = src[:-len(m)]
        if src.endswith(":drop"): drop = True; src = src[:-5]
        key = None
        if "@" in src: src, key = src.split("@")
        entries = [json.load(open(f)) for f in glob.glob(os.path.join(src, "*.json"))] if os.path.isdir(src) else json.load(open(src))
        for e in entries:
            if e["name"] not in per: continue
            k = key or ("maps" if "maps" in e else "qab"); rows = e.get(k)
            if rows is None: continue
            if drop: rows = [r for r in rows if np.linalg.svd(np.array([[r[0], r[1]], [r[2], r[3]]]), compute_uv=False)[0] < 1]
            maps = qab(rows) if (k == "qab" or "kind" in e) else L.to_qab(rows)
            if mode == ":their": maps = into(maps, e["window"], win[e["name"]])
            if mode == ":renorm" and maps:
                w = own_window(maps); maps = into(maps, w, win[e["name"]]) if w else []
            per[e["name"]][name] = maps
    return per


def job(arg):
    gt, sets, cache = arg; k = int(gt["name"].split("_")[1]); truth = L.to_qab(gt["maps"]); sets = dict(ceiling=truth, **sets); ref = None
    for name, maps in sets.items():
        f = os.path.join(cache, f"{name}__{gt['name']}.json")
        if os.path.exists(f): continue
        if ref is None: ref = T.Pic(L.draw(truth, gt["window"], T.RES, L.SEED0 + k + 1000)[0], *gt["window"], None)
        json.dump(dict(name=gt["name"], N=gt["N"], arm=name, n_maps=len(maps), score=RS.score(ref, maps, seed=777 if name == "ceiling" else 12345)), open(f, "w"))
    print(gt["name"], flush=True)


if __name__ == "__main__":
    gts = json.load(open(sys.argv[1])); cache = sys.argv[2]; os.makedirs(cache, exist_ok=True); per = load_sets(sys.argv[3:], gts)
    with Pool(int(os.environ.get("POOL", "4"))) as p: p.map(job, [(g, per[g["name"]], cache) for g in gts], chunksize=1)
