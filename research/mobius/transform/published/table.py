"""Step 6: the tables, the paired difference with a 95% bootstrap interval, the bars.   python3 table.py <scores json> <calibration json> <out json>"""
import sys, json
import numpy as np
S = json.load(open(sys.argv[1])); C = json.load(open(sys.argv[2]))
ARMS = ("ceiling", "theirs", "evol", "ours", "ours_renorm"); KEYS = ("512", "1024", "2048", "4096", "zoom")
def means(rows):
    return {a: {k: [round(float(np.mean([r[a][k][i] for r in rows if r.get(a)])), 4) for i in (0, 1)] for k in KEYS} for a in ARMS if any(r.get(a) for r in rows)}
def boot(d, n=10000, seed=1):
    rng = np.random.default_rng(seed); i = rng.integers(0, len(d), (n, len(d))); m = d[i].mean(1); return [float(np.percentile(m, 2.5)), float(np.percentile(m, 97.5))]
groups = {"all": S, "N 3-4": [r for r in S if r["N"] <= 4], "N 5-6": [r for r in S if 5 <= r["N"] <= 6], "N 7-10": [r for r in S if r["N"] >= 7]}
for n in range(3, 11): groups[f"N={n}"] = [r for r in S if r["N"] == n]
out = dict(count=len(S), groups={g: dict(n=len(rs), means=means(rs)) for g, rs in groups.items()})
pd = {}
for g, rs in groups.items():
    for k in ("zoom", "1024"):
        for i, m in ((0, "F1"), (1, "IoU")):
            d = np.array([r["ours"][k][i] - r["theirs"][k][i] for r in rs]); pd[f"{g} {m} {k}"] = dict(mean=round(float(d.mean()), 4), ci95=[round(x, 4) for x in boot(d)], wins=int((d > 0).sum()), losses=int((d < 0).sum()))
out["paired_ours_minus_theirs"] = pd
pr = {}
for g, rs in groups.items():
    for i, m in ((0, "F1"), (1, "IoU")):
        d = np.array([r["ours_renorm"]["zoom"][i] - r["theirs"]["zoom"][i] for r in rs]); pr[f"{g} {m} zoom"] = dict(mean=round(float(d.mean()), 4), ci95=[round(x, 4) for x in boot(d)], wins=int((d > 0).sum()), losses=int((d < 0).sum()))
out["paired_ours_renorm_minus_theirs"] = pr
d = pd["all F1 zoom"]; lo, hi = d["ci95"]
out["bars"] = dict(win=lo > 0, level=(lo <= 0 <= hi) and abs(d["mean"]) <= 0.03, behind=hi < 0, stretch=d["mean"] >= 0.05,
                   scorer_check=dict(theirs_F1_zoom=out["groups"]["all"]["means"]["theirs"]["zoom"][0], theirs_IoU_zoom=out["groups"]["all"]["means"]["theirs"]["zoom"][1], published=[0.691, 0.572]))
out["calibration"] = {k: C[k] for k in ("median_f1", "mean_f1", "min_f1", "bar", "passed")}
out["no_signature_map"] = [r["name"] for r in S if r.get("start") == "random"]
out["seconds_mean"] = round(float(np.mean([r["seconds"] for r in S])), 1)
json.dump(out, open(sys.argv[3], "w"), indent=1)
a = out["groups"]["all"]["means"]
for arm in a: print(f"{arm:12s}", " ".join(f"{k}: {a[arm][k][0]:.3f}/{a[arm][k][1]:.3f}" for k in KEYS))
print("paired F1 zoom", d, "bars", out["bars"]); print("renorm paired", pr["all F1 zoom"], pr["all IoU zoom"])
for g in ("N 3-4", "N 5-6", "N 7-10"): print(g, groups[g] and len(groups[g]), {a: out["groups"][g]["means"][a]["zoom"] for a in ("theirs", "ours", "ours_renorm")}, pd[g + " F1 zoom"], pr[g + " F1 zoom"])
