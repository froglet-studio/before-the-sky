import json, math
R = json.load(open("results.json")); V1 = json.load(open("first_version.json")); R3 = json.load(open("second_run.json")); I = json.load(open("inversion.json")); IR = json.load(open("inv_refine.json"))
out = dict(kmin=5, du=math.log(2) / 16, nt=128, items=[])
for k, v in R.items():
    v = dict(v); v["f1_b"] = R3[k]; v["f1_v1"] = V1[k]["f1"]; v["n_v1"] = V1[k]["maps"]; v["amp_q"] = [[round(a, 3), round(b, 3), round(c, 2)] for a, b, c in v["amp_q"]]
    v["amp_A"] = [[round(x, 2) for x in row] for row in v["amp_A"]]; v["amp_B"] = [[round(x, 2) for x in row] for row in v["amp_B"]]
    out["items"].append(v)
ap = I["Apollonian gasket"]
for r, f in zip(ap["rows"], IR["rows"]): r["refined"] = f
ap["match"] = IR["match"]; ap["orig_png"] = IR["orig_png"]; ap["inv_png"] = IR["inv_png"]
out["inv"] = ap
# ---------- squash maps (collect.py, random_ifs.py on the affine signature; squash.json is written by summarize_v3.py) ----------
import os
if os.path.exists("squash.json"):
    Q = json.load(open("squash.json")); T = Q["theory"]; rows = {r["label"].strip(): r for r in Q["rows"]}; li = lambda x: "<li>" + x + "</li>"
    allr = rows["Squash maps, all 40"]; seen = rows["the 20 the old method saw"]; new = rows["20 new"]; sim = rows["Zoom-and-turn maps, the first 20"]; h3 = rows.get("Harder: published-style sampler, 3 maps"); h10 = rows.get("Harder: published-style sampler, 10 maps")
    worst_chart = max(T["charts"][k]["worst"] for k in T["charts"]); cl = {c["name"]: c for c in Q["classics"]}; bar = allr["f1"] >= 0.69; floor = allr["f1"] >= 0.5; simok = sim["f1"] >= sim["old_f1"] - 0.03
    eleven = [c for n, c in cl.items() if n not in ("Barnsley fern", "Fractal tree", "Control: random discs")]
    aff = [p for p in Q["per"] if p["kind"] == "affine"]; fail = [p for p in aff if p["f1"] < 0.5]; med = sorted(p["f1"] for p in aff)[len(aff) // 2]
    lost = [p for p in Q["per"] if p["kind"] == "sim" and p["old"] is not None and p["f1"] < p["old"] - 0.2]; won = [p for p in Q["per"] if p["kind"] == "sim" and p["old"] is not None and p["f1"] > p["old"] + 0.2]
    text = {}
    text["sqtheory"] = (
        "<p><b>The group is the projective one.</b> A Möbius map is a 2 × 2 complex matrix. Its two eigenvectors are its two fixed points, and the ratio of its eigenvalues is its zoom-and-turn. The matching object for affine maps is a 3 × 3 real matrix acting on the plane: "
        "the projective group. It has three eigenvectors. For an affine map they are the fixed point and two directions (fixed points on the line at infinity), each with its own zoom. Measured along those directions from the fixed point, the map is a plain shift in a log-log chart, "
        f"the way a Möbius map is a shift in the log-polar chart. When the two zooms are a complex pair, the chart is the log-polar one seen through a shear. Checked on {T['charts']['real_pair']['n'] + T['charts']['complex_pair']['n']:,} random affine maps and {T['charts']['projective']['n']:,} random projective maps: worst error {worst_chart:.0e}.</p>"
        f"<p><b>Orthogonal, around a shared core.</b> Written as motions of the plane, Möbius has {T['ranks']['mobius']} generators and the projective group {T['ranks']['projective']}. They share {T['ranks']['shared']}: the two shifts, zoom and turn. Möbius adds the two inversions; the projective group adds the two squashes and the two perspectives. "
        f"Squash is exactly orthogonal to every conformal motion (cosine {abs(T['squash_against_conformal']):.0f} against z, z², up to z⁵, over the unit disc). Perspective is not: it is exactly {100 * T['perspective_split']['share_that_is_inversion']:.0f}% inversion and {100 - 100 * T['perspective_split']['share_that_is_inversion']:.0f}% a new motion that is not conformal "
        f"(cosine {abs(T['cosines']['inversion x | perspective x']):.3f} with an inversion). Together the two groups span {T['ranks']['together']} of the {T['ranks']['all_fields_to_second_order']} motions that exist up to second order; mirrored Möbius supplies the other {T['ranks']['all_fields_to_second_order'] - T['ranks']['together']}.</p>"
        f"<p><b>No finite group holds both.</b> Combining Möbius motions with projective ones produces every polynomial motion: {T['closure']['both, fields up to degree 3']}, {T['closure']['both, up to degree 4']} and {T['closure']['both, up to degree 5']} independent ones at degrees 3, 4 and 5, which is all there are. "
        "So there is no larger master matrix that collects both. Möbius and projective are the two finite pieces; what contains both is every smooth map.</p>")
    Q["groups"] = [["Matrix", "2 × 2 complex", "3 × 3 real"], ["Eigenvectors", "2 fixed points", "3: for an affine map, the fixed point and 2 directions"], ["Numbers", "6", "8 (an affine map: 6)"],
                   ["Chart in which the map is a shift", "log-polar about the fixed points", "log-log along the eigen directions"], ["Made of", "shift, zoom, turn, inversion", "shift, zoom, turn, squash, perspective"], ["Keeps", "angles and circles", "straight lines"],
                   ["Shared", "shift, zoom, turn", "shift, zoom, turn"]]
    text["sqsig"] = (
        "<p>Every linear map is a zoom-and-turn followed by a squash: L(z) = M(A·z), with M(w) = w + μ·conj(w). The number μ is the map's anti-conformal part measured against its conformal part: μ = 0 is a similarity, and |μ| = (s₁ − s₂) / (s₁ + s₂) for a map that stretches by s₁ and s₂. "
        "It carries the same information as the two eigen directions and their zooms, in coordinates where the FFT still works. In the log-polar chart about the fixed point, A is a shift as before, and M is a fixed warp of the chart that does not depend on the picture. "
        f"So the signature is computed once for each squash value ({Q['n_mu']} values on a grid out to |μ| = 0.4), each time by the same correlation. It is now a function of six numbers: the fixed point, the zoom-and-turn, the squash.</p>"
        "<p>The inverse is the earlier one with two changes. A squash is only known to a grid step, so each squash peak gets a quick fit on the whole picture before the test every peak takes. And peaks are ranked by a loose whole-picture test first and by height second, because on a solid shape thousands of maps leave a peak.</p>")
    text["sqlede"] = (
        "Bars set before the run. Squash maps, 40 random sets of 2 to 5 general affine maps (stretches 0.3 to 0.7): mean strict F1 at least 0.69, floor 0.50. Zoom-and-turn maps: no worse than the earlier method on the same 20 pictures. The method was built on 12 other sets and frozen before this run. "
        f"<b class=\"{'ok' if bar else 'bad'}\">Squash maps: mean strict F1 {allr['f1']:.2f}, IoU {allr['iou']:.2f}. {'Bar met.' if bar else 'Bar missed; floor met.' if floor else 'Bar and floor missed.'}</b> "
        f"On the 20 pictures the earlier method saw, {seen['old_f1']:.2f} became {seen['f1']:.2f}; on the 20 new ones it is {new['f1']:.2f}. The median is {med:.2f}, and the right count of maps comes back on {allr['exact']} of 40. "
        f"<b class=\"bad\">It still fails outright on {len(fail)} of 40</b> (strict F1 under 0.5). "
        f"<b class=\"{'ok' if simok else 'bad'}\">Zoom-and-turn maps: {sim['old_f1']:.2f} became {sim['f1']:.2f}</b>" + ("" if simok else ", worse than before") + f". {len(won)} sets gained more than 0.2, and {len(lost)} that the earlier method had ({', '.join('%.2f' % p['old'] for p in lost)}) now return{'s' if len(lost) == 1 else ''} no maps at all. "
        f"Median time {allr['sec']:.0f} seconds a picture on one core (it was {Q['cost']['old']:.0f}). "
        "The 0.69 is the best figure published for per-picture optimisers on random affine sets (Djeacoumar and others, 2025: F1 0.691, IoU 0.572, 55 GPU minutes). <b>It is still not like for like</b>: their pictures are not these, and their F1 also counts zoomed-in patches.")
    text["sqeiglede"] = "The maps of the set titled \"A good one\" above, each listed by the eigenvectors of its affine matrix: the fixed point, then the two directions with their zooms (or, for a complex pair, the zoom and turn and the shear they are seen through). Given, then found."
    lim = []
    if h3 and h10: lim.append(f"<b>Harder maps.</b> A group drawn in the style of the sampler the published benchmarks cite (Anderson and Farrell 2022), rebuilt from memory and not their files: maps that may be nearly flat or nearly the identity along one direction. "
                              f"Strict F1 {h3['f1']:.2f} on 8 sets of 3 maps and {h10['f1']:.2f} on 8 sets of 10 maps: <b class=\"bad\">under the published 0.69</b> on the nearest thing to their pictures that could be run here. The search stops at squash 0.4 (plus what the fit can reach) and at zoom 0.82, and such maps lie outside both; with 10 maps it returns 2 to 6.")
    lim.append(f"<b>The {len(fail)} failures look alike.</b> The maps that pass the whole-picture test cover under 60% of the picture and the search has nothing else to offer. In three of them only copies of copies pass (zoom about 0.3 where the true maps have 0.5 to 0.6); in the other two, most of the true copies never reach the shortlist. {sum(p['dim'] >= 2 for p in fail)} of the {len(fail)} are heavily overlapping blobs.")
    lim.append(f"<b>Flat maps and near-identity maps.</b> The fern's stem and the tree's trunk squash the picture onto a line (squash 1): not searched. The fern rises from {100 * cl['Barnsley fern']['old']:.1f}% to {100 * cl['Barnsley fern']['new']:.0f}%: its left leaflet is found exactly (squash 0.06), its main copy only as a copy of a copy (zoom 0.85 is above the 0.82 limit), its right leaflet and stem not. The tree stays at {100 * cl['Fractal tree']['new']:.0f}%.")
    ctl = cl["Control: random discs"]
    lim.append(f"<b>The classics hold, the control is weaker.</b> The eleven classics come back at {100 * min(c['new'] for c in eleven):.1f}% or better with no squash invented (largest |μ| {max(c['squash'] for c in eleven):.3f}). <b class=\"bad\">The non-fractal control (random discs) no longer fails clearly</b>: "
               f"{100 * ctl['old']:.0f}% and {100 * ctl['old2']:.0f}% in the earlier version's two runs, {100 * ctl['new']:.0f}% now, from {ctl['maps']} squashed maps. Squash gives the search enough freedom to explain two thirds of a picture that is not a fractal, so a middling score no longer says \"partly self-similar\".")
    co = Q["cost"]
    lim.append(f"<b>Cost.</b> The signature is computed {Q['n_mu']} times over and each squash peak needs a fit. Median {co['total']:.0f} seconds a picture ({co['sig']:.0f} on the signature, {co['fit']:.0f} on fits), worst {co['worst'] / 60:.0f} minutes; the earlier method took {co['old']:.0f} seconds on the same pictures.")
    lim.append("<b>Perspective and inversion are not in this search.</b> It covers affine maps. The projective group's two perspective numbers and Möbius's pole would each add a warp of the same kind.")
    lim.append("<b>Not run on the published pictures.</b> Their host is not reachable from this environment.")
    text["sqlimits"] = "<ul>" + "".join(li(x) for x in lim) + "</ul>"
    Q["text"] = text
    Q["tiles"] = [[f"{allr['f1']:.2f}", "mean strict F1 on 40 held-out sets of squash maps (bar 0.69, the published figure on other pictures)", "ok" if bar else "bad"], [f"{seen['old_f1']:.2f} → {seen['f1']:.2f}", "the 20 pictures the earlier method saw", "ok" if seen["f1"] > seen["old_f1"] else "bad"],
                  [f"{sim['old_f1']:.2f} → {sim['f1']:.2f}", "zoom-and-turn sets, same 20 pictures", "ok" if simok else "bad"], [f"{h3['f1']:.2f} / {h10['f1']:.2f}", "harder published-style sets of 3 and 10 maps: under the published 0.69", "bad"], [f"{allr['sec']:.0f} s", "median time a picture, one core, no training, no GPU", ""]]
    for k in ("theory", "classics", "per"): Q.pop(k, None)
    out["squash"] = Q
s = open("page.html").read().replace("/*DATA*/null", json.dumps(out, separators=(",", ":")))
open("index.html", "w").write(s); print(len(s))
