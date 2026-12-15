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

Tan Lei, Commun. Math. Phys. 134 (1990); Kawahira, arXiv 1907.13488; arXiv 2509.07266 (Multibrot sets of
correspondences). All three state the similarity as a limit only. The split itself combines known ideas: the
Reynolds operator, canonical coordinates, Fourier–Mellin, and discrete scale invariance. Before anyone claims the
rate in public, a specialist should check for later work.
