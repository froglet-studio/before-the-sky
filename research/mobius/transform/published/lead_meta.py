"""The page's words for the published-benchmark block, written from the numbers so the two cannot drift apart.

  python3 lead_meta.py     (reads lead_table.json, lead_soft.json, lead_align.json, calibration.json; writes lead_meta.json)"""
import json, os
import numpy as np

H = os.path.dirname(os.path.abspath(__file__)); J = lambda f: json.load(open(os.path.join(H, f)))
T = J("lead_table.json"); S = J("lead_soft.json"); AL = J("lead_align.json"); A = T["arms"]; P = T["pairs"]
f2 = lambda x: f"{x:.2f}"; f3 = lambda x: f"{x:.3f}"; sg = lambda x: f"{x:+.3f}"
z = lambda a: A[a]["f1_zoom"]; zi = lambda a: A[a]["iou_zoom"]
ci = lambda k: f"{sg(P[k]['zoom']['mean'])} (95% interval {sg(P[k]['zoom']['lo'])} to {sg(P[k]['zoom']['hi'])}; better on {P[k]['zoom']['wins']} of {P[k]['n']})"
by = lambda k, g: f"{sg(P[k]['by_maps'][g]['mean'])} ({sg(P[k]['by_maps'][g]['lo'])} to {sg(P[k]['by_maps'][g]['hi'])})"
cal = J("calibration.json") if os.path.exists(os.path.join(H, "calibration.json")) else None
V = S["variants"]; sv = lambda a, v: S["f1"][a][V.index(v)]; si = lambda a, v: S["iou"][a][V.index(v)]
sd = S["diff"]; rng_ = lambda k: (min(r["mean"] for r in sd[k]), max(r["mean"] for r in sd[k]), min(r["lo"] for r in sd[k]))
al = np.array([[r["decoded"], r["uniform"], r["aligned"]] for r in AL]).mean(0)
cost = dict(sig="4 minutes, one CPU core", rand="4.5 minutes, one CPU core", ours="8.5 minutes, one CPU core", bestof="13 minutes, one CPU core")
win_rn = P["ours_rn - their"]["zoom"]; win = P["ours - their"]["zoom"]
lo_rn, hi_rn, _ = rng_("ours_rn - their"); lo_o, hi_o, _ = rng_("ours - their")
tiles = [["Put down", "compression: ties the best codec by construction, wins on no photograph", "bad"],
         [f"{win_rn['mean']:+.2f}", f"F1 ahead of the published method on its own 100 pictures, both placed by its framing rule (95% interval {win_rn['lo']:+.2f} to {win_rn['hi']:+.2f}); {win['mean']:+.2f} in the picture's own frame", "ok"],
         [f"{z('ours_rn'):.2f} and {z('their'):.2f}", "signature then search, and their published maps, under one strict scorer; ours takes 8.5 minutes on one CPU core, theirs 55 GPU minutes", ""],
         ["Proved, small", "the Mandelbrot rate law: a two-term law for marked points, checked to 13 to 33 digits; our Hausdorff version was false", ""]]
body = (
    "<p><b>The run on the published files (15 December): an objective win under our scorer, with its limits.</b> Garrett allowed the benchmark's host; a second session downloaded the 100 test pictures of Djeacoumar and others (2025) "
    "and the maps their own method produced for each, and ran the frozen method (the signature, then the five-minute search, settings of the commit before the download) on each picture once. Nothing was tuned or rerun. "
    f"The scorer is the one above: both sides drawn by the same long random walk, full view at 1, 2, 4 and 8 times zoom, no tolerance; the true maps score {z('ceiling'):.2f} on it"
    + (f", and our drawing of the true maps matches their pictures to {cal['median_f1']:.3f} (bar 0.90)" if cal else "") + ". "
    "Bars set before the run: a win is a paired 95% interval for our F1 minus theirs that lies above zero; the stretch is a lead of 0.05.</p>"
    f"<p><b class=\"ok\">Both bars are met.</b> Their paper places every method's output by one rule (its own point cloud's box, centred, filling 75% of the picture). Placed that way, signature-then-search scores <b>{z('ours_rn'):.2f}</b> (IoU {zi('ours_rn'):.2f}) "
    f"against <b>{z('their'):.2f}</b> ({zi('their'):.2f}) for their published maps: {ci('ours_rn - their')}. Left where it stands in the picture's own frame, which any method that reads pixels knows, ours scores {z('ours'):.2f} ({zi('ours'):.2f}): {ci('ours - their')}. "
    f"The lead is in the pictures with few maps: {by('ours_rn - their', '3-4')} with 3 or 4 maps, {by('ours_rn - their', '5-6')} with 5 or 6, {by('ours_rn - their', '7-10')} with 7 to 10 (their framing; "
    f"{by('ours - their', '3-4')}, {by('ours - their', '5-6')}, {by('ours - their', '7-10')} in the picture's frame). So with many maps the two are level under their rule.</p>"
    f"<p><b>It is the signature that wins it.</b> The plain search from a random start scores {z('rand'):.2f} in the picture's frame but {z('rand_rn'):.2f} under their framing rule, behind their maps ({ci('rand_rn - their')}): "
    "its unused maps throw stray points that wreck a box. Started at the signature's maps the same search is ahead in both framings. "
    f"The signature alone is all or nothing ({z('sig'):.2f} on average: above 0.9 on some small pictures, nothing on most large ones).</p>")
anch = []
for k, name, pub in (("evol", "evolutionary", 0.621), ("cuckoo", "cuckoo-search", 0.490), ("nr", "neural-regression", 0.161)):
    if k in A:
        b = z(k); anch.append(f"their {name} baseline {b:.2f} (they publish {pub:.2f})")
ev = z("evol")
mid = (
    f"<p><b>The scorer check, which did not pass cleanly.</b> Their maps score {z('their'):.2f} / {zi('their'):.2f} here and 0.69 / 0.57 in their paper. Traced as far as the files allow: the file holds their best checkpoint and no hidden scale; "
    f"the best possible shift and rescale of their cloud lifts it by only {al[2] - al[0]:.3f} on 20 pictures, no flip helps, and equal map weights change it by {al[1] - al[0]:+.3f}. So the reading is right and our scorer is stricter. "
    "Their table is scored on seven views a picture (the full view and six random zoomed patches, drawn with supersampling), which are not in their files, and the paper does not say how grey becomes on or off. "
    f"Under our scorer {', '.join(anch)}: the same order, lower numbers. One thing differs: their method and their evolutionary baseline are level here ({z('their'):.2f} and {ev:.2f}), where they publish a gap of 0.07.</p>"
    f"<p>So the table below asks whether the verdict depends on strictness. Nine scorers on the full view, from strict to lenient. Their maps reach their published 0.69 near the lenient end ({sv('their', 'g256'):.2f} on a 256-cell grid, {sv('their', 'd2'):.2f} with both pictures thickened two pixels). "
    f"Our lead under their framing rule is {lo_rn:+.2f} to {hi_rn:+.2f} in every one, and {lo_o:+.2f} to {hi_o:+.2f} in the picture's frame.</p>")
bo = ""
if "bestof" in A:
    bo = (f"<p><b>A follow-up rule, written after the first cross-check pictures, so not part of the frozen run.</b> The signature alone is sometimes nearly exact and the coarse search then blurs it. Keep whichever of our three results "
          f"(signature, random-start search, signature then search) fits the input picture best at its own 1,024 pixels; no parameter, and nothing but the input is used. It scores <b>{z('bestof'):.2f}</b> in the picture's frame "
          f"({ci('bestof - their')} against their maps; {ci('bestof - ours')} against the frozen method) and {z('bestof_rn'):.2f} under their framing ({ci('bestof_rn - their')}). It costs the three runs, about 13 minutes on one core. "
          "Because the rule was chosen after seeing some of these pictures it needs a fresh test set before it is claimed.</p>")
rest = (bo +
    "<p><b>What stands, and what does not yet.</b> Stands: on the benchmark's own pictures, against the authors' own released maps, with one scorer and paired intervals, a signature followed by a five-minute CPU search is ahead of gradient descent through a renderer, "
    "under their framing rule and more so without it, at every strictness tried. Does not stand yet: a claim in their units. We could not run their seven-view scoring, their numbers under our scorer are lower than they publish, "
    "and with many maps the two methods are level. The step that would close it is their own evaluation script on our maps, which are saved for that. "
    f"The cautious reading takes their evolutionary baseline as the anchor, because its maps are plain numbers that need no decoding: ours is {ci('ours_rn - evol')} above it under their framing and {ci('ours - evol')} in the picture's frame, "
    "and they publish their own method 0.07 above it. By that reading ours is level with theirs under their rule and ahead in the picture's frame; by the direct reading it is ahead in both. "
    "The honest title is a strong simple baseline: a classical evolution search, started from a self-similarity signature, matches or beats a learned-renderer method on its own benchmark at a fraction of the compute.</p>")
json.dump(dict(tiles=tiles, body=body, mid=mid, rest=rest, cost=cost), open(os.path.join(H, "lead_meta.json"), "w"), indent=1)
print("written")
