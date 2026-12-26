"""Collects a gate of sharp_bars.json into one result file from the scorer's table and the polish's own records.

  python3 sharp_collect.py <their_score.py's out.json> <reference arm> <polish results dir> <codes.json> <out.json> <label> [base seconds a picture=754]
The reference arm is the recipe's maps on the same pictures; `sharp` is the polished arm."""
import json, os, sys
import numpy as np
SC, REF, RES, CODES, OUT, LABEL = sys.argv[1:7]; BASE = float(sys.argv[7]) if len(sys.argv) > 7 else 754.0
H = os.path.dirname(os.path.abspath(__file__)); bars = json.load(open(os.path.join(H, "sharp_bars.json"))); sc = json.load(open(SC)); a = sc["arms"]
R = [json.load(open(os.path.join(RES, c["name"] + ".json"))) for c in json.load(open(CODES))]; R = [r for r in R if r.get("x")]
r, s = np.array(a[REF]["per_picture"]), np.array(a["sharp"]["per_picture"]); d = s - r; sec = float(np.mean([x["seconds"] for x in R]))
band = lambda lo, hi: (lambda m: dict(pictures=int(m.sum()), gain=float(d[m].mean()) if m.any() else None, up=int((d[m] > 0).sum()), down=int((d[m] < 0).sum())))((r >= lo) & (r < hi))
arm = lambda n: dict(f1=a[n]["f1"], iou=a[n]["iou"], full_view=a[n]["full"], by_maps=a[n]["by_maps"], per_picture=a[n]["per_picture"])
out = dict(what=LABEL, plan=bars["amended_7"]["plan"], pictures=sc["pictures"], maps=sc["maps"], recipe=arm(REF), sharp=arm("sharp"),
           difference=dict(f1=a["sharp"]["diff"], interval=a["sharp"]["ci"], up=a["sharp"]["up"], down=a["sharp"]["down"], largest_gain=float(d.max()), largest_loss=float(d.min())),
           by_recipe_score={"under 0.5": band(0, 0.5), "0.5 to 0.7": band(0.5, 0.7), "0.7 to 0.85": band(0.7, 0.85), "0.85 and over": band(0.85, 1.01)},
           guard=dict(kept=int(sum(x["kept"] for x in R)), of=len(R), judge_before=float(np.mean([x["judge0"] for x in R])), judge_after=float(np.mean([min(x["judge"], x["judge0"]) for x in R]))),
           exact_box=dict(what="the attractor's exact box, longer side, before and after the polish, for the pictures where it was over 2.5 before (the frame is about 1.5 to 2 wide)", pictures={x["name"]: [round(x["exact_extent0"], 2), round(x["exact_extent"], 2)] for x in R if x["exact_extent0"] > 2.5}),
           seconds_a_picture=sec, cpu_minutes_total=round((BASE + sec) / 60, 1))
if "frozen" in a: out["frozen_method"] = arm("frozen")
out["passed"] = bool(a["sharp"]["ci"][0] > 0 and (a["sharp"]["diff"] >= 0.010 or "new" in LABEL.lower()) and out["cpu_minutes_total"] <= 30)
json.dump(out, open(OUT, "w"), indent=1)
print(LABEL); print(f"recipe {a[REF]['f1']:.3f}  sharp {a['sharp']['f1']:.3f}  difference {a['sharp']['diff']:+.3f} ({a['sharp']['ci'][0]:+.3f} to {a['sharp']['ci'][1]:+.3f})  {a['sharp']['up']} up, {a['sharp']['down']} down  kept {out['guard']['kept']} of {out['guard']['of']}  {out['cpu_minutes_total']} CPU minutes in all  -> {'passed' if out['passed'] else 'NOT passed'}")
for k, v in out["by_recipe_score"].items(): print(f"  recipe {k}: {v['pictures']} pictures, gain {v['gain'] if v['gain'] is None else round(v['gain'], 4)}, {v['up']} up, {v['down']} down")
