"""How well the authors' picture files match our drawings of the same true codes (the stand-in input of 18 December), a picture at 1,024 pixels.
  python3 png_match.py <gt_codes.json> <folder of the authors' fdb_K.png> <out.json>"""
import json, os, sys
import numpy as np
import lead2 as M
codes = json.load(open(sys.argv[1])); D = sys.argv[2]; rows = []
for c in codes:
    os.environ.pop("LEAD2_PICTURES", None); k, a = M.picture(c); os.environ["LEAD2_PICTURES"] = D; k, b = M.picture(c); x, y = a.any[2], b.any[2]
    tp = float((x & y).sum()); rows.append(dict(name=c["name"], N=c["N"], f1=2 * tp / float(x.sum() + y.sum()), iou=tp / float((x | y).sum()), on_ours=float(x.mean()), on_theirs=float(y.mean())))
f = np.array([r["f1"] for r in rows]); res = dict(mean_f1=float(f.mean()), median_f1=float(np.median(f)), min_f1=float(f.min()), mean_iou=float(np.mean([r["iou"] for r in rows])),
                                                  on_ours=float(np.mean([r["on_ours"] for r in rows])), on_theirs=float(np.mean([r["on_theirs"] for r in rows])), rows=rows)
json.dump(res, open(sys.argv[3], "w")); print({k: round(v, 4) for k, v in res.items() if k != "rows"})
