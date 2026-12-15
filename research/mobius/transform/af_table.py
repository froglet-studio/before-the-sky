"""af_heldout/*.refine.json -> af_bench.json: the three arms on the rebuilt benchmark, by count of maps, with the paired gap between the two starts."""
import os, sys, json
import numpy as np
parts = sys.argv[1] if len(sys.argv) > 1 else "af_heldout"; out = sys.argv[2] if len(sys.argv) > 2 else "af_bench.json"
R = [json.load(open(os.path.join(parts, f))) for f in sorted(os.listdir(parts)) if f.endswith(".refine.json")]
def get(r, arm, key, i):
    v = r[arm]; return (v[i] if key == "512" else None) if isinstance(v, list) else v[key][i]
ARMS = ("truth", "signature", "random", "both"); KEYS = ("512", "1024", "2048", "4096", "zoom")
def table(rows):
    t = {a: {k: [float(np.mean([get(r, a, k, i) for r in rows])) if all(get(r, a, k, i) is not None for r in rows) else None for i in (0, 1)] for k in KEYS} for a in ARMS}; return t
def gap(rows, a, b, key="zoom"):
    d = np.array([get(r, a, key, 0) - get(r, b, key, 0) for r in rows]); rng = np.random.default_rng(0); bs = [d[rng.integers(0, len(d), len(d))].mean() for _ in range(4000)]
    return dict(mean=float(d.mean()), lo=float(np.quantile(bs, 0.025)), hi=float(np.quantile(bs, 0.975)), wins=int((d > 0.02).sum()), losses=int((d < -0.02).sum()), n=len(d))
key = "zoom" if all(not isinstance(r["both"], list) for r in R) else "512"
res = dict(n=len(R), evals=R[0]["evals"], all=table(R), by_n={str(n): table([r for r in R if r["n"] == n]) for n in sorted(set(r["n"] for r in R))}, count={str(n): sum(r["n"] == n for r in R) for n in sorted(set(r["n"] for r in R))},
           gap_both_random=gap(R, "both", "random", key), gap_both_signature=gap(R, "both", "signature", key), gap_random_signature=gap(R, "random", "signature", key), gap_both_random_512=gap(R, "both", "random", "512"),
           no_start=sum(r["n_found"] == 0 for r in R), seconds=dict(signature=float(np.median([r.get("seconds_signature", 0) for r in R])), random=float(np.median([r["seconds_random"] for r in R])), both=float(np.median([r["seconds_both"] for r in R]))),
           rows=[dict(n=r["n"], seed=r["seed"], n_found=r["n_found"], **{a: {k: [get(r, a, k, 0), get(r, a, k, 1)] for k in KEYS} for a in ARMS}) for r in R])
json.dump(res, open(out, "w"))
f = lambda v: "  -  " if v is None else f"{v:.3f}"
for name, t in [("all", res["all"])] + [("N=" + n, t) for n, t in res["by_n"].items()]:
    print(name, " | ".join(f"{a}: F1@512 {f(t[a]['512'][0])} IoU {f(t[a]['512'][1])} zoom F1 {f(t[a]['zoom'][0])} IoU {f(t[a]['zoom'][1])}" for a in ARMS))
print("both - random:", res["gap_both_random"], "\nboth - signature:", res["gap_both_signature"], "\nat 512:", res["gap_both_random_512"], "\nno start:", res["no_start"], res["seconds"])
