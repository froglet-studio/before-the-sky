# Möbius eigenvectors as fractal primitives

A research probe (13 December 2026), not game code. Garrett's brief: Möbius transformations include every scaling,
inversion, rotation and translation; anything invariant under them could be a fractal, so the eigenvectors of the
transformation should act as fractal primitives. Explore it against our earlier work and see how far it goes.

Open `index.html` in a browser (`python3 build.py` rebuilds it from `page.html` and `results/`). It has the explorer
(drag each map's fixed points and multiplier), the dial, and every table below.

## The idea, made testable

A Möbius map `z -> (az + b)/(cz + d)` is the 2x2 complex matrix `[[a, b], [c, d]]`. An eigenvector `(z, 1)` of the
matrix is a fixed point `z` of the map, and the ratio of the eigenvalues is the multiplier `k`: conjugated so its fixed
points sit at 0 and infinity, the map is `z -> kz`. So a map *is* its eigen data `(p, q, k)`: repelling fixed point,
attracting fixed point, multiplier; six real numbers, the dimension of the group (`mobius.from_eigen`, `eigen`).

- **One map** moves points along loxodromes (log spirals between its fixed points; circles and lines as special
  cases). Its invariant sets are those curves. No fractal.
- **Two or more maps** have a limit set (a group) or an attractor (an iterated function system, IFS): the one set
  every map leaves in place. That is where the fractals are, and it is fixed by the eigen data of the generators.

So the hypothesis, as tested: *a few fixed points and multipliers are a compact vocabulary for the shapes our games
need*, compared at an equal count of numbers with the bases from the earlier work.

## Results

### Calibration (`calibrate.py`) — all pass

| check | known | measured |
|---|---|---|
| eigenvectors are the fixed points (2,000 random maps) | 0 | 6e-15 |
| `(p, q, k)` rebuilds the matrix | 0 | 3e-14 |
| Apollonian packing exponent, by counting circles (550k) | 1.30569 (McMullen) | 1.3061 |
| Apollonian gasket as a Kleinian group's limit set, box count | 1.30569 | 1.331 (+1.9%) |
| a Fuchsian group (traces 3, 3, 3): an exact circle | 1 | 1.022 |
| this terrain coder's DCT against PR 204's numbers (28 cases) | PR 204 | 1e-10 |

The circle check caught a real bug (the leaf point used the repelling fixed point, so deep words lost precision and
left the circle); the gasket alone would not have.

### Terrain (`terrain.py`): no — the win belongs to local atoms, not to Möbius maps

Landfall's 7 kinds of 64 x 64 height field from PR 204 (`targets.py`, copied from there), train seeds 1, 2, held-out
seeds 7, 8, 24 and 96 atoms, orthogonal matching pursuit. Every dictionary has 4,096 atoms, so an index costs the same
12 bits; the learned family's numbers are shared by all maps, like PR 204's genomes.

| family | train | held-out |
|---|---|---|
| DCT (PR 204's best fixed baseline) | 0.250 | 0.222 |
| random bumps, craters and ridges (no structure) | 0.132 | 0.139 |
| affine orbit: the same three mothers on the dyadic square IFS (wavelet-like) | 0.132 | 0.133 |
| Möbius orbit, evolved from the affine family (run 1) | 0.130 | 0.139 |
| Möbius orbit, evolved from random fixed points (run 2) | 0.188 | 0.191 |

- **A side finding worth keeping:** for Landfall's land, 4,096 local bumps chosen greedily beat the DCT by 40% at the
  same number of coefficients and the same index cost (craters 0.07 against 0.59 at 24 atoms; the crater mother has
  the shape of `land.js`'s crater, which flatters it). The DCT still wins the quake ring (0.08 against 0.20 at 96),
  which is a wave. Cost: encoding is a greedy search rather than one transform.
- **The Möbius part added little or nothing:** random placement of the same bumps nearly ties the affine orbit, so the
  group structure is not what wins, and moving the maps' repelling fixed points in from infinity (inversion and
  spiral) bought 1.9% on the training maps and lost 5% on the held-out ones (0.139 against 0.133). The search itself kept
  inversion nearly off: the repelling fixed points stayed 28 or more map widths away (|1/p| at most 0.036). From random fixed points the search ended 44% worse.

### Outlines (`curves.py`): yes for spirals, no for animals

Closed outlines coded with an equal count of numbers: Fourier (lowest harmonics), polyline, circle-arc spline, and a
chain of **loxodromic arcs** (one Möbius flow per piece: a knot plus two fixed points, 6 numbers). Knots follow one
rule for every spline. Error: mean distance between outlines over RMS radius; medians.

| outlines | numbers | Fourier | polyline | circle arcs | loxodromic arcs |
|---|---|---|---|---|---|
| shells (log-spiral growth, 6) | 24 | 7.0% | 14.6% | 12.2% | **3.5%** |
| shells | 96 | 0.90% | 2.6% | 4.0% | **0.53%** |
| creatures (eigen body plans corpus, 30) | 12 | 11.4% | 15.7% | 17.3% | **9.8%** |
| creatures | 24 | **6.1%** | 6.5% | 9.1% | 7.0% |
| creatures | 96 | **0.64%** | 0.90% | 1.6% | 1.0% |
| coastlines (Landfall contours, 6) | 96 | **0.66%** | 0.69% | 1.3% | 0.78% |
| wobbly limit curves (6) | 96 | **0.33%** | 0.44% | 0.77% | 0.44% |

A shell's growth law is one loxodromic map (Raup's coiling), so the primitive is the truth there and halves Fourier's
error at every budget. Everything else is smooth and not conformally self-similar, and Fourier wins from 24 numbers up.

### The bimodal dial (`dial.py dial`): bimodal only at its ends

Start at a Fuchsian group, whose limit set is an exact circle, and turn one multiplier off the real line
(`tr a = 3 + i s`):

| s | 0 | 0.5 | 1.0 | 1.4 | 1.8 | 2.2 | 2.6 | 2.8 |
|---|---|---|---|---|---|---|---|---|
| box dimension | 1.008 | 1.035 | 1.053 | 1.070 | 1.099 | 1.211 | 1.320 | 1.428 |
| departure from a circle | 0 | 21% | 38% | 53% | 72% | 96% | 92% | 100% |

The curve bends at once but stays nearly smooth (dimension under 1.1) for two thirds of the dial; real fractal detail
arrives only near the edge of discreteness (past s of about 3 the group stops being discrete and the set fills in).
Under the design rule this middle is the uncanny valley: a circle with a wobble. **Use s = 0 or the last stretch
before the edge, never between.**

### Recovering the maps from the fractal (`dial.py inverse`)

Draw a group at random, move it by a random similarity, keep only its limit points, and fit eight numbers (two
traces, a complex scale, a shift) by Nelder-Mead from random starts. **None of 7 recovered** (bar: under 1% error).
On wobbly sets (4) the fits reached 1.3% to 4.2% error with traces off by 1.2 to 2.6: different eigen data draws nearly
the same curve, so near the exact end of the dial the eigen data is not identifiable from the picture. On fractal sets
(3) the fit got lost (8% to 17%); the landscape is rough, and whether a global search recovers them is open. The
fitted errors were no better than a list of 16 to 128 of the set's own points.

### The complement: self-similar plus self-dissimilar (`decompose.py`), added after Garrett's note

Cosines and sines are the +1 and -1 eigenspaces of one Möbius map, the reflection x -> -x: orthogonal, and complete
together. Any Möbius map g gives the same kind of split once it acts unitarily. In its own coordinate
w = log((z - q)/(z - p)), g is a translation, which is unitary for the flat measure in w. On a band of M turns of
its spiral, closed into a torus, g has order M, so P = (1/M) sum g^j is the orthogonal projection onto the
self-similar part and I - P gives the self-dissimilar part. In the torus's Fourier modes this is a partition (u-frequencies that
are multiples of M against the rest), as cos and sin partition the line's. The dissimilar modes come back under g
multiplied by a root of unity, as odd functions come back multiplied by -1. `python3 decompose.py check`:

| identity | measured |
|---|---|
| orthogonality, reconstruction, idempotence | 3e-19, 4e-16, 4e-16 |
| M = 2, g = z -> -z gives even/odd; on the line, even part outside span(cos), odd outside span(sin) | 8e-16, 8e-16 |

How self-similar things are (`python3 decompose.py scan`; share of the energy not constant along the spiral; a
structureless picture gives about 1/M = 25%, smooth ones less, so each is set against surrogates with the same power
spectrum and random phases):

| target | self-similar share | control |
|---|---|---|
| shell, under its own map | 99.996% | surrogates at most 7% |
| Kleinian limit set as points, under a generator | 96% | a map outside the group: 21% |
| Landfall terrain, best of 750 maps | 10% | the same scan on surrogates: up to 10.5% |
| crater field, best of 750 maps | 20% | up to 17% |
| creature silhouette, best of 750 maps | 24% | up to 14% |

The split is exact and it detects exact self-similarity sharply: the shell's map is found only at its exact eigen
data, since the scan's grid, which does not contain it, reaches 24%. Our terrain is not exactly self-similar under any Möbius map.
Its self-similarity is statistical (a power-law spectrum), which the surrogates keep, so this split cannot see it.
A picture of a fractal is not invariant either, since a pixel does not shrink with the set (the limit set as an image
scores 10%). Draw the set in the map's own coordinates.

Open: with two or more maps (a group's fractal) the generators do not commute, so there is no shared eigenbasis. The
self-similar part (invariant under all of them) is still well defined. Its complement is orthogonal only under a
measure that every map preserves (on a limit set, the Patterson-Sullivan measure). That is the next step toward
splitting a hierarchy level by level. The statistical kind needs its own operator acting on spectra, not on pictures.

### The two bases, written out

`basis.py` writes out both bases that the split uses. On a band of M turns closed into a torus, every atom
exp(2 pi i (n s + l t)) is an eigenvector of the map, with eigenvalue exp(2 pi i n/M). The atoms with n = M n' are
self-similar (eigenvalue 1). The rest are self-dissimilar, in M − 1 kinds j = n mod M, and each one is a self-similar
atom times the turn character exp(2 pi i j s): the same pattern, its phase stepping j/M of a cycle per turn (the
Bloch or Floquet form). Checks on a 192-dimensional band (M = 4): orthonormal to 2e-15, rank 192 of 192 (so complete),
eigenvalues exact to 2e-15, the Floquet factorisation exact to 2e-15, and the same split as `decompose.split` to
3e-16. On the fern's 8-turn band, 12,288 self-similar and 86,016 dissimilar atoms span all 98,304 dimensions. The fern
is 98.7% self-similar, and 82 points of that are constant along the spiral. Enlarging one leaf moves 7.0 points into
the dissimilar atoms, spread over all seven kinds, as an edit confined to one turn must be. A function that repeats
forever is not square-integrable on the open spiral, so the self-similar subspace exists only once the band is closed.
On the open spiral the same atoms are Mellin frequencies, and the self-similar ones form the lattice
tau·a + l·phi in 2 pi Z.

### The fern test (`fern.py`), Garrett's next step: does a bigger leaf fall out as self-dissimilar?

Barnsley's fern is four affine maps. The main one, f1(z) = (0.85 - 0.04i) z + 1.6i, is a similarity (a Möbius map
with p at infinity), and it carries each leaf pair onto the next one up. So the fern, drawn in f1's own band of
8 turns about the tip, repeats exactly, and one map is enough. Each of the 14 leaves in the band was made 1.5 times
bigger in turn:

| | linear split (orthogonal) | median of the 8 turns (non-linear) |
|---|---|---|
| edited leaf found (most dissimilar energy per cell) | 14 of 14 | 14 of 14 |
| share of the dissimilar energy on the edited leaf (median) | 70% | 83% |

The unedited fern has 1.3% dissimilar energy, which is the chaos game's sampling noise. The linear split leaves a
faint ghost (-1/8 of the edit) on every other turn; the median does not. Both lose some energy where the bigger leaf
overlaps its neighbours.

### The Mandelbrot set

The Mandelbrot set is not invariant under any Möbius map, so it has no exact split as a whole. At a Misiurewicz point
c0 (its critical orbit lands on a repelling cycle with multiplier rho) Tan Lei (1990) proved the set is asymptotically
self-similar under g(c) = c0 + (c - c0)/rho, a loxodromic map with fixed points c0 and infinity. `mandel.py` finds four
such points by Newton's method, draws a scale-normalised distance estimate in each point's band (7 turns from radius
0.05) and splits each pair of neighbouring turns.

| point | abs(rho) | dissimilar share, outer to inner | map turned 0.3 rad | 0.004 off the point | ratio a turn, deepest | abs(rho)^2 |
|---|---|---|---|---|---|---|
| -2 | 4.000 | 0.37% to 4.4e-6% | 51% | 51% to flat | 16.25 | 16.00 |
| -1.5437 | 1.679 | 18.6% to 2.2% | 34 to 40% | 33 to 53% | 1.82 | 2.82 |
| i | 5.657 | 7.1% to 8.7e-6% | 35 to 37% | 48% to flat | 36.03 | 32.00 |
| -0.2282 + 1.1151i | 3.087 | 2.9% to 5.7e-4% | 43 to 44% | 44% to flat | 9.08 | 9.53 |

Deep in, the dissimilar energy falls by abs(rho)^2 a turn, as a first-order (O(r)) error predicts; within 13% at the
three fast points. At -1.5437 seven turns are not deep enough: with 16 turns the ratio climbs 1.35, 2.11, 2.51 toward
2.82. Both controls stay at 35 to 50%, so the fall is the set's, not the band's.

### Further: the rate law across 106 points, and finding the map blind

`mis_enum.py` finds every Misiurewicz point with preperiod m >= 2 and m + p <= 7 in the upper half plane (106,
Newton from a grid, each checked for exact preperiod and period). `mandel_rate.py` measures neighbouring-turn
dissimilarity for each, from radius 0.01 to 1e-8 (deeper, double precision in c - c0 sets a noise floor), on the
Mandelbrot set and, as the calibration, on its Julia set about the cycle point (Koenigs: error O(r), a theorem).
`mandel_law.py` divides the amplitude sqrt(share) by r:

| | points | amplitude/r grows inward (> 5%) | median growth, outer to inner | fit: line in ln(1/r) | fit: constant |
|---|---|---|---|---|---|
| Julia (calibration) | 84 | 40% | 3% | 0.8% | 2% |
| Mandelbrot | 86 | 85 of 86 | 71% | 4.8% | 27% |

So the Julia sets converge like r, as they must, and the Mandelbrot set like r·ln(1/r). The growth holds at line
thicknesses 0.005, 0.02 and 0.08 (17 of 18 points each). Proposed cause, not proved: the cycle multiplier rho(c)
drifts with c, and the drift compounds over ln(1/r)/ln|rho| zooms. The growth correlates with
|rho'(c0)|/(|rho| ln|rho|) at Spearman 0.54. No published rate was found: Tan Lei (1990), Kawahira (arXiv
1907.13488) and arXiv 2509.07266 state the similarity as a limit only.

`mandel_blind.py recover`: from the picture alone (log-polar, radius 1e-7 to 1e-2), the zoom-and-twist with the least
self-dissimilar energy (one FFT per zoom) is rho or a power of it at 75 of 79 points (rho itself at 42); the misses
have |rho| near 1 or lie on the real line. `mandel_blind.py locate`: a grid of 121 centres within 0.001 of c = i and
of -0.2282 + 1.1151i scores the best self-match at the true point both times, 0.9% against 32% for the next centre.
The score is 4% at 1e-6 off the point and 35% at 3e-5 off, so precision is set by how deep the window looks.

### The rate law, deep: r·ln(1/r), its cause, and the same on z³+c and z⁴+c

`NOTE.md` is the write-up, with a derivation sketch. `deep.py` zooms by perturbation about an exactly preperiodic
reference orbit, to radius 1e-30. It agrees with double precision to 0.01% where both run. The picture is the Green's
function over its own scaling (no derivative).

| degree | points | amplitude/r growth, as measured | slope left after the drift correction | slope, wrong sign (predicted 2) | flat after correction / Julia |
|---|---|---|---|---|---|
| 2 | 106 | 219% | 0.00 | 2.04 | 78% / 90% |
| 3 | 180 | 211% | 0.01 | 2.05 | 67% / 64% |
| 4 | 101 | 216% | 0.01 | 2.03 | 47% / 61% |

The correction samples at δ = δ' exp(−k δ' rho'(c0)/rho0), with k = ln(1/|δ'|)/ln|rho0|. It has no free number. The
distance-estimate picture gave the same law for d = 2, but for d ≥ 3 its derivative added a spurious growth (it looked
like a power law, r^(1−β)); the Green's function picture removed it. That failure and the others are recorded in
`NOTE.md`.

### The generator: one set of sliders for any fractal, and the 20 classics

`generator/index.html` (`python3 presets.py && python3 build.py` there) writes every map in its own eigen
coordinates: fixed point q, conformal part A (the Möbius eigenvalue: zoom and turn per step) and anti-conformal part B
(the affine complement: squash and mirror), six numbers a map; a second fixed point p makes it a Möbius map. Presets
give the slider positions of 20 classics: Cantor set and dust, Sierpinski triangle and carpet, Vicsek, Koch curve and
snowflake, Heighway, twin and golden dragons, Lévy C, pentaflake, Barnsley fern, a fractal tree, Indra's pearls
(Grandma's recipe, 1.87 ± 0.1i), the Apollonian gasket (three loxodromic Möbius maps of one curvilinear triangle), and
the z^d + c family (Mandelbrot, Douady rabbit, burning ship, tricorn), which is not a set of maps and has its own
sliders. Affine sets are drawn by exact descent bounded by an invariant convex hull (grown until every map sends it
inside itself; a hull from random-walk points alone misses the fern's tip), so zoom goes to about 1e-12; Möbius sets
by descent over reduced words. Checks: the 7-map snowflake tiling matches the level-4 snowflake on 99.3% of samples
(the rest is the polygon's level); the Apollonian maps send 99%+ of the triangle into their corners.

### Natural parameters and the basis, and charts of the sliders

Garrett asked (Dec 14) to chart the familiar parameters (branch angle, length) against the basis and look for the
translation. The generator now has family sliders that drive the basis sliders, with each fixed point's path drawn:

- **Attach a turned, scaled copy at point t** (any branch): A = r e^(i angle), B = 0, q = t/(1 − A), the sum
  t(1 + A + A² + …), so q is the tip of the path that always takes that branch. As the angle sweeps, q runs on a circle
  (centre t/(1 − r²), radius r|t|/(1 − r²)); the design coordinates and the basis differ by a Möbius map of A with its
  pole at A = 1, where a copy stops shrinking and its fixed point leaves for infinity.
- **Stems are |A| = |B|** (rank-one maps; the fern's stem and the tree's trunk), mirrors |B| > |A|.
- **Two-map curves with corner a:** Lévy family A1 + A2 = 1, Koch/Cesàro family B1 + B2 = 1 (the Koch curve is two
  anti-conformal maps at a = 1/2 + i√3/6), dragon family A1 − A2 = 1. All three share the corner (f1(1) = f2(1) = a),
  so all are always one piece. The conformal/anti-conformal split is exactly the Lévy/Koch split.
- **Julia sets** are two maps ±√(z − c): conformal, not Möbius; fixed points are those of z² + c and A = 1/(2q). The
  Mandelbrot set is the chart of the c slider (where the set is one piece), not a picture made by maps.
- **Charts** (Hata: one piece iff the graph of touching copies is connected; tested by a closest-first descent):
  the conformal twin pair Az, Az + 1 gives Barnsley and Harrington's set (fractal edge inside |A| = 1/√2). The mirror
  twin pair B conj z, B conj z + 1 is C + B·C with C the Cantor set of ratio |B|² (two steps of a mirror are a plain
  zoom), so its chart is the plain circle |B| = 1/√2 off the real line; measured 0.704, 0.706, 0.707 at 30, 60, 90
  degrees. n-flakes over complex A: twist lowers the joining size for squares (0.499 to 0.433 at 30-60 degrees) and
  raises it for triangles (0.500 to 0.553), pentagons (0.382 to 0.405) and hexagons (0.333 to 0.371).
- Not proved: the 'Mandelbrot set is no finite map set' argument (its local zoom factors are infinitely many and
  unrelated); the chart test has a tolerance of about 0.002 and runs out of budget near the real line (grey).

### The Mandelbrot set rebuilt from the basis

`mset/expand.py` and `expand2.py` (generalised in `expand3.py`) write the whole Mandelbrot set in the atom basis of its spiral point c0 = i
(rho = 4 + 4i, one turn = zoom 5.66 and 45 degrees): a chart from radius 3 (the whole set) down to 2.6e-12, 16 turns,
256 samples a turn by 2048 around, of the picture v = 1 inside, exp(-DE / (0.012 |c - c0|)) outside (looks the same at
every scale). Self-similar atoms = the limit turn (eigenvalue 1, repeats forever); dissimilar atoms = what the outer 4
turns add (dissimilar share by turn 1.11, 1.09, 0.85, 0.29, 0.035, 0.002, 0.0005). Check, bar set before running: the
limit taken from turns 4-7 predicts turns 8-15 to 0.39% (bar 1%); with the twist reversed, 74%. Rebuilding the outer
four turns (the whole set's shape): 1,000 atoms 15%, 3,000 10%, 10,000 5.6%, 30,000 2.6%, 60,000 1.4% relative error.
The generator's preset "Mandelbrot set (from the basis)" draws only from these atoms (no z^2 + c on the page), with
an atom-count slider, self-similar/dissimilar views, and a dive to 1e-300. Only c0 = i is expanded; any other
Misiurewicz point would serve.

### A centre on the mirror line needs fewer numbers (Garrett's suggestion, Dec 14)

`mset/compare.py` writes the whole set about 11 Misiurewicz points by one procedure (chart without twist and with the
mirror kept: rho, or rho² when rho is negative; 148 samples per unit of ln radius; error measured in the plane on one
grid over the whole set, each point against its own picture; cost in unique real numbers, conjugate twins once, and
on the real line mirror twins once too). Relative squared error at about 5,400 numbers: c = -1.9247 (rho 6.74) 0.033,
-2 (rho 4) 0.034, -1.8393 (rho² 11.27) 0.035, -1.6612 0.038; off the line c = i about 0.058 (interpolated), and c = i
needs about 13,600 numbers to reach 0.033. So the mirror line wins by about 2.5 times: a factor 2 from the mirror
twins, and the rest from the point (per atom, in the plane, -1.9247 is 20% better than i; in chart space the two are
equal). `mset/expand3.py` builds the page data for any centre; the preset now centres on -1.9247 and can switch to i.

### A fractal transform and its inverse (Garrett's proposal, Dec 14)

Garrett asked for a transform that shows a picture's scalings, rotations, translations and inversions the way a
Fourier transform shows frequencies: a lift from the plane to the larger space of maps, with plots of amplitude
against each, and an inverse. `transform/` builds it (`python3 run_all.py`, `diag.py`, `inversion.py`, `inv_refine.py`,
`build.py` for the page).

- **Forward.** For each point q of the picture (128 grid) and each map z -> q + A(z - q) or mirror map
  z -> q + B conj(z - q): the mean ring-by-ring correlation of the log-polar chart about q with itself shifted by
  (ln 1/|A|, arg A). One FFT per q gives every A (zoom 0.17 to 0.8 in steps of 4.4%, 128 angles).
- **Inverse.** Peaks -> candidates -> whole-picture test (the map must send the picture into itself, tolerance 0.1% of
  the frame, tightened by Nelder-Mead) -> greedy fewest maps covering the picture, then a second look for what they
  left uncovered -> their attractor.
- **Bar (set first):** rebuilt picture matches at 95% (overlap on a 256 grid, one cell of slack) on at least 8 of 11
  similarity classics; a non-fractal control fails. **Result: 11 of 11 in two runs** (table below); random discs 2.5%
  and 8.3%. Fern 0.2% and tree 73%: their maps squash (A and B both non-zero), not searched.
- **Second version (Garrett, Dec 14: "missing segments... missing peak labels; is this room for improvement in peak
  finding?").** `diag.py` follows each true map through the stages. The peaks were there; the copies were lost one
  stage later, at the coarse whole-picture test, which was stricter than a peak's own grid allows (Koch curve map 2,
  Heighway dragon map 2). Changes: a tolerant coarse gate (64-pixel cells, 90%), refinement down to the finest level,
  coverage counted on the drawn image and not on random points, and up to 3 residual rounds that rank the unrefined
  candidates by how much uncovered picture they would add. A map whose fixed point lies inside a solid area still
  leaves no peak (the snowflake's centre copy): its picture is constant near q, so every zoom repeats equally.

  | picture | first version | now | now, second run | maps used (was) | true maps |
  |---|---|---|---|---|---|
  | Cantor dust | 100.0% | 100.0% | 100.0% | 4 (4) | 4 |
  | Sierpinski triangle | 100.0% | 100.0% | 100.0% | 3 (3) | 3 |
  | Sierpinski carpet | 100.0% | 100.0% | 100.0% | 8 (8) | 8 |
  | Vicsek fractal | 100.0% | 100.0% | 100.0% | 5 (5) | 5 |
  | Koch curve | 95.3% | 100.0% | 100.0% | 5 (5) | 4 |
  | Koch snowflake | 98.3% | 98.5% | 98.3% | 8 (8) | 7 |
  | Heighway dragon | 98.9% | 99.9% | 99.9% | 5 (6) | 2 |
  | Twin dragon | 100.0% | 100.0% | 100.0% | 2 (5) | 2 |
  | Lévy C curve | 100.0% | 100.0% | 99.6% | 2 (6) | 2 |
  | Pentaflake | 100.0% | 100.0% | 100.0% | 5 (5) | 5 |
  | Golden dragon | 100.0% | 100.0% | 100.0% | 2 (3) | 2 |

  The twin dragon, the Lévy curve and the golden dragon now come back as exactly their two generators (twin: 0.7071
  at -45 degrees about (0, 0) and (0, -1); golden: 0.7427 at 32.9 degrees and 0.5517 at 46.99 degrees). The Heighway
  dragon is still rebuilt from a generator plus products (0.705, 0.5, 0.354).
- **Inversion (Apollonian gasket).** The plain signature finds each q and the multiplier roughly (0.37 to 0.40 at
  131 to 132 degrees; true 0.346 at 128.17). Re-charting in (z - q)/(z - p) over a grid of poles raises the repeat
  (0.55 to 0.66 against 0.46 to 0.50) but places the pole only to 5 to 55% (bar 5%: missed by the plot alone). The
  whole-picture step then gives the pole to 0.21 to 0.43%, the multiplier 0.3460 to 0.3464 at 128.15 to 128.21
  degrees, and the three recovered maps redraw the gasket at 99.9% (256 grid; 99.8% on a 512 grid). The gaps in the
  first version's gasket were in the drawing, not the maps: a leaf was drawn as the images of the three fixed points,
  and in a thin cusp the copy reaches further than they do. It is now drawn 8 times finer than it is scored.
  Indra's pearls: not recovered by the scan (its limit set is cut by the frame).
- **Fragile:** the candidate shortlist. Two earlier versions (by peak height only; by size only) scored 0 on the twin
  dragon or the Heighway dragon; the kept one takes the 200 largest and the 200 strongest.
- **Known, from memory, not re-searched:** the reversible lift is the 2-D continuous wavelet transform on the
  similitude group (Antoine and Murenzi); log-polar shifts are Fourier-Mellin; the inverse is Barnsley's collage theorem
  (his 'fractal transform' is a block-matching coder).

### Two-basis compression: Fourier peaks plus fractal maps (Garrett's proposal, Dec 14)

Garrett: an FFT code keeps the high-amplitude periodic components and trims the rest, which suits periodic pictures;
the fractal transform suits fractal ones. Measure both; whichever wins runs until its returns diminish (not to a loss
target), then hands the remainder to the other, and the picture is a sum of components from both bases. `hybrid/`
builds and tests it (`python3 run_set.py`, `bits.py`, `table.py`, `build.py` for the page).

- **The code.** The mean (1 number). Fourier peaks: coefficients over 30 times the 90th percentile of their own ring of
  equal |k| (3 numbers each); the step stops by itself when nothing stands out. Fractal layer: threshold the remainder,
  run the fractal transform, then fit each map to the grey picture coarse to fine (4 numbers a map, 1 amplitude). Both
  orders are measured for the first layer and the better kept. After a layer the Fourier peaks are found again without
  it. A layer is kept only if it removes more energy than the same count of Fourier numbers would. The rest goes to
  plain Fourier, and where plain Fourier alone is better the code sends that (one flag).
- **Pictures.** 512 pixels: a fractal's fill fraction (8 times supersampled) + six waves at integer frequencies holding
  0.25 or 4 times the fractal's energy + noise holding 0.5% of the energy. The peak rule was chosen on seed 0; the run
  reported is seed 1.
- **Bars (set first).** 5% error with at least 10 times fewer numbers than the better of Fourier alone and Haar alone
  on 12 of 16 (floor 5 times): **missed, 10 of 16** (also 10 at the floor). Fractal found at 95% on 12 of 16: **met,
  14 of 16**. Controls never worse than Fourier: met (ties). At 2% error 9 of 16 win by 10 times or more.

| picture | waves | Fourier 5% | Haar 5% | two-basis 5% | fewer by | Fourier 2% | two-basis 2% | fractal found | maps | head numbers, error | order kept |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Cantor dust | weak | 38,014 | 42,607 | 11,229 | 3x | 68,935 | 62,742 | 100% | 4 | 36, 8.6% | fractal first |
| Cantor dust | strong | 10,129 | 96,077 | 36 | 281x | 30,253 | 2,973 | 100% | 4 | 36, 2.6% | fourier first |
| Sierpinski triangle | weak | 59,233 | 58,645 | 32 | 1833x | 120,412 | 32 | 100% | 3 | 32, 0.6% | fractal first |
| Sierpinski triangle | strong | 9,673 | 106,015 | 32 | 302x | 43,093 | 32 | 100% | 3 | 32, 0.7% | fourier first |
| Sierpinski carpet | weak | 7,579 | 78,321 | 94 | 81x | 23,266 | 100 | 100% | 8 | 94, 2.1% | fourier first |
| Sierpinski carpet | strong | 739 | 103,319 | 52 | 14x | 5,107 | 52 | 100% | 8 | 52, 0.7% | fourier first |
| Vicsek fractal | weak | 32,953 | 59,621 | 32,953 | 1x | 69,943 | 69,943 | 0% | 0 | 511, 65.6% | fractal first |
| Vicsek fractal | strong | 7,120 | 105,711 | 7,120 | 1x | 25,144 | 25,143 | 64% | 4 | 123, 15.0% | fourier first |
| Koch snowflake | weak | 679 | 28,427 | 679 | 1x | 5,023 | 5,021 | 97% | 9 | 56, 12.4% | fourier first |
| Koch snowflake | strong | 49 | 86,303 | 49 | 1x | 382 | 382 | 97% | 9 | 56, 3.5% | fourier first |
| Twin dragon | weak | 1,723 | 38,019 | 28 | 62x | 8,854 | 28 | 100% | 2 | 28, 0.6% | fourier first |
| Twin dragon | strong | 88 | 89,783 | 28 | 3x | 1,012 | 28 | 100% | 2 | 28, 0.5% | fourier first |
| Pentaflake | weak | 40,882 | 75,591 | 40 | 1022x | 94,780 | 40 | 100% | 5 | 40, 0.5% | fractal first |
| Pentaflake | strong | 4,774 | 111,597 | 40 | 119x | 28,513 | 40 | 100% | 5 | 40, 0.6% | fourier first |
| Heighway dragon | weak | 7,288 | 40,993 | 451 | 16x | 28,999 | 25,948 | 100% | 5 | 40, 6.2% | fourier first |
| Heighway dragon | strong | 433 | 91,083 | 40 | 11x | 4,519 | 1,075 | 99% | 5 | 40, 2.5% | fourier first |
| Sierpinski triangle | pure fractal | 71,221 | 27,565 | 27 | 1021x | 134,380 | 27 | 100% | 6 | 27, 0.6% | fourier first |
| Twin dragon | pure fractal | 2,482 | 5,685 | 10 | 248x | 11,647 | 10 | 100% | 2 | 10, 0.7% | fractal first |
| six waves | pure periodic | 19 | 99,539 | 19 | 1x | 19 | 19 | 0% | 0 | 19, 0.5% | None |
| Random discs | control | 1,750 | 61,903 | 1,750 | 1x | 14,050 | 14,050 | 0% | 0 | 19, 50.2% | fourier first |
| Barnsley fern | control | 31,831 | 80,115 | 31,829 | 1x | 101,083 | 101,081 | 96% | 6 | 44, 17.9% | fourier first |
| Smooth noise | control | 4,480 | 14,401 | 4,480 | 1x | 19,639 | 19,639 | 0% | 0 | 1, 100.0% | None |
| Sierpinski triangle + Vicsek fractal | two | 56,857 | 80,231 | 53 | 1073x | 119,701 | 53 | 100% | 8 | 53, 0.6% | fourier first |

- **Where it wins:** Sierpinski triangle (32 numbers against 9,673 and 59,233), pentaflake (40), carpet (52 and 94),
  twin dragon under weak waves (28 against 1,723), Heighway dragon, Cantor dust under strong waves. A picture of two
  fractals is handled by running the transform again on each connected piece of the remainder: 53 numbers for 0.6%
  error, Fourier alone 56,857 for 5%.
- **Where it does not:** Vicsek fractal (4 of 5 maps from the 512 mask: faint cells fall under the threshold); Cantor
  dust under weak waves (found, but the layer needs the maps to about 0.02 pixel and the fit reaches about 0.2); Koch
  snowflake (found, but as 9 overlapping maps that are not fitted, and Fourier alone is cheap for a compact solid: 49
  numbers); twin dragon under strong waves (28 against 88: 3 times at 5%, 36 times at 2%). Fern: squash maps, no gain.
- **Orthogonality.** Not orthogonal, incoherent. A fractal has energy on every wave, but the six waves present hold at
  most 0.09% of it and 95% of it needs 285 to 22,429 waves, against 2 to 8 maps. The layers of one picture overlap by
  at most 0.006% (squared cosine). Solid fractals are the exception at low frequency: the largest single wave holds
  19 to 29% of a snowflake or dragon. A looser peak rule (ring median) took 70% of a twin dragon as "peaks" and left
  nothing for the maps.
- **Bits.** A map's numbers need 9 to 12 bits each before the drawn layer moves by 1% of its energy (`bits.py`); a
  Fourier coefficient needs about 34 bits for its 3 numbers. So counts of numbers are close to counts of bits.
- **Lessons.** Thin fractals have Bragg-like Fourier peaks of their own (up to 18% of their energy), so the peaks must
  be found again after the fractal is removed. The threshold's background must come from the histogram's mode and its
  left side; a median-based spread breaks when the fractal covers 40% of the frame. Squared error on grey pixels needs
  maps to sub-pixel accuracy, the transform gives about a pixel, and the fit that closes the gap is the slow part
  (minutes; 20 to 30 for the carpet and the Heighway dragon). A set of maps whose copies overlap many times over
  cannot be drawn by descending words (the count grows like (1/pixel)^D with D near 4): it is drawn by iterating the
  frame.
- **Known, from memory, not re-searched:** transform coding; matching pursuit (Mallat and Zhang); morphological
  component analysis (Starck, Elad, Donoho); mutual coherence (Donoho and Huo; Elad and Bruckstein); block fractal
  coding (Jacquin) and hybrid fractal-DCT coders; rate-distortion mode selection. New here as far as I can tell: the
  second dictionary is whole attractors read from the map signature, and the Fourier step stops by a spectral rule.
- **Open:** a faster and joint fit of the maps; keeping faint cells (Vicsek); squash maps; natural images (the code
  falls back to Fourier there; local block self-similarity is the classic tool).

### Against real compression standards, in bytes (Garrett's request, Dec 14)

"Test on an arbitrary image compression standard or benchmark and see if you can beat something to produce a
publishable result." Code: `hybrid/bench.py` (the bitstream, the codecs, the rate measures), `hybrid/run_bench.py`,
`hybrid/bench_table.py`; results in `hybrid/bench.json`; the page has the curves.

- **Set-up.** The head of the two-basis code (mean, Fourier peaks, maps) is packed into real bytes: 16 bits for each
  number of a map, 42 bits a peak. The picture is drawn back from those bytes alone. For quality past the head, a
  standard codec codes what the head leaves ("head + codec"; an offset and, if needed, a scale move the remainder into
  8 bits, nothing clipped). Rivals, run alone on the same 8-bit 512 × 512 grey picture: JPEG, JPEG 2000, WebP, AVIF
  (Pillow 13) and JPEG XL (imagecodecs 2026.11.11, effort 7). Rates are compared at equal PSNR and by Bjøntegaard
  rate difference.
- **Bars, set before the run.** (1) On the fractal pictures that won by count of numbers, the head needs at least 10
  times fewer bytes than the best of the five codecs at the head's own PSNR. (2) On standard photographs, head + codec
  saves at least 1% of bytes on average.
- **Bar 1: met, 10 of 10** (and on all 15 pictures where a fractal layer is kept):

| Picture | Head | Head bytes | Head PSNR | Best standard codec at that PSNR | Fewer by | Maps add (AVIF) | Maps add (JPEG XL) |
|---|---|---|---|---|---|---|---|
| Cantor dust, weak waves | 4 maps, 6 peaks | 73 | 34.3 dB | 6,526 (AVIF) | 89× | -80% | -73% |
| Cantor dust, strong waves | 4 maps, 6 peaks | 73 | 36.8 dB | 12,119 (AVIF) | 166× | -60% | -60% |
| Sierpinski triangle, weak waves | 3 maps, 6 peaks | 65 | 39.8 dB | 29,569 (AVIF) | 455× | -74% | -69% |
| Sierpinski triangle, strong waves | 3 maps, 6 peaks | 65 | 40.8 dB | 34,512 (AVIF) | 531× | -50% | -57% |
| Sierpinski carpet, weak waves | 8 maps, 6 peaks | 106 | 33.5 dB | 36,150 (AVIF) | 341× | -60% | -60% |
| Sierpinski carpet, strong waves | 8 maps, 6 peaks | 106 | 39.2 dB | 42,824 (AVIF) | 404× | -50% | -56% |
| Twin dragon, weak waves | 2 maps, 6 peaks | 57 | 36.5 dB | 26,069 (AVIF) | 457× | -36% | -36% |
| Twin dragon, strong waves | 2 maps, 6 peaks | 57 | 39.8 dB | 30,192 (AVIF) | 530× | -25% | -39% |
| Pentaflake, weak waves | 5 maps, 6 peaks | 81 | 39.0 dB | 46,374 (AVIF) | 573× | -68% | -68% |
| Pentaflake, strong waves | 5 maps, 6 peaks | 81 | 40.5 dB | 44,508 (AVIF) | 549× | -56% | -66% |
| Heighway dragon, weak waves | 5 maps, 6 peaks | 81 | 27.1 dB | 4,100 (AVIF) | 51× | -19% | -16% |
| Heighway dragon, strong waves | 5 maps, 6 peaks | 81 | 33.2 dB | 6,135 (AVIF) | 76× | -10% | -12% |
| Sierpinski triangle alone | 6 maps, 1 peaks | 66 | 38.6 dB | 19,130 (AVIF) | 290× | -77% | -75% |
| Twin dragon alone | 2 maps, 0 peaks | 23 | 31.0 dB | 12,052 (WebP) | 524× | -40% | -36% |
| Two fractals and six waves | 8 maps, 6 peaks | 108 | 41.6 dB | 28,938 (AVIF) | 268× | -60% | -69% |

  "Maps add" is the rate difference of the full head + codec against a head of Fourier peaks only + the same codec.
- **Bar 2: failed.** On 14 standard photographs (scikit-image: camera, astronaut, moon, brick, grass, gravel, Hubble
  deep field, retina, immunohistochemistry, cell, coffee, chelsea, coins, rocket) the code finds nothing to keep on 13
  and sends the codec's own file: no gain. On one (`cell`, a bright shape on a dark field) it keeps a 7-map layer,
  64 bytes for 25.1 dB, and head + codec then needs 18% to 51% **more** bytes than the codec alone. The Kodak set
  could not be fetched (its host, r0k.us, is blocked in this environment).
- **What the win does not show.** The winning pictures are built from the code's own parts (attractor of similarity
  maps + frame-periodic waves + 0.5% noise, drawn by the routine the decoder uses). Part of the gain is the waves:
  six waves alone are 38 bytes at 39.6 dB against 17,215 for the best codec, and removing global sinusoids
  before a codec is old. Under weak waves a peaks-only head can cost more than no head, because the peak rule then
  picks a thin fractal's own diffraction spots. A fractal is always cheap to send as a recipe; what is measured is
  that the recipe is found from the pixels. Encoding takes 1 to 30 minutes a picture.
- **A harness fault found on the way.** The first harness shifted the remainder by 128 and clipped; on dark
  photographs with a mean-only head that destroyed bright pixels (+240% to +1,080% on the Hubble deep field).
  Fixed (offset and scale) and everything re-run. Also fixed: the peak scale overflowed 12 bits on faint waves.

### The inverse on map sets it has never seen (`transform/random_ifs.py`)

The eleven classics were used while the transform was built. This is the held-out test: 60 sets of maps drawn at
random (fixed seed, run once, nothing tuned afterwards). 40 sets of 2 to 5 similarity maps (zoom 0.3 to 0.7, any
turn, 30% mirrored) and 20 sets of general affine maps (singular values 0.3 to 0.7). "Match" is the transform's own
score (F1 with one pixel of tolerance on the 512 grid); strict F1 and IoU have no tolerance.

| Random map sets | Sets | Match, mean | Match ≥ 95% | Strict F1, mean | IoU, mean | Right count of maps | Time, median |
|---|---|---|---|---|---|---|---|
| Similarity maps, all | 40 | 82% | 15 of 40 | 0.74 | 0.65 | 16 of 40 | 26 s |
| — dimension 1.4 to 2 | 13 | 95% | 10 of 13 | 0.88 | 0.81 | 11 of 13 | 12 s |
| — dimension under 1.4 (thin dusts) | 9 | 53% | 2 of 9 | 0.45 | 0.37 | 2 of 9 | 3 s |
| — dimension over 2 (heavy overlap) | 18 | 86% | 3 of 18 | 0.79 | 0.68 | 3 of 18 | 28 s |
| General affine maps | 20 | 24% | 2 of 20 | 0.21 | 0.18 | 0 of 20 | 27 s |

The classics flattered it (98% or better on all eleven). It is good on clear fractals, fails on two-map dusts
(strict F1 0.25 on 5), is middling where the picture is a blob that many map sets draw, and fails on squash maps.

### Is anything publishable? (my judgment, Dec 14)

- **As image compression: no.** It beats every standard by two orders of magnitude only on pictures made of its own
  parts, and on photographs it ties by declining, or loses. A demonstration, not a benchmark win.
- **As a method for the fractal inverse problem: possibly.** A short search (four queries) found an active line with
  a public benchmark: Tu et al. 2023 (arXiv 2303.12722, gradient descent through a renderer); Liu, Luo and Xu, IJCAI
  2024 (auto-encoder); Djeacoumar et al. 2025 (arXiv 2502.17230: F1 0.691, IoU 0.572, 55 min a picture on a GPU, on
  100 random affine sets of 3 or 10 maps (in fact 3 to 10, as their files showed on 15 December); their evolutionary and cuckoo-search baselines 0.621 and 0.490 in 180 and
  540 min); Yamaguti 2026 (arXiv 2608.24175, a trained network, about a minute). All optimise or learn; the 2025
  paper calls direct methods "only feasible for simple synthetic cases". The transform here needs no training, no
  gradient and no GPU and takes about 26 s. **Not a like-for-like win:** different pictures, their F1 also counts
  zoomed patches, and their class is the wider one, on which this method scored 0.21. Needed for a submission:
  (1) search squash maps (A and B together); (2) run on their published pictures
  (chaotic-fractals.mpi-inf.mpg.de, not reachable from this environment); (3) read the direct methods they cite
  (Berkner 1997; Struzik 1993). **Update, later on Dec 14: (1) is done** (next section): 0.78 on 40 held-out sets
  of general affine maps, about 3 minutes a picture on one core, but 0.62 and 0.41 on a harder group drawn in the
  style of the published sampler. (2) and (3) stand.
- **Also with a claim on print**, from earlier here: the r·ln(1/r) rate at Misiurewicz points (`NOTE.md`).

### Squash maps: the affine half of the signature (Garrett's request, Dec 14)

Garrett: find the transformation that collects affine maps the way a Möbius map collects conformal ones; affine and
conformal should be orthogonal; "we just need the eigenvectors of the affine matrix". Then the signature can
describe what the conformal part cannot, and be tested against a benchmark.

**What collects affine maps (`transform/collect.py`, all checked numerically).**

- The group is the projective one: 3 × 3 real matrices acting on the plane, as Möbius maps are 2 × 2 complex ones.
  An affine map's matrix has three eigenvectors: the fixed point, and two directions (fixed points on the line at
  infinity), each with its own zoom. Along those directions from the fixed point the map is a plain shift in a
  log-log chart, as a Möbius map is a shift in the log-polar chart; for a complex pair of zooms the chart is the
  log-polar one seen through a shear. Worst error over 2,000 random affine and 2,000 random projective maps: 4e-10.
- Orthogonal around a shared core. As motions of the plane Möbius has 6 generators and the projective group 8; they
  share 4 (two shifts, zoom, turn). Squash is exactly orthogonal to every conformal motion (cosine 0 against z⁰ to
  z⁵ over the unit disc). Perspective is not: it is exactly 50% inversion and 50% a non-conformal motion,
  z·conj(z)/2 (cosine 0.707 with an inversion). Together the two groups span 10 of the 12 motions that exist up to
  second order; mirrored Möbius supplies the other 2.
- No finite group holds both. Brackets of Möbius with projective motions give 20, 30 and 42 independent fields at
  degrees 3, 4 and 5, which is every polynomial field. The two are the finite pieces; what contains both is every
  smooth map.

**The signature on six numbers (`transform/transform.py`).** Every linear map is a zoom-and-turn followed by a
squash, L(z) = M(A·z) with M(w) = w + μ·conj(w); |μ| = (s₁ − s₂)/(s₁ + s₂) for stretches s₁ and s₂, and μ = 0 is a
similarity. μ carries the same information as the two eigen directions and their zooms, in coordinates where the FFT
still works: in the log-polar chart about the fixed point, A is a shift as before and M is a fixed warp of the chart
that does not depend on the picture. The signature is computed once per squash value (64 values out to |μ| = 0.4),
each time by the same ring correlation. The inverse is the earlier one with two changes: a squash peak gets a quick
six-number fit on the whole picture before the test every peak takes, and peaks are ranked by a loose whole-picture
test first and by height second (on a solid shape thousands of maps leave a peak).


**Held-out test (`transform/random_ifs.py`, bars set before the run).** The method was built on 12 practice sets
(seeds 3000 on; strict F1 0.84 there) and frozen. Bars: on 40 random sets of 2 to 5 general affine maps (stretches
0.3 to 0.7), mean strict F1 at least 0.69, the best figure published for per-picture optimisers on random affine sets,
with a floor of 0.50; on the 20 zoom-and-turn sets, no worse than the earlier method on the same pictures.

| Random map sets | Sets | Strict F1, mean | Old method, same pictures | IoU, mean | Match, mean | Match ≥ 95% | Right count of maps | Time, median |
|---|---|---|---|---|---|---|---|---|
| Squash maps, all 40 | 40 | 0.78 |  | 0.70 | 86% | 26 of 40 | 21 of 40 | 188 s |
| — the 20 the old method saw | 20 | 0.76 | 0.21 | 0.67 | 84% | 11 of 20 | 9 of 20 | 194 s |
| — 20 new | 20 | 0.80 |  | 0.72 | 89% | 15 of 20 | 12 of 20 | 185 s |
| — dimension under 1.4 | 9 | 0.85 |  | 0.74 | 99% | 8 of 9 | 8 of 9 | 54 s |
| — dimension 1.4 to 2 | 15 | 0.86 |  | 0.80 | 93% | 12 of 15 | 11 of 15 | 184 s |
| — dimension over 2 | 16 | 0.66 |  | 0.58 | 73% | 6 of 16 | 2 of 16 | 200 s |
| — two maps | 8 | 0.84 |  | 0.72 | 99% | 7 of 8 | 7 of 8 | 50 s |
| — strongest squash under 0.2 | 19 | 0.78 |  | 0.68 | 88% | 12 of 19 | 12 of 19 | 190 s |
| — strongest squash 0.2 and over | 21 | 0.78 |  | 0.71 | 85% | 14 of 21 | 9 of 21 | 187 s |
| Zoom-and-turn maps, the first 20 | 20 | 0.84 | 0.78 | 0.77 | 89% | 14 of 20 | 13 of 20 | 183 s |
| Harder: published-style sampler, 3 maps | 8 | 0.62 |  | 0.53 | 71% | 3 of 8 | 2 of 8 | 174 s |
| Harder: published-style sampler, 10 maps | 8 | 0.41 |  | 0.31 | 52% | 1 of 8 | 0 of 8 | 196 s |

- **Squash maps: mean strict F1 0.78, IoU 0.70. Bar met.** On the 20 pictures the earlier method saw,
  0.21 became 0.76; on the 20 new ones 0.80. Median 0.89; 32 of 40 at 0.69 or better.
- **It still fails outright on 5 of 40** (strict F1 under 0.5: sets 4, 5, 12, 21, 37). In each, the maps that pass
  the whole-picture test cover under 60% of the picture and the search has nothing else to offer: in three only
  copies of copies pass (zoom about 0.3 where the true maps have 0.5 to 0.6), in the other two most of the true
  copies never reach the shortlist. 4 of the 5 are heavy-overlap blobs (dimension over 2).
- **Zoom-and-turn maps: 0.78 became 0.84** on the same 20 pictures. Bar met. Sets 9, 13 and 19 gained
  more than 0.2; set 16, which the earlier method had at 0.85, now returns no maps at all.
- **Cost.** Median 188 s a picture on one core (62 s on the 64 signatures, 119 s on fits), worst 3.8 min; the
  earlier method took 21 s on the same pictures. No training, no gradient through a renderer, no GPU.
- **Harder maps.** A group drawn in the style of the sampler the published benchmarks cite (Anderson and Farrell
  2022), rebuilt from memory and not their files, so maps may be nearly flat or nearly the identity along one
  direction: strict F1 0.62 on 8 sets of 3 maps and 0.41 on 8 sets of 10 maps (no bar was set): **under the
  published 0.69** on the nearest thing to their pictures that could be run here. The search stops at squash 0.4
  (plus what the fit reaches) and at zoom 0.82, and such maps lie outside both; with 10 maps it returns 2 to 6.
- **Classics** (seed 5, the frozen version, `classics_v3.json`): the eleven come back at 98.0% or better with no squash
  invented (largest |μ| 0.012). Fern 0.2% → 33%: its left leaflet is found exactly (squash 0.06), its
  main copy only as a copy of a copy (zoom 0.85 is above the limit), its right leaflet and flat stem not. Tree
  73% → 74% (flat trunk, squash 1, not searched).
- **The control is weaker.** The non-fractal picture (random discs) scored 3% and 8% in the earlier version's
  two runs and scores 64% now, from 14 squashed maps. Squash gives the search enough freedom to explain two
  thirds of a picture that is not a fractal, so a middling score no longer says "partly self-similar".
- **Still not like for like with the published 0.69** (Djeacoumar and others 2025: F1 0.691, IoU 0.572, 55 GPU
  minutes). Their pictures are not these (their host is not reachable from here), their sets have 3 or 10 maps (in fact 3 to 10) from
  a wider sampler, and their F1 also counts zoomed-in patches. The harder group above is the nearest thing run here.
- **Not in the search:** perspective (the projective group's other two numbers) and inversion (Möbius's pole). Each
  would add a warp of the same kind.
- **Files.** `results.json`, `second_run.json` and `random_ifs.json` are the earlier version's runs, kept as
  recorded; this version's are `classics_v3.json`, `random_ifs_v3.json` and `squash.json`. `hybrid/` calls the
  transform with squash off, as its layer fit handles zoom-and-turn maps only.

### Is there one super transform? (Garrett's question, Dec 14; `super/`)

Garrett: conformal and affine overlap too much to be orthogonal, but the insight holds for maps that keep angles
and not lengths, and lengths and not angles; the issue is the overlap that keeps both and the maps that keep
neither. There must be a super transform that does it all, whose eigenvectors form the complete basis and recover
the reversibility of the Fourier transform.

**The four classes are exactly orthogonal (`super/classes.py`).** Möbius and projective maps together span 10
motions. Sorted from the fields themselves (keeps angles: no anti-conformal part; keeps areas: no divergence):

| Keeps | Motions | Count |
|---|---|---|
| lengths and angles | shift (2), turn | 3 |
| angles only | zoom, inversion (2) | 3 |
| areas only | squash (2) | 2 |
| neither | bend (2): the part of perspective that is not conformal | 2 |

Every motion in one class is orthogonal to every motion in the others (largest cosine over the unit disc: 0). A
map that keeps every length keeps every angle, so the class opposite "angles only" is "areas only". The two groups
overlap because each is a mixture of classes: perspective is bend/2 + inversion/2 + shift/4 (12%, 50%, 38% by size).

**Why there is no single eigenbasis.** Fourier is reversible with one number a wave because the two shifts commute.
Of the 45 pairs among the ten motions, 5 commute and no three do: shift x and y (plane waves), zoom and turn
(log-polar atoms, this project's basis), zoom and either squash (log-log along the affine matrix's eigen
directions), the two inversions (waves in 1/z). Each pair is its own complete, reversible Fourier transform. No
basis serves two pairs, because a motion of one pair does not commute with the other pair.

**Which sets close into one finite group** (Poisson brackets of the motions as operators on pictures; the Fourier
transform is a quarter turn of the oscillator):

| Set of motions | Size, round by round | Closes? |
|---|---|---|
| affine maps (shift, zoom, turn, squash) | 6 → 6 | yes, 6 numbers |
| affine maps and the Fourier transform | 7 → 12 → 15 → 15 | yes, 15 numbers |
| Mobius maps (shift, zoom, turn, inversion) | 6 → 6 | yes, 6 numbers |
| projective maps (affine and perspective) | 8 → 8 | yes, 8 numbers |
| Mobius maps and the Fourier transform | 7 → 12 → 27 → 98 | no, still growing at the cut |
| affine, inversion and Fourier | 9 → 20 → 53 → 122 | no, still growing at the cut |
| Mobius and projective together | 10 → 16 → 30 → 30 | no, still growing at the cut |

Affine maps and the Fourier transform close at 15 numbers (from memory: the linear canonical transforms of optics),
so for the affine classes a finite super transform exists and Fourier is one of its elements. With inversion
nothing closes.

**One operator for a whole map set (`super/transfer.py`).** T sends a picture to the union of its copies, whatever
classes the maps are. The fractal is its eigenvector with eigenvalue 1; every other eigenvector is a way of not
being that fractal, and its coefficient is multiplied by its eigenvalue at each application of the maps. Affine
maps keep polynomial degree, so the eigenvalues at degree n are those of Σ p·Symⁿ(L). Calibration (four quarters
of a square: eigenvalues 2⁻ⁿ, n + 1 times, Bernoulli polynomials): worst error 9e-16. Coefficient size on the
other eigenvectors, in units of the sampling noise (2 million points), by degree 1 to 6:

| Map set | Picture | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| Barnsley fern | the fractal | 1 | 1 | 1 | 1 | 0 | 0 |
| Barnsley fern | edited: 10% of it moved into one disc | 732 | 418 | 380 | 374 | 375 | 378 |
| Barnsley fern | fractal of maps 3% off | 126 | 9 | 13 | 15 | 16 | 18 |
| Barnsley fern | not a fractal (a square) | 1,302 | 781 | 693 | 793 | 941 | 1,176 |
| One map of each kind | the fractal | 2 | 2 | 1 | 1 | 1 | 1 |
| One map of each kind | edited: 10% of it moved into one disc | 422 | 337 | 381 | 276 | 191 | 162 |
| One map of each kind | fractal of maps 3% off | 26 | 4 | 5 | 7 | 7 | 8 |
| One map of each kind | not a fractal (a square) | 335 | 203 | 298 | 254 | 246 | 279 |

- The fractal is a single peak: at the noise floor on everything else. An edit, a 3% error in the maps or a
  non-fractal picture is 4 to 1,300 times above it.
- Decay rates match the maps: predicted and measured within 1.0% on the 9 strongest modes (bar 2%). The fern's
  slowest modes are 0.757 and 0.726; the grid (Ulam) estimate of Dec 13, 0.714 ± 0.060i, was 2% to 6% off and wrongly
  complex.
- With two or more maps the self-similar part of any picture is one-dimensional: its mass times the fractal.
  That answers the whole-map-set split left open on Dec 13.
- **Not reversible in practice:** the eigenvectors are complete but nearly parallel. Condition number of going
  back: 2e+02 at degree 4, 2e+05 at degree 8, 2e+11 at degree 16 (fern). Bar (under 1e6 at degree 16): missed. And it is
  one operator per map set. Known theory: the transfer (Hutchinson) operator; moments, Barnsley and Demko (from
  memory).

**The reversible transform is the lift over the shared motions (`super/lift.py`).** Shift, zoom and turn do not
commute, so what replaces the eigenbasis is one complex number for every placed, zoomed and turned copy of an atom:
four numbers for a picture of two, with windows that sum to one (11 scales, 16 directions, 512 px).

- Exactly reversible for any picture: worst error 1e-15 on a fractal, a photograph and noise (bar 1e-10).
- The shared motions are enough. A family squashed by any one value is complete by itself too (1e-15), so squash
  adds descriptions, not missing pieces. Summed over every squash with the group's own measure the total diverges:
  the squash number lives on the hyperbolic disc (against 20 million random matrices: within 0.2%), of infinite area.
- A motion of the picture only moves the lift's coefficients (shift 5e-16, quarter turn 1e-15; inner products
  kept, 3e-16). So self-similarity is a symmetry of the lift, and the signature is, up to normalisation, the
  lift's autocorrelation with the phase dropped: its diffractogram.
- A fractal's lift repeats along the zoom axis: correlation 0.77 between octaves about the Sierpinski triangle's
  corner (bar 0.8: just missed), -0.04 for a photograph, -0.09 about the wrong corner.
- Cost: 354 numbers a pixel in this undecimated form. Prior art (from memory): the 2-D wavelet transform on the
  similitude group (Antoine and Murenzi), in discrete form a steerable pyramid.

**Verdict.** Holds: four orthogonal classes; a reversible transform carried by the shared motions alone; for a map
set, one operator whose eigenvectors separate the fractal from the rest; affine maps and Fourier in one finite
group. Does not hold: one finite super transform for all four classes (inversion never closes); one eigenbasis
for several motions (they do not commute, so the reversible object is the redundant lift); reading a picture back
from transfer-operator coefficients (too badly conditioned). Untested idea: use those coefficients as a cheap
whole-picture test of "is this the fractal of these maps", to restore the control that squash weakened.

### Best of every reversible set (Garrett's suggestion, Dec 14 evening; `hybrid/bestof.py`)

Garrett: "if we have multiple sets that work then we have multiple sets to test. we could test on each and use the
best one. then our composite metric would score a decent benchmark score because it will be equivalent to the best
when it uses the same one, but it will test if the others are better using our novel peaks technique for each
reversible set." Code: `hybrid/bestof.py` (the sets, the search, the bytes), `hybrid/run_bestof.py`,
`hybrid/bestof_table.py`; results in `hybrid/bestof.json` and `hybrid/bestof_parts/`; shown on the
"Two-basis compression" page.

**The sets.** A reversible set is a chart in which a commuting pair of motions both become shifts, with Fourier in
that chart. The class table of the super-transform section has four such pairs: the two shifts (plane waves),
zoom and turn about a point (log-polar), zoom and squash about a point (signed log along two axes), and the two
inversions (the plane seen through 1/(z − pole)). The peak rule is the same in each: a coefficient that stands 30
times above the 90th percentile of its ring. The centre of a chart is searched. A layer keeps a peak only if taking
its wave out saves a stand-in for a block codec (8 × 8 cosine coefficients at step 8) more bits than the peak costs.
Layers are packed to real bytes (44 bits a peak, 58 a layer) and drawn back from the bytes alone. The composite
sends, for each picture and quality, the smallest of: a codec alone, or a head of one set or a chain of sets plus
a codec, with one byte that says which.

**Bars, set before the run.** A, true by construction: never more than one byte above the best standard codec.
B, the real question: on the 14 standard photographs some set makes the file at least 1% smaller than the best of
JPEG, JPEG 2000, WebP, AVIF and JPEG XL on at least 1 photograph (floor), 3 (stretch). C, the controls: on 12
pictures (astronaut, coins, moon at 60% contrast, each with a three-wave pattern planted in one set's chart, about
7% of the variance, frequencies 15 to 30) the matching set is sent on 10, the file is 10% smaller on 9, and the
log-polar centre and the 1/z pole land within 3 px on 5 of 6.

**Result.** A holds (at most 1 byte over, on all 26 pictures). **B fails, floor included: 0 of 14.** On 12
photographs no centre in any set holds a peak that pays for itself. On 2 a single peak is kept (Hubble deep field,
log-polar; immunohistochemistry, 1/z) and neither helps: head + codec is 0.3% to 0.6% and 0% to 0.5% larger than
the codec alone. The composite's best figure, −0.15% on the Hubble deep field, is three quality points where the
curves cross by 5 to 228 bytes: reading noise, not a gain. **C is met: 11 of 12 sent the matching set, 11 of 12 are
10% smaller or better (17% to 55% fewer bytes than the best codec), 6 of 6 centres within 3 px (0.2 to 1.8 px).**
The log-log set missed one of its three (nothing found on the astronaut).

| photograph | planted in | sent | peaks | head bytes | centre off by | against the best codec |
|---|---|---|---|---|---|---|
| astronaut | plane | plane | 3 | 27 |  | -22% |
| astronaut | log-polar | log-polar | 3 | 27 | 0.2 px | -17% |
| astronaut | log-log | codec alone | 0 |  | not found | 0 |
| astronaut | 1/z | 1/z | 3 | 27 | 0.4 px | -22% |
| coins | plane | plane | 3 | 27 |  | -32% |
| coins | log-polar | log-polar | 4 | 27 | 0.3 px | -19% |
| coins | log-log | log-log | 3 | 27 | 0.2 px | -30% |
| coins | 1/z | 1/z | 3 | 27 | 1.8 px | -20% |
| moon | plane | plane | 3 | 27 |  | -50% |
| moon | log-polar | log-polar | 6 | 44 | 0.2 px | -43% |
| moon | log-log | log-log | 6 | 44 | 0.3 px | -55% |
| moon | 1/z | 1/z | 3 | 27 | 0.6 px | -44% |

**What it shows and does not.**

- A tie with the best standard is built in, so the tie is not a result. The test was whether another set ever
  wins on pictures nobody built for it, and on these photographs none does. Photographs do not hold global patterns
  that repeat under zoom, squash or inversion strongly enough to stand out of their own spectrum.
- The controls are made of the code's own parts (an inverse crime, as in the earlier benchmark): they show the
  machinery picks the right set unprompted, finds its centre, and how large the gain is when such a pattern exists.
  The largest gains are on the moon, a smooth picture that is cheap to code, so the pattern is most of its cost.
- Three runs. The first two were stopped when their first 1/z control missed its pole. Faults, all in the search:
  pole candidates 180 px apart (the basin is about 30 px; the practice pole had sat on a candidate by luck); centres
  ranked by variance removed; only the 30 best-screened centres scored in full (now 200). The last was diagnosed on
  the failed control picture, which was discarded. Each restart drew fresh controls (seeds 2000+); the table is the
  third run, unchanged. Do not tune on these seeds.
- Variance removed is the wrong guide. On the practice picture (`bestof_practice.py`, the cameraman) a 1/z layer
  that removed 17% of the variance made every codec's file 7% to 8% larger; the planted log-polar layer removed 7%
  and made them 7% to 27% smaller. Smooth structure is cheap for a codec; a global chirp is not.
- Frequencies under about 12 cycles do not pass the peak rule against a photograph.
- Cost: 2 to 10 minutes a picture on one core (median 3), nearly all in the search for centres.
- Known, from memory and not searched: choosing among several transforms by actual cost is standard in codecs
  (rate-distortion optimised transform selection, multiple transform sets in newer video codecs); log-polar
  Fourier is the Fourier-Mellin transform. Specific here: the family of four commuting pairs and one stand-out
  rule for all of them.

### Publish, or put down (Garrett's request, Dec 14 late; `transform/af_bench.py`, `transform/refine_set.py`)

Garrett: "take this to point where we either get a publishable result or a conclusion as to why we should put this
down. if we can get an objective win that lets take it there." Three things here had a claim on print. Each got a
test that could end it.

**1. Compression: put down.** The best-of code ties the best standard codec by construction and wins on none of
14 standard photographs; even the brick wall, a real periodic texture, has no peak that pays for itself against a
modern codec. Its wins are on pictures built from its own parts. Choosing a transform by measured cost is what
codecs already do.

**2. The fractal inverse: first on a rebuilt test, then on the published files (2a, a first reading that had it winning), then verified with the authors' own scoring (2b), where it was second, then with the last leads followed (2c), where it is ahead, confirmed on the authors' own picture files (2d).** The number to beat is F1 0.69, IoU 0.57 at 55 GPU
minutes (Djeacoumar and others 2025, 100 random map sets of 3 to 10 maps, read at this point as 3 or 10; their best simple baseline, an
evolutionary search, scores 0.62 / 0.49). Their pictures are on a host this environment blocks
(chaotic-fractals.mpi-inf.mpg.de), so their sampler was rebuilt from the paper they cite (Anderson and Farrell
2022, Algorithms 1 and 2, read from the paper: `af_bench.py`). Three arms on 24 fresh pictures (seeds
9000+; practice was on 8000 to 8003): the frozen signature alone; CMA-ES over ten maps, 12,000 tries, about
five minutes on one core, from a random start; the same search started at the signature's maps (`refine_set.py`).
The search sees a 128-cell occupancy grid at two blurs and is not told the number of maps. The scorer draws both
sides by the same long random walk and scores the full view at 512, 1024, 2048 and 4096 cells (1 to 8 times zoom)
with no tolerance. Bars set first: floor, the signature start beats the random start by 0.05 F1; bar, 0.69; kill,
a gap under 0.02.

| pictures | arm | F1, full view | IoU, full view | F1, with zoom | IoU, with zoom |
|---|---|---|---|---|---|
| all 24 | the true maps (ceiling) | 0.99 | 0.98 | 0.98 | 0.96 |
| all 24 | signature alone | 0.42 | 0.35 | 0.39 | 0.31 |
| all 24 | search from a random start | 0.73 | 0.60 | 0.67 | 0.54 |
| all 24 | signature, then the same search | 0.78 | 0.65 | 0.72 | 0.58 |
| 12 with 3 maps | the true maps (ceiling) | 0.99 | 0.98 | 0.98 | 0.96 |
| 12 with 3 maps | signature alone | 0.43 | 0.36 | 0.39 | 0.32 |
| 12 with 3 maps | search from a random start | 0.67 | 0.53 | 0.59 | 0.45 |
| 12 with 3 maps | signature, then the same search | 0.76 | 0.62 | 0.68 | 0.54 |
| 12 with 10 maps | the true maps (ceiling) | 0.99 | 0.98 | 0.98 | 0.95 |
| 12 with 10 maps | signature alone | 0.42 | 0.34 | 0.39 | 0.30 |
| 12 with 10 maps | search from a random start | 0.79 | 0.66 | 0.76 | 0.62 |
| 12 with 10 maps | signature, then the same search | 0.80 | 0.67 | 0.77 | 0.63 |

**The floor is met, narrowly: a search started at the signature beats the same search started at random.** The paired gap between the two starts is +0.052 F1 with zoom (95% bootstrap interval
+0.016 to +0.094; better on 13, worse on 4, of 24), and it comes from the
3-map pictures (+0.09; +0.01 with 10 maps). The signature alone is bimodal: 9 of 24
pictures score under 0.05 and 3 return no map; the search repairs that. **The 0.69 bar is passed by
the number (0.72, IoU 0.58) and that is not yet a win**: the rebuilt test is not their
test. The plain random-start search scores 0.67 here and their evolutionary baseline 0.62 on theirs;
if that difference is the test being easier, signature-then-search is level with the published method, not ahead.
What is solid is the cost: about 9 minutes on one CPU core against 55 GPU minutes.

What it means: on a rebuilt copy of the benchmark, a signature followed by a five-minute search is level with the
state of the art at a fraction of the cost, and most of that is the search (CMA-ES alone 0.67, the
signature adds 0.05). The paper, if there is one, is a strong-simple-baseline paper, not a paper about
a new transform. It becomes an objective result only on their files: the 100 pictures and their own optimised
maps are public on that host, and scoring their maps and ours with one scorer settles it in one run of four to
six hours. Level or better: write it up. Clearly behind on their own pictures: put the inverse down.

**2a. The run on the published files (15 December; `transform/published/`): a first reading, corrected by 2b.**
**Correction (16 December).** Every comparison with "their published maps" in this block is wrong: our reader decoded
their saved maps differently from their own code on three maps in four (2b). The win, both bars and the "scorer check"
paragraph below are withdrawn. Our own rows, their three baselines and the true-map ceiling are as measured. The block
is kept as the record of the run; 2b is the result.

Garrett: "get to the objective win by getting what you need and completing the job." He allowed the benchmark's host
for a new session. That session downloaded the 100 test pictures and the maps the authors' own method produced for
each (`fetch.sh`, `pub.py`; nothing of theirs is kept in this repository), and ran the frozen method (the signature,
then the five-minute search, settings of commit 58cfd4b) on each picture once (`run.py`). Nothing was tuned or rerun.
This session scored everything again independently (`lead_score.py`, `lead_table.py`) and ran the plain
random-start search on all 100 as the control (`lead_arms.py`).

What their files turned out to be: the benchmark is fdb_0 to fdb_99, pictures of 1,024 pixels, with 3 to 10 maps
(21, 21, 14, 15, 8, 6, 8, 7 pictures), not only 3 or 10 as the paper had been read; the rebuilt test above used 3 and
10. Their method always returns 10 maps. Their paper places every method's output by one rule: the output's own point
cloud's box, centred, its longer side 75% of the picture.

Calibration first (bar 0.90): our drawing of the true maps against their picture, median F1
0.986 (`calibrate.py`). Scorer as above: both sides by the same long random walk, full view at 1, 2, 4
and 8 times zoom, no tolerance, against an independent drawing of the true maps; the true maps score 0.99. Bars
set before the run: a win is a paired 95% bootstrap interval of our F1 minus theirs above zero; stretch +0.05;
level if the interval holds zero and the difference is within 0.03.

| their 100 pictures, one scorer | F1 with zoom, their framing rule | IoU | against their maps (95% interval) | F1 with zoom, picture's own frame | IoU | against their maps (95% interval) |
|---|---|---|---|---|---|---|
| the true maps (ceiling) | | | | 0.99 | 0.98 | |
| **their published maps** (gradient descent, 55 GPU minutes), *as wrongly decoded; see 2b* | 0.56 | 0.42 | | | | |
| their evolutionary baseline (180 minutes) | 0.58 | 0.43 | +0.017 (+0.002 to +0.032) | | | |
| their cuckoo-search baseline (540 minutes) | 0.40 | 0.25 | -0.165 (-0.200 to -0.131) | | | |
| their neural-regression baseline | 0.14 | 0.09 | -0.420 (-0.472 to -0.367) | | | |
| ours: the signature alone (4 CPU minutes) | 0.28 | 0.22 | -0.284 (-0.370 to -0.194) | 0.33 | 0.26 | -0.235 (-0.335 to -0.133) |
| ours: CMA-ES from a random start (4.5 CPU minutes) | 0.48 | 0.34 | -0.084 (-0.116 to -0.054) | 0.65 | 0.50 | +0.086 (+0.070 to +0.102) |
| **ours: signature, then the same search** (8.5 CPU minutes; the frozen method) | 0.63 | 0.48 | +0.071 (+0.037 to +0.106) | 0.73 | 0.58 | +0.164 (+0.135 to +0.194) |
| follow-up rule: keep whichever of ours fits the input best (13 CPU minutes) | 0.66 | 0.52 | +0.095 (+0.052 to +0.140) | 0.77 | 0.64 | +0.209 (+0.169 to +0.252) |

**(Withdrawn, see 2b.) Both bars are met in both framings.** Placed by their own rule, signature-then-search scores 0.63 against
0.56 for their published maps: +0.071 (95% interval +0.037 to +0.106; better on 67 of 100). Left where it stands in the picture's own frame, which
any method that reads pixels knows, it scores 0.73: +0.164 (95% interval +0.135 to +0.194; better on 89 of 100). The lead is in the pictures with few
maps. Their framing: +0.141 (+0.090 to +0.193) with 3 or 4 maps, +0.059 (-0.010 to +0.120) with 5 or 6,
-0.018 (-0.068 to +0.031) with 7 to 10, so with many maps the two are level under their rule. Picture's frame:
+0.218 (+0.170 to +0.269), +0.165 (+0.116 to +0.215), +0.084 (+0.053 to +0.123).

**It is the signature that wins it.** The plain search from a random start is ahead of their maps in the picture's
frame (+0.086 (+0.070 to +0.102)) but behind under their framing rule (-0.084 (-0.116 to -0.054)): its unused maps throw
stray points that wreck a box. Started at the signature's maps the same search gains +0.078 (+0.056 to +0.101) in the
picture's frame and +0.155 (+0.117 to +0.196) under their rule. The signature alone is all or nothing (0.33
on average; above 0.9 on some small pictures; no map at all on 16 pictures, most of them large). Input check: the
same method run on our own drawings of the true maps instead of their pictures differs by
-0.004 (-0.015 to +0.006) on 44 pictures, so the random-start arm, which used those drawings, stands.

**The scorer check did not pass cleanly, and this is the main limit.** Their maps score 0.56 / 0.42
here and 0.69 / 0.57 in their paper. Traced as far as the files allow: the file holds their best checkpoint and no
hidden scale or frame; the best possible shift and rescale of their cloud lifts it by 0.027 on 20
pictures, no flip or turn helps, equal map weights change it by -0.006 (`lead_align.py`). So the reading
is right and our scorer is stricter. Their table is scored on seven views a picture (the full view and six random
zoomed patches, 50 million points, 8 by 8 supersampling); the patches are not in their files and the paper does not
say how grey becomes on or off. Their baselines under our scorer: evolutionary 0.58 (they publish 0.62; 0.57
if its maps that stretch are left out), cuckoo 0.40 to 0.44 (0.49), neural regression 0.14 (0.16): the same
order, lower. One thing differs: their method is level with their own evolutionary baseline here
(-0.017 (-0.032 to -0.002)), where they publish it 0.07 ahead. So their scoring rewards something ours does not see
(ours scores where the fractal is, not how bright it is), or something in their maps is lost in our reading.

Does the verdict depend on how strict the scorer is? Nine scorers on the full view, strict to lenient
(`lead_soft.py`):

| F1 on the full view | 1,024 cells | 512 | 256 | 128 | 1 px tolerance | 2 px | 4 px | thickened 1 px | thickened 2 px |
|---|---|---|---|---|---|---|---|---|---|
| their published maps | 0.58 | 0.62 | 0.67 | 0.72 | 0.66 | 0.70 | 0.76 | 0.65 | 0.68 |
| their evolutionary baseline | 0.59 | 0.62 | 0.65 | 0.69 | 0.66 | 0.69 | 0.74 | 0.64 | 0.66 |
| their cuckoo baseline | 0.41 | 0.45 | 0.49 | 0.54 | 0.48 | 0.52 | 0.57 | 0.47 | 0.51 |
| their neural regression | 0.15 | 0.18 | 0.21 | 0.26 | 0.20 | 0.23 | 0.28 | 0.20 | 0.23 |
| ours, random start, their framing | 0.50 | 0.54 | 0.59 | 0.64 | 0.58 | 0.62 | 0.68 | 0.57 | 0.60 |
| **ours, their framing** | 0.66 | 0.70 | 0.75 | 0.79 | 0.75 | 0.80 | 0.85 | 0.73 | 0.76 |
| ours, picture's frame | 0.75 | 0.79 | 0.83 | 0.86 | 0.85 | 0.89 | 0.93 | 0.81 | 0.84 |
| follow-up rule, their framing | 0.68 | 0.72 | 0.76 | 0.79 | 0.76 | 0.80 | 0.84 | 0.74 | 0.77 |
| follow-up rule, picture's frame | 0.79 | 0.82 | 0.85 | 0.88 | 0.87 | 0.90 | 0.94 | 0.84 | 0.86 |
| lead of ours, their framing | +0.08 | +0.08 | +0.08 | +0.07 | +0.09 | +0.10 | +0.09 | +0.08 | +0.08 |
| lead of ours, picture's frame | +0.17 | +0.17 | +0.16 | +0.14 | +0.19 | +0.19 | +0.17 | +0.16 | +0.15 |

Their maps reach their published 0.69 near the lenient end. The lead of signature-then-search is +0.07 to
+0.10 under their framing and +0.14 to +0.19 in the picture's frame, and the lower end of every
interval is above zero (smallest +0.038).

The cautious reading uses their evolutionary baseline as the anchor, since its maps are plain numbers that need no
decoding: ours is +0.054 (+0.022 to +0.087) above it under their framing and +0.147 (+0.121 to +0.175) in the picture's frame, and
they publish their own method 0.07 above it. By that reading ours is level with theirs under their rule and ahead in
the picture's frame; by the direct reading it is ahead in both.

**A follow-up rule, written after the first cross-check pictures, so not part of the frozen run** (`lead_bestof.py`).
On some small pictures the signature alone is nearly exact and the 128-cell search then blurs it. Keep whichever of
our three results (signature, random-start search, signature then search) fits the input picture best at its own
1,024 pixels: no parameter, nothing but the input used. It keeps the signature on 23 pictures, the random-start
search on 24 and the frozen result on 53, and scores 0.77 / 0.64 in the picture's frame
(+0.209 (+0.169 to +0.252) against their maps, +0.045 (+0.030 to +0.062) against the frozen method) and 0.66
under their framing (+0.095 (+0.052 to +0.140)). Because it was chosen after seeing some of these pictures it needs a
fresh test before it is claimed.

**(Withdrawn, see 2b.) Verdict on the inverse: an objective win on their files under our scorer; not yet a claim in their units.** On
the benchmark's own pictures, against the authors' released maps, with one scorer, paired intervals and bars set
first, a self-similarity signature followed by a five-minute evolution search on one CPU core is ahead of gradient
descent through a renderer (55 GPU minutes), under their framing rule and more so without it, at every strictness
tried. Limits: we could not run their seven-view scoring; their numbers under our scorer are lower than they
publish, their main method most of all; with 7 to 10 maps the methods are level under their rule; worst pictures
for ours are fdb_7 and fdb_40 (0.43, 0.46). The one step left before print is their own evaluation script on our maps
(`ours_codes.json` holds them); their code is public (github.com/sshadr/chaotic-fractals) but outside what these
sessions may read. The honest title is a strong simple baseline, not a new transform: the search does most of
the work in the picture's frame, and the signature is what makes it hold under their rule.

**2b. Verified with the authors' own scoring (16 December; `transform/published/verify/`): the win of 2a does not hold; the frozen method is second on their table (2c takes it further).**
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
two decodes agree on 236 of 1,000 maps; on 286 the matrix comes out with the opposite sign; ours gave
478 maps a reflection where their formula can give none. So 2a compared against damaged copies of their maps.
The damaged maps still drew recognisable pictures, because a map's shift carries the layout, which is how the error
passed for a strict scorer.

What was built (`verify/`): `cfview.c`, a CPU stand-in for their GPU point renderer that writes the same above-zero
picture; `verify.py`, which samples views as their script does and runs **their own F1 and IoU functions, loaded from
their file and unchanged**; `prep.py`, the decodes, from raw copies of their files fetched by the session that can
reach their host (kept outside the repository); `their_gen.py` and `compare_gen.py`, which run **their own point
generator unchanged** on a CPU and compare it with `cfview.c`. On 12 codes the stand-in agrees with their generator
as closely as it agrees with itself: mean F1 0.814 between the two, 0.820 between two runs of the stand-in, at 2 million
points a view (sparse at that count, and one of the codes blows up and scores 0 either way).

Bars, committed before any method was scored (`bars.json`, commit 2f442e3): the scorer must land their published rows
within 0.03 F1; the verdict is the paired 95% bootstrap interval, over the 100 pictures, of our F1 minus theirs (win
above zero, stretch +0.05, level if it holds zero within 0.03, behind if below zero); one draw of views, nothing
changed after a score is seen; our maps are the frozen run's (`ours_codes.json`), not rerun.

| their 100 pictures, their scoring | F1 | IoU | they publish (F1 / IoU) | F1, full view | F1, zoomed patches | F1 by maps: 3-4 / 5-6 / 7-10 | against their maps (95% interval) | cost a picture |
|---|---|---|---|---|---|---|---|---|
| the true maps, drawn a second time (ceiling) | 0.961 | 0.929 |  | 0.977 | 0.959 | 0.96 / 0.96 / 0.97 |  |  |
| **their published maps**, decoded as their code decodes them | 0.682 | 0.562 | 0.691 / 0.572 | 0.720 | 0.676 | 0.61 / 0.65 / 0.81 |  | 55 GPU minutes |
| their evolutionary baseline | 0.614 | 0.483 | 0.621 / 0.492 | 0.590 | 0.617 | 0.52 / 0.60 / 0.76 | -0.068 (-0.081 to -0.056) | 180 minutes |
| their cuckoo-search baseline | 0.506 | 0.367 | 0.490 / 0.351 | 0.412 | 0.522 | 0.47 / 0.47 / 0.59 | -0.176 (-0.207 to -0.148) | 540 minutes |
| their neural-regression baseline | 0.160 | 0.104 | 0.161 / 0.106 | 0.151 | 0.162 | 0.17 / 0.21 / 0.10 | -0.522 (-0.579 to -0.464) |  |
| **ours: signature, then search** (the frozen run) | 0.649 | 0.513 |  | 0.661 | 0.647 | 0.62 / 0.61 / 0.74 | -0.033 (-0.061 to -0.006) | 8.5 CPU minutes |
| ours: the plain search from a random start | 0.523 | 0.399 |  | 0.494 | 0.528 | 0.44 / 0.52 / 0.64 | -0.159 (-0.193 to -0.128) | 4.5 CPU minutes |
| follow-up rule (chosen after seeing pictures; not a claim) | 0.677 | 0.547 |  | 0.681 | 0.676 | 0.68 / 0.64 / 0.72 | -0.005 (-0.042 to +0.033) | 13 CPU minutes |
| their maps as 2a decoded them (wrong) | 0.581 | 0.455 |  | 0.581 | 0.581 | 0.49 / 0.56 / 0.73 | -0.101 (-0.115 to -0.088) |  |
| their maps, Gram-Schmidt signs, not transposed (also wrong) | 0.571 | 0.444 |  | 0.566 | 0.572 | 0.48 / 0.55 / 0.72 | -0.111 (-0.124 to -0.099) |  |

**Calibration: passed.** The rebuilt scorer lands all four published rows within 0.016 F1: their method
0.682 / 0.562 (0.691 / 0.572), evolutionary 0.614 / 0.483 (0.621 / 0.492), cuckoo 0.506 / 0.367
(0.490 / 0.351), neural regression 0.160 / 0.104 (0.161 / 0.106). Their random patches were not published, so
ours are a fresh draw of their sampler; the spread that adds to an average is under 0.003. The ceiling bar (two
drawings of the true maps agree at 0.97) was missed narrowly: 0.961. Each drawing sets its own frame from a random
batch, so a pixel of jitter at 8 times zoom is built into their protocol, and their published numbers carry it too.

**Verdict against the bars: behind.** Ours 0.649 / 0.513, theirs 0.682 / 0.562: -0.033 (-0.061 to -0.006), better on
22 pictures and worse on 78; IoU -0.049 (-0.076 to -0.023). By number of maps: 3 or 4, +0.004 (-0.037 to +0.049), level;
5 or 6, -0.048 (-0.110 to +0.006); 7 to 10, -0.073 (-0.110 to -0.039), clearly behind. On the full view alone -0.059, on
the zoomed patches -0.029. Against their evolutionary baseline ours is ahead, +0.035 (+0.008 to +0.064) (with 3 or 4
maps +0.098 (+0.055 to +0.145)), and far ahead of cuckoo search and neural regression. Their method is +0.068 (+0.056 to +0.081)
above their evolutionary baseline here; they publish +0.070.

The earlier scorer, fed the right maps, agrees: their maps score 0.696 on it, not 0.562, and ours under
their framing rule (0.633) is -0.064 (-0.096 to -0.032) against them; left in the picture's own frame (0.725) it is
+0.029 (+0.004 to +0.056), but that sets our maps where the picture is against their maps re-placed by their rule, and their
protocol re-places every method, so it is not a like-for-like reading. The warning was in 2a all along: their method came out level with their own
evolutionary baseline, where they publish it 0.07 ahead. That was our decode, not their scorer.

Other arms, for the record: the plain random-start search scores 0.523 their way (-0.159 (-0.193 to -0.128) against
their maps; the signature start is worth +0.126 (+0.090 to +0.163)). The follow-up rule of 2a scores 0.677
(-0.005 (-0.042 to +0.033) against their maps, +0.028 (+0.005 to +0.052) against the frozen run); it was chosen after seeing
some of these pictures, so it is not a claim. Views a code never filled to 50 million points after 4 billion generated
(scored as they stood): ours 1 of 700, theirs 2, evolutionary 19, cuckoo 7, neural regression 15.

**Where this left the inverse on 16 December (2c changes it).** Not a result that beats the published method, and not to be written up as one. What
is true: a classical evolution search started from a self-similarity signature takes second place on a published
benchmark, above the benchmark's own evolutionary baseline (180 minutes) in 8.5 minutes on one CPU core, and level
with the published method on pictures of 3 or 4 maps. With more maps the gradient method pulls ahead. Limits of the
verification: the random patches are our draw; the GPU renderer is replaced by a CPU one checked against their
generator; a cap replaces their endless loop on views a code never reaches.

Lessons: read the authors' code before trusting a home-made decode or scorer (a public repository was readable all
along); a baseline ordering that contradicts the paper is a bug in our reading until proved otherwise; reproduce every
published row before reading our own.

**2c. The last leads (17 December; `transform/published/lead2/`): ahead of the published method on its own table, by more than the stretch bar.**
Garrett: "if there is only one lead (big if) then you may as well follow it so we can focus on the tool knowing that we
exhausted all avenues." There was one mechanism and five ways to act on it. The benchmark re-places every code by the box
of its own point cloud before it compares; our search's loss compared the candidate where it stood in the picture, so a
stray map cost it little and then moved and shrank the whole drawing when re-placed (2b: the same maps score 0.725 left
in the picture's frame, 0.633 re-placed).

*Bars first* (`bars.json`, committed before any lead was tried): the leads; a cap of 30 CPU minutes a picture; every
choice made on 24 fresh pictures from the authors' own sampler (`fresh.py`, their `sample_system` run unchanged),
scored the authors' way (`their_score.py`); a recipe may go to the benchmark only if it gains at least 0.04 F1 over the
frozen method there with the paired 95% interval above zero; of those, the highest, or the cheaper of two within 0.01;
one benchmark run; win if the interval of recipe minus their maps is above zero, level if it holds zero within 0.03.

| 24 practice pictures, their scoring | F1 | IoU | against the frozen method (95% interval) | CPU min a picture | gate |
|---|---|---|---|---|---|
| the frozen method: signature, then search | 0.626 | 0.507 |  | 8.6 |  |
| signature alone | 0.397 | 0.341 | -0.230 (-0.326 to -0.135) | 3.8 |  |
| search from a random start | 0.525 | 0.426 | -0.101 (-0.186 to -0.032) | 3.9 |  |
| lead A: the 15 December rule (best of the three, fit in the picture's frame) | 0.628 | 0.514 | +0.001 (-0.030 to +0.032) | 12.5 |  |
| lead A2: the same rule, fit measured after the benchmark's placement | 0.656 | 0.540 | +0.030 (+0.011 to +0.052) | 12.5 |  |
| lead E: the frozen result, then a short search with the placement inside the loss | 0.697 | 0.577 | +0.071 (+0.041 to +0.108) | 9.8 | passes |
| the random-start result, then the same short search | 0.660 | 0.543 | +0.034 (-0.000 to +0.073) | 5.2 |  |
| best of the signature and the two rows above | 0.704 | 0.586 | +0.077 (+0.044 to +0.116) | 15.0 | passes |
| lead E in full: the whole search under the new loss, from the signature | 0.689 | 0.574 | +0.062 (+0.025 to +0.098) | 7.8 | passes |
| the whole search under the new loss, from a random start | 0.643 | 0.528 | +0.017 (-0.022 to +0.058) | 3.8 |  |
| best of the signature and the two rows above | 0.697 | 0.581 | +0.070 (+0.041 to +0.103) | 11.6 | passes |
| **leads E and B: the short search, then a finer pass on a 256-cell grid (frozen)** | 0.709 | 0.591 | +0.083 (+0.043 to +0.126) | 12.6 | passes |
| lead D: best of every candidate above | 0.715 | 0.598 | +0.088 (+0.052 to +0.131) | 25.5 | passes |

The selection rule of 15 December does not repeat on fresh pictures (+0.001 (-0.030 to +0.032)); measured after placement it is real and
under the gate (+0.030 (+0.011 to +0.052)). The placement inside the loss is what works: +0.071 (+0.041 to +0.108) from a short second search, +0.083 (+0.043 to +0.126)
with the finer pass, better on 21 of 24. The best of every candidate is 0.005 higher at twice the cost, so by the rule the
cheaper one was frozen (`frozen_recipe.json`, committed before the run).

**The one benchmark run (`bench.sh`): a win, stretch met.** Recipe 0.738 / 0.607, their maps 0.682 / 0.562: +0.056 (+0.029 to +0.084),
better on 44 pictures and worse on 56; IoU +0.045 (+0.021 to +0.070). By number of maps: 3 or 4, +0.098 (+0.049 to +0.150);
5 or 6, +0.057 (+0.010 to +0.110); 7 to 10, -0.006 (-0.018 to +0.011). Full view +0.055, zoomed patches +0.056.
The lead is in the mean, not in the count: median difference -0.005, 64 of 100 within 0.05 (their maps a little ahead on
more of those); ours more than 0.1 ahead on 24 pictures, more than 0.1 behind on 0. Ours fails less often; it is not better picture for picture.
Against the frozen method +0.089 (+0.070 to +0.110) (the practice pictures said +0.083). Cost 12.1 CPU minutes a picture on one core
(8.6 the frozen method, 1.2 and 2.4 the two added passes) against 55 GPU minutes. Views never filled: 2 of 700 (theirs 2).

Cross-check with a scorer that shares no code with the authors' (`../lead_score.py`, every arm placed by its own cloud's box): 0.746 against
0.696, +0.050 (+0.023 to +0.079), the same verdict (`old_scorer.json`). The authors' scorer is the one calibrated in 2b (all four published rows within 0.016).

Limits: the third reading of these 100 pictures by this method family (frozen run, selection rule, this recipe); leads
suggested by the benchmark's aggregates, settings chosen on fresh pictures only; the added passes take the true code
drawn at 1,024 pixels by our renderer as the input picture, because their picture files cannot be downloaded here (our
drawings matched their files at a median F1 of 0.986 on 15 December; the search reads only the picture's pixels); the
random patches are our draw and the renderer our CPU stand-in, both as in 2b; the run was resumed once after a machine
restart (finished pictures kept, same seeds). Before any outside claim: rerun the two added passes on their picture files.

**2d. The rerun on the authors' own picture files (19 December; `rerun_bars.json`): confirmed; ahead of the published method on its own table, stretch met.**
Garrett: "if there is a potential to show we did something better than anything known and there is an open call to do
exactly that then we should continue." The one step 2c owed. A second thread on a machine that can reach the authors' host
fetched their 100 picture files (zip and file checksums match). The rule was committed before any file was read: only the
input picture of the two added passes changes (their `fdb_K.png`, read as `../run.py` read it, through `LEAD2_PICTURES`);
recipe, seeds, start maps, views and scorer as before; one run; confirmed only if the paired interval against their maps
stays above zero. Their files match our drawings at a mean F1 of 0.975 a picture (median 0.986, lowest 0.865; `png_match.json`).

| their 100 pictures, their scoring | F1 | IoU | against their maps (95% interval) |
|---|---|---|---|
| their published maps | 0.682 | 0.562 | |
| **the recipe, reading their picture files** | **0.742** | 0.612 | **+0.060 (+0.033 to +0.090)** |
| the recipe, reading our drawings (2c) | 0.738 | 0.607 | +0.056 (+0.030 to +0.084) |
| the frozen method (2b) | 0.649 | 0.513 | -0.033 (-0.061 to -0.006) |

Better on 45 pictures and worse on 55; IoU +0.049 (+0.025 to +0.076). By number of maps: 3 or 4, +0.102 (+0.055 to +0.153);
5 or 6, +0.066 (+0.015 to +0.124); 7 to 10, -0.005 (-0.019 to +0.016). Against the run on our drawings +0.005 (-0.001 to +0.010);
against the frozen method +0.094 (+0.076 to +0.113). Median difference from their maps -0.005, 63 of 100 within 0.05, ours more than 0.1
ahead on 23 pictures and more than 0.1 behind on 0: the lead is still in the mean, not picture for picture.
The second scorer (`../lead_score.py`) reads these maps 0.749 against 0.696: +0.052 (+0.025 to +0.081) (`old_scorer_png.json`).
An independent copy on a second machine (its own download, clone and build; `independent_copy.json`) returned the same maps on all 100 pictures and the same score, 0.742 / 0.612: the run repeats exactly. That is reproducibility, not new evidence (same code, same seeds).
Cost 12.1 CPU minutes a picture. Views never filled: 1 of 700. Fourth reading of these pictures by this method family; this
rerun could confirm or withdraw 2c, not improve it by choice.

**2e. Picture by picture (25 December; `lead2/sharp_bars.json`): further ahead in the mean, and now ahead picture by picture.**
Garrett: "Continue on all research threads." The question 2d left: the recipe leads in the mean because it fails less often, and trails on 55 of the
100 pictures, by 0.012 to 0.02 wherever both methods solve the picture. Can a last pass close that, reading only the input picture?
The leads, a gate on the practice pictures (+0.010 over the recipe, interval above zero), a second gate on 24 new pictures, the cap (30 CPU
minutes), the verdict rule and the stop rule (a failed gate means no benchmark run) were committed before anything was tried; every later
choice is an amendment in that file, in order.

- **Calibration.** The recipe's own loss draws a candidate with 16,000 walkers on a 256-cell grid; that drawing matches a benchmark-style
  drawing of the same maps (50 million points, 1,024 pixels) at an F1 of only 0.87, and two benchmark-style drawings of the same maps agree at
  0.92. So `judge_draw.c` draws the benchmark's way inside the loss, and every pilot is read on several fresh drawings (one is good to 0.01).
- **What did not work** (8 practice pictures, all recorded): a further CMA-ES pass under 1 - F1 of a benchmark-style drawing, +0.006; a collage
  loss, worse; the two mixed, +0.002; a pass that redraws every generation, +0.006; removing maps, nothing removable; shrinking, worse.
- **Finding: rare far points.** The attractor's exact bounding box (by its support function, `exact_box`) is more than 1.02 times the box a
  benchmark first batch samples on 45 of the 100 benchmark pictures for the recipe's maps, 2 for the true maps and 2 for the published maps;
  the sampled box moves by more than half a percent between drawings on 50, 10 and 7. The benchmark places every code by that box,
  so our drawings shift from one scoring to the next. On solved pictures ours are also drawn 14% too full (precision 0.81 against 0.88).
  A CMA-ES pass that places by the exact box removes the far points and leaves the fit level: the search is too blunt, not the loss.
- **The lead that works: a gradient polish** (`grad.py`). The same loss made differentiable (bilinear counts, a cell on to the degree
  1 - exp(-kappa count)), with the exact reverse-mode gradient along every walker's path (picks held, redrawn each step), Adam, the candidate
  placed by the box of a benchmark first batch with the gradient sent through the walker that made each side, plus a penalty on the exact
  box exceeding it. Three stages (256, 512, 1,024 cells; the last with the benchmark's own on/off rule); kept only if two full benchmark-style
  drawings are not worse. Checked against finite differences and against a numpy reference (`python3 grad.py check`). **The method is no
  longer gradient-free**: signature, CMA-ES, the recipe's two passes, then this.

| scored the authors' way | the recipe | with the polish | difference (95% interval) | up / down | kept by the guard |
|---|---|---|---|---|---|
| gate 1: the 24 practice pictures (used before) | 0.709 | 0.738 | +0.029 (+0.014 to +0.046) | 21 / 3 | 24 of 24 |
| gate 2: 24 new pictures, the fixed plan, once | 0.651 | 0.670 | +0.020 (+0.010 to +0.030) | 19 / 5 | 21 of 24 |
| **the benchmark's 100 pictures, once** | 0.742 | **0.772** | +0.029 (+0.022 to +0.037) | 91 / 9 | 98 of 100 |

| their 100 pictures, their scoring | F1 | IoU | against their maps (95% interval) | pictures ahead / behind |
|---|---|---|---|---|
| their published maps | 0.682 | 0.562 | | |
| **the recipe with the gradient polish** | **0.772** | 0.649 | **+0.090 (+0.059 to +0.123)** | **61 / 39** |
| the recipe (2d) | 0.742 | 0.612 | +0.060 (+0.034 to +0.089) | 45 / 55 |

Verdict by the rule written first: **ahead in the mean; clearly ahead picture by picture** (61 of 100 ahead; the rule: ahead on more than half, clearly at 61 of 100 or more, level from 40 to 60, behind under 40).
How firm the count is: 61 sits exactly on the bar for "clearly"; 56 pictures are ahead and 35 behind by more than 0.002, 9 are closer than that, and the second scorer counts 58 ahead. Read it as ahead on a clear majority, not as a settled 61.
Ahead by number of maps: 3 or 4, 28 of 42 (the recipe 24); 5 or 6, 18 of 29 (15); 7 to 10, 15 of 29 (6).
Median difference from their maps +0.007 (the recipe's was -0.005); 60 of 100 within 0.05; more than 0.1 ahead on 29, more than 0.1 behind on 0.
Where both methods score at least 0.7: 59 pictures, +0.004 (-0.005 to +0.014), ahead on 27 (the recipe: 58 pictures, -0.012 (-0.019 to -0.004), ahead on 14).
Where their maps score at least 0.7: 62 pictures, +0.002 (-0.007 to +0.011), ahead on 27 (the recipe -0.015, ahead on 14); at least 0.85: 27 pictures, -0.009 (-0.016 to -0.003), ahead on 9 (the recipe -0.021, ahead on 1).
By number of maps: 3 or 4, +0.144 (+0.090 to +0.201); 5 or 6, +0.094 (+0.037 to +0.160); 7 to 10, +0.007 (-0.007 to +0.030). IoU +0.087 (+0.057 to +0.118). Full view +0.095, zoomed patches +0.089.
Far points after the polish: exact box over 1.02 times the sampled box on 15 pictures (the recipe 45); sampled box moving over half a percent on 25 (the recipe 50).
The second scorer (`../lead_score.py`, no code shared with the authors') reads these maps 0.785 against 0.696: +0.088 (+0.059 to +0.120), ahead on 58; against the recipe +0.036 (+0.030 to +0.042).
Cost: the polish 3.6 CPU minutes a picture, 15.8 in all (their method: 55 GPU minutes). Views never filled: 4 of 700.
Limits: the fifth reading of these 100 pictures by this method family, and the lead was suggested by their per-picture numbers; the plan was
chosen on 8 practice pictures and held on 24 new ones before the run (gain over the recipe: practice +0.029, new +0.020, here +0.029).
On the pictures the published method solves best (their maps at 0.85 or more) it is still behind, -0.009 (-0.016 to -0.003): the gap there halved, it did not close.
The scorer is still our CPU rebuild of the authors' evaluation with our draw of their random patches. The maps sent to the authors on
20 December (`bench_png_codes.json`) stay as sent; these are a second file (`sharp_bench_codes.json`).

Calibration and a correction to earlier numbers: the old scorer (attractor by iterating the frame, against a
picture drawn by a random walk) gives the TRUE maps only 0.83 to 0.99 on these weakly contracting sets, because
frame iteration draws parts the walk almost never visits. The new scorer gives the true maps 0.98.
The earlier "published-style" rows (0.62 and 0.41) were scored the old way on a sampler rebuilt from memory; this
table replaces them. Do not tune on seeds 9000 to 9011.

**3. The Mandelbrot rate law: proved for marked points; our wider conjecture disproved** (15 December, `NOTE.md`,
`rate/`). Garrett: "finish the follow up work before reaching out to an expert. try to be that expert." Done:

- **Theorem A.** Every marked parameter near a Misiurewicz point c0 (a centre, a Misiurewicz point, anything whose
  critical orbit lands on a holomorphically moving point after k turns) satisfies
  c_k - c0 = eps_k (1 - k sigma eps_k + tau eps_k) + O(k^2 eps_k^3), eps_k = xi0/(A rho0^k), sigma = rho'(c0)/rho0.
  That is the r ln(1/r) law with its constant, proved in a page (a contraction plus an expansion), uniform on
  hyperbolic subsets, with the change of coordinate that removes the logarithm.
- **Theorem B.** The same law in Hausdorff distance for the whole set, which the note had proposed, is false:
  beside every small copy there are Misiurewicz parameters at rescaled distance of order r^(1/d) from the model, so
  the rate in Tan Lei's theorem is at most 1/d. At c = -2 they sit at height (3 pi^2/64) 8^-k above the antenna.
- **Checks, nothing fitted** (`rate/law.py`, `rate/decor.py`, `rate/antenna.py`, 90 to 120 digits) at c = -2, c = i
  and a cubic point: the two-term error falls as (k r)^2; the coefficient of the logarithm is right to 4e-21, 3e-13
  and 1.5e-18 (1e-33 at c = -2 with k = 60); the decoration exponent is 0.50000, 0.50000, 0.33333 and the constant
  matches to 7e-10, 1e-7, 2e-6.
- **A prediction tested on old data** (`rate/energy_check.py`): decorations should add r^(gamma + 1/d) to the
  mean-square deviation. Bar (pooled Spearman 0.4 over d = 3, 4) **missed**, 0.11. For d = 4 alone the predicted
  points grow 43% against 2% (Spearman 0.40); for d = 3 the effect is too small to see.
- **Known already:** the bound O(n rho^-n) (inside proofs by Tan Lei, Kawahira and Wolf Jung), the r^(1/d)
  structures (embedded Julia sets). **Not found:** the coefficient, the uniform statement, the correction, the
  "at most 1/d" remark. Verdict: correct and complete, folklore-level; a short expository note, not a journal
  paper. One source (Eckmann and Epstein 1985) could not be opened.

**Recommendation.** Put compression down. The inverse is no longer put down: with the benchmark's placement step inside
the search's loss (2c), reading the authors' own picture files (2d), and a gradient polish as its last step (2e), it
scores 0.772 against 0.682 for the published method on the authors' own table and scoring, +0.090 (+0.059 to +0.123),
at 16 CPU minutes a picture against 55 GPU minutes, with a second scorer agreeing on the mean. It is now better on a
clear majority of the pictures too (61 of 100 by the authors' scoring, 58 by the second scorer; 2d had 45), though on
the pictures the published method solves best it is still 0.009 behind, and with 7 to 10 maps the two are level. What a
write-up still needs is in the limits of 2c to 2e: say it is the fifth reading of these pictures, that the last step
descends a gradient, give the picture-by-picture shape, and release the code so the authors can rerun it on their GPU
renderer and their own random patches. The tool should score a
candidate the way it will be judged (placed by its own box). The rate-law question no longer needs a specialist. The
editors, the explorer and the signature stay useful for making fractals for the games.

### The studio: fractals built from the basis

`studio/index.html` (one file, no build) draws every picture as a sum of basis atoms, with the basis itself under
your hands: drag each map's fixed points q and p, set its zoom and twist per turn (or put p at infinity), and pick the
atoms (n along, l around, amplitude, phase, and a step per turn that makes an atom dissimilar). Self-similar atoms
repeat exactly every turn, so a dive toward q or p goes to 1e-300 (the view is kept relative to the fixed point).
Two maps fold each point by their Schottky group into a fundamental domain before colouring, so the picture is
invariant under both maps and nests toward the group's limit set (double precision ends near 1e-13 there).

### The explorer, and conformal against affine

`explorer/` holds the fractal basis explorer: the Mandelbrot set, its Julia sets, Barnsley's fern and Kleinian limit
sets, all in colour. Zoom and pan freely. In the Mandelbrot and Julia views, perturbation about an exactly
preperiodic reference orbit (with rebasing) goes down to 1e-300 at a Misiurewicz point. Elsewhere double precision
ends near 1e-13, and "Snap" finds the nearest special point by Newton's method. The fern (affine) and the Kleinian
sets (Möbius) are drawn by descending the tree of maps, pruning with exact bounds: the fern's convex hull, whose
affine images are polygons. The Kleinian sets were checked down to 1e-11.

The basis panel splits the view in the chosen map's band into self-similar and dissimilar parts. It can also show
one class j, any single atom (n, l), or the picture rebuilt from the K strongest atoms (all, self-similar only, or
dissimilar only). The point clouds for the band use a leaf size proportional to the distance from the fixed point;
pixel-sized leaves undersample the inner turns and fake dissimilarity. Measured in the explorer: the fern about its
tip 100% self-similar; the Mandelbrot set at c = i 91% at radius 0.08 and 100% at 1e-40; the quasi-Fuchsian group
98%.

`affine.py` covers conformal against affine. Every real-linear map is A z + B conj(z). The conformal part
(rotate-scale) and the anti-conformal part (reflect-stretch) are orthogonal 2-dimensional subspaces of the 2x2
matrices (checked to 2e-16). So the complement of "angle-preserving" is anti-conformal, not "length-preserving":
isometries are conformal maps with |A| = 1. The fern's maps:

| map | mu = B/A | conformal share |
|---|---|---|
| f1 | 0 | 100% |
| f2 | 0.06 | 99.7% |
| f3 | 7.2 | 1.9% (a mirror) |
| f4 | 1 | 50% (flattens onto the stem) |

So apart from the stem, the fern is a conformal map, a nearly conformal one and a mirror. A function or measure with
eigenvalue 1 for all the maps at once is the eigenvalue-1 eigenvector of the transfer operator, sum of p_k (f_k)_*.
On a 192 x 192 grid (Ulam's method) it is the fern's own measure (correlation 0.944 with a 4-million-point chaos
game). The next eigenvalue is 0.714, so anything not invariant decays by about 0.71 a step. An enlarged leaf raises
the operator's residual from 0.178 (sampling noise) to 0.25 to 0.32. But only 21 to 30% of that residual lies on the
edit, because the operator copies the edit into every image; the one-map split localises it better (70 to 83%).

## Is it new? What we can claim

A literature pass found every ingredient in print: the Reynolds operator (averaging over a group), Zabrodsky's
continuous symmetry measure, Segman and Zeevi's canonical coordinates, Fourier–Mellin and Sornette's discrete scale
invariance, Ammari, Chow and Han's dilation-only Floquet split (arXiv 2608.12728), periodic-texture defect removal
(Tsai and Hsieh; Aiger and Talbot; Ehret et al., arXiv 1808.02564) and fractal-coding defect detection (US 7218772).
Tan Lei (1990), Kawahira (arXiv 1907.13488) and later surveys prove asymptotic similarity but give no measured rate.

What we did not find, and claim with care:

- One exact orthogonal split for any loxodromic map (any two fixed points, any complex multiplier), reducing to
  even/odd and cosine/sine; Fourier–Mellin is the case p = infinity, q = 0.
- Locating an edit inside a self-similar fractal from its one map: the fern's leaf, 14 of 14.
- A convergence rate for Tan Lei's similarity (updated 15 December, `NOTE.md`): proved for marked parameters, a
  two-term law with coefficient rho'(c0)/rho0 for the r·ln(1/r) term, checked to 13 to 33 digits; measured in mean
  square across 387 points on M_2, M_3 and M_4 to radius 1e-30, with a parameter-free correction that removes the
  term. In Hausdorff distance the rate is no better than r^(1/d) (proved), so the earlier Hausdorff conjecture is
  withdrawn. The bound O(n rho^-n) and the decorations are in print (Jung; Kawahira and Kisaka); the coefficient and
  the "at most 1/d" remark were not found.
- Recovering the map (75 of 79) and the point (2 of 2, exact on a 121-centre grid) from the picture alone.
- Speed: with the map known the split is one FFT, O(N log N), against O(N^2) or worse for fractal-coding searches.
  Finding the map is still a search, and fitting maps to a fractal failed here (0 of 7).

Not claimed: terrain against its surrogates is a sanity check (fractal noise is Gaussian, like its surrogates). The
split is exact on the band grid; resampling into the band is approximate. A whole-group split needs the group's
invariant measure (Patterson–Sullivan) and is not built.

## What this means for our games

- **Not a terrain basis.** Keep Before the Sky's land as it is. If land ever needs coding (streaming, edits over the
  network), the local-bump dictionary above is the lead, not Möbius maps.
- **Exact spirals.** Shells, horns, coiled tails and spiral landforms are one loxodromic map each: 6 numbers, exact
  at every scale (perfect-science side of the rule). The mesh-genome fauna with coils (Nautilus, Ammon) are the first
  candidates.
- **Bonkers landmarks.** A limit set or Möbius IFS is 12 to 24 numbers for a strikingly aphysical place or creature of
  unbounded detail: an Apollonian crater field, a spiral fern of craters, a swarm that swims a limit curve (the page's
  tadpole swarm). Keep the dials at the fractal end.

## Files

| file | what |
|---|---|
| `mobius.py` | maps from eigen data, Grandma's recipe, limit sets, box dimension, Apollonian circle counting |
| `calibrate.py` | the calibration table |
| `terrain.py` | orbit dictionaries, controls, the eigen-data search (`calib`, `controls`, `search SEED GENS`) |
| `curves.py` | loxodromic, circle-arc and polyline splines against Fourier on four outline sets |
| `dial.py` | the dial and the inverse test |
| `fern.py` | the fern test |
| `transform/` | the fractal transform: signature over the space of maps (fixed point, zoom and turn, squash), and the inverse that rebuilds the picture; `random_ifs.py` is the held-out test on random map sets, `collect.py` the checks on what collects affine maps, `squash_table.py` the summary the page reads |
| `hybrid/` | two-basis compression (`hybrid.py`, `run_set.py`), the codec benchmark in bytes (`bench.py`, `run_bench.py`), the best-of code over the four reversible sets (`bestof.py`, `run_bestof.py`, `bestof_table.py`; needs `pip install imagecodecs scikit-image`) |
| `transform/af_bench.py`, `refine_set.py`, `af_table.py` | the published benchmark's sampler rebuilt from its paper; signature alone, CMA-ES from a random start, CMA-ES from the signature; `af_bench.json` (needs `pip install cma`) |
| `transform/published/verify/` | the verification with the authors' own scoring (16 December). `bars.json` (bars, committed first), `cfview.c` (CPU stand-in for their point renderer; `gcc -O3 -march=native -o cfview cfview.c -lm`), `verify.py` (their view sampler, their F1 and IoU functions run unchanged; `render` and `score`), `prep.py` (the three decodes of their maps), `their_gen.py` and `compare_gen.py` (their own point generator run unchanged on a CPU, against `cfview.c`), `verify_table.py`, `verify_pack.py`, `verify_meta.py` (the page's words), `verify_readme.py` (block 2b), with `verify_table.json`, `verify_scores.json` (every view's F1 and IoU), `gen_check.json`, `old_scorer.json`, `verify_meta.json`. Needs a clone of github.com/sshadr/chaotic-fractals beside the repository, `pip install scikit-learn torch easydict tqdm`, and the raw benchmark files, which are not in the repository |
| `transform/published/BENCHMARK_NOTE.md` | the result as a short technical note for the benchmark's audience (19 December): summary, setting, method, protocol, results, checks, limits, how to reproduce it; its chart is `lead2/shape.svg` from `lead2/shape_chart.py` |
| `transform/published/lead2/` | the last leads (17 December). `bars.json` (leads, cap, gate and verdict rule, committed first), `fresh.py` + `practice_codes.json` (24 fresh codes from the authors' sampler), `lead2.py` (the loss with the benchmark's placement inside it; `polish`, `search`, `select`, `export`), `their_score.py` (the authors' scoring on any list of codes), `practice_table.py/.json` (every lead on the practice pictures), `frozen_recipe.json` (the recipe, committed before the run), `bench.sh` (the one benchmark run), `bench_collect.py`, `bench_table.json`, `bench_scores.json`, `bench_codes.json` (our maps), `old_scorer.json` (cross-check), `rerun_bars.json` (rule for the rerun on the authors' picture files, committed first), `png_match.py/.json` (their files against our drawings), `bench_png_table.json`, `bench_png_scores.json`, `bench_png_codes.json` (our maps from their files), `old_scorer_png.json`, `lead2_meta.py` (the page's words), `lead2_readme.py` (block 2c). **The gradient polish (25 December):** `sharp_bars.json` (leads, two gates, verdict and stop rules, committed first; every pilot and choice as an amendment), `judge_draw.c` (the benchmark's drawing, the exact box, and the heavy halves of the gradient; `cc -O2 -ffp-contract=off -fPIC -shared -o judge_draw.so judge_draw.c -lm`), `sharp.py` (the losses and passes that did not work, and the pilots' reading), `grad.py` (the gradient polish; `check`, `polish`), `sharp_pilots.json`, `new_codes.json` (24 new codes for gate 2), `sharp_collect.py`, `sharp_gate1.json`, `sharp_gate2.json`, `bench_sharp.sh` (the one benchmark run), `sharp_bench_collect.py`, `sharp_bench.json`, `sharp_bench_codes.json` (our maps), `sharp_readme.py` (block 2e) |
| `transform/published/` | the published benchmark itself (15 December). From the session that could reach the files: `fetch.sh`, `pub.py` (reader), `safepth.py` (reads their checkpoints without running pickled code), `export_codes.py`, `calibrate.py`, `run.py` (the frozen method on their pictures), `score.py`, `sensitivity.py`, `table.py`, with `calibration.json`, `ours_codes.json`, `scores.json`, `result.json`. From this session: `lead_arms.py` (random-start arm and cross-check from the true codes), `lead_score.py` (independent re-score, both framings), `lead_table.py`, `lead_soft.py` and `lead_soft_table.py` (nine scorers), `lead_align.py` (is their frame read right), `lead_bestof.py` (the follow-up rule), `lead_pack.py`, `lead_meta.py` (the page's words), with `lead_scores.json`, `lead_soft_scores.json`, `lead_table.json`, `lead_soft.json`, `lead_align.json`, `lead_rand_codes.json`, `lead_bestof.json`. Their pictures and codes are not in the repository; `fetch.sh` then `export_codes.py` rebuild the inputs |
| `super/` | is there one super transform: the four classes and closure (`classes.py`), the transfer operator of a map set (`transfer.py`), the reversible lift (`lift.py`) |
| `generator/` | one set of sliders for any fractal, with the slider positions of 20 classics |
| `studio/` | the basis fractal studio: fractals made of atoms, with the maps and atoms as controls |
| `explorer/` | the escape-time explorer (`python3 build.py` there inlines the special points) |
| `affine.py` | conformal / anti-conformal split, the fern's transfer operator and its eigenvalue-1 eigenvector |
| `basis.py` | the two bases written out, their checks, the fern expanded in them, atom pictures |
| `NOTE.md`, `deep.py` | the rate-law note (two theorems, proofs, checks, prior art); deep zoom, multibrot enumeration, the drift correction (`results/deep_*`, `results/law_summary.json`) |
| `rate/law.py`, `rate/decor.py`, `rate/antenna.py`, `rate/energy_check.py` | the two-term law and the decorations checked at 90 to 120 digits (`pip install mpmath`); the energy prediction on the 387-point data |
| `mis_enum.py`, `mandel_rate.py`, `mandel_law.py`, `mandel_blind.py` | the 106 points, the rate law, the blind map and point finding |
| `mandel.py` | Misiurewicz points and the Mandelbrot split (the 16-turn run was by hand, `turns = 16` for c = -1.5437) |
| `decompose.py`, `decompose_figs.py` | the self-similar / self-dissimilar split, its checks, the scan, the page's pictures |
| `targets.py` | Landfall's terrain targets, copied unchanged from TumultTTG PR 204 (`prototypes/landfall/research/basis-evo`) |
| `creatures.js`, `make_creatures.js` | the eigen body plans corpus, copied from TumultTTG PR 205, and the 30 outlines used here |
| `page.html`, `build.py`, `index.html` | the page |
| `results/` | every number above, as JSON |

Run: `pip install numpy`, then `node make_creatures.js`, `python3 calibrate.py`, `python3 terrain.py calib`,
`python3 terrain.py controls`, `python3 terrain.py search 1 30` (about 40 min on 4 cores), `python3 curves.py --limit`
(about 15 min), `python3 dial.py dial`, `python3 dial.py inverse 4 fractal 7 _fractal`, `python3 decompose.py check`,
`python3 decompose.py scan` (about 10 min), `python3 decompose_figs.py`, `python3 fern.py`, `python3 mandel.py` (about 5 min), `python3 mis_enum.py 7`, `python3 mandel_rate.py` (1 min), `python3 mandel_law.py`,
`python3 mandel_blind.py recover` (5 min), `python3 mandel_blind.py locate` (5 min), `python3 build.py`.
