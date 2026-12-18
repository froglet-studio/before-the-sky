"""The practice pictures' table: every lead scored the authors' way against the frozen method, and the gate of bars.json read.

  python3 practice_table.py <out.json> <score.json> [<score.json> ...]     (their_score.py's files; the first arm of each is the frozen method)
Costs are CPU seconds a picture on one core, read from the runs' own result files where given as name=folder after a `--`."""
import glob, json, os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); BARS = json.load(open(os.path.join(HERE, "bars.json")))
GATE, CAP = 0.04, 30 * 60

def seconds(folder):
    s = []
    for f in sorted(glob.glob(os.path.join(folder, "fdb_*.json"))):
        r = json.load(open(f)); s.append(float(r.get("seconds", 0.0)))
    return float(np.mean(s)) if s else 0.0

if __name__ == "__main__":
    a = sys.argv[1:]; cut = a.index("--") if "--" in a else len(a); out, files, cost = a[0], a[1:cut], dict(x.split("=", 1) for x in a[cut + 1:])
    arms, ref = {}, None
    for f in files:
        d = json.load(open(f))
        for n, r in d["arms"].items():
            if n == "frozen" and ref is not None: assert np.allclose(r["per_picture"], ref["per_picture"]); continue
            if n == "frozen": ref = r
            arms[n] = {k: r[k] for k in ("f1", "iou", "full", "by_maps", "diff", "ci", "up", "down", "short", "per_picture")}
        pics, maps = d["pictures"], d["maps"]
    sec = {n: seconds(p) for n, p in cost.items()}
    if "frozen" in cost: sec["signature"] = float(np.mean([json.load(open(f))["seconds_signature"] for f in glob.glob(os.path.join(cost["frozen"], "fdb_*.json"))]))
    for n, r in arms.items():
        r["passes_gate"] = bool(n != "frozen" and r["diff"] >= GATE and r["ci"][0] > 0)
    res = dict(pictures=pics, maps=maps, gate=BARS["gate_to_the_benchmark"], cap_seconds=CAP, seconds=sec, arms=arms)
    json.dump(res, open(out, "w"), indent=1)
    print(f"{'arm':14s} {'F1':>6s} {'IoU':>6s}  against frozen              gate")
    for n, r in arms.items():
        print(f"{n:14s} {r['f1']:6.3f} {r['iou']:6.3f}  {r['diff']:+.3f} ({r['ci'][0]:+.3f} to {r['ci'][1]:+.3f})  {'PASS' if r['passes_gate'] else '-'}")
    print("seconds a picture:", {n: round(v) for n, v in sec.items()})
