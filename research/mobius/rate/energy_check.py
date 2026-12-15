"""A prediction tested on data measured two days earlier (results/deep_corr_green*.json, 387 points).

Heuristic: the decorations of size r^(1/d) around each small copy change the picture G/|delta|^gamma by about
r^gamma on a disc of radius r^(1/d), so they add about r^(gamma + 1/d) to the L2 deviation, with
gamma = p ln d / ln|rho0|.  After the logarithm is removed, amplitude/r should therefore stay flat when
gamma + 1/d >= 1 (always so for d = 2, because |rho0| <= d^(2p)) and grow like r^-(1 - gamma - 1/d) otherwise.
Bar set before looking: pooled Spearman(e, fitted exponent) over d = 3 and 4 above 0.4, e = 1 - gamma - 1/d."""
import json, math, numpy as np
from scipy.stats import spearmanr

out = {}; pool = []
for deg, suf in ((2, ""), (3, "_d3"), (4, "_d4")):
    C = json.load(open(f"../results/deep_corr_green{suf}.json"))
    R = json.load(open(f"../results/deep_rate_green{suf}.json"))
    rows = []
    for c, r in zip(C, R):
        f, jf = c.get("corrected_fit"), r.get("julia_fit")
        if not f or not jf: continue
        g = r["p"] * math.log(deg) / math.log(abs(complex(*r["rho"])))
        rows.append((1 - g - 1 / deg, f["growth"], np.polyfit(f["L"], np.log(f["a"]), 1)[0],
                     np.polyfit(jf["L"], np.log(jf["a"]), 1)[0]))
    e, gr, pw, jpw = np.array(rows).T
    pos = e > 0
    o = dict(n=len(e), predicted_to_grow=int(pos.sum()), max_e=float(e.max()))
    if pos.sum() >= 3:
        o.update(median_growth_grow=float(np.median(gr[pos])), median_growth_flat=float(np.median(gr[~pos])),
                 not_flat_grow=float(np.mean(abs(gr[pos]) > 0.15)), not_flat_flat=float(np.mean(abs(gr[~pos]) > 0.15)),
                 median_exponent_grow=float(np.median(pw[pos])), median_e_grow=float(np.median(e[pos])),
                 median_exponent_flat=float(np.median(pw[~pos])),
                 spearman=float(spearmanr(e, pw)[0]), spearman_julia=float(spearmanr(e, jpw)[0]))
        pool += [(a, b) for a, b in zip(e, pw)]
    else:
        o.update(median_growth=float(np.median(gr)), not_flat=float(np.mean(abs(gr) > 0.15)))
    out[str(deg)] = o
    print(deg, o)
pe, pp = np.array(pool).T
out["pooled_spearman_d3_d4"] = float(spearmanr(pe, pp)[0]); out["bar"] = 0.4
out["bar_met"] = bool(out["pooled_spearman_d3_d4"] > 0.4)
print("pooled Spearman d = 3, 4:", round(out["pooled_spearman_d3_d4"], 3), "bar 0.4:", "met" if out["bar_met"] else "missed")
json.dump(out, open("energy_check.json", "w"), indent=1)
