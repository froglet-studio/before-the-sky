"""Prints README block 2c from the numbers (practice_table.json, bench_table.json, bench_scores.json), so the text cannot drift from them.
  python3 lead2_readme.py"""
import json, os
H = os.path.dirname(os.path.abspath(__file__)); J = lambda f: json.load(open(os.path.join(H, f)))
PT = J("practice_table.json"); PA = PT["arms"]; SEC = PT["seconds"]; T = J("bench_table.json"); A = T["arms"]; P = T["pairs"]; S = J("bench_scores.json")
sg = lambda x: f"{x:+.3f}"; f3 = lambda x: f"{x:.3f}"; mn = lambda s: f"{s / 60:.1f}"
pc = lambda k: f"{sg(PA[k]['diff'])} ({sg(PA[k]['ci'][0])} to {sg(PA[k]['ci'][1])})"
ci = lambda k: f"{sg(P[k]['diff'])} ({sg(P[k]['ci'][0])} to {sg(P[k]['ci'][1])})"
by = lambda k, g: f"{sg(P[k]['by_maps'][g]['diff'])} ({sg(P[k]['by_maps'][g]['ci'][0])} to {sg(P[k]['by_maps'][g]['ci'][1])})"
d = P["lead2 - their_code"]; L = A["lead2"]; TH = A["their_code"]; c = S["seconds"]; total = c["frozen_method"] + c["first_pass"] + c["second_pass"]; v = d["verdict"]
sig, fr = SEC["signature"], SEC["frozen"]
cost = dict(frozen=fr, sig=sig, rand=SEC["rand"], selA=fr + SEC["rand"], selA2=fr + SEC["rand"], pol_both=fr + SEC["pol_both"], pol_rand=SEC["rand"] + SEC["pol_rand"],
            selP=fr + SEC["rand"] + SEC["pol_both"] + SEC["pol_rand"], e_sig=sig + SEC["e_sig"], e_rand=SEC["e_rand"], selE=sig + SEC["e_sig"] + SEC["e_rand"], b_both=fr + SEC["pol_both"] + SEC["b_both"],
            selD=fr + SEC["rand"] + SEC["pol_both"] + SEC["pol_rand"] + SEC["e_sig"] + SEC["e_rand"] + SEC["b_both"])
name = dict(frozen="the frozen method: signature, then search", sig="signature alone", rand="search from a random start", selA="lead A: the 15 December rule (best of the three, fit in the picture's frame)",
            selA2="lead A2: the same rule, fit measured after the benchmark's placement", pol_both="lead E: the frozen result, then a short search with the placement inside the loss",
            pol_rand="the random-start result, then the same short search", selP="best of the signature and the two rows above", e_sig="lead E in full: the whole search under the new loss, from the signature",
            e_rand="the whole search under the new loss, from a random start", selE="best of the signature and the two rows above", b_both="**leads E and B: the short search, then a finer pass on a 256-cell grid (frozen)**",
            selD="lead D: best of every candidate above")
title = {"win, stretch met": "ahead of the published method on its own table, by more than the stretch bar", "win": "ahead of the published method on its own table", "level": "level with the published method; the gap is closed, no lead is opened",
         "behind": "still behind the published method", "undecided": "the gap is narrower and the test cannot tell the two apart"}[v]
print(f"**2c. The last leads (17 December; `transform/published/lead2/`): {title}.**")
print("Garrett: \"if there is only one lead (big if) then you may as well follow it so we can focus on the tool knowing that we")
print("exhausted all avenues.\" There was one mechanism and five ways to act on it. The benchmark re-places every code by the box")
print("of its own point cloud before it compares; our search's loss compared the candidate where it stood in the picture, so a")
print("stray map cost it little and then moved and shrank the whole drawing when re-placed (2b: the same maps score 0.725 left")
print("in the picture's frame, 0.633 re-placed).")
print()
print("*Bars first* (`bars.json`, committed before any lead was tried): the leads; a cap of 30 CPU minutes a picture; every")
print(f"choice made on {len(PT['pictures'])} fresh pictures from the authors' own sampler (`fresh.py`, their `sample_system` run unchanged),")
print("scored the authors' way (`their_score.py`); a recipe may go to the benchmark only if it gains at least 0.04 F1 over the")
print("frozen method there with the paired 95% interval above zero; of those, the highest, or the cheaper of two within 0.01;")
print("one benchmark run; win if the interval of recipe minus their maps is above zero, level if it holds zero within 0.03.")
print()
print("| 24 practice pictures, their scoring | F1 | IoU | against the frozen method (95% interval) | CPU min a picture | gate |")
print("|---|---|---|---|---|---|")
for k in ("frozen", "sig", "rand", "selA", "selA2", "pol_both", "pol_rand", "selP", "e_sig", "e_rand", "selE", "b_both", "selD"):
    r = PA[k]; print(f"| {name[k]} | {f3(r['f1'])} | {f3(r['iou'])} | {'' if k == 'frozen' else pc(k)} | {mn(cost[k])} | {'passes' if r['passes_gate'] else ''} |")
print()
print(f"The selection rule of 15 December does not repeat on fresh pictures ({pc('selA')}); measured after placement it is real and")
print(f"under the gate ({pc('selA2')}). The placement inside the loss is what works: {pc('pol_both')} from a short second search, {pc('b_both')}")
print(f"with the finer pass, better on {PA['b_both']['up']} of {len(PT['pictures'])}. The best of every candidate is {PA['selD']['f1'] - PA['b_both']['f1']:.3f} higher at twice the cost, so by the rule the")
print("cheaper one was frozen (`frozen_recipe.json`, committed before the run).")
print()
print(f"**The one benchmark run (`bench.sh`): {v.replace('win, stretch met', 'win, stretch met').replace('win', 'a win', 1) if v.startswith('win') else v}.** Recipe {f3(L['f1'])} / {f3(L['iou'])}, their maps {f3(TH['f1'])} / {f3(TH['iou'])}: {ci('lead2 - their_code')},")
print(f"better on {d['wins']} pictures and worse on {d['losses']}; IoU {sg(d['diff_iou'])} ({sg(d['ci_iou'][0])} to {sg(d['ci_iou'][1])}). By number of maps: 3 or 4, {by('lead2 - their_code', '3-4')};")
print(f"5 or 6, {by('lead2 - their_code', '5-6')}; 7 to 10, {by('lead2 - their_code', '7-10')}. Full view {sg(d['diff_full'])}, zoomed patches {sg(d['diff_zoom'])}.")
import numpy as np
DF = np.array(S["f1"]["lead2"]) - np.array(S["f1"]["their_code"])
print(f"The lead is in the mean, not in the count: median difference {float(np.median(DF)):+.3f}, {int((np.abs(DF) <= 0.05).sum())} of 100 within 0.05 (their maps a little ahead on")
print(f"more of those); ours more than 0.1 ahead on {int((DF > 0.1).sum())} pictures, more than 0.1 behind on {int((DF < -0.1).sum())}. Ours fails less often; it is not better picture for picture.")
print(f"Against the frozen method {ci('lead2 - ours')} (the practice pictures said {sg(PA['b_both']['diff'])}). Cost {mn(total)} CPU minutes a picture on one core")
print(f"({mn(c['frozen_method'])} the frozen method, {mn(c['first_pass'])} and {mn(c['second_pass'])} the two added passes) against 55 GPU minutes. Views never filled: {L['short_views']} of 700 (theirs {TH['short_views']}).")
print()
OS = J("old_scorer.json")
print(f"Cross-check with a scorer that shares no code with the authors' (`../lead_score.py`, every arm placed by its own cloud's box): {OS['lead2']:.3f} against")
print(f"{OS['their_fix']:.3f}, {OS['diff']:+.3f} ({OS['lo']:+.3f} to {OS['hi']:+.3f}), the same verdict (`old_scorer.json`). The authors' scorer is the one calibrated in 2b (all four published rows within 0.016).")
print()
print("Limits: the third reading of these 100 pictures by this method family (frozen run, selection rule, this recipe); leads")
print("suggested by the benchmark's aggregates, settings chosen on fresh pictures only; the added passes take the true code")
print("drawn at 1,024 pixels by our renderer as the input picture, because their picture files cannot be downloaded here (our")
print("drawings matched their files at a median F1 of 0.986 on 15 December; the search reads only the picture's pixels); the")
print("random patches are our draw and the renderer our CPU stand-in, both as in 2b; the run was resumed once after a machine")
print("restart (finished pictures kept, same seeds). Before any outside claim: rerun the two added passes on their picture files.")

# ---------- block 2d: the rerun on the authors' picture files, when it has been run ----------
if os.path.exists(os.path.join(H, "bench_png_table.json")):
    X = J("bench_png_table.json"); XA = X["arms"]; XP = X["pairs"]; SP = J("bench_png_scores.json"); MT = J("png_match.json"); OP = J("old_scorer_png.json") if os.path.exists(os.path.join(H, "old_scorer_png.json")) else None
    G = XA["lead2png"]; dp = XP["lead2png - their_code"]; cp = SP["seconds"]; tot = cp["frozen_method"] + cp["first_pass"] + cp["second_pass"]
    xc = lambda k: f"{sg(XP[k]['diff'])} ({sg(XP[k]['ci'][0])} to {sg(XP[k]['ci'][1])})"; xb = lambda k, g: f"{sg(XP[k]['by_maps'][g]['diff'])} ({sg(XP[k]['by_maps'][g]['ci'][0])} to {sg(XP[k]['by_maps'][g]['ci'][1])})"
    state = "confirmed" if dp["ci"][0] > 0 else "reversed" if dp["ci"][1] < 0 else "not confirmed"; stretch = state == "confirmed" and dp["diff"] >= 0.05
    D2 = np.array(SP["f1"]["lead2png"]) - np.array(SP["f1"]["their_code"])
    ttl = {"confirmed": "confirmed; ahead of the published method on its own table" + (", stretch met" if stretch else ""), "not confirmed": "not confirmed; the win of 2c is withdrawn to level", "reversed": "reversed; behind, and the win of 2c is withdrawn"}[state]
    print()
    print(f"**2d. The rerun on the authors' own picture files (19 December; `rerun_bars.json`): {ttl}.**")
    print("Garrett: \"if there is a potential to show we did something better than anything known and there is an open call to do")
    print("exactly that then we should continue.\" The one step 2c owed. A second thread on a machine that can reach the authors' host")
    print("fetched their 100 picture files (zip and file checksums match). The rule was committed before any file was read: only the")
    print("input picture of the two added passes changes (their `fdb_K.png`, read as `../run.py` read it, through `LEAD2_PICTURES`);")
    print("recipe, seeds, start maps, views and scorer as before; one run; confirmed only if the paired interval against their maps")
    print(f"stays above zero. Their files match our drawings at a mean F1 of {MT['mean_f1']:.3f} a picture (median {MT['median_f1']:.3f}, lowest {MT['min_f1']:.3f}; `png_match.json`).")
    print()
    print("| their 100 pictures, their scoring | F1 | IoU | against their maps (95% interval) |")
    print("|---|---|---|---|")
    print(f"| their published maps | {f3(XA['their_code']['f1'])} | {f3(XA['their_code']['iou'])} | |")
    print(f"| **the recipe, reading their picture files** | **{f3(G['f1'])}** | {f3(G['iou'])} | **{xc('lead2png - their_code')}** |")
    print(f"| the recipe, reading our drawings (2c) | {f3(XA['lead2']['f1'])} | {f3(XA['lead2']['iou'])} | {xc('lead2 - their_code')} |")
    print(f"| the frozen method (2b) | {f3(XA['ours']['f1'])} | {f3(XA['ours']['iou'])} | {xc('ours - their_code')} |")
    print()
    print(f"Better on {dp['wins']} pictures and worse on {dp['losses']}; IoU {sg(dp['diff_iou'])} ({sg(dp['ci_iou'][0])} to {sg(dp['ci_iou'][1])}). By number of maps: 3 or 4, {xb('lead2png - their_code', '3-4')};")
    print(f"5 or 6, {xb('lead2png - their_code', '5-6')}; 7 to 10, {xb('lead2png - their_code', '7-10')}. Against the run on our drawings {xc('lead2png - lead2')};")
    print(f"against the frozen method {xc('lead2png - ours')}. Median difference from their maps {float(np.median(D2)):+.3f}, {int((np.abs(D2) <= 0.05).sum())} of 100 within 0.05, ours more than 0.1")
    print(f"ahead on {int((D2 > 0.1).sum())} pictures and more than 0.1 behind on {int((D2 < -0.1).sum())}: the lead is still in the mean, not picture for picture.")
    if OP: print(f"The second scorer (`../lead_score.py`) reads these maps {OP['lead2']:.3f} against {OP['their_fix']:.3f}: {OP['diff']:+.3f} ({OP['lo']:+.3f} to {OP['hi']:+.3f}) (`old_scorer_png.json`).")
    if os.path.exists(os.path.join(H, "independent_copy.json")):
        IC = J("independent_copy.json"); print(f"An independent copy on a second machine (its own download, clone and build; `independent_copy.json`) returned the same maps on all 100 pictures and the same score, {IC['f1']:.3f} / {IC['iou']:.3f}: the run repeats exactly. That is reproducibility, not new evidence (same code, same seeds).")
    print(f"Cost {mn(tot)} CPU minutes a picture. Views never filled: {G['short_views']} of 700. Fourth reading of these pictures by this method family; this")
    print("rerun could confirm or withdraw 2c, not improve it by choice.")
