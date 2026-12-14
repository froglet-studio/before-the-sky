import json, math
R = json.load(open("results.json")); R3 = json.load(open("second_run.json")); I = json.load(open("inversion.json")); IR = json.load(open("inv_refine.json"))
out = dict(kmin=5, du=math.log(2) / 16, nt=128, items=[])
for k, v in R.items():
    v = dict(v); v["f1_b"] = R3[k]; v["amp_q"] = [[round(a, 3), round(b, 3), round(c, 2)] for a, b, c in v["amp_q"]]
    v["amp_A"] = [[round(x, 2) for x in row] for row in v["amp_A"]]; v["amp_B"] = [[round(x, 2) for x in row] for row in v["amp_B"]]
    out["items"].append(v)
ap = I["Apollonian gasket"]
for r, f in zip(ap["rows"], IR): r["refined"] = f
out["inv"] = ap
s = open("page.html").read().replace("/*DATA*/null", json.dumps(out, separators=(",", ":")))
open("index.html", "w").write(s); print(len(s))
