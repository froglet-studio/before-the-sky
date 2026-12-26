# A self-similarity signature and a placement-aware search for the fractal inverse problem

Froglet, 19 December 2026. Not peer reviewed. The code, the runs and this text were produced with Claude (AI) under
direction from Froglet; AI-written work is labelled in this repository. The check that matters most, the authors
scoring our maps with their own renderer and patches, has not been run (see "Limits").

**Addendum, 25 December 2026.** The note below is as it stood on 19 December and describes a derivative-free method.
A later last step that descends a gradient raises the score to 0.772 and puts the method ahead on a majority of the
pictures; it is set out in "Addendum: a gradient polish" at the end, with its own limits.

## Summary

The benchmark of Djeacoumar, Mujkanovic, Seidel and Leimkühler (*Learning Image Fractals Using Chaotic Differentiable
Point Splatting*, 2025) asks for the maps of an iterated function system given only a picture of its attractor. It has
100 pictures with 3 to 10 affine maps each, and it scores a recovered code by redrawing it at seven views, full and
zoomed.

We report a classical method, with no learning and no gradients, that scores above the published method on that
benchmark when both are scored with the authors' own functions.

| On the benchmark's 100 pictures, the authors' scoring as rebuilt on CPU | F1 | IoU | Cost a picture |
|---|---|---|---|
| Published method, their released maps, as we score them | 0.682 | 0.562 | 55 GPU minutes (as published) |
| This note | 0.742 | 0.612 | 12.1 minutes on one CPU core |
| Paired difference, 95% interval over pictures | +0.060 (+0.033 to +0.090) | +0.049 (+0.025 to +0.076) | |

The method has three parts: a self-similarity signature that proposes maps, a derivative-free search that starts from
them, and one change to the search's loss, which is to place each candidate the way the benchmark's renderer will
place it before it is scored. The third part is what moved the method from behind the published one to ahead of it.

The lead is in the mean, not picture by picture. Our maps are better on 45 pictures and worse on 55, and the median
difference is −0.005. We are ahead by more than 0.1 on 23 pictures, where the published method's result is poor, and
behind by more than 0.1 on none. With 7 to 10 maps the two methods are level.

The recipe was chosen on 24 fresh pictures and committed before its single benchmark run. The scoring is our CPU
rebuild of the authors' evaluation, which reproduces their four published rows within 0.016. Those and the other
limits are set out in the last sections, and they matter for how far the result can be taken.

## Setting

**The task.** A picture is the attractor of N affine maps of the plane, drawn by a random walk. Given the 1,024 pixel
picture alone, return a set of maps whose attractor matches it, including under zoom.

**The data.** The authors released 100 pictures (`fdb_0` to `fdb_99`), their true codes, and the maps recovered by
their method and by three baselines. The number of maps is 3 to 10, with 21, 21, 14, 15, 8, 6, 8 and 7 pictures at
each count. The codes come from the sampler of Anderson and Farrell (2022).

**The scoring, as their released code does it.** Every code, the true one included, is first placed by the bounding
box of its own point cloud. It is then drawn at seven views: the full view and two random patches at each of zoom 1
to 2, 2 to 4 and 4 to 8. A pixel is on if any point lands in it, and F1 and IoU are taken over the middle 768 of
1,024 pixels and averaged over the 700 images.

**Our rebuild of that scoring.** Their renderer needs a GPU we do not have, so we rebuilt the drawing step on CPU from
their code (same walkers, steps, weights, point counts, grid and crop) and call their own F1 and IoU functions
unchanged. The random patches are our draw of their patch sampler, fixed by one seed for every method. Before reading
any number of our own, we checked the rebuild against all four rows of their Table 3.

| Method, their released maps | Published F1 / IoU | Our rebuild F1 / IoU |
|---|---|---|
| Their method | 0.691 / 0.572 | 0.682 / 0.562 |
| Evolutionary baseline | 0.621 / 0.492 | 0.614 / 0.483 |
| Cuckoo search baseline | 0.490 / 0.351 | 0.506 / 0.367 |
| Neural regression baseline | 0.161 / 0.106 | 0.160 / 0.104 |

All four are within 0.016 in F1, against a bar of 0.03 set beforehand. Every comparison below uses the rebuilt numbers
for both sides, so the published method is held to 0.682, not 0.691.

## Method

A map is written about its fixed point q as z ↦ q + A(z − q) + B·conj(z − q), with A and B complex. That covers every
affine map of the plane. A = 0 or B = 0 gives the similarities and their mirror images.

**1. The signature proposes maps.** Every linear map is a zoom and turn followed by a squash, L(z) = M(A·z) with
M(w) = w + μ·conj(w), where μ = 0 is a similarity. For each candidate fixed point q on a grid, the picture is resampled
in a log-polar chart about q. There a zoom and turn is a plain shift (by the log of the zoom and by the angle), so one
FFT correlation per q scores every zoom and turn at once, and a squash is a fixed warp of the chart that does not
depend on the picture, so the same correlation is repeated once per squash value (64 values out to |μ| = 0.4). Peaks
become candidate maps, each candidate is tested against the whole picture (a true map sends the picture into itself),
and a greedy cover keeps the fewest maps that account for the picture. On its own this stage is all or nothing: on the
24 fresh pictures it scores 0.40 in F1, and under 0.05 on 9 of them.

**2. A derivative-free search refines them.** CMA-ES searches over ten maps, started at the signature's maps. A
candidate is drawn by a short random walk (8,000 walkers), rasterised to a 128 cell occupancy grid, and compared with
the picture's grid at two Gaussian blurs (1.5 and 4 cells) by normalised squared difference. The search is not told
the number of maps. Stages 1 and 2 together are the method we froze on 15 December. Scored the authors' way it was
behind the published method: 0.649 against 0.682.

**3. The benchmark's placement goes inside the loss.** The evaluation re-places every code by the bounding box of its
own cloud before scoring. Our loss compared the candidate where it stood in the picture's frame, so it never saw that
step. A weak stray map costs almost nothing in the loss, because it carries few points, but it stretches the bounding
box, and the benchmark then shifts and shrinks the whole drawing. The fix is one line of geometry: before rasterising,
the candidate's cloud is centred by its own box and its longer side is laid onto the input picture's box. The loss is
otherwise unchanged.

The final recipe runs two short passes of the same search with that loss, starting from the stage 2 result: 4,000
evaluations at step size 0.02 on the 128 grid, then 3,000 evaluations at step size 0.01 on a 256 grid with 16,000
walkers.

Nothing in the method is trained, and it reads only the input picture's pixels. It does not use the true codes, the
number of maps, or any output of the published method.

## Protocol

An earlier reading of ours on this benchmark was wrong: we had decoded the authors' saved maps incorrectly and
reported a win that did not exist. Everything after that was run under rules written down first, and each file below
is in the repository with its commit.

1. **Calibration before any claim.** The rebuilt scoring had to reproduce the four published rows within 0.03
   (previous section).
2. **Bars first.** Before any lead was tried we committed the list of leads, a compute cap of 30 CPU minutes a
   picture, a gate, and the verdict rule (`lead2/bars.json`). The verdict is the paired 95% bootstrap interval, over
   the 100 pictures, of our F1 minus the published method's: a win if its lower end is above zero, a stretch if the
   difference is also at least 0.05.
3. **All choices on fresh pictures.** 24 new codes were drawn from the authors' own sampler, with the benchmark's mix
   of map counts, and scored the authors' way against their true codes. A recipe could go to the benchmark only if it
   beat the frozen method there by at least 0.04 with the interval above zero.
4. **One recipe, frozen before the benchmark was touched.** Six recipes passed the gate. By the rule in the bars, the
   cheaper of the two best was frozen (`lead2/frozen_recipe.json`).
5. **One benchmark run.** Same seeds, same views, same scorer as the calibration.
6. **A confirming rerun with its own rule.** The first run's two added passes read our redrawing of each true code,
   because the authors' picture files could not be reached from that machine. A second rule was committed
   (`lead2/rerun_bars.json`): rerun the two passes on the authors' own files, change nothing else, and withdraw the
   claim if the interval holds zero. The numbers in this note are from that rerun.

| Recipe on the 24 fresh pictures | F1 | Difference from the frozen method (95% interval) | Gate |
|---|---|---|---|
| Signature alone | 0.397 | −0.230 (−0.326 to −0.135) | |
| Search from a random start | 0.525 | −0.101 (−0.186 to −0.032) | |
| Frozen method: signature, then search | 0.626 | | |
| Best-fit selection among the three, as first proposed | 0.628 | +0.001 (−0.030 to +0.032) | fails |
| The same selection, fit measured after placement | 0.656 | +0.030 (+0.011 to +0.052) | fails |
| Full search with placement in the loss, random start | 0.643 | +0.017 (−0.022 to +0.058) | fails |
| Full search with placement in the loss, signature start | 0.689 | +0.062 (+0.025 to +0.098) | passes |
| Frozen method, then one pass with placement in the loss | 0.697 | +0.071 (+0.041 to +0.108) | passes |
| **That, then a finer pass (the recipe)** | **0.709** | **+0.083 (+0.043 to +0.126)** | **passes, frozen** |
| Selection over every candidate above | 0.715 | +0.088 (+0.052 to +0.131) | passes, twice the cost |

Two things in this table are worth a reader's attention. The selection rule that had looked promising on the benchmark
itself did not repeat on fresh pictures, which is why it was dropped. And the placement loss helps little from a
random start, so the signature's starting maps are still doing work. The full table, with the other recipes that were
tried, is `lead2/practice_table.json`.

## Results

All rows are the benchmark's 100 pictures under the rebuilt authors' scoring, seven views a picture, one view draw for
every method.

| Maps scored | F1 | IoU | F1, full view | F1, zoomed views |
|---|---|---|---|---|
| Neural regression baseline (their maps) | 0.160 | 0.104 | | |
| Cuckoo search baseline (their maps) | 0.506 | 0.367 | | |
| Our search from a random start | 0.523 | 0.399 | 0.494 | 0.528 |
| Evolutionary baseline (their maps) | 0.614 | 0.483 | 0.590 | 0.618 |
| Our frozen method, before the placement loss | 0.649 | 0.513 | 0.661 | 0.647 |
| Published method (their maps) | 0.682 | 0.562 | 0.720 | 0.676 |
| **This note, reading the authors' picture files** | **0.742** | **0.612** | **0.779** | **0.736** |
| A second drawing of the true maps (ceiling) | 0.961 | 0.929 | | |

**Against the published method.** F1 +0.060 (95% interval +0.033 to +0.090). IoU +0.049 (+0.025 to +0.076). Full view
+0.059 (+0.031 to +0.088), zoomed views +0.061. The win bar and the stretch bar are both met.

**By number of maps.** The gain is on the pictures with few maps.

| Maps | Pictures | Published method | This note | Difference (95% interval) |
|---|---|---|---|---|
| 3 to 4 | 42 | 0.611 | 0.713 | +0.102 (+0.055 to +0.153) |
| 5 to 6 | 29 | 0.654 | 0.720 | +0.066 (+0.015 to +0.124) |
| 7 to 10 | 29 | 0.813 | 0.808 | −0.005 (−0.019 to +0.016) |

**Picture by picture.** Ours is better on 45 pictures and worse on 55. The median difference is −0.005, and 63 of the
100 differences are within 0.05 either way. Ours is ahead by more than 0.1 on 23 pictures and behind by more than 0.1
on none. Put plainly, when the published method succeeds it is usually a little sharper than ours, and when it fails
ours usually does not. The mean favours us because its failures are large and our losses are small.

![The 100 paired differences, sorted: 23 large gains, 55 small losses](lead2/shape.svg)

*From `lead2/bench_png_scores.json`, drawn by `lead2/shape_chart.py`: 100 pictures, mean F1 over seven views each.*

**What the placement loss is worth.** Against our own frozen method the recipe gains +0.094 (+0.076 to +0.113) and is
better on 97 of 100 pictures. The fresh pictures had predicted +0.083.

**Cost.** 12.1 minutes a picture on one CPU core: 513 seconds for the signature and first search, 70 and 145 seconds
for the two added passes. The authors report 55 GPU minutes for their method and 180 minutes for the evolutionary
baseline. These are different machines and we did not time their code, so read this as an order of magnitude only.

## Checks

**A second scorer.** A scorer we wrote before reading the authors' code, which shares no code with theirs, gives 0.749
for our maps against 0.696 for the published method's: +0.052 (+0.025 to +0.081). The verdict does not depend on our
rebuild of their evaluation.

**The fresh pictures predicted the benchmark.** The recipe's gain over the frozen method was +0.083 on the 24 fresh
pictures and +0.094 on the benchmark. The gain was measured on pictures the benchmark does not contain, and the recipe
was committed, before the benchmark run was made.

**Their files against our redrawings.** The run that read our redrawings of the true codes scored 0.738. The rerun on
the authors' own files scored 0.742, a paired difference of +0.005 (−0.001 to +0.010). The authors' picture files
match our redrawings at a mean F1 of 0.975 (median 0.986, lowest 0.865).

**No leak from the true codes.** The search reads only the raster of the input picture. We checked that no sub-pixel
point of the true attractor reaches the loss.

**The decode is right this time.** Our earlier error was in decoding the authors' saved parameters into maps. The
decode now follows their code line for line, their inference class run unchanged on CPU agrees with our renderer on 12
codes, and the decoded maps reproduce their published score.

**The view draw.** The standard error of a method's mean F1 from the random draw of patches is about 0.002, far below
the difference reported.

**An independent copy repeats the run exactly.** A second session on a separate machine made its own download of the
authors' files, a fresh clone of their repository and a fresh build of the renderer, and ran the two passes again. Its
scorer reproduces 0.682 for the published method and 0.738 for our first run. Its maps are identical to ours on all
100 pictures, and so is the score: 0.742 and 0.612 (`lead2/independent_copy.json`). This shows the run is
deterministic and reproducible from the repository. It is not new statistical evidence, because the code and seeds are
the same.

## Limits and what we do not claim

**The scoring is a rebuild, not the authors' run.** Their GPU point renderer is replaced by a CPU one that writes the
same above-zero picture, and the six random patches a picture are our draw of their sampler, because the patches they
drew were not published. The rebuild reproduces their four rows within 0.016 and scores their method at 0.682 where
they publish 0.691. The decisive check is the authors scoring our released maps with their own renderer and patches.
We would expect the difference to hold, and we have not shown it.

**The lead is in the mean.** The published method is slightly better on more than half of the pictures. A reader who
cares about the typical picture, or about pictures with 7 or more maps, should read the two methods as level. What we
show is fewer failures, concentrated on pictures with 3 to 6 maps.

**The benchmark has been read four times by this method family.** The frozen method was scored on it, then a selection
rule, then the recipe on our redrawings, then the recipe on the authors' files. The first two readings told us where
the method was weak, and the idea behind the fix came from them. The recipe and all its settings were chosen on fresh
pictures only, and the last reading could only confirm or withdraw the third. Even so, the benchmark's 100 pictures
are no longer unseen data for us, and the 24 fresh pictures are the cleaner evidence that the fix is real.

**The fix is specific to how this benchmark scores.** Placing a candidate by its own bounding box is this evaluation's
convention. Under an evaluation that scored codes in the picture's own frame, the placement loss would have nothing to
add, and we have not compared the two methods under such an evaluation. The general point is narrower and, we think,
still useful: a search should be scored the way it will be judged, and a bounding-box placement makes stray low-weight
maps expensive in a way a pixel loss does not see.

**Pictures only of this kind.** The benchmark's pictures are binary attractors of 3 to 10 affine maps from one
sampler. We make no claim about photographs, grey-level or coloured pictures, or any other experiment in the authors'
paper. Their method is a differentiable renderer and can serve objectives beyond this table. Ours is a search for
binary pictures and nothing more.

**Cost is not a like-for-like timing.** One CPU core here, a GPU there, different code. The honest statement is that
the method is cheap, not that it is a measured number of times faster.

**One run was resumed.** A machine restart interrupted the first benchmark run, the one on our redrawings, at 60 of
100 pictures in its second pass. It was resumed with the same seeds from the finished result files.

**What is and is not new.** Log-polar correlation for finding similarities, CMA-ES for fitting map sets, and occupancy
losses are all established. What we add is the particular signature over zoom, turn and squash used as a starting
point, and the observation about placement. We would describe the result as a strong classical baseline for this
benchmark, not as a new state of the art for fractal inverse problems in general.

## Reproducing it

The code is MIT licensed in this repository, under `research/mobius/transform/`. The authors' data and code are not
copied into the repository; the scripts fetch them or take a path to them. It needs Python with numpy, scipy,
scikit-learn, Pillow and `cma`, a C compiler for the renderer, and the authors' repository
(`sshadr/chaotic-fractals`, commit 0e47513) for their two metric functions. Paths below are relative to this file.

| Step | Where | What it does |
|---|---|---|
| Fetch the benchmark | `fetch.sh` | Downloads the authors' pictures and released maps into a directory outside the repository |
| Signature, then search | `run.py` | The frozen method on their 100 picture files, one result file a picture |
| The two added passes | `lead2/lead2.py polish` | The search with the benchmark's placement in the loss, at 128 and then 256 cells |
| The whole benchmark run | `lead2/bench.sh` | The two passes, then rendering, scoring and the table. Set `LEAD2_PICTURES` to the folder of the authors' picture files |
| Scoring | `verify/verify.py`, `verify/cfview.c` | The rebuilt evaluation: seven views, the authors' placement, their F1 and IoU functions |
| Calibration | `verify/verify_table.py` | The four published rows, and every paired difference with its interval |
| Fresh pictures | `lead2/fresh.py`, `lead2/their_score.py`, `lead2/practice_table.py` | The 24 practice codes and the table every choice was made on |

The rules and results are committed beside the code, in `lead2/`: `bars.json`, `frozen_recipe.json` and
`rerun_bars.json` (the rules, each committed before its run), `practice_table.json` (the fresh pictures),
`bench_png_table.json` (the benchmark numbers in this note and their intervals), `bench_png_scores.json` (F1 for each
picture), `old_scorer_png.json` (the second scorer) and `bench_png_codes.json` (our maps). The longer record, with the
earlier wrong reading and its correction left in place, is in [`research/mobius/README.md`](../../README.md) under
"Publish, or put down", blocks 2a to 2d.

**For the authors, the shortest check.** [`lead2/bench_png_codes.json`](lead2/bench_png_codes.json) holds our 100
recovered codes as rows `[a, b, c, d, e, f]` in the benchmark's own convention (x′ = a·x + b·y + e,
y′ = c·x + d·y + f), ten maps a picture. Scoring that file with the original evaluation script, renderer and patches
is the test this note cannot run itself, and we would report its outcome whichever way it falls.

## Addendum: a gradient polish (25 December 2026)

The result above has a known shape: ahead in the mean because it fails less often, and a little behind on most
pictures, by 0.012 to 0.02 wherever both methods solve the picture. We asked whether a last pass could close that,
reading only the input picture. The leads, two gates, the verdict rule and a stop rule (a failed gate means no
benchmark run) were committed before anything was tried (`lead2/sharp_bars.json`; every later choice is an amendment
in that file, in order).

**What did not work.** Four more derivative-free passes, under losses closer and closer to the benchmark's own
drawing (including 1 − F1 of a benchmark-style drawing), each gained under 0.01 on practice pictures.

**Why.** Our maps threw rare far-off points. The attractor's exact bounding box, computed from its support function,
was more than 2% wider than the box a benchmark first batch samples on 45 of the 100 pictures for our maps, on 2 for
the true maps and on 2 for the published maps. The benchmark places every code by that sampled box, so our drawings
moved from one scoring to the next. Our drawings of solved pictures were also about 14% too full. A search without a
gradient left maps a pixel or two off and could fix neither.

**What worked.** The same loss made differentiable (bilinear counts; a cell on to the degree 1 − exp(−κ·count)), with
the exact reverse-mode gradient along every walker's path, the candidate placed by the box of a benchmark first batch
with the gradient sent through the walker that made each side, and a penalty on the exact box exceeding it. Adam,
three stages (256, 512 and 1,024 cells, the last with the benchmark's own on/off rule), 3.6 CPU minutes a picture, kept
only where two full benchmark-style drawings are not worse (98 of 100). The gradient was checked against finite
differences (`python3 grad.py check`). **The method is then no longer gradient-free.**

**Protocol.** One setting was chosen on 8 practice pictures and fixed. Gate 1, the 24 practice pictures: +0.029
(+0.014 to +0.046) over the recipe, 21 up and 3 down. Gate 2, 24 new pictures the setting had never seen, run once:
+0.020 (+0.010 to +0.030), 19 up and 5 down. Then one benchmark run.

| On the benchmark's 100 pictures, the authors' scoring as rebuilt on CPU | F1 | IoU | Against their maps (95% interval) | Pictures ahead / behind |
|---|---|---|---|---|
| Published method, their released maps | 0.682 | 0.562 | | |
| This note with the gradient polish | 0.772 | 0.649 | +0.090 (+0.059 to +0.123) | 61 / 39 |
| This note as above | 0.742 | 0.612 | +0.060 (+0.033 to +0.090) | 45 / 55 |

Against the recipe above: +0.029 (+0.022 to +0.037), 91 pictures up and 9 down. By number of maps, against their
maps: 3 or 4, +0.144 (+0.090 to +0.201); 5 or 6, +0.094 (+0.037 to +0.160); 7 to 10, +0.007 (−0.007 to +0.030).
After the polish the exact box exceeds the sampled one on 15 pictures, down from 45.

**How to read the picture count.** The rule written first called 61 of 100 or more "clearly ahead", and 61 is exactly
that bar. Nine pictures are within 0.002 of level (56 ahead and 35 behind by more than that), and the second scorer,
which shares no code with the authors', counts 58 ahead while agreeing on the mean (0.785 against 0.696, +0.088,
+0.059 to +0.120). We read it as ahead on a clear majority of pictures, not as a settled 61. The median difference
moved from −0.005 to +0.007.

**Where it is still behind.** On the 27 pictures the published method solves best (their maps at 0.85 or more) ours is
still behind by 0.009 (−0.016 to −0.003), ahead on 9; before the polish it was 0.021 behind and ahead on 1. Where both
methods score at least 0.7 the two are level: +0.004 (−0.005 to +0.014), ahead on 27 of 59. With 7 to 10 maps the two
are level in the mean, and ours is ahead on 15 of 29.

**Limits of this step.** It is the fifth reading of the benchmark's 100 pictures by this method family, and the lead
was suggested by their per-picture numbers; the setting was fixed on practice pictures and held on new ones before the
run. The scorer is still our CPU rebuild of the authors' evaluation, with our draw of their random patches; views
never filled to 50 million points: 4 of 700 (1 before). Total cost 15.8 CPU minutes a picture. The maps of the note
above (`lead2/bench_png_codes.json`) are unchanged; the maps of this step are a second file,
`lead2/sharp_bench_codes.json`, in the same [a, b, c, d, e, f] row format.

**Reproducing it.** `lead2/bench_sharp.sh` runs the polish from the recipe's results and scores it; `lead2/grad.py`
is the polish, `lead2/judge_draw.c` its compiled part, `lead2/sharp_bench.json` the per-picture results.
