"""Table for lead_soft.py:  python3 lead_soft_table.py <cache dir or lead_soft_scores.json> <out.json> [base arm for paired differences]"""
import sys, json, glob, os
import numpy as np
import lead_table as LT

V = ["g1024", "g512", "g256", "g128", "t1", "t2", "t4", "d1", "d2"]
import lead_pack
d = lead_pack.load(sys.argv[1])["arms"]
base = sys.argv[3] if len(sys.argv) > 3 else "their"; out = dict(variants=V, f1={}, iou={}, diff={}, published=LT.PUBLISHED)
print(f"{'F1':12s} n   " + " ".join(f"{v:>6s}" for v in V))
for a in sorted(d):
    out["f1"][a] = [float(np.mean([x[v][0] for x in d[a].values()])) for v in V]; out["iou"][a] = [None if d[a][next(iter(d[a]))][v][1] is None else float(np.mean([x[v][1] for x in d[a].values()])) for v in V]
    print(f"{a:12s} {len(d[a]):3d} " + " ".join(f"{x:6.3f}" for x in out["f1"][a]))
print("IoU")
for a in sorted(d): print(f"{a:12s}     " + " ".join("      " if x is None else f"{x:6.3f}" for x in out["iou"][a]))
for a in sorted(d):
    if a in (base, "ceiling") or base not in d: continue
    ks = sorted(set(d[a]) & set(d[base])); row = []
    for v in V:
        x = np.array([d[a][k][v][0] - d[base][k][v][0] for k in ks]); lo, hi = LT.boot(x); row.append(dict(mean=float(x.mean()), lo=lo, hi=hi, wins=int((x > 0).sum())))
    out["diff"][f"{a} - {base}"] = row
    print(f"{a} - {base} (n={len(ks)}): " + "  ".join(f"{v} {r['mean']:+.3f} [{r['lo']:+.3f},{r['hi']:+.3f}]" for v, r in zip(V, row)))
json.dump(out, open(sys.argv[2], "w"), indent=1)
