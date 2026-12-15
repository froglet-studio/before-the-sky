"""The table of the published-benchmark comparison, from the lead session's independent re-scores.

  python3 lead_table.py <out.json> <cache dir of lead_score.py, or lead_scores.json> [arm=dir ...]

"arm=dir" reads the result files lead_arms.py wrote (their own score block, same scorer, same reference drawing).
An arm named x_rn is arm x placed by their framing rule (lead_score.py, :renorm).  For every arm:
mean F1 and IoU with zoom, at 512 and at 1024, overall and by number of maps.  For every pair named in PAIRS that is
present: the paired difference in F1 with zoom, a 95% bootstrap interval over pictures (20,000 resamples, seed 1),
wins and losses, and the verdict against the bars that were set before the run."""
import sys, json, glob, os
import numpy as np
import lead_pack

GROUPS = [("3-4", 3, 4), ("5-6", 5, 6), ("7-10", 7, 10)]
OURS = ["ours", "rand", "sig", "bestof", "lead_both"]
PAIRS = ([(a + s, b) for a in OURS for s in ("", "_rn") for b in ("their", "evol", "cuckoo", "nr")] + [("their", "evol"), ("their", "cuckoo"), ("their", "nr"), ("evol", "cuckoo")]
         + [("ours", "rand"), ("ours_rn", "rand_rn"), ("bestof", "ours"), ("bestof_rn", "ours_rn"), ("lead_both", "ours"), ("lead_both", "rand"), ("sig", "ours")])
PUBLISHED = dict(their=(0.691, 0.572), evol=(0.621, 0.492), cuckoo=(0.490, 0.351))


def boot(d, n=20000, seed=1):
    rng = np.random.default_rng(seed); d = np.asarray(d)
    m = d[rng.integers(0, len(d), (n, len(d)))].mean(1)
    return float(np.percentile(m, 2.5)), float(np.percentile(m, 97.5))


def verdict(mean, lo, hi):
    if lo > 0: return "win, stretch met" if mean >= 0.05 else "win"
    if hi < 0: return "behind"
    return "level" if abs(mean) <= 0.03 else "undecided (interval includes zero, difference over 0.03)"


def main():
    out_path = sys.argv[1]; arms = {}; N = {}
    for a in sys.argv[2:]:
        if "=" in a:
            name, d = a.split("=")
            for f in sorted(glob.glob(os.path.join(d, "*.json"))):
                r = json.load(open(f)); arms.setdefault(name, {})[r["name"]] = r["score"]; N[r["name"]] = r["N"]
        else:
            d = lead_pack.load(a); N.update(d["N"])
            for name, v in d["arms"].items(): arms.setdefault(name, {}).update(v)
    res = dict(arms={}, pairs={}, published=PUBLISHED)
    print(f"{'arm':10s} {'n':>4s} {'F1 zoom':>8s} {'IoU zoom':>9s} {'F1 512':>7s} {'F1 1024':>8s} {'IoU 1024':>9s}   by maps (F1 zoom)")
    for name, s in arms.items():
        ks = sorted(s); v = np.array([[s[k]["zoom"][0], s[k]["zoom"][1], s[k]["512"][0], s[k]["1024"][0], s[k]["1024"][1]] for k in ks])
        by = {g: float(np.mean([s[k]["zoom"][0] for k in ks if lo <= N[k] <= hi] or [np.nan])) for g, lo, hi in GROUPS}
        res["arms"][name] = dict(n=len(ks), f1_zoom=float(v[:, 0].mean()), iou_zoom=float(v[:, 1].mean()), f1_512=float(v[:, 2].mean()),
                                 f1_1024=float(v[:, 3].mean()), iou_1024=float(v[:, 4].mean()), by_maps=by,
                                 median=float(np.median(v[:, 0])), worst=[(ks[i], float(v[i, 0])) for i in np.argsort(v[:, 0])[:3]])
        print(f"{name:10s} {len(ks):4d} {v[:,0].mean():8.3f} {v[:,1].mean():9.3f} {v[:,2].mean():7.3f} {v[:,3].mean():8.3f} {v[:,4].mean():9.3f}   "
              + "  ".join(f"{g} {by[g]:.3f}" for g, _, _ in GROUPS))
    print()
    for a, b in PAIRS:
        if a not in arms or b not in arms: continue
        ks = sorted(set(arms[a]) & set(arms[b]))
        if len(ks) < 5: continue
        row = {}
        for label, key in (("zoom", "zoom"), ("512", "512"), ("1024", "1024")):
            d = np.array([arms[a][k][key][0] - arms[b][k][key][0] for k in ks]); lo, hi = boot(d)
            row[label] = dict(mean=float(d.mean()), lo=lo, hi=hi, wins=int((d > 0).sum()), losses=int((d < 0).sum()))
        d = np.array([arms[a][k]["zoom"][1] - arms[b][k]["zoom"][1] for k in ks]); lo, hi = boot(d)
        row["iou_zoom"] = dict(mean=float(d.mean()), lo=lo, hi=hi)
        row["by_maps"] = {}
        for g, glo, ghi in GROUPS:
            kk = [k for k in ks if glo <= N[k] <= ghi]
            if len(kk) >= 5:
                d = np.array([arms[a][k]["zoom"][0] - arms[b][k]["zoom"][0] for k in kk]); lo, hi = boot(d)
                row["by_maps"][g] = dict(n=len(kk), mean=float(d.mean()), lo=lo, hi=hi)
        z = row["zoom"]; row["n"] = len(ks); row["verdict"] = verdict(z["mean"], z["lo"], z["hi"])
        res["pairs"][f"{a} - {b}"] = row
        print(f"{a:9s} - {b:6s} n={len(ks):3d}  F1 zoom {z['mean']:+.3f} [{z['lo']:+.3f}, {z['hi']:+.3f}]  {z['wins']} wins {z['losses']} losses"
              f"  | 512 {row['512']['mean']:+.3f} [{row['512']['lo']:+.3f}, {row['512']['hi']:+.3f}]  1024 {row['1024']['mean']:+.3f}"
              f"  IoU {row['iou_zoom']['mean']:+.3f}  -> {row['verdict']}")
        print("            by maps: " + "  ".join(f"{g} {v['mean']:+.3f} [{v['lo']:+.3f}, {v['hi']:+.3f}] (n={v['n']})" for g, v in row["by_maps"].items()))
    res["rows"] = [dict(name=k, N=N[k], **{a: round(arms[a][k]["zoom"][0], 4) for a in arms if k in arms[a]}) for k in sorted(N, key=lambda s: int(s.split("_")[1]))]
    res["count_by_maps"] = {g: sum(lo <= n <= hi for n in N.values()) for g, lo, hi in GROUPS}
    json.dump(res, open(out_path, "w"), indent=1)


if __name__ == "__main__":
    main()
