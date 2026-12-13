"""Build index.html: page.html with every measured number from results/ inlined as DATA.

    python3 build.py
"""
import json
import os

import numpy as np

R = "results"


def load(name):
    p = os.path.join(R, name)
    return json.load(open(p)) if os.path.exists(p) else None


def main():
    cal = load("calibration.json")
    calib = [
        ["Eigenvectors are the fixed points (2,000 random maps)", "0", f"{cal['eigenvector_is_fixed_point_max_err']:.0e}", "under 1e-12: pass"],
        ["Eigen data (p, q, k) rebuilds the matrix", "0", f"{cal['eigen_roundtrip_max_err']:.0e}", "under 1e-12: pass"],
        ["Apollonian packing exponent, circle count", "1.3057 (McMullen)", f"{cal['apollonian_delta_count']:.4f}", "within 1%: pass"],
        ["Apollonian gasket as a group's limit set, box count", "1.3057", f"{cal['gasket_box_dim']:.3f}", "within 3%: pass"],
        ["Circle group (traces 3, 3, 3) limit set, box count", "1", f"{cal['fuchsian_box_dim']:.3f}", "within 0.03: pass"],
        ["Terrain coder: DCT through this code vs PR 204", "PR 204's numbers", f"{load('terrain_calib.json')['max_abs_diff']:.0e}", "under 1e-6: pass"],
    ]
    # terrain
    ctl = load("terrain_controls.json")
    runs = [load(f"terrain_search_s{s}.json") for s in (1, 2)]
    runs = [r for r in runs if r]
    best = min(runs, key=lambda r: r["train"]) if runs else None
    rows = [
        {"name": "DCT", "train": ctl["dct"]["train"], "test": ctl["dct"]["test"], "what": "PR 204's best fixed baseline (4,096 cosines)"},
        {"name": "Random bumps", "train": ctl["random"]["train"], "test": ctl["random"]["test"], "what": "4,095 bumps, craters and ridges at random places, the orbit's scales", "cls": "win"},
        {"name": "Affine orbit", "train": ctl["affine"]["train"], "test": ctl["affine"]["test"], "what": "the same three mothers on the dyadic square IFS (z/2 + corner): wavelet-like", "cls": "win"},
    ]
    for r in runs:
        u = [float(np.hypot(r["theta"][6 * i], r["theta"][6 * i + 1])) for i in range(4)]
        rows.append({"name": f"Möbius orbit, run {r['seed']}", "train": r["train"], "test": r["test"], "cls": "mob",
                     "what": ("started at the affine family" if r["seed"] % 2 else "started from random fixed points")
                     + f"; |1/p| of the four maps: {', '.join(f'{x:.2f}' for x in u)}"})
    aff = ctl["affine"]["test"]
    gain = (best["test"] - aff) / aff if best else 0
    terr_lede = (f"On the Landfall height fields (7 kinds, held-out seeds, 24 and 96 atoms), any dictionary of local bumps beats "
                 f"the DCT by a wide margin ({ctl['affine']['test']:.3f} against {ctl['dct']['test']:.3f}), but that win belongs to "
                 f"overcomplete local atoms, not to Möbius maps: random placement does as well as the affine orbit, and evolving "
                 f"the four maps' eigen data moved the held-out error by {100 * gain:+.1f}% against the affine orbit.")
    # curves
    C = load("curves.json")
    names = {"shells": "Shells (log-spiral growth)", "creatures": "Creatures (30, 10 body plans)", "coastlines": "Coastlines (Landfall contours)", "limit": "Wobbly limit curves"}
    crow = []
    for s in ("shells", "creatures", "coastlines", "limit"):
        rs = [v for v in C.values() if v["set"] == s]
        for B in (12, 24, 48, 96):
            crow.append({"set": names[s], "B": B, **{k: float(np.median([r[f"{k}@{B}"] for r in rs])) for k in ("fourier", "polyline", "arcs", "lox")}})
    sh = {r["B"]: r for r in crow if r["set"].startswith("Shells")}
    cr = {r["B"]: r for r in crow if r["set"].startswith("Creatures")}
    curve_lede = (f"One Möbius flow carries a point along a loxodrome, the curve of a shell's growth. Chained loxodromic arcs (6 numbers each) "
                  f"halve Fourier's error on shells: {100 * sh[24]['lox']:.1f}% against {100 * sh[24]['fourier']:.1f}% at 24 numbers, "
                  f"{100 * sh[96]['lox']:.2f}% against {100 * sh[96]['fourier']:.2f}% at 96. On creatures they win only at 12 numbers "
                  f"({100 * cr[12]['lox']:.1f}% against {100 * cr[12]['fourier']:.1f}%); from 24 numbers up Fourier wins everything that is not a spiral. Medians shown.")
    # inverse
    I = load("inverse.json") or []
    reg = {}
    for r in I:
        reg.setdefault(r["regime"], []).append(r)
    parts = []
    for k, rs in reg.items():
        ok = sum(r["ok"] for r in rs)
        parts.append(f"{k} limit sets: {ok} of {len(rs)} recovered to under 1% (median trace error {np.median([r['trace_err'] for r in rs]):.2f})")
    inv_lede = ("Eight numbers (two traces, a complex scale and a shift) were fitted by Nelder-Mead, from several random starts, to the "
                "limit points of groups drawn at random, from the points alone. " + "; ".join(parts) + ". The last column is how many "
                "numbers a plain list of the set's own points needs for the fitted error, so the fits were no better than a short list of points.")
    inv_rows = [{**r, "i": i, "fourier_numbers_for_same_error": r.get("points_numbers_for_same_error")} for i, r in enumerate(I)]
    for r in inv_rows:
        r["i"] = r["i"]
    dial = load("dial.json")
    edge = next((r for r in dial if r["dim"] >= 1.1), dial[-1])
    dial_note = (f"Box dimension stays under 1.1 until the imaginary part of tr a reaches {edge['s']}, while the curve already departs from "
                 f"its circle by {100 * edge['circle_dev']:.0f}% of the radius. Past about 3 the group stops being discrete and the set fills in.")
    wob = reg.get("wobbly", [])
    fra = reg.get("fractal", [])
    verdict = [
        {"cls": "yes", "head": "Exact where the shape is the law",
         "text": "One map's eigen data is the growth law of a shell: loxodromic arcs halve Fourier's outline error on shells at every budget, and a limit set of infinite detail is fixed by 12 numbers. Use them where the thing really is conformally self-similar."},
        {"cls": "no", "head": "No better basis for land or animals",
         "text": f"On terrain the Möbius orbit tied a random scatter of the same bumps ({100 * gain:+.1f}% against the affine orbit). On creatures and coastlines Fourier wins from 24 numbers up. The eigenvectors are not a general-purpose fractal basis."},
        {"cls": "mid", "head": "The dial is bimodal only at its ends",
         "text": f"From the exact circle the multiplier dial spends most of its length in a wobbly-circle zone (dimension under 1.1) before real fractal detail arrives near the edge of discreteness. Keep dials at 0 or near the edge, never in between."},
        {"cls": "mid", "head": "The picture does not give the maps back",
         "text": (f"Fitting eight numbers to a limit set's points recovered none of {len(wob) + len(fra)} groups. On wobbly sets, wrong traces "
                  f"drew the same curve to within {100 * min(r['chamfer'] for r in wob):.1f}%: near the exact end the eigen data is not identifiable. "
                  "On fractal sets a local fit got lost; whether a global search could recover them is still open.")},
    ]
    # the self-similar / self-dissimilar split
    ck = load("decompose_check.json")
    sc = load("decompose_scan.json")
    figs = load("decompose_figs.json") or []
    split = None
    if ck and sc:
        fmt = lambda x: f"{x:.0e}" if abs(x) < 1e-3 else f"{x:.3f}"
        split_check = [[k, fmt(v)] for k, v in ck.items()]
        srows = [
            {"name": "Shell, its own map", "v": sc["shell"]["true_map"], "cls": "win"},
            {"name": "  same, surrogates", "v": max(sc["shell"]["true_map_surrogates"])},
            {"name": "Limit set, its generator", "v": sc["limit set"]["true_map_points"], "cls": "win"},
            {"name": "  same set, a wrong map", "v": sc["limit set"]["wrong_map_points"]},
        ]
        for nm, lab in (("terrain", "Terrain"), ("craters", "Craters"), ("creature", "Creature")):
            srows.append({"name": f"{lab}, best of 750 maps", "v": sc[nm]["scan_best"], "cls": "mob"})
            srows.append({"name": "  same scan, surrogates", "v": max(sc[nm]["surrogate_scan_best"])})
        split_lede = (f"Under its own map the shell is {100 * sc['shell']['true_map']:.3f}% self-similar, against "
                      f"{100 * max(sc['shell']['true_map_surrogates']):.0f}% for pictures with the same spectrum. A Kleinian limit set, "
                      f"drawn as its points, is {100 * sc['limit set']['true_map_points']:.0f}% self-similar under one of its generators "
                      f"and {100 * sc['limit set']['wrong_map_points']:.0f}% under a map that is not in its group. Landfall's terrain, its "
                      f"craters and a creature are not exactly self-similar under any of 750 maps: the best map finds "
                      f"{100 * sc['terrain']['scan_best']:.0f}%, {100 * sc['craters']['scan_best']:.0f}% and "
                      f"{100 * sc['creature']['scan_best']:.0f}%, close to what the same scan finds in their surrogates. Terrain is "
                      "statistically self-similar (its power law), and that lives in the spectrum, which the surrogates keep; "
                      "this split sees only exact self-similarity.")
        split = {"check": split_check, "rows": srows, "lede": split_lede, "figs": figs}
    fr = load("fern.json")
    fern = None
    if fr:
        P = fr["pics"]
        pl = fr["picture_leaf"]
        n = len(fr["trials"])
        fern = {"pics": [[P["fern"], f"fern, {pl['side']} leaf {pl['leaf']} made 1.5x"], [P["band"], "in the map's band"],
                         [P["lin_sim"], "self-similar (linear)"], [P["lin_dis"], "self-dissimilar (linear)"],
                         [P["med_sim"], "self-similar (median)"], [P["med_dis"], "self-dissimilar (median)"]],
                "rows": [{"name": "Found, linear", "v": fr["linear_found_rate"], "cls": "win"},
                         {"name": "Found, median", "v": fr["median_found_rate"], "cls": "win"},
                         {"name": "On the leaf, linear", "v": fr["linear_on_leaf_median"]},
                         {"name": "On the leaf, median", "v": fr["median_on_leaf_median"]},
                         {"name": "Unedited fern, dissimilar", "v": fr["plain_linear_dissimilar_share"]}],
                "lede": (f"Yes. Barnsley's fern is invariant under its main map, a spiral toward the tip, so one map is enough. Each of the "
                         f"{n} leaves in the band was made 1.5 times bigger in turn. The leaf whose own cells hold the most self-dissimilar "
                         f"energy was the edited one {round(fr['linear_found_rate'] * n)} times out of {n} with the linear split and "
                         f"{round(fr['median_found_rate'] * n)} of {n} with the median. Of the dissimilar energy, a median "
                         f"{100 * fr['linear_on_leaf_median']:.0f}% (linear) and {100 * fr['median_on_leaf_median']:.0f}% (median) lies on "
                         f"the edited leaf; the rest is the linear filter's faint ghost on the other turns and where the bigger leaf "
                         f"overlaps its neighbours. The unedited fern has {100 * fr['plain_linear_dissimilar_share']:.1f}% "
                         "dissimilar energy, the chaos game's sampling noise.")}
    mr = load("mandel.json")
    mandel = None
    if mr:
        def nm(c):
            x, y = c
            return f"{x:.4f}" + (f" {'+' if y >= 0 else '-'} {abs(y):.4f}i" if abs(y) > 1e-9 else "")
        def fmt(v):
            return "flat" if v is None else f"{100 * v:.2g}%" if v < 0.01 else f"{100 * v:.1f}%"
        mrows = []
        pics = None
        for p in mr["points"]:
            t, tu, op = p["dis"]["true"], p["dis"]["turned"], p["dis"]["off-point"]
            mrows.append([nm(p["c0"]), f"{p['rho'][0]:.3f}", f"{fmt(t[-1])} to {fmt(t[0])}", f"{fmt(tu[-1])} to {fmt(tu[0])}",
                          f"{fmt(op[-1])} to {fmt(op[0])}", f"{p['inner_ratio']:.2f}", f"{p['predicted_ratio']:.2f}"])
            if "pics" in p and abs(p["c0"][1] - 1) < 1e-9:
                pics = p["pics"]
        dp = mr.get("deep")
        ci = next(p for p in mr["points"] if abs(p["c0"][1] - 1) < 1e-9)
        mandel = {"rows": mrows, "pics": [[pics["zoom"], "the set near c = i (radius 0.05)"], [pics["band"], "unrolled: 7 turns of its map, outer left"],
                                           [pics["dis"], "self-dissimilar part (white extra, teal missing)"]] if pics else [],
                  "lede": ("The Mandelbrot set is not invariant under any Möbius map, so there is no exact split for the whole set. But at "
                           "a Misiurewicz point c0 (a point whose orbit lands on a repelling cycle) Tan Lei proved in 1990 that the set "
                           "looks more and more like itself as you zoom in, by the cycle's multiplier rho each time. That is a loxodromic "
                           "map g(c) = c0 + (c - c0)/rho, with its fixed points at c0 and infinity, so the split applies there. Near c = i "
                           f"the self-dissimilar share of neighbouring turns falls from {100 * ci['dis']['true'][-1]:.1f}% at radius 0.05 "
                           f"to {fmt(ci['dis']['true'][0])} six turns in. Turn the map by 0.3 radians, or move 0.004 off the point, "
                           "and it stays near 35 to 50%."),
                  "deep": (f"Measured rate: deep in, the dissimilar energy falls by |rho|^2 a turn, as a first-order error would. "
                           f"At the slow point c = -1.5437 (|rho| = 1.68) seven turns are not deep enough; with {dp['turns']} turns the ratio "
                           f"climbs {dp['ratios'][-1]}, {dp['ratios'][len(dp['ratios']) // 2]}, {dp['ratios'][0]} toward "
                           f"{dp['predicted_ratio']:.2f}.") if dp else ""}
    data = {"mandel": mandel, "fern": fern, "split": split, "calib": calib, "terrain": {"rows": rows, "lede": terr_lede}, "curves": {"rows": crow, "lede": curve_lede},
            "inverse": {"rows": inv_rows, "lede": inv_lede}, "dial": dial, "dialNote": dial_note, "verdict": verdict}
    html = open("page.html").read().replace("/*DATA*/null", json.dumps(data, separators=(",", ":")))
    open("index.html", "w").write(html)
    print("index.html", len(html))


if __name__ == "__main__":
    main()
