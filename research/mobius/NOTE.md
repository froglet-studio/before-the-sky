# How fast does the Mandelbrot set become self-similar? A measured law and its cause

Working note, 13 December 2026. Code and data: this folder (`deep.py`, `results/deep_*`, `results/law_summary.json`).
This is a numerical result with a derivation sketch, not a proof.

## Result

Take a Misiurewicz parameter c0 of f_c(z) = z^d + c. Its critical value lands on a repelling p-cycle with multiplier
rho0. Tan Lei (1990, d = 2) showed that the set M_d near c0 becomes self-similar under zooms by rho0 as you zoom in.
We found no published rate. The measurements give one:

1. **Julia sets** (the calibration; Koenigs linearisation makes the deviation O(r)). The deviation from exact
   self-similarity, divided by r, is flat down to r = 1e-30 at every point measured.
2. **The parameter sets M_2, M_3, M_4** deviate like **kappa · r ln(1/r) + O(r)**, with
   kappa = |rho'(c0)| / (|rho0| ln|rho0|). Here rho(c) is the multiplier of the cycle continued to the parameter c.
3. **Cause.** In a zoom k = ln(1/r)/ln|rho0| turns deep, the parameter set has compounded k multipliers rho(c)
   rather than rho0. Undoing exactly that, with no free number, by sampling at
   δ = δ' · exp(−k(δ') δ' rho'(c0)/rho0), removes the ln(1/r) term completely. Undoing it with the wrong sign doubles
   it.

| degree | points | amplitude/r growth from r=1e-3 to the floor | slope left after the correction | slope with the wrong sign (predicted 2) | flat (<15%) after correction / Julia |
|---|---|---|---|---|---|
| 2 | 106 | 219% | 0.00 (IQR −0.003 to 0.009) | 2.04 (2.01 to 2.13) | 78% / 90% |
| 3 | 180 | 211% | 0.01 (−0.006 to 0.034) | 2.05 (2.01 to 2.13) | 67% / 64% |
| 4 | 101 | 216% | 0.01 (−0.010 to 0.077) | 2.03 (1.99 to 2.13) | 47% / 61% |

The points are every Misiurewicz parameter with preperiod m ≥ 2 and m + p ≤ 7 (d = 2), ≤ 6 (d = 3) and ≤ 5
(d = 4), one per symmetry class.

## Derivation sketch

Let α(c) be the continued cycle point and ψ_c a Koenigs coordinate there: ψ_c ∘ f_c^p = rho(c) ψ_c. In ψ_c the
Julia set near α(c) is a set Λ_c with rho(c) Λ_c = Λ_c, moving holomorphically with c. The parameter c is in M_d
when w(c) = ψ_c(f_c^{m−1}(c)) is in Λ_c. Transversality gives w(c) = A δ + O(δ²) with A ≠ 0, where δ = c − c0.

At depth |w| ≈ |rho0|^−k, Λ_c is rho(c)^−k times its outer piece, and the outer piece is within O(δ) of Λ_c0's.
So it equals rho0^−k (rho0/rho(c))^k (Λ_c0's piece + O(δ)). Since (rho0/rho(c))^k = exp(−k δ rho'(c0)/rho0 + ...)
and k = ln(1/|δ|)/ln|rho0| + O(1), the parameter set is the limit model distorted by a relative
(rho'/rho0) δ ln(1/|δ|)/ln|rho0|, plus O(r). A Julia set has a fixed c, so its multiplier never drifts and it keeps
only the O(r). A proof would need the O(δ) bound to be uniform over the outer piece, and the statement in Hausdorff
distance rather than as picture energy.

## Method

- **The split.** In w = ln(c − c0), the zoom-and-twist by rho is a translation. The shift-average over turns is the
  orthogonal projection onto the self-similar part, and the remainder is the self-dissimilar part. For two
  neighbouring turns, the share of their energy in the remainder measures the deviation. Its square root over r is
  "amplitude/r".
- **The pictures.** A sample is placed at every band point, with no pixels. The picture is the Green's function
  divided by its own scaling, G(c)/|δ|^α with α = p ln d / ln|rho0|, which needs no derivative. The distance-estimate
  picture used first gave the same law for d = 2. For d ≥ 3 it added a spurious extra growth, which disappeared with
  the Green's function picture (see "What died").
- **Deep zoom.** The perturbation is taken about an exactly preperiodic reference orbit, so no high precision is
  needed. It agrees with direct double precision to 0.01% at r ≥ 1e-8 and reaches r = 1e-30. Each point's own noise
  plateau sets a floor, at 300 times its minimum.
- **Blind.** The same split also finds the map and the point without being told them. From the picture alone it
  gives rho, or a power of rho, at 75 of 79 points. Among 121 nearby centres it picks the exact Misiurewicz point:
  0.9% against 32% for the next-best centre.

## What died, and why

- **The first bar** (amplitude growth under 15% at 80% of points after the correction) failed with the
  distance-estimate picture, at 16%. The correction cut 88% of the slope, but the distance estimate's own derivative
  added a remainder. With the Green's function picture the corrected sets are as flat as the Julia calibration
  (table).
- **Fitting the coefficient by correlation** (Spearman 0.54 against kappa) was replaced by the parameter-free
  correction, which is a much sharper test.
- **"Multibrot sets converge like a power r^(1−β)"** looked real under the distance estimate: β ≈ 0.1 for d = 3 and
  0.2 for d = 4, stable under 4× resolution and 10× line thickness. It was an artefact of the picture.
- **Earlier in this folder:** Möbius maps as a terrain basis (no gain over local bumps), and fitting group maps to a
  fractal (0 of 7).

## Prior art checked

First pass (Dec 13): Tan Lei, Commun. Math. Phys. 134 (1990); Kawahira, arXiv 1907.13488; arXiv 2509.07266 (Multibrot
sets of correspondences). All three state the similarity as a limit only.

Second pass (Dec 15, seven searches, sources read in full where they could be fetched):

- **Rivera-Letelier, Fund. Math. 170 (2001)** proves the similarity for a larger class (Collet-Eckmann parameters)
  with a rate: the Hausdorff distance between the rescaled sets at scale r is at most C r^alpha for some alpha > 0.
  The exponent is not named and no sharpness is claimed. Our law says the true leading term is r ln(1/r), so any
  alpha < 1 is allowed and alpha = 1 is not; that is consistent with his bound and sharper than it.
- **Kawahira, arXiv 1907.13488, proof of Lemma 1** contains the mechanism in one line: log(lambda(c)^k / lambda0^k) =
  k O(c - c0) = O(k / lambda0^k), used only to show that it tends to zero. That is our drift term. It is not stated
  as a rate, its constant is not computed, and nothing is measured. A specialist could reach kappa from that line in
  a page.
- **Dobbs, Graczyk and Mihalache, arXiv 2607.29326 (August 2026)** give precise first-order asymptotics of the
  Hausdorff dimension of Julia sets for parameters near the tip c = -2, and quote a non-sharp |log(c + 2)| sqrt(c + 2)
  bound from earlier work. A different quantity, one point, degree 2 only; it shows the area is active.
- Nothing found that states r ln(1/r), the constant kappa = |rho'(c0)| / (|rho0| ln|rho0|), the correction that
  removes the term, or a measurement of any rate.

**What the claim is worth (my judgment).** True, sharp, and apparently unstated, but small: it is the first-order
expansion of a step specialists already use. As it stands it is a numerical result with a derivation sketch. A short
note is realistic if (1) the statement is made in Hausdorff distance, not picture energy, (2) the sketch above is
turned into a proof (the uniform O(delta) bound on the outer piece is the missing step; Kawahira's Lemma 1 and
Theorem 12 look like the right tools), and (3) someone who works in holomorphic dynamics confirms it is not folklore.
Without (2) it is an observation for a blog post or an experimental-mathematics venue, not a theorem.

## A question for a specialist (draft, not sent)

> Let c0 be a Misiurewicz parameter of f_c(z) = z^d + c: f_c0^m(c0) lies on a repelling cycle of period p with
> multiplier rho0, and rho(c) is the multiplier of the continued cycle. Tan Lei's theorem says rho0^k (M_d - c0)
> converges in the Hausdorff topology on compact sets. Is the rate known? Numerically (387 Misiurewicz points,
> d = 2, 3, 4, scales down to 1e-30) the deviation from exact self-similarity at scale r = |c - c0| is
> kappa r ln(1/r) + O(r) with kappa = |rho'(c0)| / (|rho0| ln|rho0|), while for the Julia set J_c0 it is O(r).
> The cause seems to be that at depth k the parameter set has compounded k multipliers rho(c) and not rho0:
> resampling at delta = delta' exp(-k(delta') delta' rho'(c0) / rho0), with k = ln(1/|delta'|) / ln|rho0| and no
> fitted constant, removes the logarithmic term. The line log(lambda(c)^k / lambda0^k) = k O(c - c0) in the proof
> of Lemma 1 of Kawahira (arXiv 1907.13488) is the same mechanism. Is the sharp statement written down anywhere,
> or is it folklore? Rivera-Letelier (2001) gives C r^alpha with alpha unnamed.

Where it could go: MathOverflow (tags complex-dynamics, ds.dynamical-systems), or a short email to an author of
one of the papers above. Sending it is Garrett's call.

The split itself combines known ideas: the Reynolds operator, canonical coordinates, Fourier-Mellin, and discrete
scale invariance.
