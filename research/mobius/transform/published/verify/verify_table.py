"""Tables and the verdict from verify.py's scores, read against bars.json.
  python3 verify_table.py <out dir> <gt codes.json> <result.json> [arm ...]"""
import json, os, sys
import numpy as np
OUT, GT, DST = sys.argv[1], sys.argv[2], sys.argv[3]
ARMS = sys.argv[4:] or ["gt2", "their_code", "their_pos", "their_old", "evol", "cuckoo", "nr", "ours", "rand", "bestof"]
PUBLISHED = dict(their_code=(0.691, 0.572), evol=(0.621, 0.492), cuckoo=(0.490, 0.351), nr=(0.161, 0.106))   # their Table 3
N = np.array([len(e["maps"]) for e in json.load(open(GT))]); GROUPS = (("3-4", (3, 4)), ("5-6", (5, 6)), ("7-10", (7, 8, 9, 10)))
rng = np.random.default_rng(1)

def boot(d, n=20000):
    m = d[rng.integers(0, len(d), (n, len(d)))].mean(1); return [float(np.quantile(m, 0.025)), float(np.quantile(m, 0.975))]
def read(arm):
    rows = json.load(open(f"{OUT}/scores_{arm}.json")); F = np.array([[v["f1"] for v in r["views"]] for r in rows])
    I = np.array([[np.nan if v["iou"] is None else v["iou"] for v in r["views"]] for r in rows]); S = np.array([[v["scale"] for v in r["views"]] for r in rows])
    short = int(sum(v["points"] < 50_000_000 for r in rows for v in r["views"])); bad = int(sum(bool(r["bad"]) for r in rows)); return F, I, S, short, bad
def view_draw_se(F):
    """Spread of the 700-view mean that comes from which random patches were drawn: views 1-2, 3-4 and 5-6 (sorted by scale)
    are the two draws of one zoom range, so their difference estimates that range's variance for the picture."""
    d = np.stack([F[:, 1] - F[:, 2], F[:, 3] - F[:, 4], F[:, 5] - F[:, 6]], 1); return float(np.sqrt((d ** 2).sum()) / F.size)

res = dict(arms={}, published=PUBLISHED, count_by_maps={g: int(np.isin(N, ns).sum()) for g, ns in GROUPS}); data = {}
for arm in ARMS:
    if not os.path.exists(f"{OUT}/scores_{arm}.json"): continue
    F, I, S, short, bad = read(arm); data[arm] = (F, I)
    e = dict(f1=float(F.mean()), iou=float(np.nanmean(I)), f1_full=float(F[:, 0].mean()), f1_zoom=float(F[:, 1:].mean()), iou_full=float(np.nanmean(I[:, 0])),
             f1_by_range=[float(F[:, 1:3].mean()), float(F[:, 3:5].mean()), float(F[:, 5:7].mean())], view_draw_se=view_draw_se(F),
             picture_ci=boot(F.mean(1)), short_views=short, unplaceable=bad, by_maps={g: float(F[np.isin(N, ns)].mean()) for g, ns in GROUPS})
    if arm in PUBLISHED:
        e["published"] = PUBLISHED[arm]; e["gap_f1"] = e["f1"] - PUBLISHED[arm][0]; e["gap_iou"] = e["iou"] - PUBLISHED[arm][1]; e["within_0.03"] = bool(abs(e["gap_f1"]) <= 0.03)
    res["arms"][arm] = e
def pair(a, b):
    Fa, Ia = data[a]; Fb, Ib = data[b]; d = Fa.mean(1) - Fb.mean(1); di = np.nanmean(Ia, 1) - np.nanmean(Ib, 1); ci = boot(d)
    out = dict(diff=float(d.mean()), ci=ci, wins=int((d > 0).sum()), losses=int((d < 0).sum()), diff_iou=float(di.mean()), ci_iou=boot(di),
               diff_full=float((Fa[:, 0] - Fb[:, 0]).mean()), ci_full=boot(Fa[:, 0] - Fb[:, 0]), diff_zoom=float((Fa[:, 1:].mean(1) - Fb[:, 1:].mean(1)).mean()),
               by_maps={g: dict(diff=float(d[np.isin(N, ns)].mean()), ci=boot(d[np.isin(N, ns)])) for g, ns in GROUPS})
    out["verdict"] = ("win, stretch met" if d.mean() >= 0.05 else "win") if ci[0] > 0 else "behind" if ci[1] < 0 else "level" if abs(d.mean()) <= 0.03 else "undecided"
    return out
want = [(a, "their_code") for a in ARMS if a != "their_code"] + [("lead2", "ours"), ("lead2png", "ours"), ("lead2png", "lead2"), ("ours", "evol"), ("their_code", "evol"), ("ours", "their_old"), ("ours", "rand"), ("bestof", "ours"), ("sharp", "lead2png")]
res["pairs"] = {f"{a} - {b}": pair(a, b) for a, b in want if a in data and b in data}
json.dump(res, open(DST, "w"), indent=1)
print(f"{'arm':12s} {'F1':>6s} {'IoU':>6s} {'full':>6s} {'zoom':>6s} {'view se':>7s}  published   gap    short bad   by maps 3-4 / 5-6 / 7-10")
for arm, e in res["arms"].items():
    p = e.get("published"); print(f"{arm:12s} {e['f1']:6.3f} {e['iou']:6.3f} {e['f1_full']:6.3f} {e['f1_zoom']:6.3f} {e['view_draw_se']:7.4f}  " + (f"{p[0]:.3f}/{p[1]:.3f} {e['gap_f1']:+.3f}" if p else " " * 18)
                                  + f"  {e['short_views']:4d} {e['unplaceable']:3d}   " + " / ".join(f"{v:.3f}" for v in e["by_maps"].values()))
for k, v in res["pairs"].items():
    print(f"{k:24s} {v['diff']:+.3f} ({v['ci'][0]:+.3f} to {v['ci'][1]:+.3f})  {v['wins']} up, {v['losses']} down  IoU {v['diff_iou']:+.3f}  full {v['diff_full']:+.3f} zoom {v['diff_zoom']:+.3f}  "
          + "  ".join(f"{g} {x['diff']:+.3f} ({x['ci'][0]:+.3f} to {x['ci'][1]:+.3f})" for g, x in v["by_maps"].items()) + f"  -> {v['verdict']}")
