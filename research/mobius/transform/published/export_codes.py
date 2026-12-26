"""Write the codes the lead's second arm reads, from the published files (none of these outputs go in this repository).
  python3 export_codes.py <data dir> <out dir>
gt_codes.json      true codes: name, N, maps [a,b,c,d,e,f] (x' = a x + b y + e, y' = c x + d y + f), p (their ifs_p), window [x0, y0, side]
                   (the picture's window in the code's plane: cloud box, longer side 75%), 5 decimals
their_codes.json   their method's codes (opt/ours/*.pth, decoded by pub.rows_theirs), window = their own cloud's box (their frame), 5 decimals
evol_codes.json, cuckoo_codes.json, nr_codes.json   their baselines (opt/evol_pcov, cuckoo, neural_regression), their own frame, p if stored, 6 decimals;
                   maps with largest singular value >= 1 are kept in the file (dropped when drawn)"""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import pub
D, OUT = sys.argv[1], sys.argv[2]; os.makedirs(OUT, exist_ok=True)
def R(v, d): return [round(float(x), d) for x in v]
gt, th = [], []
for k in pub.K_ALL:
    r, p = pub.rows_gt(D, k); w = pub.window(pub.to_maps(r)); gt.append(dict(name=f"fdb_{k}", N=len(r), maps=[R(x, 5) for x in r], p=R(p, 5), window=R(w, 5)))
    t = pub.rows_theirs(D, k); w2 = pub.window(pub.to_maps(t)); th.append(dict(name=f"fdb_{k}", N=len(t), maps=[R(x, 5) for x in t], window=R(w2, 5)))
json.dump(gt, open(f"{OUT}/gt_codes.json", "w"), separators=(',', ':')); json.dump(th, open(f"{OUT}/their_codes.json", "w"), separators=(',', ':'))
for src, name in (("evol_pcov", "evol"), ("cuckoo", "cuckoo"), ("neural_regression", "nr")):
    out = []
    for k in pub.K_ALL:
        c = json.load(open(f"{D}/opt/{src}/fdb_{k}.json")); M = np.array(c["ifs_m"]); t = np.array(c["ifs_t"]); rows = [[*M[i].ravel(), *t[i]] for i in range(len(M))]
        m = pub.to_maps(rows); e = dict(name=f"fdb_{k}", N=len(rows), maps=[R(x, 6) for x in rows], window=R(pub.window(m), 6) if m else None)
        if "ifs_p" in c: e["p"] = R(c["ifs_p"], 6)
        out.append(e)
    json.dump(out, open(f"{OUT}/{name}_codes.json", "w"), separators=(',', ':'))
print("wrote", OUT)
