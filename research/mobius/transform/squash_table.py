"""Everything the page's squash section needs, in one file: squash.json.

Reads random_parts_v3/ (written by `python3 random_ifs.py random_parts_v3 random_ifs_v3.json affine:40 sim:20 style3:8 style10:8`; not committed,
the pictures are in it), random_ifs.json (the earlier method on the same pictures), classics_v3.json (run_all.py 5 on this version, trimmed),
results.json and second_run.json (the earlier version's two runs on the classics) and collect.json (collect.py)."""
import json, glob, math, numpy as np
P = {}
for f in sorted(glob.glob("random_parts_v3/*.json")): r = json.load(open(f)); P[(r["kind"], r["i"])] = r
OLD = {(r["kind"], r["i"]): r for r in json.load(open("random_ifs.json"))}
m = lambda v: float(np.mean(v)) if len(v) else None
def row(label, keys, old=False):
    x = [P[k] for k in keys if k in P]
    if not x: return None
    r = dict(label=label, n=len(x), match=m([a["f1"] for a in x]), n95=sum(a["f1"] >= 0.95 for a in x), f1=m([a["strict_f1"] for a in x]), iou=m([a["iou"] for a in x]), exact=sum(a["n_found"] == a["n_true"] for a in x),
             sec=float(np.median([a["seconds"] for a in x])), f1_median=float(np.median([a["strict_f1"] for a in x])))
    if old: o = [OLD[k] for k in keys if k in OLD and k in P]; r["old_f1"] = m([a["strict_f1"] for a in o]); r["old_iou"] = m([a["iou"] for a in o]); r["old_n"] = len(o)
    return r
def keys(kind, a, b): return [(kind, i) for i in range(a, b)]
def mumax(r): return max((s[0] - s[1]) / (s[0] + s[1]) for s in r["singular"])
aff = [k for k in keys("affine", 0, 40) if k in P]
rows = [row("Squash maps, all 40", keys("affine", 0, 40)), row("  the 20 the old method saw", keys("affine", 0, 20), old=True), row("  20 new", keys("affine", 20, 40)),
        row("  dimension under 1.4", [k for k in aff if P[k]["dim"] < 1.4]), row("  dimension 1.4 to 2", [k for k in aff if 1.4 <= P[k]["dim"] < 2]), row("  dimension over 2", [k for k in aff if P[k]["dim"] >= 2]),
        row("  two maps", [k for k in aff if P[k]["n_true"] == 2]), row("  strongest squash under 0.2", [k for k in aff if mumax(P[k]) < 0.2]), row("  strongest squash 0.2 and over", [k for k in aff if mumax(P[k]) >= 0.2]),
        row("Zoom-and-turn maps, the first 20", keys("sim", 0, 20), old=True),
        row("Harder: published-style sampler, 3 maps", keys("style3", 0, 8)), row("Harder: published-style sampler, 10 maps", keys("style10", 0, 8))]
rows = [r for r in rows if r]
def eig(q, A, B):
    L = np.array([[(A + B).real, (B - A).imag], [(A + B).imag, (A - B).real]]); w, V = np.linalg.eig(L)
    if abs(w.imag).max() < 1e-9:
        o = np.argsort(-abs(w.real)); return dict(kind="real", zoom=[float(w.real[i]) for i in o], dir=[float(math.degrees(math.atan2(V[1, i].real, V[0, i].real)) % 180) for i in o])
    e = V[:, 0]; S = np.c_[e.real, e.imag]; sv = np.linalg.svd(S, compute_uv=False); return dict(kind="complex", zoom=float(abs(w[0])), turn=float(abs(math.degrees(np.angle(w[0])))), shear=float(sv[0] / sv[1]))
def example(key, tag):
    r = P[key]; tr = [(complex(t[0], t[1]), complex(t[2], t[3]), complex(t[4], t[5])) for t in r["truth"]]; fo = [(complex(*f["q"]), complex(*f["A"]), complex(*f["B"])) for f in r["found"]]; side = 1.0
    maps = []
    for t in tr:
        j = min(range(len(fo)), key=lambda j: abs(fo[j][0] - t[0]) + abs(fo[j][1] - t[1]) + abs(fo[j][2] - t[2])) if fo else None
        d = None if j is None else abs(fo[j][0] - t[0]) + abs(fo[j][1] - t[1]) + abs(fo[j][2] - t[2])
        maps.append(dict(q=[t[0].real, t[0].imag], eig=eig(*t), found=None if j is None or d > 0.15 else dict(q=[fo[j][0].real, fo[j][0].imag], eig=eig(*fo[j]), mu=abs(min(fo[j][1:], key=abs) / max(fo[j][1:], key=abs))), mu=abs(min(t[1:], key=abs) / max(t[1:], key=abs))))
    return dict(tag=tag, kind=key[0], i=key[1], n_true=r["n_true"], n_found=r["n_found"], f1=r["f1"], strict_f1=r["strict_f1"], iou=r["iou"], dim=r["dim"], seconds=r["seconds"], orig=r["orig_png"], inv=r["inv_png"], maps=maps)
ex = []
if aff:
    s = sorted(aff, key=lambda k: P[k]["strict_f1"]); exact = [k for k in aff if P[k]["n_found"] == P[k]["n_true"] and P[k]["n_true"] >= 3 and 1.3 <= P[k]["dim"] < 2.1]
    best = max(exact or aff, key=lambda k: P[k]["strict_f1"]); ex = [example(best, "A good one"), example(s[len(s) // 2], "The middle one"), example(s[0], "The worst")]
    two = [k for k in aff if P[k]["n_true"] == 2]
    if two: ex.append(example(max(two, key=lambda k: P[k]["strict_f1"]), "A two-map set"))
for kind, tag in (("style3", "Harder group, 3 maps"), ("style10", "Harder group, 10 maps")):
    ks = [k for k in keys(kind, 0, 8) if k in P]
    if ks: s = sorted(ks, key=lambda k: P[k]["strict_f1"]); ex.append(example(s[len(s) // 2], tag + ", the middle one"))
C3 = json.load(open("classics_v3.json")); C2 = json.load(open("results.json")); C2b = json.load(open("second_run.json"))
classics = [dict(name=k, new=v["f1"], old=C2[k]["f1"], old2=C2b[k], maps=len(v["maps"]), seconds=v["seconds"], squash=max([abs(complex(*mm["mu"])) for mm in v["maps"]] or [0])) for k, v in C3.items()]
per = [dict(kind=k[0], i=k[1], n=r["n_true"], found=r["n_found"], f1=r["strict_f1"], iou=r["iou"], match=r["f1"], dim=r["dim"], mu=mumax(r), s1=max(s[0] for s in r["singular"]), s2=min(s[1] for s in r["singular"]), sec=r["seconds"],
            old=OLD[k]["strict_f1"] if k in OLD else None) for k, r in sorted(P.items())]
md = lambda v: float(np.median(v)) if len(v) else None
cost = dict(sig=md([P[k]["seconds_signature"] for k in aff]), fit=md([P[k]["seconds_fit"] for k in aff]), total=md([P[k]["seconds"] for k in aff]), worst=max([P[k]["seconds"] for k in aff] or [0]),
            old=md([OLD[k]["seconds"] for k in aff if k in OLD]))
json.dump(dict(theory=json.load(open("collect.json")), rows=rows, examples=ex, classics=classics, per=per, n=len(P), n_mu=64, cost=cost), open("squash.json", "w"), separators=(",", ":"))
for r in rows: print(r["label"].ljust(44), r["n"], "F1 %.3f" % r["f1"], "IoU %.3f" % r["iou"], "match %.3f" % r["match"], "exact", r["exact"], "sec %.0f" % r["sec"], ("old F1 %.3f" % r["old_f1"]) if "old_f1" in r else "")
