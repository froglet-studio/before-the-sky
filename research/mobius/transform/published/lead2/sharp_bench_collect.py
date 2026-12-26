"""Small per-picture results of the one benchmark run of the gradient polish (bench_sharp.sh), for the repository:
our maps and our numbers only (no map of theirs, no picture of theirs), and the verdict by the rule of sharp_bars.json.

  JUDGE_SO=<judge_draw.so> python3 sharp_bench_collect.py <the verification's image dir> <gt_codes.json> <bench_sharp.sh's work dir> [their decoded codes.json, for the box count] [the second scorer's cache]
The second scorer is ../lead_score.py (shares no code with the authors'); run it first with the arm  sharp_rn=<work dir>/sharp_codes.json:renorm  into the cache that holds lead2png_rn and their_fix.
Writes sharp_bench.json and copies the run's maps to sharp_bench_codes.json ([a, b, c, d, e, f] rows)."""
import ctypes as c, glob, json, os, shutil, sys
import numpy as np
IMG, GT, W = sys.argv[1:4]; THEIRS = sys.argv[4] if len(sys.argv) > 4 else None; CACHE = sys.argv[5] if len(sys.argv) > 5 else None; H = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, H)
gt = json.load(open(GT)); N = np.array([len(e["maps"]) for e in gt]); T = json.load(open(os.path.join(W, "table.json")))
views = lambda arm: np.array([[v["f1"] for v in r["views"]] for r in json.load(open(f"{IMG}/scores_{arm}.json"))])
V = {a: views(a) for a in ("their_code", "lead2png", "sharp")}; F = {a: v.mean(1) for a, v in V.items()}; R = [json.load(open(f)) for f in glob.glob(os.path.join(W, "sharp", "fdb_*.json"))]
rng = np.random.default_rng(1); boot = lambda d: [float(q) for q in np.quantile(d[rng.integers(0, len(d), (20000, len(d)))].mean(1), [0.025, 0.975])]

def shape(a, b):
    """Picture by picture, arm a against arm b."""
    d = F[a] - F[b]; both = np.minimum(F[a], F[b]) >= 0.7; m = (F[a] + F[b]) / 2
    band = lambda s: dict(pictures=int(s.sum()), difference=float(d[s].mean()) if s.any() else None, ahead=int((d[s] > 0).sum()))
    firm = {str(e): dict(ahead_by_more=int((d > e).sum()), behind_by_more=int((d < -e).sum()), within=int((np.abs(d) <= e).sum())) for e in (0.002, 0.005, 0.01, 0.02)}
    return dict(ahead=int((d > 0).sum()), behind=int((d < 0).sum()), median=float(np.median(d)), by_margin=firm, by_maps={g: dict(pictures=int(m.sum()), ahead=int((d[m] > 0).sum())) for g, m in (("3-4", N <= 4), ("5-6", (N >= 5) & (N <= 6)), ("7-10", N >= 7))}, within_0_05=int((np.abs(d) <= 0.05).sum()), ahead_by_over_0_1=int((d > 0.1).sum()), behind_by_over_0_1=int((d < -0.1).sum()),
                where_both_score_at_least_0_7=dict(band(both), interval=boot(d[both]) if both.sum() > 1 else None),
                where_arm_b_scores={"at least 0.7": dict(band(F[b] >= 0.7), interval=boot(d[F[b] >= 0.7])), "at least 0.85": dict(band(F[b] >= 0.85), interval=boot(d[F[b] >= 0.85]))},
                by_mean_of_the_two={"under 0.5": band(m < 0.5), "0.5 to 0.7": band((m >= 0.5) & (m < 0.7)), "0.7 to 0.8": band((m >= 0.7) & (m < 0.8)), "0.8 to 0.9": band((m >= 0.8) & (m < 0.9)), "0.9 and over": band(m >= 0.9)},
                by_view=dict(full=float((V[a][:, 0] - V[b][:, 0]).mean()), zoom_1_2=float((V[a][:, 1:3] - V[b][:, 1:3]).mean()), zoom_2_4=float((V[a][:, 3:5] - V[b][:, 3:5]).mean()), zoom_4_8=float((V[a][:, 5:7] - V[b][:, 5:7]).mean())))

def boxes(maps_of):
    """For each picture: the attractor's exact box over the box a benchmark first batch samples (mean of 4 batches), and how far that sampled box moves between batches."""
    import sharp as S
    lib = S.judge_lib(); P = c.POINTER; e4 = np.zeros(4); who = (c.c_int * 4)(); when = (c.c_int * 4)(); out = []
    for k in range(len(gt)):
        M = np.ascontiguousarray(np.array(maps_of(k), float).reshape(-1, 6)); b = S.exact_box(M); smp = []
        for s in range(4): lib.box_walk(M.ctypes.data_as(P(c.c_double)), len(M), 25000, 8800 + 31 * s + k, e4.ctypes.data_as(P(c.c_double)), who, when); smp.append(max(e4[1] - e4[0], e4[3] - e4[2]))
        out.append((max(b[1] - b[0], b[3] - b[2]) / np.mean(smp) if b is not None else float("nan"), max(smp) / min(smp) - 1))
    o = np.array(out); return dict(exact_over_1_02_times_sampled=int((o[:, 0] > 1.02).sum()), over_1_2_times=int((o[:, 0] > 1.2).sum()), sampled_box_moves_over_half_a_percent=int((o[:, 1] > 0.005).sum()), over_2_percent=int((o[:, 1] > 0.02).sum())), o

codes = json.load(open(os.path.join(W, "sharp_codes.json"))); bx = {}; ob = None
if os.path.exists(os.path.join(W, "sharp_codes.json")):
    bx["sharp"], ob = boxes(lambda k: codes[k]["maps"]); rec = json.load(open(os.path.join(H, "bench_png_codes.json"))); bx["recipe"], orc = boxes(lambda k: rec[k]["maps"]); bx["true"], _ = boxes(lambda k: gt[k]["maps"])
    if THEIRS:
        th = json.load(open(THEIRS)); bx["published"], _ = boxes(lambda k: th[k]["maps"])
second = None
if CACHE and os.path.exists(os.path.join(CACHE, "sharp_rn__fdb_0.json")):
    Z = lambda arm: np.array([json.load(open(os.path.join(CACHE, f"{arm}__fdb_{k}.json")))["score"]["zoom"][0] for k in range(len(gt))]); zs, zr, zt = Z("sharp_rn"), Z("lead2png_rn"), Z("their_fix")
    second = dict(scorer="../lead_score.py (strict F1 with zoom, every method placed by its own cloud's box; shares no code with the authors')", sharp=float(zs.mean()), recipe=float(zr.mean()), their_maps=float(zt.mean()),
                  against_their_maps=dict(diff=float((zs - zt).mean()), ci=boot(zs - zt), ahead=int((zs > zt).sum()), behind=int((zs < zt).sum())), against_the_recipe=dict(diff=float((zs - zr).mean()), ci=boot(zs - zr), up=int((zs > zr).sum()), down=int((zs < zr).sum())))
sv, sr = shape("sharp", "their_code"), shape("sharp", "lead2png"); n = len(gt); a = sv["ahead"]
rule = "clearly ahead picture by picture" if a >= 0.61 * n else "ahead picture by picture" if a > 0.5 * n else "level picture by picture" if a >= 0.4 * n else "behind picture by picture"
P = T["pairs"]; pv = P["sharp - their_code"]; res = dict(
    what="The one benchmark run of the gradient polish (sharp_bars.json, amended_7), from the recipe's results on the authors' picture files; the verification's renderer, view draw and scorer as for every earlier arm.",
    maps=N.tolist(), f1={k: [round(float(x), 4) for x in v] for k, v in (("their_maps", F["their_code"]), ("recipe", F["lead2png"]), ("sharp", F["sharp"]))},
    arms={k: T["arms"][a_] for k, a_ in (("their_maps", "their_code"), ("recipe", "lead2png"), ("sharp", "sharp"))}, against_their_maps=pv, against_the_recipe=P["sharp - lead2png"], recipe_against_their_maps=P["lead2png - their_code"],
    second_scorer=second, picture_by_picture=dict(against_their_maps=sv, against_the_recipe=sr, recipe_against_their_maps=shape("lead2png", "their_code")), boxes=bx,
    guard=dict(kept=int(sum(r["kept"] for r in R)), of=len(R)), seconds_a_picture=float(np.mean([r["seconds"] for r in R])), cpu_minutes_total=round((728.2 + float(np.mean([r["seconds"] for r in R]))) / 60, 1),
    verdict=dict(mean="ahead in the mean" if pv["ci"][0] > 0 else "not ahead in the mean", pictures=rule,
                 how_firm=f"{sv['ahead']} of {n} by the count the rule names; {sv['by_margin']['0.002']['ahead_by_more']} ahead and {sv['by_margin']['0.002']['behind_by_more']} behind by more than 0.002, {sv['by_margin']['0.002']['within']} closer than that"
                          + (f"; the second scorer counts {second['against_their_maps']['ahead']} ahead and {second['against_their_maps']['behind']} behind" if second else ""), rule="mean: the paired 95% interval against their maps above zero; pictures: ahead on more than half, clearly at 61 of 100 or more, level from 40 to 60, behind under 40"))
json.dump(res, open(os.path.join(H, "sharp_bench.json"), "w"), indent=1); shutil.copy(os.path.join(W, "sharp_codes.json"), os.path.join(H, "sharp_bench_codes.json"))
print(f"sharp {F['sharp'].mean():.4f}  recipe {F['lead2png'].mean():.4f}  their maps {F['their_code'].mean():.4f}")
print(f"against their maps {pv['diff']:+.3f} ({pv['ci'][0]:+.3f} to {pv['ci'][1]:+.3f}); ahead on {sv['ahead']}, behind on {sv['behind']}, median {sv['median']:+.4f}; where both >= 0.7: {sv['where_both_score_at_least_0_7']}")
print(f"against the recipe {P['sharp - lead2png']['diff']:+.3f} ({P['sharp - lead2png']['ci'][0]:+.3f} to {P['sharp - lead2png']['ci'][1]:+.3f}); up {sr['ahead']}, down {sr['behind']}")
print("by mean of the two:", {k: (v["pictures"], None if v["difference"] is None else round(v["difference"], 4), v["ahead"]) for k, v in sv["by_mean_of_the_two"].items()}); print("by view:", {k: round(v, 4) for k, v in sv["by_view"].items()})
print("where their maps score at least 0.7 / 0.85:", sv["where_arm_b_scores"]); print("second scorer:", second)
print("boxes:", bx); print("how firm:", res["verdict"]["how_firm"]); print("short views:", [(r["name"], sum(v["points"] < 50000000 for v in r["views"])) for r in json.load(open(f"{IMG}/scores_sharp.json")) if any(v["points"] < 50000000 for v in r["views"])])
print("verdict:", res["verdict"]["mean"], "/", rule, "| kept", res["guard"], "| CPU minutes", res["cpu_minutes_total"])
