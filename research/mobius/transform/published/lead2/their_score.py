"""Score sets of codes the benchmark authors' way (../verify/verify.py: their views, their placement, their F1 and IoU
functions run unchanged) against the true codes of any list of pictures, here the fresh practice pictures.

  python3 their_score.py <their repo> <work dir> <true codes.json> <out.json> arm=codes.json ...
The first arm is the reference for the paired differences (95% bootstrap interval over pictures, 20,000 resamples)."""
import json, os, sys
import numpy as np
from multiprocessing import Pool
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(os.path.dirname(HERE), "verify"))
import verify
REPO, WORK, GT, OUT = sys.argv[1:5]; ARMS = [a.split("=", 1) for a in sys.argv[5:]]; C, R = verify.CROP, verify.RES

def job(arg):
    arm, e = arg; k = int(e["name"].split("_")[1]); dst = f"{WORK}/{arm}/{e['name']}"
    if os.path.exists(dst + ".npz") or not e["maps"]: return
    verify.render(e["maps"], verify.views(k), dst, seed=1000 * (k + 1) + sum(map(ord, arm)) % 997)

def score(arg):
    arm, e = arg; f1, iou = score.m; g, gm = verify.load(f"{WORK}/gt/{e['name']}.npz"); cut = lambda x: np.repeat(x[C:R - C, C:R - C, None], 3, 2).astype(np.float32)
    if not e["maps"]: return dict(name=e["name"], f1=[0.0] * len(g), iou=[0.0] * len(g), short=0, empty=[not g[v][C:R - C, C:R - C].any() for v in range(len(g))])
    a, am = verify.load(f"{WORK}/{arm}/{e['name']}.npz"); assert gm["views"] == am["views"]; F, I, E = [], [], []
    for v in range(len(g)):
        i1, i2 = cut(g[v]), cut(a[v]); E.append(not i1.any()); F.append(float(f1(i1, i2))); I.append(float(iou(i1, i2)) if (i1.any() or i2.any()) else 0.0)
    return dict(name=e["name"], f1=F, iou=I, short=int(sum(c < verify.TARGET for c in am["in_view"])), empty=E)
def init(): score.m = verify.their_metrics(REPO)

if __name__ == "__main__":
    gt = json.load(open(GT)); sets = dict(gt=gt, **{n: json.load(open(f)) for n, f in ARMS})
    for n in sets: os.makedirs(f"{WORK}/{n}", exist_ok=True)
    with Pool(int(os.environ.get("POOL", "4"))) as p: p.map(job, [(n, e) for n, s in sets.items() for e in s], chunksize=1)
    with Pool(int(os.environ.get("POOL", "4")), initializer=init) as p: res = {n: p.map(score, [(n, e) for e in json.load(open(f))], chunksize=1) for n, f in ARMS}
    N = np.array([len(e["maps"]) for e in gt]); rng = np.random.default_rng(1); keep = ~np.array([r["empty"] for r in res[ARMS[0][0]]])       # views the true code leaves empty are left out
    mean = lambda rows, key: np.array([[x for x, k in zip(r[key], kp) if k] and np.mean([x for x, k in zip(r[key], kp) if k]) for r, kp in zip(rows, keep)], float)
    boot = lambda d: [float(q) for q in np.quantile(d[rng.integers(0, len(d), (20000, len(d)))].mean(1), [0.025, 0.975])]
    ref = mean(res[ARMS[0][0]], "f1"); tab = {}
    print(f"{'arm':16s} {'F1':>6s} {'IoU':>6s} {'full':>6s}   3-4 / 5-6 / 7-10        against {ARMS[0][0]} (95% interval)      up/down  short")
    for n, _ in ARMS:
        f = mean(res[n], "f1"); i = mean(res[n], "iou"); d = f - ref; lo, hi = boot(d) if n != ARMS[0][0] else (0.0, 0.0); by = [float(f[np.isin(N, g)].mean()) for g in ((3, 4), (5, 6), (7, 8, 9, 10))]
        tab[n] = dict(f1=float(f.mean()), iou=float(i.mean()), full=float(np.mean([r["f1"][0] for r in res[n]])), by_maps=by, diff=float(d.mean()), ci=[lo, hi], up=int((d > 0).sum()), down=int((d < 0).sum()), short=int(sum(r["short"] for r in res[n])), per_picture=[round(float(x), 4) for x in f])
        print(f"{n:16s} {f.mean():6.3f} {i.mean():6.3f} {tab[n]['full']:6.3f}   " + " / ".join(f"{b:.3f}" for b in by) + (f"   {d.mean():+.3f} ({lo:+.3f} to {hi:+.3f})   {tab[n]['up']}/{tab[n]['down']}" if n != ARMS[0][0] else " " * 40) + f"   {tab[n]['short']}")
    json.dump(dict(pictures=[e["name"] for e in gt], maps=N.tolist(), empty_views=int((~keep).sum()), arms=tab), open(OUT, "w"), indent=1)
