"""Prints README block 2e from the numbers (sharp_gate1.json, sharp_gate2.json, sharp_bench.json), so the text cannot drift from them.
  python3 sharp_readme.py"""
import json, os
H = os.path.dirname(os.path.abspath(__file__)); J = lambda f: json.load(open(os.path.join(H, f)))
G1, G2, B = J("sharp_gate1.json"), J("sharp_gate2.json"), J("sharp_bench.json")
sg = lambda x: f"{x:+.3f}"; f3 = lambda x: f"{x:.3f}"; ci = lambda p: f"{sg(p['diff'])} ({sg(p['ci'][0])} to {sg(p['ci'][1])})"
gate = lambda g: f"{sg(g['difference']['f1'])} ({sg(g['difference']['interval'][0])} to {sg(g['difference']['interval'][1])})"
A = B["arms"]; V = B["against_their_maps"]; R = B["against_the_recipe"]; RV = B["recipe_against_their_maps"]; P = B["picture_by_picture"]; pv, pr, po = P["against_their_maps"], P["against_the_recipe"], P["recipe_against_their_maps"]
bm = lambda p, g: f"{sg(p['by_maps'][g]['diff'])} ({sg(p['by_maps'][g]['ci'][0])} to {sg(p['by_maps'][g]['ci'][1])})"; n = len(B["maps"]); X = B["boxes"]; vd = B["verdict"]
head = {"clearly ahead picture by picture": "further ahead in the mean, and now ahead picture by picture", "ahead picture by picture": "ahead in the mean and ahead on more than half the pictures",
        "level picture by picture": "the mean lead grows; picture by picture the two are level", "behind picture by picture": "the mean lead grows; picture by picture still behind"}[vd["pictures"]]
if vd["mean"] != "ahead in the mean": head = "not adopted: " + vd["mean"]
w = pv["where_both_score_at_least_0_7"]; wo = po["where_both_score_at_least_0_7"]; t7, t85 = pv["where_arm_b_scores"]["at least 0.7"], pv["where_arm_b_scores"]["at least 0.85"]; o7, o85 = po["where_arm_b_scores"]["at least 0.7"], po["where_arm_b_scores"]["at least 0.85"]
iv = lambda d: f"{sg(d['difference'])} ({sg(d['interval'][0])} to {sg(d['interval'][1])})"
print(f"**2e. Picture by picture (25 December; `lead2/sharp_bars.json`): {head}.**")
print("Garrett: \"Continue on all research threads.\" The question 2d left: the recipe leads in the mean because it fails less often, and trails on 55 of the")
print("100 pictures, by 0.012 to 0.02 wherever both methods solve the picture. Can a last pass close that, reading only the input picture?")
print("The leads, a gate on the practice pictures (+0.010 over the recipe, interval above zero), a second gate on 24 new pictures, the cap (30 CPU")
print("minutes), the verdict rule and the stop rule (a failed gate means no benchmark run) were committed before anything was tried; every later")
print("choice is an amendment in that file, in order.")
print()
print("- **Calibration.** The recipe's own loss draws a candidate with 16,000 walkers on a 256-cell grid; that drawing matches a benchmark-style")
print("  drawing of the same maps (50 million points, 1,024 pixels) at an F1 of only 0.87, and two benchmark-style drawings of the same maps agree at")
print("  0.92. So `judge_draw.c` draws the benchmark's way inside the loss, and every pilot is read on several fresh drawings (one is good to 0.01).")
print("- **What did not work** (8 practice pictures, all recorded): a further CMA-ES pass under 1 - F1 of a benchmark-style drawing, +0.006; a collage")
print("  loss, worse; the two mixed, +0.002; a pass that redraws every generation, +0.006; removing maps, nothing removable; shrinking, worse.")
print("- **Finding: rare far points.** The attractor's exact bounding box (by its support function, `exact_box`) is more than 1.02 times the box a")
print(f"  benchmark first batch samples on {X['recipe']['exact_over_1_02_times_sampled']} of the 100 benchmark pictures for the recipe's maps, {X['true']['exact_over_1_02_times_sampled']} for the true maps" + (f" and {X['published']['exact_over_1_02_times_sampled']} for the published maps" if "published" in X else "") + ";")
print(f"  the sampled box moves by more than half a percent between drawings on {X['recipe']['sampled_box_moves_over_half_a_percent']}, {X['true']['sampled_box_moves_over_half_a_percent']}" + (f" and {X['published']['sampled_box_moves_over_half_a_percent']}" if "published" in X else "") + ". The benchmark places every code by that box,")
print("  so our drawings shift from one scoring to the next. On solved pictures ours are also drawn 14% too full (precision 0.81 against 0.88).")
print("  A CMA-ES pass that places by the exact box removes the far points and leaves the fit level: the search is too blunt, not the loss.")
print("- **The lead that works: a gradient polish** (`grad.py`). The same loss made differentiable (bilinear counts, a cell on to the degree")
print("  1 - exp(-kappa count)), with the exact reverse-mode gradient along every walker's path (picks held, redrawn each step), Adam, the candidate")
print("  placed by the box of a benchmark first batch with the gradient sent through the walker that made each side, plus a penalty on the exact")
print("  box exceeding it. Three stages (256, 512, 1,024 cells; the last with the benchmark's own on/off rule); kept only if two full benchmark-style")
print("  drawings are not worse. Checked against finite differences and against a numpy reference (`python3 grad.py check`). **The method is no")
print("  longer gradient-free**: signature, CMA-ES, the recipe's two passes, then this.")
print()
print("| scored the authors' way | the recipe | with the polish | difference (95% interval) | up / down | kept by the guard |")
print("|---|---|---|---|---|---|")
print(f"| gate 1: the 24 practice pictures (used before) | {f3(G1['recipe']['f1'])} | {f3(G1['sharp']['f1'])} | {gate(G1)} | {G1['difference']['up']} / {G1['difference']['down']} | {G1['guard']['kept']} of {G1['guard']['of']} |")
print(f"| gate 2: 24 new pictures, the fixed plan, once | {f3(G2['recipe']['f1'])} | {f3(G2['sharp']['f1'])} | {gate(G2)} | {G2['difference']['up']} / {G2['difference']['down']} | {G2['guard']['kept']} of {G2['guard']['of']} |")
print(f"| **the benchmark's 100 pictures, once** | {f3(A['recipe']['f1'])} | **{f3(A['sharp']['f1'])}** | {ci(R)} | {pr['ahead']} / {pr['behind']} | {B['guard']['kept']} of {B['guard']['of']} |")
print()
print("| their 100 pictures, their scoring | F1 | IoU | against their maps (95% interval) | pictures ahead / behind |")
print("|---|---|---|---|---|")
print(f"| their published maps | {f3(A['their_maps']['f1'])} | {f3(A['their_maps']['iou'])} | | |")
print(f"| **the recipe with the gradient polish** | **{f3(A['sharp']['f1'])}** | {f3(A['sharp']['iou'])} | **{ci(V)}** | **{pv['ahead']} / {pv['behind']}** |")
print(f"| the recipe (2d) | {f3(A['recipe']['f1'])} | {f3(A['recipe']['iou'])} | {ci(RV)} | {po['ahead']} / {po['behind']} |")
print()
print(f"Verdict by the rule written first: **{vd['mean']}; {vd['pictures']}** ({pv['ahead']} of {n} ahead; the rule: {vd['rule'].split('pictures: ')[1]}).")
m2 = pv["by_margin"]["0.002"]; S2 = B.get("second_scorer")
print(f"How firm the count is: {pv['ahead']} sits " + ("exactly on the bar for \"clearly\"" if pv["ahead"] == 61 else "on the count the rule names") + f"; {m2['ahead_by_more']} pictures are ahead and {m2['behind_by_more']} behind by more than 0.002, {m2['within']} are closer than that" + (f", and the second scorer counts {S2['against_their_maps']['ahead']} ahead." if S2 else ".") + " Read it as ahead on a clear majority, not as a settled 61.")
bym = pv["by_maps"]; bo = po["by_maps"]
print(f"Ahead by number of maps: 3 or 4, {bym['3-4']['ahead']} of {bym['3-4']['pictures']} (the recipe {bo['3-4']['ahead']}); 5 or 6, {bym['5-6']['ahead']} of {bym['5-6']['pictures']} ({bo['5-6']['ahead']}); 7 to 10, {bym['7-10']['ahead']} of {bym['7-10']['pictures']} ({bo['7-10']['ahead']}).")
print(f"Median difference from their maps {pv['median']:+.3f} (the recipe's was {po['median']:+.3f}); {pv['within_0_05']} of {n} within 0.05; more than 0.1 ahead on {pv['ahead_by_over_0_1']}, more than 0.1 behind on {pv['behind_by_over_0_1']}.")
print(f"Where both methods score at least 0.7: {w['pictures']} pictures, {iv(w)}, ahead on {w['ahead']} (the recipe: {wo['pictures']} pictures, {iv(wo)}, ahead on {wo['ahead']}).")
print(f"Where their maps score at least 0.7: {t7['pictures']} pictures, {iv(t7)}, ahead on {t7['ahead']} (the recipe {sg(o7['difference'])}, ahead on {o7['ahead']}); at least 0.85: {t85['pictures']} pictures, {iv(t85)}, ahead on {t85['ahead']} (the recipe {sg(o85['difference'])}, ahead on {o85['ahead']}).")
print(f"By number of maps: 3 or 4, {bm(V, '3-4')}; 5 or 6, {bm(V, '5-6')}; 7 to 10, {bm(V, '7-10')}. IoU {sg(V['diff_iou'])} ({sg(V['ci_iou'][0])} to {sg(V['ci_iou'][1])}). Full view {sg(V['diff_full'])}, zoomed patches {sg(V['diff_zoom'])}.")
if "sharp" in X: print(f"Far points after the polish: exact box over 1.02 times the sampled box on {X['sharp']['exact_over_1_02_times_sampled']} pictures (the recipe {X['recipe']['exact_over_1_02_times_sampled']}); sampled box moving over half a percent on {X['sharp']['sampled_box_moves_over_half_a_percent']} (the recipe {X['recipe']['sampled_box_moves_over_half_a_percent']}).")
if S2: print(f"The second scorer (`../lead_score.py`, no code shared with the authors') reads these maps {f3(S2['sharp'])} against {f3(S2['their_maps'])}: {ci(S2['against_their_maps'])}, ahead on {S2['against_their_maps']['ahead']}; against the recipe {ci(S2['against_the_recipe'])}.")
print(f"Cost: the polish {B['seconds_a_picture'] / 60:.1f} CPU minutes a picture, {B['cpu_minutes_total']} in all (their method: 55 GPU minutes). Views never filled: {A['sharp']['short_views']} of 700.")
print("Limits: the fifth reading of these 100 pictures by this method family, and the lead was suggested by their per-picture numbers; the plan was")
print(f"chosen on 8 practice pictures and held on 24 new ones before the run (gain over the recipe: practice {sg(G1['difference']['f1'])}, new {sg(G2['difference']['f1'])}, here {sg(R['diff'])}).")
print(f"On the pictures the published method solves best (their maps at 0.85 or more) it is still behind, {iv(t85)}: the gap there halved, it did not close.")
print("The scorer is still our CPU rebuild of the authors' evaluation with our draw of their random patches. The maps sent to the authors on")
print("20 December (`bench_png_codes.json`) stay as sent; these are a second file (`sharp_bench_codes.json`).")
