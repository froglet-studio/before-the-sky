"""The page's words and tables for the verification block, written from the numbers so the two cannot drift apart.
  python3 verify_meta.py     (reads verify_table.json, verify_scores.json, gen_check.json, old_scorer.json; writes verify_meta.json)"""
import json, os
import numpy as np
H = os.path.dirname(os.path.abspath(__file__)); J = lambda f: json.load(open(os.path.join(H, f)))
T = J("verify_table.json"); A = T["arms"]; P = T["pairs"]; S = J("verify_scores.json"); G = J("gen_check.json")
OLD = J("old_scorer.json") if os.path.exists(os.path.join(H, "old_scorer.json")) else None
f2 = lambda x: f"{x:.2f}"; f3 = lambda x: f"{x:.3f}"; sg = lambda x: f"{x:+.3f}"
ci = lambda k: f"{sg(P[k]['diff'])} (95% interval {sg(P[k]['ci'][0])} to {sg(P[k]['ci'][1])})"
by = lambda k, g: f"{sg(P[k]['by_maps'][g]['diff'])} ({sg(P[k]['by_maps'][g]['ci'][0])} to {sg(P[k]['by_maps'][g]['ci'][1])})"
d = P["ours - their_code"]; e = P["ours - evol"]; gaps = [abs(A[k]["gap_f1"]) for k in ("their_code", "evol", "cuckoo", "nr")]
gen_t = np.mean([np.mean(r["theirs_vs_cfview"]) for r in G]); gen_c = np.mean([np.mean(r["cfview_vs_cfview"]) for r in G])
tiles = [["Put down", "compression: ties the best codec by construction, wins on no photograph", "bad"],
         [f"{d['diff']:+.2f}", f"F1 behind the published method on its own 100 pictures, scored the authors' own way (95% interval {d['ci'][0]:+.2f} to {d['ci'][1]:+.2f}). The win reported on 15 December came from decoding their maps wrongly", "bad"],
         [f"{A['ours']['f1']:.2f} and {A['their_code']['f1']:.2f}", f"signature then search (8.5 minutes, one CPU core) and their published maps (55 GPU minutes), in their units; their evolutionary baseline (180 minutes) scores {A['evol']['f1']:.2f}", ""],
         ["Proved, small", "the Mandelbrot rate law: a two-term law for marked points, checked to 13 to 33 digits; our Hausdorff version was false", ""]]
body = (
    "<p><b class=\"bad\">Verified with the authors' own scoring (16 December): the win does not hold.</b> Garrett asked for the result to be verified. The authors' code is public, so this time it was read rather than guessed at, "
    "and it showed two things. First, how their table is scored: seven views of every picture (the full view and six random patches at up to 8 times zoom), every method's maps and the true maps drawn by one renderer that places each by its own point cloud, "
    "50 million points inside each view, the middle three quarters of each view kept, a pixel counted when it is above zero. Second, how their saved maps are decoded, and it is not how our first run decoded them: "
    f"the two decodes agree on only {T['decode']['agree']} of 1,000 maps. So the 15 December comparison was against damaged copies of their maps.</p>"
    "<p><b>The rebuilt scorer is in their units.</b> Their scoring was rebuilt on a CPU (their own F1 and IoU functions, run unchanged; our stand-in for their GPU renderer agrees with their own point generator, run unchanged, "
    f"as closely as it agrees with itself: mean F1 {gen_t:.3f} between the two and {gen_c:.3f} between two runs of the stand-in, on {len(G)} codes at a reduced point count). Bars were committed before any method was scored: the scorer must reproduce their published table within 0.03, and the verdict is the paired 95% interval of our F1 minus theirs. "
    f"It reproduces all four of their rows within {max(gaps):.3f}: their method {A['their_code']['f1']:.3f} (they publish 0.691), their evolutionary baseline {A['evol']['f1']:.3f} (0.621), cuckoo search {A['cuckoo']['f1']:.3f} (0.490), neural regression {A['nr']['f1']:.3f} (0.161).</p>"
    f"<p><b class=\"bad\">Verdict against the bars: behind.</b> The frozen run's maps, unchanged, score <b>{A['ours']['f1']:.3f}</b> (IoU {A['ours']['iou']:.3f}) against <b>{A['their_code']['f1']:.3f}</b> ({A['their_code']['iou']:.3f}) for their published maps: {ci('ours - their_code')}, "
    f"better on {d['wins']} pictures and worse on {d['losses']}. With 3 or 4 maps the two are level ({by('ours - their_code', '3-4')}); with 5 or 6, {by('ours - their_code', '5-6')}; with 7 to 10 ours is clearly behind ({by('ours - their_code', '7-10')}). "
    f"Ours is ahead of their evolutionary baseline, {ci('ours - evol')}, and far ahead of cuckoo search and neural regression. So on their table signature-then-search is second: behind gradient descent through a renderer at 55 GPU minutes, "
    "ahead of their three baselines, at 8.5 minutes on one CPU core.</p>")
rows = []
LAB = [("gt2", "The true maps, drawn a second time (the ceiling of their protocol)", "", ""), ("their_code", "Their published maps, decoded as their code decodes them", "", "55 GPU minutes"),
       ("evol", "Their evolutionary baseline", "", "180 minutes"), ("cuckoo", "Their cuckoo-search baseline", "", "540 minutes"), ("nr", "Their neural-regression baseline", "", ""),
       ("ours", "Ours: signature, then search (the frozen run's maps)", "ok", "8.5 minutes, one CPU core"), ("rand", "Ours: the plain search from a random start", "", "4.5 minutes, one CPU core"),
       ("bestof", "Follow-up rule (chosen after seeing pictures; not a claim)", "dim", "13 minutes, one CPU core"), ("their_old", "Their maps as our first run decoded them (wrong)", "dim", "")]
for k, lab, cls, cost in LAB:
    if k not in A: continue
    a = A[k]; p = P.get(f"{k} - their_code") if k != "gt2" else None; pub = a.get("published")
    rows.append(dict(label=lab, cls=cls, f1=a["f1"], iou=a["iou"], pub=f"{pub[0]:.3f} / {pub[1]:.3f}" if pub else "", full=a["f1_full"], zoom=a["f1_zoom"], by=list(a["by_maps"].values()), cost=cost,
                     diff=f"{sg(p['diff'])} ({sg(p['ci'][0])} to {sg(p['ci'][1])})" if p else "", dcls=("ok" if p["ci"][0] > 0 else "bad" if p["ci"][1] < 0 else "dim") if p else ""))
old = ""
if OLD: old = (f" Scored again with our earlier scorer, their correctly decoded maps get {OLD['their_fix']:.2f}, not {OLD['their']:.2f}, and ours under their framing rule ({OLD['ours_rn']:.2f}) is {OLD['diff']:+.3f} "
               f"({OLD['lo']:+.3f} to {OLD['hi']:+.3f}) against them: the earlier scorer, fed the right maps, " + ("agrees." if OLD["hi"] < 0 else "calls it level." if OLD["lo"] < 0 else "still has ours ahead, so the two scorers differ.") )
extra = ""
if "rand" in A: extra += f" The plain random-start search scores {A['rand']['f1']:.3f} their way."
if "bestof" in A: extra += f" The follow-up rule scores {A['bestof']['f1']:.3f} ({ci('bestof - their_code')} against their maps); it was chosen after seeing some of these pictures, so it is not a claim."
rest = (
    "<p><b>What went wrong on 15 December.</b> Their checkpoints store two raw 2 by 2 matrices a map; their code turns each into an orthogonal factor with a QR step and multiplies factor, stretch, factor. "
    "Our reader rebuilt the factors with the signs of a textbook Gram-Schmidt and transposed the second one; their library returns a reflection with other signs and their code does not transpose. "
    f"The damaged maps still drew recognisable pictures, because each map's shift carries the layout, which is how the error passed for a strict scorer: they scored {A['their_old']['f1']:.3f} their way against {A['their_code']['f1']:.3f} decoded correctly."
    if "their_old" in A else "<p><b>What went wrong on 15 December.</b> Our reader decoded their checkpoints with the wrong signs.") + old + (
    " The warning was on the page at the time: their method came out level with their own evolutionary baseline, where they publish it 0.07 ahead. That was the decode, not the scorer.</p>"
    f"<p><b>What stands.</b> Our own numbers, the three baselines and the ordering among our arms.{extra} A classical evolution search started from a self-similarity signature takes second place on a published benchmark, "
    "above the benchmark's own evolutionary baseline, in minutes on one CPU core; with 3 or 4 maps it is level with the published method. That is a useful baseline and an honest one. It is not a result that beats the published method, "
    "and it should not be written up as one.</p>"
    "<p class=\"dim\">Limits of the verification: the six random patches a picture are our draw of their sampler, because theirs were not published (the spread this adds to an average is under 0.003); their GPU renderer is replaced by a CPU one that writes the same above-zero picture; "
    f"a code whose points never reach a view is scored as it stands after 4 billion points ({A['ours']['short_views']} of our 700 views, {A['their_code']['short_views']} of theirs, {A['evol']['short_views']} of the evolutionary baseline's). "
    f"Two drawings of the true maps agree at {A['gt2']['f1']:.3f} under this protocol, not 1, because each drawing sets its own frame from a random batch.</p>")
N = S["maps"]; cols = [("their_code", "Their maps"), ("evol", "Their evolutionary"), ("ours", "Signature, then search")]
prow = [[i, N[i]] + [round(float(np.mean(S["f1"][k][i])), 3) for k, _ in cols] + [round(float(np.mean(S["f1"]["ours"][i]) - np.mean(S["f1"]["their_code"][i])), 3)] for i in range(100)]
json.dump(dict(tiles=tiles, body=body, rest=rest, rows=rows, cols=[h for _, h in cols] + ["Ours minus theirs"], pictures=prow), open(os.path.join(H, "verify_meta.json"), "w"), indent=1)
print("written")
