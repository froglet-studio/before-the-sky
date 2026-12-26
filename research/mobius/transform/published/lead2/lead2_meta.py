"""The page's words and tables for the last-leads block, written from the numbers so the two cannot drift apart.
  python3 lead2_meta.py     (reads bars.json, frozen_recipe.json, practice_table.json, bench_table.json, bench_scores.json; writes lead2_meta.json)"""
import json, os
import numpy as np
H = os.path.dirname(os.path.abspath(__file__)); J = lambda f: json.load(open(os.path.join(H, f)))
PT = J("practice_table.json"); PA = PT["arms"]; SEC = PT["seconds"]; T = J("bench_table.json"); A = T["arms"]; P = T["pairs"]; S = J("bench_scores.json"); R = J("frozen_recipe.json")
f3 = lambda x: f"{x:.3f}"; sg = lambda x: f"{x:+.3f}"; mins = lambda s: f"{s / 60:.1f}"
ci = lambda k: f"{sg(P[k]['diff'])} (95% interval {sg(P[k]['ci'][0])} to {sg(P[k]['ci'][1])})"
by = lambda k, g: f"{sg(P[k]['by_maps'][g]['diff'])} ({sg(P[k]['by_maps'][g]['ci'][0])} to {sg(P[k]['by_maps'][g]['ci'][1])})"
d = P["lead2 - their_code"]; o = P["lead2 - ours"]; L = A["lead2"]; TH = A["their_code"]; cost = S["seconds"]; total = cost["frozen_method"] + cost["first_pass"] + cost["second_pass"]
DF = np.array(S["f1"]["lead2"]) - np.array(S["f1"]["their_code"]); MED = float(np.median(DF)); BIGW, BIGL, NEAR = int((DF > 0.1).sum()), int((DF < -0.1).sum()), int((np.abs(DF) <= 0.05).sum())
shape = (f" The lead is in the mean, not in the count: on the typical picture the two are within a few hundredths (median difference {MED:+.3f}; {NEAR} of 100 within 0.05), "
         f"their maps a little ahead on more of those, while on {BIGW} pictures ours is more than 0.1 ahead and on {BIGL} more than 0.1 behind. Ours fails less often; it is not better picture for picture.")
OS = J("old_scorer.json") if os.path.exists(os.path.join(H, "old_scorer.json")) else None
cross = (f" A second scorer that shares no code with the authors' (our earlier one, every method placed by its own cloud's box) reads the same maps {OS['lead2']:.3f} against {OS['their_fix']:.3f}: {OS['diff']:+.3f} ({OS['lo']:+.3f} to {OS['hi']:+.3f}), "
         + ("the same verdict." if OS["lo"] > 0 else "which does not confirm it.")) if OS else ""
verdict = d["verdict"]; win = verdict.startswith("win"); cls = "ok" if win else "bad" if verdict == "behind" else ""
word = {"win, stretch met": "ahead, and by more than the stretch bar", "win": "ahead", "level": "level", "behind": "behind", "undecided": "undecided"}[verdict]
head = {"win, stretch met": "The last lead holds: ahead of the published method on its own table.", "win": "The last lead holds: ahead of the published method on its own table.",
        "level": "The last lead closes the gap but does not open one: level with the published method.", "behind": "The last lead does not close the gap: still behind the published method.",
        "undecided": "The last lead narrows the gap; the test cannot tell the two apart."}[verdict]
pr = PA["b_both"]; fz = PA["frozen"]
tiles = [["Put down", "compression: ties the best codec by construction, wins on no photograph", "bad"],
         [f"{d['diff']:+.2f}", f"F1 against the published method on its own 100 pictures, scored the authors' own way, after the last leads (95% interval {d['ci'][0]:+.2f} to {d['ci'][1]:+.2f}): {word}. Before them it was -0.03", cls],
         [f"{L['f1']:.2f} and {TH['f1']:.2f}", f"ours ({mins(total)} minutes, one CPU core) and their published maps (55 GPU minutes), in their units; their evolutionary baseline (180 minutes) scores {A['evol']['f1']:.2f}", ""],
         ["Proved, small", "the Mandelbrot rate law: a two-term law for marked points, checked to 13 to 33 digits; our Hausdorff version was false", ""]]
passed = [n for n, r in PA.items() if r["passes_gate"]]
body = (
    f"<p><b class=\"{cls}\">{head}</b> Garrett (17 December): \"if there is only one lead (big if) then you may as well follow it so we can focus on the tool knowing that we exhausted all avenues.\" "
    "There was one mechanism and five ways to act on it. The benchmark does not score a method's maps where the method put them: it re-places every code by the box of its own point cloud, then compares. "
    "Our search never saw that step. Its loss compared the candidate where it stood in the picture, so one stray map cost it little, and the same stray map then moved and shrank the whole drawing when the benchmark re-placed it. "
    "The verification had shown the size of this: the same maps scored 0.725 left in the picture's frame and 0.633 once re-placed.</p>"
    "<p><b>Bars first, and fresh pictures.</b> The leads, a compute cap (30 CPU minutes a picture), a gate and the verdict rule were committed before any lead was tried. "
    f"Every choice was made on {len(PT['pictures'])} new pictures drawn from the authors' own sampler, never on the benchmark's 100, and scored the authors' way. A recipe could go to the benchmark only if it gained at least 0.04 F1 over the frozen method there with the interval above zero; "
    "the benchmark run was allowed once.</p>"
    f"<p><b>On the practice pictures</b> the frozen method scores {f3(fz['f1'])}. "
    f"<b>The selection rule of 15 December does not repeat</b>: {sg(PA['selA']['diff'])} ({sg(PA['selA']['ci'][0])} to {sg(PA['selA']['ci'][1])}); with the fit measured after placement it gains {sg(PA['selA2']['diff'])}, real and under the gate. "
    f"<b>Putting the placement step inside the search's loss works</b>: a short second search from the frozen result gains {sg(PA['pol_both']['diff'])} ({sg(PA['pol_both']['ci'][0])} to {sg(PA['pol_both']['ci'][1])}), "
    f"a finer last pass on top {sg(pr['diff'])} ({sg(pr['ci'][0])} to {sg(pr['ci'][1])}), better on {pr['up']} of {len(PT['pictures'])}. {len(passed)} recipes passed the gate; the best was within 0.01 of this one at twice the cost, so this one was frozen and committed: "
    f"signature, then search, then two passes with the placement inside the loss, the second on a 256-cell grid ({mins(total)} CPU minutes a picture).</p>"
    f"<p><b class=\"{cls}\">The one benchmark run: {word}.</b> On the authors' 100 pictures, their scoring, the recipe scores <b>{f3(L['f1'])}</b> (IoU {f3(L['iou'])}) against <b>{f3(TH['f1'])}</b> ({f3(TH['iou'])}) for their published maps: {ci('lead2 - their_code')}, "
    f"better on {d['wins']} pictures and worse on {d['losses']}; IoU {sg(d['diff_iou'])} ({sg(d['ci_iou'][0])} to {sg(d['ci_iou'][1])}). By number of maps: 3 or 4, {by('lead2 - their_code', '3-4')}; 5 or 6, {by('lead2 - their_code', '5-6')}; 7 to 10, {by('lead2 - their_code', '7-10')}. "
    f"On the full view {sg(d['diff_full'])}, on the zoomed patches {sg(d['diff_zoom'])}.{shape} Against the frozen method the recipe gains {ci('lead2 - ours')} here; the practice pictures had said {sg(pr['diff'])}.{cross} "
    "The scorer is the one calibrated on 16 December, which reproduces all four of the authors' published rows within 0.016.</p>")
LAB = [("their_code", "Their published maps (gradient descent through a renderer)", "", "55 GPU min"),
       ("lead2", "Ours, after the last leads: signature, search, then the placement inside the loss", "ok", f"{mins(total)} CPU min"),
       ("ours", "Ours as verified on 16 December: signature, then search", "", f"{mins(cost['frozen_method'])} CPU min"),
       ("bestof", "The selection rule of 15 December (does not repeat on fresh pictures)", "dim", "13 CPU min"),
       ("evol", "Their evolutionary baseline", "", "180 min"), ("rand", "Ours: the plain search from a random start", "", "4.5 CPU min")]
rows = []
for k, lab, c, cst in LAB:
    if k not in A: continue
    a = A[k]; p = P.get(f"{k} - their_code"); pub = a.get("published")
    rows.append(dict(label=lab, cls=c, f1=a["f1"], iou=a["iou"], pub=f"{pub[0]:.3f} / {pub[1]:.3f}" if pub else "", full=a["f1_full"], by=list(a["by_maps"].values()), cost=cst,
                     diff=f"{sg(p['diff'])} ({sg(p['ci'][0])} to {sg(p['ci'][1])})" if p else "", dcls=("ok" if p["ci"][0] > 0 else "bad" if p["ci"][1] < 0 else "dim") if p else ""))
sig = SEC["signature"]; fr = SEC["frozen"]
PLAB = [("frozen", "The frozen method: signature, then search", fr), ("sig", "Signature alone", sig), ("rand", "Search from a random start", SEC["rand"]),
        ("selA", "Lead A: the 15 December rule, keep the best of the three by fit in the picture's frame", fr + SEC["rand"]),
        ("selA2", "Lead A2: the same rule, fit measured after the benchmark's placement", fr + SEC["rand"]),
        ("pol_both", "Lead E: the frozen result, then a short search with the placement inside the loss", fr + SEC["pol_both"]),
        ("pol_rand", "The random-start result, then the same short search", SEC["rand"] + SEC["pol_rand"]),
        ("selP", "Best of the signature and the two rows above", fr + SEC["rand"] + SEC["pol_both"] + SEC["pol_rand"]),
        ("e_sig", "Lead E in full: the whole search under the new loss, from the signature", sig + SEC["e_sig"]),
        ("e_rand", "The whole search under the new loss, from a random start", SEC["e_rand"]),
        ("selE", "Best of the signature and the two rows above", sig + SEC["e_sig"] + SEC["e_rand"]),
        ("b_both", "Leads E and B: the short search, then a finer pass on a 256-cell grid (the recipe frozen)", fr + SEC["pol_both"] + SEC["b_both"]),
        ("selD", "Lead D: best of every candidate above", fr + SEC["rand"] + SEC["pol_both"] + SEC["pol_rand"] + SEC["e_sig"] + SEC["e_rand"] + SEC["b_both"])]
prac = [dict(label=lab, f1=PA[k]["f1"], iou=PA[k]["iou"], by=PA[k]["by_maps"], cost=f"{mins(c)} min", gate="passes" if PA[k]["passes_gate"] else "", cls="ok" if k == "b_both" else "",
             diff="" if k == "frozen" else f"{sg(PA[k]['diff'])} ({sg(PA[k]['ci'][0])} to {sg(PA[k]['ci'][1])})", dcls="ok" if PA[k]["ci"][0] > 0 and k != "frozen" else "bad" if PA[k]["ci"][1] < 0 else "dim") for k, lab, c in PLAB if k in PA]
meaning = {
    "win, stretch met": "On the benchmark's own table, in its own units, a classical search started from a self-similarity signature now scores above the published gradient method on average, at 12 CPU minutes against 55 GPU minutes. "
                        "After the false win of 15 December this one was held to more: bars and recipe committed first, settings from fresh pictures, the authors' own scoring, a second scorer. It could be written up as a short note, with the limits below stated in it and one step first: "
                        "rerun the two added passes on the authors' picture files instead of our drawings of them, which needs a session that can reach their host.",
    "win": "On the benchmark's own table, in its own units, a classical search started from a self-similarity signature now scores above the published gradient method, at a few CPU minutes against 55 GPU minutes. The margin is small; it could be written up as a strong cheap baseline that matches or edges the published method, with the limits below stated in it.",
    "level": "The gap of 16 December is closed and no lead is opened. A classical search started from a self-similarity signature matches the published gradient method on its own table at a few CPU minutes against 55 GPU minutes. That is a strong baseline, not a result that beats the published method.",
    "behind": "The mechanism was real and worth what the practice pictures said, and it is not enough. The published gradient method stays ahead on its own table. The inverse is second, ahead of their three baselines, at a few CPU minutes.",
    "undecided": "The gap is smaller and the test cannot tell the two methods apart. That is not a win."}[verdict]
rest = (
    f"<p><b>What this means.</b> {meaning} The question is now closed as Garrett asked: every lead on the list was run to its end on fresh pictures, the one that survived got its one run, and the work goes to the tool. "
    "The part worth keeping for the tool is plain: score a candidate the way it will be judged. Placing the candidate by its own box inside the loss makes a stray map expensive, which is what an editor that fits maps to a drawing wants too.</p>"
    "<p class=\"dim\">Limits. This is the third time this method family has been read on the benchmark's 100 pictures (the frozen run, the selection rule, this recipe), and the leads were suggested by the benchmark's aggregate numbers; "
    "the settings were chosen on fresh pictures only, and the gain there predicted the gain here. The two added passes saw the true code drawn at the benchmark's 1,024 pixels by our renderer, a stand-in for the authors' picture file, which this environment cannot download "
    "(on 15 December our drawings matched their files at a median F1 of 0.986); the search reads only that picture's pixels. A resumed run: the machine restarted at picture 60 of the second pass, finished pictures were kept and the rest run with the same seeds. "
    "The six random patches a picture are our draw of their sampler, the same draw for every method; their GPU renderer is replaced by the CPU one checked on 16 December. "
    f"Views never filled to 50 million points after 4 billion: {L['short_views']} of the recipe's 700, {TH['short_views']} of theirs. Their method always returns 10 maps; so does ours.</p>")
cols = [("their_code", "Their maps"), ("ours", "Ours, 16 December"), ("lead2", "Ours, after the last leads")]; N = S["maps"]
prow = [[i, N[i]] + [round(float(S["f1"][k][i]), 3) for k, _ in cols] + [round(float(S["f1"]["lead2"][i] - S["f1"]["their_code"][i]), 3)] for i in range(100)]
# ---------- the rerun on the authors' picture files (rerun_bars.json), when it has been run ----------
if os.path.exists(os.path.join(H, "bench_png_table.json")):
    X = J("bench_png_table.json"); XA = X["arms"]; XP = X["pairs"]; SP = J("bench_png_scores.json"); MT = J("png_match.json"); OP = J("old_scorer_png.json") if os.path.exists(os.path.join(H, "old_scorer_png.json")) else None
    G = XA["lead2png"]; dp = XP["lead2png - their_code"]; ds = XP["lead2png - lead2"]; do = XP["lead2png - ours"]; cp = SP["seconds"]; tot = cp["frozen_method"] + cp["first_pass"] + cp["second_pass"]
    xc = lambda k: f"{sg(XP[k]['diff'])} (95% interval {sg(XP[k]['ci'][0])} to {sg(XP[k]['ci'][1])})"; xb = lambda k, g: f"{sg(XP[k]['by_maps'][g]['diff'])} ({sg(XP[k]['by_maps'][g]['ci'][0])} to {sg(XP[k]['by_maps'][g]['ci'][1])})"
    state = "confirmed" if dp["ci"][0] > 0 else "reversed" if dp["ci"][1] < 0 else "not confirmed"; stretch = state == "confirmed" and dp["diff"] >= 0.05; rc = "ok" if state == "confirmed" else "bad"
    D2 = np.array(SP["f1"]["lead2png"]) - np.array(SP["f1"]["their_code"]); m2 = float(np.median(D2)); bw, bl, nr = int((D2 > 0.1).sum()), int((D2 < -0.1).sum()), int((np.abs(D2) <= 0.05).sum())
    rhead = {"confirmed": "Confirmed on the authors' own picture files (19 December): ahead of the published method on its own table.",
             "not confirmed": "Not confirmed on the authors' own picture files (19 December): the win below is withdrawn to level.",
             "reversed": "Reversed on the authors' own picture files (19 December): behind the published method; the win below is withdrawn."}[state]
    cross2 = (f" The second scorer, which shares no code with the authors', reads these maps {OP['lead2']:.3f} against {OP['their_fix']:.3f}: {OP['diff']:+.3f} ({OP['lo']:+.3f} to {OP['hi']:+.3f}).") if OP else ""
    IC = J("independent_copy.json") if os.path.exists(os.path.join(H, "independent_copy.json")) else None
    indep = (f" An independent copy on a second machine (its own download of the authors' files, a fresh clone and build) returned the same maps on all 100 pictures and the same score, {IC['f1']:.3f}: the run repeats exactly. That is reproducibility, not new evidence, since code and seeds are the same.") if IC else ""
    rerun = (
        f"<p><b class=\"{rc}\">{rhead}</b> Garrett (19 December): \"if there is a potential to show we did something better than anything known and there is an open call to do exactly that then we should continue.\" "
        "The run below had one step owed: its two added passes read our own drawing of each picture, because this thread cannot reach the authors' host. A second thread on a machine that can fetched their 100 picture files (checksums match), "
        "and the rule for the rerun was committed before any file was read: nothing changes but the input picture, one run, confirmed only if the interval against their maps stays above zero, otherwise the win is withdrawn. "
        f"Their files match our drawings at a mean F1 of {MT['mean_f1']:.3f} a picture (median {MT['median_f1']:.3f}, lowest {MT['min_f1']:.3f}).</p>"
        f"<p><b class=\"{rc}\">Reading their files, the recipe scores {f3(G['f1'])}</b> (IoU {f3(G['iou'])}) against <b>{f3(XA['their_code']['f1'])}</b> ({f3(XA['their_code']['iou'])}) for their published maps: {xc('lead2png - their_code')}"
        + (", win and stretch bars met" if stretch else ", win bar met" if state == "confirmed" else "") +
        f"; better on {dp['wins']} pictures and worse on {dp['losses']}; IoU {sg(dp['diff_iou'])} ({sg(dp['ci_iou'][0])} to {sg(dp['ci_iou'][1])}). By number of maps: 3 or 4, {xb('lead2png - their_code', '3-4')}; 5 or 6, {xb('lead2png - their_code', '5-6')}; "
        f"7 to 10, {xb('lead2png - their_code', '7-10')}. Against the run on our drawings: {xc('lead2png - lead2')}. Against the frozen method: {xc('lead2png - ours')}. "
        f"The shape is the same: median difference {m2:+.3f}, {nr} of 100 within 0.05, ours more than 0.1 ahead on {bw} pictures and more than 0.1 behind on {bl}.{cross2}{indep} Cost {mins(tot)} CPU minutes a picture.</p>")
    body = rerun + "<p class=\"dim\"><b>Below: the run of 18 December, as written then.</b></p>" + body
    w2 = "ahead" + (", and by more than the stretch bar" if stretch else "") if state == "confirmed" else "level: not confirmed" if state == "not confirmed" else "behind"
    tiles[1] = [f"{dp['diff']:+.2f}", f"F1 against the published method on its own 100 pictures, reading the authors' own picture files and scored the authors' own way (95% interval {dp['ci'][0]:+.2f} to {dp['ci'][1]:+.2f}): {w2}. Before the last leads it was -0.03", rc if state != "not confirmed" else ""]
    tiles[2] = [f"{G['f1']:.2f} and {XA['their_code']['f1']:.2f}", f"ours ({mins(tot)} minutes, one CPU core) and their published maps (55 GPU minutes), in their units; their evolutionary baseline (180 minutes) scores {XA['evol']['f1']:.2f}", ""]
    p = dp; rows.insert(1, dict(label="Ours, the same recipe reading the authors' picture files (19 December)", cls="ok", f1=G["f1"], iou=G["iou"], pub="", full=G["f1_full"], by=list(G["by_maps"].values()), cost=f"{mins(tot)} CPU min",
                                diff=f"{sg(p['diff'])} ({sg(p['ci'][0])} to {sg(p['ci'][1])})", dcls="ok" if p["ci"][0] > 0 else "bad" if p["ci"][1] < 0 else "dim"))
    rows[2]["label"] = "Ours, the recipe reading our drawings of the pictures (18 December)"; rows[2]["cls"] = ""
    cols = [("their_code", "Their maps"), ("ours", "Ours, 16 December"), ("lead2", "Recipe, our drawings"), ("lead2png", "Recipe, their files")]
    prow = [[i, N[i]] + [round(float(SP["f1"][k][i]), 3) for k, _ in cols] + [round(float(SP["f1"]["lead2png"][i] - SP["f1"]["their_code"][i]), 3)] for i in range(100)]
    step = " and one step first: rerun the two added passes on the authors' picture files instead of our drawings of them, which needs a session that can reach their host."
    assert step in rest or not win
    rest = rest.replace(step, "." + (" The step that was owed, rerunning the two added passes on the authors' picture files, is now done (above), and the result stands on their files." if state == "confirmed" else " That rerun is now done (above) and did not confirm the win; the claim is withdrawn to what the rerun shows."))
    rest = rest.replace("This is the third time this method family has been read on the benchmark's 100 pictures (the frozen run, the selection rule, this recipe)", "This method family has now been read four times on the benchmark's 100 pictures (the frozen run, the selection rule, this recipe on our drawings, this recipe on their files)")
    old = "The two added passes saw the true code drawn at the benchmark's 1,024 pixels by our renderer, a stand-in for the authors' picture file, which this environment cannot download "
    assert old in rest
    rest = rest.replace(old, "On 18 December the two added passes saw the true code drawn at the benchmark's 1,024 pixels by our renderer, a stand-in for the authors' picture file; the rerun of 19 December read the authors' files themselves and is the result to quote "
                             "(the frozen method's first stage read their files from the start) ")
    rest = rest.replace(" (on 15 December our drawings matched their files at a median F1 of 0.986)", "")
    rest = rest.replace("A resumed run: the machine restarted", "The 18 December run was resumed once: the machine restarted")
    rest = rest.replace(f"Views never filled to 50 million points after 4 billion: {L['short_views']} of the recipe's 700", f"Views never filled to 50 million points after 4 billion: {G['short_views']} of the recipe's 700 on their files")
    verdict = verdict + "; on their files: " + state
# ---------- the gradient polish (sharp_bars.json), when its one benchmark run has been made ----------
if os.path.exists(os.path.join(H, "sharp_bench.json")):
    SB = J("sharp_bench.json"); G1 = J("sharp_gate1.json"); G2 = J("sharp_gate2.json"); SA = SB["arms"]; sv = SB["against_their_maps"]; sr = SB["against_the_recipe"]; PP = SB["picture_by_picture"]; pv, pr2, po = PP["against_their_maps"], PP["against_the_recipe"], PP["recipe_against_their_maps"]
    BX = SB["boxes"]; vd = SB["verdict"]; nn = len(SB["maps"]); c3 = lambda q: f"{sg(q['diff'])} (95% interval {sg(q['ci'][0])} to {sg(q['ci'][1])})"; gg = lambda g: f"{sg(g['difference']['f1'])} ({sg(g['difference']['interval'][0])} to {sg(g['difference']['interval'][1])})"
    sb = lambda q, g: f"{sg(q['by_maps'][g]['diff'])} ({sg(q['by_maps'][g]['ci'][0])} to {sg(q['by_maps'][g]['ci'][1])})"; mean_ok = vd["mean"] == "ahead in the mean"; pw = vd["pictures"]
    shead = ("Not adopted (25 December): with a gradient polish the mean no longer leads." if not mean_ok else
             {"clearly ahead picture by picture": f"Further ahead in the mean, and now ahead picture by picture (25 December): better than the published maps on {pv['ahead']} of {nn} pictures.",
              "ahead picture by picture": f"A wider lead, and now ahead on more than half the pictures (25 December): better than the published maps on {pv['ahead']} of {nn}.",
              "level picture by picture": f"A wider lead in the mean; picture by picture the two are level (25 December): better than the published maps on {pv['ahead']} of {nn}.",
              "behind picture by picture": f"A wider lead in the mean; picture by picture still behind (25 December): better than the published maps on {pv['ahead']} of {nn}."}[pw])
    sc = "ok" if mean_ok and pw in ("clearly ahead picture by picture", "ahead picture by picture") else "" if mean_ok else "bad"
    w = pv["where_both_score_at_least_0_7"]; wo = po["where_both_score_at_least_0_7"]; S2 = SB.get("second_scorer"); t85 = pv["where_arm_b_scores"]["at least 0.85"]; o85 = po["where_arm_b_scores"]["at least 0.85"]
    cross3 = (f" The second scorer, which shares no code with the authors', reads these maps {S2['sharp']:.3f} against {S2['their_maps']:.3f}: {sg(S2['against_their_maps']['diff'])} ({sg(S2['against_their_maps']['ci'][0])} to {sg(S2['against_their_maps']['ci'][1])}), ahead on {S2['against_their_maps']['ahead']} pictures.") if S2 else ""
    sharp = (
        f"<p><b class=\"{sc}\">{shead}</b> Garrett (25 December): \"Continue on all research threads.\" The result below had a known shape: ahead in the mean because it fails less often, and a little behind on most pictures, by 0.012 to 0.02 wherever both methods solve the picture. "
        "The question was whether a last pass could close that, reading only the input picture. The leads, two gates, the verdict rule and a stop rule (a failed gate means no benchmark run) were committed before anything was tried.</p>"
        "<p><b>What did not work, and why.</b> Four more passes of the same derivative-free search, under losses closer and closer to the benchmark's own drawing, each gained under 0.01. "
        f"The reason turned out to be in our maps, not in the loss: they throw rare far-off points. The attractor's exact bounding box is more than 2% wider than the box the benchmark samples on {BX['recipe']['exact_over_1_02_times_sampled']} of the 100 pictures for our maps, "
        f"and on {BX['true']['exact_over_1_02_times_sampled']} for the true maps" + (f" and {BX['published']['exact_over_1_02_times_sampled']} for the published maps" if "published" in BX else "") + ". The benchmark places every drawing by that sampled box, so ours shifted from one scoring to the next. "
        "Our drawings of solved pictures were also 14% too full. A search that cannot feel which way to move a map by a pixel cannot fix either.</p>"
        "<p><b>What worked: a gradient polish.</b> The same loss, made differentiable, with the exact gradient followed back along every walker's path, the drawing placed by the benchmark's own sampled box, and a penalty on far points. "
        f"About {SB['seconds_a_picture'] / 60:.0f} CPU minutes a picture on top of the recipe, kept only where two full benchmark-style drawings are not worse. One setting was chosen on 8 practice pictures and fixed. "
        f"<b>Gate 1</b>, the 24 practice pictures: {gg(G1)} over the recipe, {G1['difference']['up']} up and {G1['difference']['down']} down. <b>Gate 2</b>, 24 new pictures it had never seen, once: {gg(G2)}, {G2['difference']['up']} up and {G2['difference']['down']} down. Both passed, so it got its one benchmark run.</p>"
        f"<p><b class=\"{sc}\">The one benchmark run.</b> On the authors' 100 pictures and scoring it reaches <b>{f3(SA['sharp']['f1'])}</b> (IoU {f3(SA['sharp']['iou'])}) against <b>{f3(SA['their_maps']['f1'])}</b> ({f3(SA['their_maps']['iou'])}) for their published maps: {c3(sv)}; "
        f"against the recipe below {c3(sr)}, {pr2['ahead']} pictures up and {pr2['behind']} down. <b>Picture by picture it is better than their maps on {pv['ahead']} and worse on {pv['behind']}</b> (the recipe: {po['ahead']} and {po['behind']}); "
        f"median difference {pv['median']:+.3f} (the recipe's {po['median']:+.3f}); more than 0.1 ahead on {pv['ahead_by_over_0_1']}, more than 0.1 behind on {pv['behind_by_over_0_1']}. "
        f"Where both methods score at least 0.7 ({w['pictures']} pictures) the difference is {sg(w['difference'])} ({sg(w['interval'][0])} to {sg(w['interval'][1])}), ahead on {w['ahead']}; the recipe was {sg(wo['difference'])} there. "
        f"By number of maps: 3 or 4, {sb(sv, '3-4')}; 5 or 6, {sb(sv, '5-6')}; 7 to 10, {sb(sv, '7-10')}. "
        + (f"The far points are gone from most pictures: exact box over the sampled one on {BX['sharp']['exact_over_1_02_times_sampled']} (was {BX['recipe']['exact_over_1_02_times_sampled']}). " if "sharp" in BX else "")
        + f"By the rule written first: {vd['mean']}; {pw}. <b>How firm the count is:</b> {vd['how_firm']}" + (", and 61 is exactly the bar for \"clearly\"" if pv["ahead"] == 61 else "") + f". Read it as ahead on a clear majority, not as a settled {pv['ahead']}. "
          f"On the pictures the published method solves best (their maps at 0.85 or more, {t85['pictures']} pictures) ours is still behind, {sg(t85['difference'])} ({sg(t85['interval'][0])} to {sg(t85['interval'][1])}), ahead on {t85['ahead']}: that gap halved (it was {sg(o85['difference'])}) and did not close.{cross3} Cost {SB['cpu_minutes_total']} CPU minutes a picture in all, against 55 GPU minutes.</p>"
        "<p class=\"dim\">Limits of this step. It is the fifth reading of the benchmark's 100 pictures by this method family, and the lead was suggested by their per-picture numbers; the setting was fixed on practice pictures and held on new ones before the run. "
        "The method is no longer gradient-free: signature, search, the recipe's two passes, then gradient descent. The scorer is still our CPU rebuild of the authors' evaluation. "
        "The maps sent to the authors on 20 December are the recipe's, below, and stay as sent; these are a second file.</p>")
    body = sharp + "<p class=\"dim\"><b>Below: the rerun of 19 December and the run of 18 December, as written then.</b></p>" + body
    tiles[1] = [f"{sv['diff']:+.2f}", f"F1 against the published method on its own 100 pictures, scored the authors' own way (95% interval {sv['ci'][0]:+.2f} to {sv['ci'][1]:+.2f}); better on {pv['ahead']} of {nn} pictures" + (f" ({S2['against_their_maps']['ahead']} by a second scorer)" if S2 else "") + f". Before the gradient polish it was {dp['diff']:+.2f} and {po['ahead']} of {nn}", sc]
    tiles[2] = [f"{SA['sharp']['f1']:.2f} and {SA['their_maps']['f1']:.2f}", f"ours ({SB['cpu_minutes_total']:.0f} minutes, one CPU core) and their published maps (55 GPU minutes), in their units; their evolutionary baseline (180 minutes) scores {XA['evol']['f1']:.2f}", ""]
    a = SA["sharp"]; rows.insert(1, dict(label="Ours, the recipe with the gradient polish (25 December)", cls="ok", f1=a["f1"], iou=a["iou"], pub="", full=a["f1_full"], by=list(a["by_maps"].values()), cost=f"{SB['cpu_minutes_total']} CPU min",
                                         diff=f"{sg(sv['diff'])} ({sg(sv['ci'][0])} to {sg(sv['ci'][1])})", dcls="ok" if sv["ci"][0] > 0 else "bad" if sv["ci"][1] < 0 else "dim"))
    rows[2]["cls"] = ""
    cols = cols + [("sharp", "With the gradient polish")]; fs = SB["f1"]["sharp"]
    prow = [r[:-1] + [round(float(fs[i]), 3), round(float(fs[i] - SP["f1"]["their_code"][i]), 3)] for i, r in enumerate(prow)]
    rest = ("<p><b>After the gradient polish (25 December).</b> The paragraphs below were written for the recipe before it and still hold for that recipe. What changes: the method's last step now descends a gradient, so it is no longer derivative-free; "
            f"it costs {SB['cpu_minutes_total']:.0f} CPU minutes a picture; it is ahead on a clear majority of pictures and not only in the mean; and this is the fifth reading of the benchmark's pictures. "
            "For the tool the lesson is the same one, sharper: draw the candidate the way the judge draws it, and when the search stalls a pixel or two off, follow the gradient of that same loss.</p>") + rest
    verdict = verdict + "; with the gradient polish: " + vd["mean"] + ", " + pw
json.dump(dict(verdict=verdict, tiles=tiles, body=body, rest=rest, rows=rows, practice=prac, cols=[h for _, h in cols] + ["Ours minus theirs"], pictures=prow), open(os.path.join(H, "lead2_meta.json"), "w"), indent=1)
print("written", verdict)
