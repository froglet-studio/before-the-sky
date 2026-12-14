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
# ---------- is there one super transform? (../super/classes.py, transfer.py, lift.py) ----------
if os.path.exists("../super/classes.json"):
    C = json.load(open("../super/classes.json")); TR = json.load(open("../super/transfer.json")); LF = json.load(open("../super/lift.json")); li = lambda x: "<li>" + x + "</li>"; text = {}
    e = lambda x: f"{x:.0e}".replace("e-0", "e-").replace("e+0", "e").replace("e+", "e")
    cl = C["classes"]; sh = C["perspective_is"]["shares"]; n_mot = sum(len(v) for v in cl.values())
    text["suclasses"] = (
        f"<p>Your split holds once the motions are sorted by what each one keeps. Möbius and projective maps together span {n_mot} motions. Sorted from the motions themselves (keeps angles: no anti-conformal part; keeps areas: no divergence), they fall into four classes, "
        f"and every motion in one class is exactly orthogonal to every motion in the others (largest cosine over the unit disc: {C['class_gram_worst']:.0f}). One correction: a map that keeps every length keeps every angle too, so the class opposite \"angles only\" is \"areas only\", the two squashes.</p>"
        f"<p>So the overlap never broke orthogonality. Möbius and projective maps are each a mixture of classes, and that is why the two groups overlap: perspective alone is half a bend, half an inversion and a quarter shift ({100 * sh['bend x']:.0f}%, {100 * sh['inversion x']:.0f}% and {100 * sh['shift x']:.0f}% of its size).</p>")
    pretty = {"lengths and angles": "shift (2), turn", "angles only": "zoom, inversion (2)", "areas only": "squash (2)", "neither": "bend (2): the part of perspective that is not conformal"}
    classes = [[k, pretty[k], len(v)] for k, v in cl.items()]
    cm = C["commute"]
    text["sucommute"] = (
        f"<p>The Fourier transform is reversible, one number a wave, because the two shifts commute. Commuting motions share eigenvectors (for shifts, the plane waves), and two of them are exactly enough to label a point of the plane. "
        f"Of the {cm['of']} pairs among the ten motions, <b>{cm['count']} commute, and no three do</b>. Each commuting pair is its own Fourier transform: a chart in which both motions are shifts, and waves in that chart.</p>")
    chart = {"shift x|shift y": ["the plane itself", "plane waves: the Fourier transform"], "turn|zoom": ["log-polar about the fixed point", "the atoms of this project's basis (Fourier–Mellin)"],
             "zoom|squash +": ["log-log along the two axes", "powers along the two eigen directions of the affine matrix"], "zoom|squash x": ["log-log along the two diagonals", "the same, turned 45°"],
             "inversion x|inversion y": ["the plane seen through 1/z", "plane waves in 1/z"]}
    pairs = [[f"{a} and {b}"] + chart[f"{a}|{b}"] for a, b in cm["pairs"]]
    text["sucommute"] += ("<p>Each of these is complete and reversible by itself (the log-polar atoms were tested to 2e-15, the affine chart to 4e-12, earlier in this project). No basis serves two pairs at once, because a motion from one pair does not commute with the other pair. "
                          "<b>That, and not the overlap, is what blocks a single eigenbasis.</b></p>")
    cz = C["closure"]; aff_f = cz["affine maps and the Fourier transform"]
    text["suclose"] = ("<p>A motion of the plane acts on pictures, and so does the Fourier transform, which is a quarter turn between position and frequency. Taking brackets of a set of them until nothing new appears shows whether the set sits inside one finite group.</p>")
    closure = [[k, " → ".join(str(d) for d in v["dims"]), f"<span class=\"ok\">yes, {v['size']} numbers</span>" if v["closes"] else "<span class=\"bad\">no, still growing at the cut</span>"] for k, v in cz.items()]
    text["suclose"] += (f"<p><b>Affine maps and the Fourier transform close: {aff_f['size']} numbers.</b> So for the affine classes a finite super transform exists, and the Fourier transform is one of its elements. From memory, it is the group optics calls linear canonical transforms; "
                        "it also holds frequency shifts, chirps and the fractional Fourier transform. Its elements still do not commute, so it has no single eigenbasis either. <b>With inversion nothing closes</b>: each round of brackets makes motions of higher degree, and no finite set holds them.</p>")
    cal = TR["calibration"]; sets = {k: v for k, v in TR.items() if k != "calibration"}; fern = sets["Barnsley fern"]; mix = sets["One map of each class"]
    text["sutransfer"] = (
        "<p>For a given set of maps, of any mix of classes, one linear operator holds them all: <b>T sends a picture to the union of its copies</b> (each map applied, with its weight). Its eigenvectors split a picture the way you describe. "
        "The fractal is the eigenvector with eigenvalue 1. Every other eigenvector is a way of not being that fractal, and each application of the maps multiplies its coefficient by its eigenvalue, which is below 1 and comes straight from the maps "
        "(at degree n, the eigenvalues of the weighted sum of the n-th symmetric powers of the maps' matrices).</p>"
        f"<p>Calibration: for the four quarters of a square the eigenvalues must be 2⁻ⁿ, n + 1 times each, with the Bernoulli polynomials as eigenvectors. Worst error {e(cal['worst_eigenvalue_error'])}. "
        "Then two map sets: Barnsley's fern (a zoom-and-turn, a slight squash, a mirror with squash, and a flat map onto a line) and a set with one map of each kind (a zoom-and-turn, a mirrored zoom-and-turn, a squash, and a shear that keeps neither angles nor areas).</p>")
    spec_rows = []
    for nm, v in sets.items():
        for pic, c in v["spectrum"].items(): spec_rows.append([nm.replace("each class", "each kind"), pic] + [f"{a / b:,.0f}" for a, b in zip(c, v["noise_floor"])])
    spec = dict(head=["Map set", "Picture"] + [f"degree {n}" for n in range(1, 7)], rows=spec_rows)
    rat = lambda v, pic: [a / b for a, b in zip(v["spectrum"][pic], v["noise_floor"])]
    rng_ = lambda pic: (min(min(rat(v, pic)) for v in sets.values()), max(max(rat(v, pic)) for v in sets.values()))
    f_, ed_, wr_, sq_ = (rng_(k) for k in ("the fractal", "edited: 10% of it moved into one disc", "fractal of maps 3% off", "not a fractal (a square)"))
    dworst = max(v["decay_worst"] for v in sets.values()); dn = sum(len(v["decay"]) for v in sets.values()); l1 = fern["eigenvalues"]["1"]
    tl = [f"<b>A single peak.</b> The table gives the size of a picture's coefficients on the other eigenvectors, in units of the sampling noise (2 million points). The fractal sits at the floor ({f_[0]:.1f} to {f_[1]:.1f} times). "
          f"Moving 10% of it into one disc lifts them to {ed_[0]:,.0f} to {ed_[1]:,.0f} times the floor; maps 3% off, {wr_[0]:,.0f} to {wr_[1]:,.0f} times; a plain square, {sq_[0]:,.0f} to {sq_[1]:,.0f} times.",
          f"<b>Decay rates from the maps.</b> Applying the maps once to a square multiplies each coefficient by its eigenvalue: predicted and measured agree within {100 * dworst:.1f}% on the {dn} strongest modes (bar 2%: met). "
          f"The fern's slowest modes are {l1[0]:.3f} and {l1[1]:.3f}; the grid estimate of Dec 13 (0.714 ± 0.060i) was 2% to 6% off and wrongly complex.",
          f"<b>What it says about a split for a whole map set.</b> With two or more maps the self-similar part of any picture has one dimension: its total mass times the fractal (eigenvector 1 matches the fractal's own coefficients to {min(v['eigenvector_1_is_the_fractal'] for v in sets.values()):.6f}). "
          "Everything else is the dissimilar part, and it decays. That closes the question left open on Dec 13.",
          f"<b class=\"bad\">Not reversible in practice.</b> The eigenvectors are complete but nearly parallel. The condition number of going back from the coefficients is {e(fern['condition']['4'])} at degree 4, {e(fern['condition']['8'])} at degree 8 and {e(fern['condition']['16'])} at degree 16 for the fern "
          f"({e(mix['condition']['8'])} at degree 8 for the mixed set). Bar (under 1e6 at degree 16): missed. And it is one operator for each map set, not one for all pictures.",
          "<b>Known.</b> This is the transfer (Hutchinson) operator of the map set, and reading maps from moments goes back to Barnsley and Demko. From memory; not re-searched."]
    text["sutransfer2"] = "<ul>" + "".join(li(x) for x in tl) + "</ul>"
    pics = [dict(png=mix["figs"]["the fractal"], alt="fractal of four maps, one of each class", cap="One map of each kind: the fractal. Coefficients at the noise floor."), dict(png=mix["figs"]["edited"], alt="the same with a disc added", cap="Edited: 10% of it moved into one disc."),
            dict(png=mix["figs"]["maps 3% off"], alt="fractal of slightly different maps", cap="The fractal of maps 3% off."), dict(png=fern["figs"]["the fractal"], alt="Barnsley fern", cap="Barnsley's fern: four maps of four kinds, one operator.")]
    fr = LF["frame"]; inv = LF["inverse"]; cov = LF["covariance"]; rp = LF["repeat"]; hz = LF["haar"]; ar = hz["area_up_to"]
    text["sulift"] = (
        "<p>Shift, zoom and turn are the motions Möbius and projective maps share, and they do not commute, so they have no common eigenvectors. What replaces the eigenbasis is the <b>lift over the group</b>: one complex number, amplitude and phase, for every placed, zoomed and turned copy of one atom. "
        f"That is four numbers for a picture of two, the deliberately larger space you asked for on Dec 14, and with windows that sum to one it inverts exactly. Here: {fr['scales']} scales (two an octave) and {fr['directions']} directions on a 512 px picture.</p>")
    liftpics = [dict(png=LF["figs"]["picture"], alt="Sierpinski triangle", cap="The picture.")] + [dict(png=x["png"], alt="amplitude of the lift", cap=f"Its lift at wavelength {x['wavelength']:.0f} px (amplitude, summed over direction). One octave finer each panel: the same picture, one level deeper.") for x in LF["figs"]["scales"]]
    f_rp = rp["a fractal (Sierpinski triangle)"]
    ll = [f"<b class=\"ok\">Exactly reversible, for any picture.</b> Worst error after going there and back: fractal {e(inv['a fractal (Sierpinski triangle)'])}, photograph {e(inv['a photograph'])}, noise {e(inv['noise'])}. Bar (1e-10): met.",
          "<b>The overlap is enough.</b> Shift, zoom and turn alone span every picture. No squash or inversion atom is needed for completeness: the shared part is the solution, not the issue.",
          f"<b>Squash adds descriptions, not missing pieces.</b> A family squashed by any one value is complete by itself too (worst error {e(max(LF['squash_alone'].values()))}). Summed over every squash with the group's own measure, the total diverges: "
          f"the squash number lives on the hyperbolic disc (checked against 20 million random matrices: within {100 * hz['worst']:.1f}%), whose area up to |μ| = 0.4, 0.95 and 0.999 is {ar['0.4']:.1f}, {ar['0.95']:.0f} and {ar['0.999']:,.0f}. So four numbers is the natural size of the lift, and six is a choice of dictionary.",
          f"<b>A motion of the picture is a motion of the lift.</b> Shifting or quarter-turning the picture only moves the coefficients (errors {e(cov['shift'])} and {e(cov['quarter turn'])}), and inner products are kept ({e(cov['inner product from the lift'])}). "
          "So a picture's self-similarity is a symmetry of its lift, and the signature at the top of this page is, up to how it is normalised, the lift's autocorrelation with the phase dropped: the diffractogram of this transform.",
          f"<b>A fractal's lift repeats along the zoom axis.</b> Zooming by 2 about the triangle's corner moves the lift one octave: correlation {f_rp['mean']:.2f} between octaves (bar 0.8: just missed), against {rp['a photograph']['mean']:.2f} for a photograph, {rp['noise']['mean']:.2f} for noise and {f_rp['wrong_corner']:.2f} about the wrong corner.",
          f"<b>Cost and prior art.</b> {fr['numbers_per_pixel']} numbers a pixel in this form, which keeps every position at every scale. It is the two-dimensional wavelet transform on the group of shifts, zooms and turns (Antoine and Murenzi); in discrete form, a steerable pyramid. From memory."]
    text["sulift2"] = "<ul>" + "".join(li(x) for x in ll) + "</ul>"
    text["suverdict"] = (
        "<p><b>Holds.</b> The four classes are exactly orthogonal. A reversible transform exists, and the shared motions (shift, zoom, turn) alone carry it. For a given map set, one operator's eigenvectors separate the fractal (one coefficient) from everything else (the rest, with decay rates read from the maps). "
        "Affine maps and the Fourier transform sit in one finite group.</p>"
        "<p><b>Does not hold.</b> One finite super transform for all four classes: with inversion nothing closes. One eigenbasis for several motions: they do not commute, so the reversible object is the redundant lift, not a basis of eigenvectors. "
        "Reading a picture back from the transfer operator's coefficients: complete on paper, too badly conditioned to use.</p>"
        "<p><b>For a benchmark.</b> The complete code this points to is the maps (the one fractal eigenvector) plus the lift's coefficients for the remainder. That is the \"head + codec\" test already run, where JPEG 2000 (a wavelet transform) coded the remainder: "
        "large wins where the fractal part is large, none on photographs, whose fractal part was nil. One new idea from this section, not yet tested: the transfer operator's coefficients are a cheap whole-picture test of \"is this the fractal of these maps\", which might restore the control that squash weakened.</p>")
    out["sup"] = dict(text=text, classes=classes, pairs=pairs, closure=closure, spec=spec, pics=pics, liftpics=liftpics,
                      tiles=[[f"{n_mot} = 3 + 3 + 2 + 2", "motions in four classes, each class exactly orthogonal to the others", "ok"], [f"{cm['count']} of {cm['of']}", "pairs of motions that commute, and no three: why no single eigenbasis exists", ""],
                             [f"{aff_f['size']}", "numbers in the one finite group that holds every affine map and the Fourier transform", "ok"], [e(max(inv.values())), "error of the reversible lift over shift, zoom and turn alone", "ok"]])
s = open("page.html").read().replace("/*DATA*/null", json.dumps(out, separators=(",", ":")))
open("index.html", "w").write(s); print(len(s))
