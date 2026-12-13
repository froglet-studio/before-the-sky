import json
P = json.load(open("../results/mis_points.json"))
P = sorted(P, key=lambda p: (p["m"] + p["p"], p["p"], p["c"][0]))
mis = [[p["m"], p["p"], p["c"][0] if abs(p["c"][0]) > 1e-15 else 0.0, p["c"][1]] for p in P]
html = open("page.html").read().replace("/*MIS*/[]", json.dumps(mis, separators=(",", ":")))
open("index.html", "w").write(html)
print("index.html", len(html))
