"""Small per-picture results of the one benchmark run, for the repository (no map of theirs, no picture of theirs).

  python3 bench_collect.py <the verification's image dir> <gt_codes.json> <the frozen method's run folder> <work dir> [arm=lead2] [prefix=bench]
Writes bench_scores.json (per-picture mean F1 over the seven views for their maps, the frozen method and the recipe; CPU seconds a picture)
and copies the work dir's table.json to bench_table.json and the recipe's maps to bench_codes.json (our maps, as [a, b, c, d, e, f] rows)."""
import glob, json, os, shutil, sys
import numpy as np
IMG, GT, RUNS, W = sys.argv[1:5]; ARM = sys.argv[5] if len(sys.argv) > 5 else "lead2"; PRE = sys.argv[6] if len(sys.argv) > 6 else "bench"; H = os.path.dirname(os.path.abspath(__file__))
F = lambda arm: [float(np.mean([v["f1"] for v in r["views"]])) for r in json.load(open(f"{IMG}/scores_{arm}.json"))]
sec = lambda d, k="seconds": float(np.mean([json.load(open(f))[k] for f in glob.glob(os.path.join(d, "fdb_*.json"))]))
res = dict(maps=[len(e["maps"]) for e in json.load(open(GT))], f1={a: F(a) for a in dict.fromkeys(("their_code", "ours", "lead2", ARM))},
           seconds=dict(frozen_method=sec(RUNS), first_pass=sec(os.path.join(W, "pol")), second_pass=sec(os.path.join(W, "fine"))))
json.dump(res, open(os.path.join(H, PRE + "_scores.json"), "w")); shutil.copy(os.path.join(W, "table.json"), os.path.join(H, PRE + "_table.json")); shutil.copy(os.path.join(W, ARM + "_codes.json"), os.path.join(H, PRE + "_codes.json"))
print({k: round(v, 1) for k, v in res["seconds"].items()}, {a: round(float(np.mean(v)), 4) for a, v in res["f1"].items()})
