"""Pack the verification's small results into this folder (none of the authors' data).
  python3 verify_pack.py <out dir of verify.py> <codes dir of prep.py> <generator-check .jsonl> ... [old=<cache dir of ../lead_score.py>]
Writes verify_scores.json (F1 and IoU of every view, per arm), gen_check.json, old_scorer.json, and adds the decode
counts to verify_table.json (which verify_table.py must have written here first)."""
import glob, json, os, sys
import numpy as np
H = os.path.dirname(os.path.abspath(__file__)); OUT, CODES = sys.argv[1], sys.argv[2]; rest = sys.argv[3:]
old = next((a[4:] for a in rest if a.startswith("old=")), None); gens = [a for a in rest if not a.startswith("old=")]
gt = json.load(open(f"{CODES}/gt.json")); S = dict(maps=[len(e["maps"]) for e in gt], f1={}, iou={}, views=None)
for f in sorted(glob.glob(f"{OUT}/scores_*.json")):
    arm = os.path.basename(f)[7:-5]; rows = json.load(open(f))
    S["f1"][arm] = [[round(v["f1"], 4) for v in r["views"]] for r in rows]; S["iou"][arm] = [[None if v["iou"] is None else round(v["iou"], 4) for v in r["views"]] for r in rows]
    S["views"] = [[round(v["scale"], 4) for v in r["views"]] for r in rows]
json.dump(S, open(f"{H}/verify_scores.json", "w"), separators=(",", ":"))
json.dump([json.loads(l) for g in gens for l in open(g) if l.strip()], open(f"{H}/gen_check.json", "w"), indent=0)
a, b = json.load(open(f"{CODES}/their_code.json")), json.load(open(f"{CODES}/their_old.json")); det = lambda r: r[0] * r[3] - r[1] * r[2]
pairs = [(x, y) for e, g in zip(a, b) for x, y in zip(e["maps"], g["maps"])]
T = json.load(open(f"{H}/verify_table.json"))
T["decode"] = dict(maps=len(pairs), agree=int(sum(np.allclose(x, y, atol=1e-4) for x, y in pairs)), opposite=int(sum(np.allclose(x[:4], -np.array(y[:4]), atol=1e-4) for x, y in pairs)),
                   old_reflections=int(sum(det(y) < 0 for _, y in pairs)), code_reflections=int(sum(det(x) < 0 for x, _ in pairs)))
json.dump(T, open(f"{H}/verify_table.json", "w"), indent=1)
if old:
    z = lambda arm: np.array([json.load(open(f"{old}/{arm}__fdb_{k}.json"))["score"]["zoom"][0] for k in range(100)])
    rng = np.random.default_rng(1); boot = lambda d: [float(q) for q in np.quantile(d[rng.integers(0, len(d), (20000, len(d)))].mean(1), [0.025, 0.975])]
    th, fx, orn, o = z("their"), z("their_fix"), z("ours_rn"), z("ours"); d = orn - fx; lo, hi = boot(d); d2 = o - fx; lo2, hi2 = boot(d2)
    json.dump(dict(their=float(th.mean()), their_fix=float(fx.mean()), ours_rn=float(orn.mean()), ours=float(o.mean()), evol=float(z("evol").mean()), diff=float(d.mean()), lo=lo, hi=hi, wins=int((d > 0).sum()),
                   diff_frame=float(d2.mean()), lo_frame=lo2, hi_frame=hi2, wins_frame=int((d2 > 0).sum())), open(f"{H}/old_scorer.json", "w"), indent=1)
print("packed")
