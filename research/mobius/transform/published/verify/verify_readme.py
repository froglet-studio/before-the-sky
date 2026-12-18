"""Print README block 2b from the verification's numbers (verify_table.json, gen_check.json, old_scorer.json).
  python3 verify_readme.py > block.md"""
import json, os
import numpy as np
H = os.path.dirname(os.path.abspath(__file__)); J = lambda f: json.load(open(os.path.join(H, f)))
T = J("verify_table.json"); A = T["arms"]; P = T["pairs"]; G = J("gen_check.json"); O = J("old_scorer.json"); D = T["decode"]
sg = lambda x: f"{x:+.3f}"; ci = lambda k: f"{sg(P[k]['diff'])} ({sg(P[k]['ci'][0])} to {sg(P[k]['ci'][1])})"
by = lambda k, g: f"{sg(P[k]['by_maps'][g]['diff'])} ({sg(P[k]['by_maps'][g]['ci'][0])} to {sg(P[k]['by_maps'][g]['ci'][1])})"
gt_ = np.mean([np.mean(r["theirs_vs_cfview"]) for r in G]); gc = np.mean([np.mean(r["cfview_vs_cfview"]) for r in G]); d = P["ours - their_code"]
def row(k, label, cost=""):
    a = A[k]; pub = a.get("published"); p = P.get(f"{k} - their_code") if k != "gt2" else None
    return (f"| {label} | {a['f1']:.3f} | {a['iou']:.3f} | {f'{pub[0]:.3f} / {pub[1]:.3f}' if pub else ''} | {a['f1_full']:.3f} | {a['f1_zoom']:.3f} | "
            + " / ".join(f"{v:.2f}" for v in a["by_maps"].values()) + f" | {ci(f'{k} - their_code') if p else ''} | {cost} |")
print(f"""**2b. Verified with the authors' own scoring (16 December; `transform/published/verify/`): the win does not hold; ours is second on their table.**
Garrett: "Let's get it verified." The authors' code is public (github.com/sshadr/chaotic-fractals, MIT, commit 0e47513),
and a session may read a public repository, so no fork was needed. Reading it settled the two things 2a had guessed at.

*How their table is scored* (`scripts/scale_space_eval.py`, `scripts/compute_metrics.py`): seven views of every
picture, the full view and two random patches in each of the zoom ranges 1 to 2, 2 to 4 and 4 to 8; every method's
maps, and the true maps, go through one renderer that places a code by its own point cloud (the box of its first batch,
longer side 75%); 25,000 walkers, the first 51 steps dropped, map weights |det| + 0.01; points are generated until 50
million lie inside each view; drawn on an 8,192 grid, averaged 8 by 8; the middle 768 of 1,024 pixels kept; a pixel
counts when it is above zero; F1 and IoU averaged over the 700 pictures.

*How their saved maps are decoded* (`system/blocks.py`): each map stores two raw 2 by 2 matrices `au`, `av`, two
stretches and a shift, and is `Q(au) diag(sigmoid(psigmas)) Q(av)` with shift `tanh(lbias)`, where `Q` is the
orthogonal factor exactly as the library's QR returns it (a Householder reflection) and the second factor is not
transposed. Our reader (`pub.rows_theirs`) rebuilt the factors with Gram-Schmidt signs and transposed the second. The
two decodes agree on {D['agree']} of {D['maps']:,} maps; on {D['opposite']} the matrix comes out with the opposite sign; ours gave
{D['old_reflections']} maps a reflection where their formula can give none. So 2a compared against damaged copies of their maps.
The damaged maps still drew recognisable pictures, because a map's shift carries the layout, which is how the error
passed for a strict scorer.

What was built (`verify/`): `cfview.c`, a CPU stand-in for their GPU point renderer that writes the same above-zero
picture; `verify.py`, which samples views as their script does and runs **their own F1 and IoU functions, loaded from
their file and unchanged**; `prep.py`, the decodes, from raw copies of their files fetched by the session that can
reach their host (kept outside the repository); `their_gen.py` and `compare_gen.py`, which run **their own point
generator unchanged** on a CPU and compare it with `cfview.c`. On {len(G)} codes the stand-in agrees with their generator
as closely as it agrees with itself: mean F1 {gt_:.3f} between the two, {gc:.3f} between two runs of the stand-in, at 2 million
points a view (sparse at that count, and one of the codes blows up and scores 0 either way).

Bars, committed before any method was scored (`bars.json`, commit 2f442e3): the scorer must land their published rows
within 0.03 F1; the verdict is the paired 95% bootstrap interval, over the 100 pictures, of our F1 minus theirs (win
above zero, stretch +0.05, level if it holds zero within 0.03, behind if below zero); one draw of views, nothing
changed after a score is seen; our maps are the frozen run's (`ours_codes.json`), not rerun.

| their 100 pictures, their scoring | F1 | IoU | they publish (F1 / IoU) | F1, full view | F1, zoomed patches | F1 by maps: 3-4 / 5-6 / 7-10 | against their maps (95% interval) | cost a picture |
|---|---|---|---|---|---|---|---|---|
{row('gt2', 'the true maps, drawn a second time (ceiling)')}
{row('their_code', '**their published maps**, decoded as their code decodes them', '55 GPU minutes')}
{row('evol', 'their evolutionary baseline', '180 minutes')}
{row('cuckoo', 'their cuckoo-search baseline', '540 minutes')}
{row('nr', 'their neural-regression baseline')}
{row('ours', '**ours: signature, then search** (the frozen run)', '8.5 CPU minutes')}
{row('rand', 'ours: the plain search from a random start', '4.5 CPU minutes')}
{row('bestof', 'follow-up rule (chosen after seeing pictures; not a claim)', '13 CPU minutes')}
{row('their_old', 'their maps as 2a decoded them (wrong)')}
{row('their_pos', 'their maps, Gram-Schmidt signs, not transposed (also wrong)')}

**Calibration: passed.** The rebuilt scorer lands all four published rows within {max(abs(A[k]['gap_f1']) for k in ('their_code', 'evol', 'cuckoo', 'nr')):.3f} F1: their method
{A['their_code']['f1']:.3f} / {A['their_code']['iou']:.3f} (0.691 / 0.572), evolutionary {A['evol']['f1']:.3f} / {A['evol']['iou']:.3f} (0.621 / 0.492), cuckoo {A['cuckoo']['f1']:.3f} / {A['cuckoo']['iou']:.3f}
(0.490 / 0.351), neural regression {A['nr']['f1']:.3f} / {A['nr']['iou']:.3f} (0.161 / 0.106). Their random patches were not published, so
ours are a fresh draw of their sampler; the spread that adds to an average is under {max(a['view_draw_se'] for a in A.values()):.3f}. The ceiling bar (two
drawings of the true maps agree at 0.97) was missed narrowly: {A['gt2']['f1']:.3f}. Each drawing sets its own frame from a random
batch, so a pixel of jitter at 8 times zoom is built into their protocol, and their published numbers carry it too.

**Verdict against the bars: behind.** Ours {A['ours']['f1']:.3f} / {A['ours']['iou']:.3f}, theirs {A['their_code']['f1']:.3f} / {A['their_code']['iou']:.3f}: {ci('ours - their_code')}, better on
{d['wins']} pictures and worse on {d['losses']}; IoU {sg(d['diff_iou'])} ({sg(d['ci_iou'][0])} to {sg(d['ci_iou'][1])}). By number of maps: 3 or 4, {by('ours - their_code', '3-4')}, level;
5 or 6, {by('ours - their_code', '5-6')}; 7 to 10, {by('ours - their_code', '7-10')}, clearly behind. On the full view alone {sg(d['diff_full'])}, on
the zoomed patches {sg(d['diff_zoom'])}. Against their evolutionary baseline ours is ahead, {ci('ours - evol')} (with 3 or 4
maps {by('ours - evol', '3-4')}), and far ahead of cuckoo search and neural regression. Their method is {ci('their_code - evol')}
above their evolutionary baseline here; they publish +0.070.

The earlier scorer, fed the right maps, {'agrees' if O['hi'] < 0 else 'calls it level' if O['lo'] < 0 else 'still has ours ahead'}: their maps score {O['their_fix']:.3f} on it, not {O['their']:.3f}, and ours under
their framing rule ({O['ours_rn']:.3f}) is {sg(O['diff'])} ({sg(O['lo'])} to {sg(O['hi'])}) against them; left in the picture's own frame ({O['ours']:.3f}) it is
{sg(O['diff_frame'])} ({sg(O['lo_frame'])} to {sg(O['hi_frame'])}), but that sets our maps where the picture is against their maps re-placed by their rule, and their
protocol re-places every method, so it is not a like-for-like reading. The warning was in 2a all along: their method came out level with their own
evolutionary baseline, where they publish it 0.07 ahead. That was our decode, not their scorer.

Other arms, for the record: the plain random-start search scores {A['rand']['f1']:.3f} their way ({ci('rand - their_code')} against
their maps; the signature start is worth {ci('ours - rand')}). The follow-up rule of 2a scores {A['bestof']['f1']:.3f}
({ci('bestof - their_code')} against their maps, {ci('bestof - ours')} against the frozen run); it was chosen after seeing
some of these pictures, so it is not a claim. Views a code never filled to 50 million points after 4 billion generated
(scored as they stood): ours {A['ours']['short_views']} of 700, theirs {A['their_code']['short_views']}, evolutionary {A['evol']['short_views']}, cuckoo {A['cuckoo']['short_views']}, neural regression {A['nr']['short_views']}.

**Where this leaves the inverse.** Not a result that beats the published method, and not to be written up as one. What
is true: a classical evolution search started from a self-similarity signature takes second place on a published
benchmark, above the benchmark's own evolutionary baseline (180 minutes) in 8.5 minutes on one CPU core, and level
with the published method on pictures of 3 or 4 maps. With more maps the gradient method pulls ahead. Limits of the
verification: the random patches are our draw; the GPU renderer is replaced by a CPU one checked against their
generator; a cap replaces their endless loop on views a code never reaches.

Lessons: read the authors' code before trusting a home-made decode or scorer (a public repository was readable all
along); a baseline ordering that contradicts the paper is a bug in our reading until proved otherwise; reproduce every
published row before reading our own.
""")
