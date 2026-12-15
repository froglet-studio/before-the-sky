# How fast does the Mandelbrot set become self-similar? A two-term law, where it holds, and where it fails

Working note. First version 13 December 2026 (a measured law with a sketch); rewritten 15 December 2026 after doing
the specialist's pass ourselves: a proof, a correction to our own conjecture, a third literature pass, and checks to
13 to 30 digits. Code and data: `rate/` (the proofs' checks), `deep.py` and `results/deep_*` (the 387-point
measurement).

## Summary

Let c0 be a Misiurewicz parameter of f_c(z) = z^d + c, and rho0 the multiplier of the cycle its critical orbit lands
on. Tan Lei (1990) proved that the Mandelbrot set M_d, magnified by rho0^k about c0, converges to a model set X built
from the Julia set. The question was: how fast?

1. **Proved (Theorem A).** Every marked parameter (a centre, a Misiurewicz point, any parameter whose critical orbit
   lands on a holomorphically moving point after k turns round the cycle) obeys a two-term law

       c_k - c0 = eps_k [ 1 - k sigma eps_k + tau eps_k ] + O(k^2 eps_k^3),    eps_k = xi0 / (A rho0^k),

   with sigma = rho'(c0)/rho0, the logarithmic derivative of the multiplier. So the relative error of Tan Lei's
   similarity at scale r = |c - c0| is exactly |sigma| r ln(1/r) / ln|rho0| + O(r): the constant kappa of the first
   version of this note. The bound holds uniformly on the parameters whose critical orbit falls into a hyperbolic
   subset (Corollary A2), and an explicit change of coordinate removes the logarithm there.
2. **Our own conjecture was wrong, and we prove that too (Theorem B).** The first version proposed the same law in
   Hausdorff distance for the whole set. That is false. Beside every small copy of M there are Misiurewicz
   parameters at rescaled distance of order r^(1/d) from the model, which is far more than r ln(1/r). So the
   Hausdorff rate in Tan Lei's theorem can be no better than r^(1/d).
3. **Measured.** At c = -2, c = i and a cubic point, the two-term law holds with every constant computed from its
   definition and none fitted: the error falls as (k r)^2 and the coefficient of the logarithm is right to 13 to
   21 digits (30 at c = -2). The decorations sit at r^(1/d) with the predicted constant; at c = -2 they are
   Misiurewicz points at height (3 pi^2 / 64) 8^-k above the antenna. The 387-point picture measurement of
   13 December stands as a measurement of a smooth observable.
4. **Known already.** The bound O(n rho^-n) appears inside proofs by Tan Lei, Kawahira and Wolf Jung; the r^(1/d)
   structures are the embedded Julia sets of Douady, Buff, Devaney and Sentenac, of Kawahira and Kisaka, and of
   Jung. We did not find the exact coefficient, the uniform statement, the correcting coordinate,
   or the remark that the Hausdorff rate cannot beat r^(1/d). See "Prior art" and "What it is worth".

## Setting

- f_c(z) = z^d + c, d >= 2. c0 is Misiurewicz: a(c) = f_c^m(c) lands at c = c0 on a repelling periodic point alpha0
  of period p, with multiplier rho0 = (f_c0^p)'(alpha0), |rho0| > 1.
- For c in a disc V about c0, alpha(c) and rho(c) are the continued cycle point and its multiplier (holomorphic).
- psi_c is the Poincaré function of the cycle: entire in w, psi_c(0) = alpha(c), psi_c'(0) = 1, and
  f_c^p(psi_c(w)) = psi_c(rho(c) w). It is holomorphic in (c, w), as the locally uniform limit of
  f_c^(pn)(alpha(c) + w rho(c)^-n). phi_c is its local inverse at alpha(c) (the Koenigs coordinate).
- u(c) = phi_c(a(c)), so psi_c(u(c)) = a(c) and u(c0) = 0. A = u'(c0). **A is not zero**: this is transversality at
  a Misiurewicz point (Tan Lei 1990, Lemma 5.4, where it is attributed to Douady and Hubbard).
- X = psi_c0^-1(J_c0). It is closed and X = rho0 X. In this normalisation Tan Lei's theorem reads
  A rho0^k (M_d - c0) -> X on compact sets.
- sigma = rho'(c0) / rho0.

For a parameter c put W(c) = rho(c)^k u(c). Then f_c^(m+kp)(c) = psi_c(W(c)): the linear coordinate of the critical
orbit after k turns round the cycle. Everything below comes from that identity.

## Theorem A: the two-term law for marked parameters

A *marked point* is a holomorphic function xi on V with xi0 = xi(c0) not zero. The case to keep in mind:
psi_c(xi(c)) = z(c) for a holomorphically moving point z(c), such as the critical point 0 (then the parameters below
are centres of hyperbolic components) or a repelling preperiodic point (then they are Misiurewicz points).

**Theorem A.** Let xi be holomorphic on V with |xi| <= R and |xi0| >= 1/R. There are k0 and C, depending only on c0,
V and R, such that for every k >= k0 the equation

    rho(c)^k u(c) = xi(c)

has exactly one solution c_k in a fixed disc about c0, and

    | c_k - c0 - eps_k (1 - k sigma eps_k + tau eps_k) | <= C k^2 |eps_k|^3,

where eps_k = xi0 / (A rho0^k) and tau = xi'(c0)/xi0 - u''(c0)/(2A).

*Proof.* Write delta = c - c0 and rewrite the equation as a fixed point problem,

    delta = G(delta) := [ xi(c) rho(c)^-k - (u(c) - A delta) ] / A.

On the disc |delta| <= 2|eps_k| we have rho(c)^-k = rho0^-k exp(-k log(rho(c)/rho0)), and
k |log(rho(c)/rho0)| <= L k |delta| <= 2 L k |eps_k|, which tends to 0 (L bounds |rho'/rho| on V). Also
u(c) - A delta = O(delta^2). Hence |G(delta) - eps_k| <= C1 k |eps_k|^2, so G maps the disc into itself for large k,
and

    |G'(delta)| <= ( |xi'| + k |xi| |rho'/rho| ) |rho(c)|^-k / |A| + |u'(c) - A| / |A| = O(k |rho0|^-k) < 1/2.

So G is a contraction with one fixed point c_k, and |c_k - c0 - eps_k| <= C1 k |eps_k|^2. Outside that disc but inside
a small fixed disc, |rho(c)| >= |rho0|^(1/2) forces any solution to have |delta| <= C |rho0|^(-k/2), hence
k |delta| -> 0, hence |delta| <= |eps_k| (1 + o(1)): there is no other solution. Now expand at the fixed point:

    xi(c)/xi0 = 1 + (xi'(c0)/xi0) delta + O(delta^2),
    (rho0/rho(c))^k = exp(-k sigma delta + O(k delta^2)) = 1 - k sigma delta + O(k^2 delta^2),
    (u(c) - A delta)/A = (u''(c0)/(2A)) delta^2 + O(delta^3).

Substituting delta = eps_k + O(k eps_k^2) gives the statement. All constants depend on xi only through R (Cauchy
estimates on a smaller disc). ∎

**Corollary A1 (how fast the scaling ratio converges).**

    (c_k - c0) / (c_{k+1} - c0) = rho0 [ 1 - sigma eps_k ( k - (k+1)/rho0 ) + tau eps_k (1 - 1/rho0) ] + O(k^2 eps_k^2).

The ratio tends to rho0 at the rate k |rho0|^-k, and no faster unless rho'(c0) = 0. In terms of the scale
r = |c_k - c0| and k = ln(1/r)/ln|rho0| + O(1): the relative error is |sigma| r ln(1/r)/ln|rho0| + O(r), which is
kappa r ln(1/r) with kappa = |rho'(c0)| / (|rho0| ln|rho0|).

**Corollary A2 (uniform on hyperbolic subsets, and the coordinate that removes the logarithm).** Let Lambda be a
compact hyperbolic subset of J_c0 with f(Lambda) inside Lambda that contains the cycle of alpha0 and is carried into
itself by the local inverse branch of f^p fixing alpha0. Example: the points of J_c0 whose orbit never enters a
fixed small disc about the critical point. Lambda moves holomorphically, h_c: Lambda -> Lambda_c, for c in a disc
V_Lambda. Put X_Lambda = union over j of rho0^j phi_c0(Lambda near alpha0), a closed subset of X with
rho0 X_Lambda = X_Lambda, and M_Lambda = { c : f_c^m(c) in Lambda_c }, the parameters whose critical orbit falls
into the moving set. Each w in X_Lambda is carried by the motion to

    xi_w(c) = rho(c)^j phi_c( h_c( psi_c0( rho0^-j w ) ) )    (any large j; the value does not depend on j),

which is holomorphic in c, bounded uniformly for w in the annulus 1 <= |w| <= |rho0|, and satisfies
xi_{rho0 w} = rho(c) xi_w. Near c0, M_Lambda minus c0 is exactly the set of solutions c_k(w) of
rho(c)^k u(c) = xi_w(c), so Theorem A applies with one constant for all of them:

    A rho0^k (c_k(w) - c0) = w [ 1 - k sigma w / (A rho0^k) ] + O_Lambda(|rho0|^-k),   uniformly in w.

So A rho0^k (M_Lambda - c0) converges to X_Lambda at the rate k |rho0|^-k, and after the change of coordinate
T_k(W) = W (1 + k sigma W / (A rho0^k)) at the rate |rho0|^-k. That change of coordinate is the "correction" of the
first version of this note (sampling at delta' exp(-k sigma delta')), and Theorem A is why it removed the
logarithm with no fitted constant and why the wrong sign doubled it.

## Theorem B: the whole set is not that close, and cannot be

**Lemma.** Every zero of psi_c0 is simple, and psi_c0 has zeros.
*Proof.* Write a zero as zeta0 = rho0^j w1 with w1 where psi_c0 is injective. Then
psi'(zeta0) rho0^j = (f^(pj))'(psi(w1)) psi'(w1), so psi'(zeta0) = 0 would put the critical point 0 on the orbit
from psi(w1) to psi(zeta0) = 0 and make 0 periodic, which it is not. Zeros exist because the backward orbit of 0
under f^p accumulates on alpha0. ∎

Let zeta0 be a zero of psi_c0, zeta(c) its continuation, and c_k the centres given by Theorem A for xi = zeta. Put
B = (f_c0^m)'(c0), which is not zero because the orbit of c0 does not meet the critical point.

**Theorem B.** Suppose **(H)**: -zeta0 is not in X (that is, the orbit of psi_c0(-zeta0) escapes; a finite check).
Then for every large k there are d parameters c'_k in the boundary of M_d, each a Misiurewicz parameter with
f_c^(2m+kp+1)(c) = alpha(c), such that with t = A rho0^k (c'_k - c_k),

    t^d = Theta_k (1 + O(|rho0|^(-k/d))),    Theta_k = -zeta0 / ( B psi_c0'(zeta0)^d rho0^k ),

and the rescaled points A rho0^k (c'_k - c0) stay at distance at least c |rho0|^(-k/d) from X, for some c > 0.
Consequently the Hausdorff distance between A rho0^k (M_d - c0) and X on a fixed compact annulus is at least
c |rho0|^(-k/d): at scale r it is of order r^(1/d) or worse, never r ln(1/r).

*Proof.* For c near c_k let W = rho(c)^k u(c) and s = psi_c(W) = f_c^(m+kp)(c), a point near the critical point. One
more step gives s^d + c, and for v near c0 the function u_c(v) = phi_c(f_c^m(v)) is holomorphic with
u_c(c + h) = u(c) + B_c(h) h, B_c0(0) = B. The critical orbit lands on alpha(c) exactly when u_c(s^d + c) = 0:

    s^d = -u(c) / B_c(s^d) = -rho(c)^-k W / B_c(s^d).

By the argument of Theorem A, c -> W is a conformal map from a neighbourhood of c_k onto a disc of fixed size
about zeta0, with derivative A rho0^k (1 + o(1)). Use t = W - zeta(c) as the unknown; then
s = psi_c'(zeta(c)) t (1 + O(t)), and the equation becomes t^d = Theta_k (1 + g_k(t)) with g_k holomorphic and
|g_k(t)| <= C (|t| + k |rho0|^-k). Rouché's theorem on the circle |t| = 2 |Theta_k|^(1/d) gives exactly d solutions,
t = Theta_k^(1/d) (1 + O(|Theta_k|^(1/d))). Their critical orbits are preperiodic, so they lie in the boundary of
M_d.

Distance to the model. For small t, zeta0 + t is in X exactly when psi_c0(zeta0 + t) is in J_c0, that is, when
Q(t) := u_c0(c0 + psi_c0(zeta0 + t)^d) is in X. Here Q(t) = B psi'(zeta0)^d t^d (1 + O(t)). At a solution t' we get
Q(t') = -zeta0 rho0^-k (1 + o(1)). By (H) and X = rho0 X, the distance from Q(t') to X is at least eta |rho0|^-k
with eta > 0. If zeta0 + t'' were in X with |t'' - t'| <= q |t'|, then
|Q(t') - Q(t'')| <= sup|Q'| q |t'| <= C q |t'|^d <= C' q |rho0|^-k, a contradiction once q is small. So the distance
from zeta0 + t' to X is at least q |t'|, of order |rho0|^(-k/d). ∎

Remarks.

- At c0 = -2 everything is explicit: psi(w) = 2 cosh(sqrt(w)), X is the ray (-inf, 0], the first zero is
  zeta0 = -pi^2/4, A = -8/3, B = -4, psi'(zeta0) = 2/pi, and (H) holds because pi^2/4 > 0. The theorem gives
  Misiurewicz parameters at c_k +- i (3 pi^2/64) 8^-k (1 + o(1)), off a model that is a straight ray. These are
  the tips of the short hairs that cross the antenna at each small copy.
- (H) was checked at the three points below. A variant always holds, and the proof goes through with it unchanged:
  **(H')** there are a zero zeta0 and a point eta0 of some X_Lambda with eta0 - zeta0 not in X. One then asks the
  critical orbit to land, after the return and k more turns, on the moving hyperbolic point eta(c), and gets
  Theta_k = (eta0 - zeta0) / (B psi'(zeta0)^d rho0^k). *Sketch of why (H') holds.* If it failed, then
  X - zeta would lie in X for every zero zeta (the X_Lambda are dense in X and X is closed), and by X = rho0 X also
  X - rho0^-j zeta for every j >= 0. The points rho0^-j zeta are dense in X. If X is not contained in a line
  through 0, these translations include arbitrarily short vectors in two independent directions, so X, which
  contains 0, would contain a sector with interior, and J_c0 has none. If X is contained in a line, J_c0 lies
  locally on an analytic arc, which for a Misiurewicz z^d + c means d = 2 and c0 = -2 (a classical fact about
  Julia sets on smooth curves, quoted from memory and not re-derived), where (H) holds as computed above. The
  last step is the part of this note that leans on a result we did not check line by line.
- We did not prove the matching upper bound, that the Hausdorff distance is O(r^(1/d)). Rivera-Letelier's theorem
  gives C r^alpha for some alpha > 0; Theorem B shows alpha <= 1/d under (H).
- Why the picture is this way: near a small copy at rescaled position zeta0 the first-return map of the critical
  orbit is t -> t + rho0^k B psi'(zeta0)^d t^d. Its fixed scale t ~ r^(1/(d-1)) is the small copy of M_d itself, and
  the scale t ~ r^(1/d), where the second term is of order one, is the d-th root of the model seen from zeta0:
  the embedded Julia set. The model X has a plain d-fold branch point there and nothing else.

## Checks (`rate/`, nothing fitted)

Every constant (rho0, sigma, A, xi0, tau, B, psi') is computed from its definition at 90 digits (120 for
`antenna.py`); parameters are found by Newton's method on the polynomial equation, started from the prediction.

**Theorem A** (`law.py`; marked point: the first zero of psi, so the c_k are centres).

| point | rho0 | sigma | k up to | one-term error / (k r), last | \|sigma\| | two-term error / (k r)^2 | coefficient of the logarithm, relative error |
|---|---|---|---|---|---|---|---|
| c = -2, d = 2 | 4 | -1/6 | 40 | 0.1678 | 0.1667 | 0.058 down to 0.045 | 4e-21 (and 1e-33 at k = 60, `antenna.py`) |
| c = i, d = 2 | 4 + 4i | 0.5 - 0.5i | 22 | 0.7133 | 0.7071 | 0.89 down to 0.78 | 3e-13 |
| cubic, c^2 = e^(2 pi i/3) - 1 | 4.5 + 2.598i | 0.2166 - 0.2732i | 30 | 0.3565 | 0.3486 | 0.28 down to 0.21 | 1.5e-18 |

"One-term error" is the relative error of Tan Lei's leading term; divided by k r it tends to |sigma|, as Corollary
A1 says. "Two-term error" is the relative error of Theorem A's prediction; it falls as (k r)^2 until it meets the
1e-26 accuracy to which tau was computed (finite differences). The last column tests the coefficient with no use of
tau: rho0^k D_k / E^2 is linear in k with slope -sigma (1 - 1/rho0), where
D_k = rho0^k (c_k - c0) - rho0^(k+1) (c_{k+1} - c0) and E = xi0 / A.

**Theorem B** (`decor.py`, `antenna.py`).

| point | (H): orbit of psi(-zeta0) | fitted exponent of the rescaled offset | 1/d | t^d rho0^k against Theta, last |
|---|---|---|---|---|
| c = -2 | escapes after 1 step | 0.50000 | 0.5 | 7e-10 at k = 30; Im c' 8^k = 0.462637706301 = 3 pi^2/64 |
| c = i | escapes after 2 steps | 0.50000 | 0.5 | 1.2e-7 at k = 18 |
| cubic | escapes after 1 step | 0.33333 | 0.3333 | 2.1e-6 at k = 24 |

The relative error of the prediction falls like r^(1/d), as the theorem's error term says.

## The 13 December measurement, and what it measured

The first version of this note measured, at 387 Misiurewicz points (every one with preperiod m >= 2 and
m + p <= 7 for d = 2, <= 6 for d = 3, <= 5 for d = 4, one per symmetry class), the share of picture energy that is
not self-similar between neighbouring turns, down to r = 1e-30. The picture is the Green's function divided by its
own scaling, G(c)/|delta|^gamma with gamma = p ln d / ln|rho0|, sampled in the band w = ln(c - c0), where the
zoom-and-twist by rho0 is a translation.

| degree | points | amplitude/r growth from r=1e-3 to the floor | slope left after the correction | slope with the wrong sign (predicted 2) | flat (<15%) after correction / Julia |
|---|---|---|---|---|---|
| 2 | 106 | 219% | 0.00 (IQR −0.003 to 0.009) | 2.04 (2.01 to 2.13) | 78% / 90% |
| 3 | 180 | 211% | 0.01 (−0.006 to 0.034) | 2.05 (2.01 to 2.13) | 67% / 64% |
| 4 | 101 | 216% | 0.01 (−0.010 to 0.077) | 2.03 (1.99 to 2.13) | 47% / 61% |

That is a statement about a smooth observable in mean square, not about Hausdorff distance, and both theorems are
consistent with it. Theorem A is why the leading term is kappa r ln(1/r) and why the correction removes it.
Theorem B's decorations are large in distance and small in energy. A heuristic count: around each small copy the
picture changes by about r^gamma on a disc of radius r^(1/d), which adds about r^(gamma + 1/d) to the
root-mean-square deviation. Since |rho0| <= d^(2p) for a connected Julia set (Pommerenke, Levin, Yoccoz), gamma >= 1/2, so for d = 2 this never
exceeds r. For d >= 3 it can, when gamma + 1/d < 1.

That heuristic makes a prediction about data already on disk (`rate/energy_check.py`, bar set before looking:
pooled Spearman over d = 3 and 4 between e = 1 - gamma - 1/d and the fitted exponent of amplitude/r above 0.4).
**The bar was missed: 0.11 pooled.** By degree: for d = 4, the 24 points with e > 0 grow by a median 43% after the
correction against 2% for the other 77, fitted exponent 0.022 against a predicted median 0.030, Spearman 0.40
(Julia control -0.01). For d = 3 only 15 points have e > 0 and the largest e is 0.016, too small to see in this
data (Spearman -0.10). So the heuristic is supported where it is large enough to detect and untested elsewhere. It
is not a theorem. It does explain the "Multibrot power law" that the distance-estimate picture showed and that
"What died" below called an artefact: with that picture the same decorations weigh r^(2/d), which is r^0.67 for
d = 3 and r^0.5 for d = 4.

Method details that still hold: the deep zoom is a perturbation about an exactly preperiodic reference orbit and
agrees with direct double precision to 0.01% at r >= 1e-8; each point's noise plateau sets its floor; and the same
split finds the map and the centre blind (rho or a power of rho at 75 of 79 points; the exact Misiurewicz point
among 121 nearby centres, 0.9% against 32% for the next best).

## What died, and why

- **"The same law in Hausdorff distance" (our conjecture of 13 and 15 December).** False by Theorem B. The earlier
  sentence that Rivera-Letelier's exponent "can be anything below 1" was wrong: it can be at most 1/d.
- **The first bar** (amplitude growth under 15% at 80% of points after the correction) failed with the
  distance-estimate picture, at 16%, and passed with the Green's function picture.
- **Fitting the coefficient by correlation** (Spearman 0.54 against kappa) was replaced by the parameter-free
  correction, and now by Theorem A's direct check to 13 to 30 digits.
- **"Multibrot sets converge like a power r^(1−β)"**, called an artefact of the distance-estimate picture on
  13 December. It has a real cause (the decorations), seen through a picture that weighs them more.
- **The pooled bar for the energy heuristic**, missed as reported above.
- **Earlier in this folder:** Möbius maps as a terrain basis (no gain over local bumps), and fitting group maps to a
  fractal (0 of 7).

## Prior art

Read on 13 and 15 December (three passes; sources read through a page reader, so quotations are as extracted).

- **Tan Lei, Commun. Math. Phys. 134 (1990).** The similarity as a limit in the Hausdorff-Chabauty distance
  (Theorem 5.1); no rate is stated. Inside the proof of Proposition 4.1 a bound of the form C n mu^n appears, used
  only to show that a term tends to zero. Section 6.1 describes the small copies (Eckmann and Epstein; Douady and
  Hubbard): positions shrink like 1/|rho|, diameters like 1/|rho|^2, with no error terms quoted.
- **Rivera-Letelier, Fund. Math. 170 (2001).** The similarity for Collet-Eckmann parameters with a rate
  C r^alpha, alpha > 0 not named. Theorem B bounds it: alpha <= 1/d at Misiurewicz points with (H).
- **Kawahira, arXiv 1907.13488, proof of Lemma 1.** The line log(lambda(c)^k / lambda0^k) = k O(c - c0), used to
  show a term vanishes. This is the mechanism of Theorem A.
- **Wolf Jung, "Renormalization and embedded Julia sets in the Mandelbrot set" (mndynamics.com/papers/embed.pdf).**
  In the proof of Theorem 3.3: rho_c^n = rho_a^n (1 + O(n rho_a^-n)), the same bound as an error term. Figure 8 and
  Proposition 4.3 ("asymptotics on multiple scales"): rho_a^(3n/2) (K - c) converges to a conformal copy of the
  square root of a Julia set, "slower on the second level". That is the r^(1/d) structure of Theorem B for d = 2.
- **Kawahira and Kisaka, arXiv 1804.00176** (and part II, arXiv 2510.01013); **Douady, Buff, Devaney and
  Sentenac**, "Baby Mandelbrot sets are born in cauliflowers". Quasiconformal copies of Julia sets in M around
  small copies: the decorations.
- **Eckmann and Epstein, Commun. Math. Phys. 101 (1985)**, scaling of the small copies near a Misiurewicz point
  (positions like rho^-n, sizes like rho^-2n). We could not open the paper (the publisher's page blocks automated
  readers), so we do not know what error terms it states. This is the one source still to read.
- **Dobbs, Graczyk and Mihalache, arXiv 2607.29326.** Dimension asymptotics near c = -2; a different quantity.

Not found anywhere: the coefficient sigma = rho'(c0)/rho0 of the logarithm, the two-term expansion with tau, the
uniform statement on hyperbolic subsets, the correcting coordinate T_k, the statement that the Hausdorff rate is at
most 1/d, or any measurement of a rate.

## What it is worth

The question we had drafted for a specialist was: is the rate known, and is r ln(1/r) with this constant written
down or folklore? Having done the work, our answer:

- The **bound** O(n rho^-n) for corresponding points is in print inside proofs (Tan Lei's own, then Kawahira,
  then Jung). The **sharp coefficient** is one more line for anyone who writes that proof, so it is folklore-level
  even if unwritten.
  Theorem A is correct, complete and elementary. It is not a research result in holomorphic dynamics on its own.
- The **Hausdorff statement** we had hoped for is false, and the reason (embedded Julia sets at the scale
  rho^(-3n/2)) is known. The explicit corollary, that the rate in Tan Lei's theorem is at most 1/d, with explicit
  Misiurewicz parameters at (3 pi^2/64) 8^-k above the antenna, is a clean remark we did not find stated.
- Together with the 387-point measurement this makes a short expository or experimental note (an arXiv math.DS
  note, a column, a MathOverflow answer), not a journal paper. The honest title is "the rate of convergence in Tan
  Lei's theorem: n rho^-n for marked points, rho^(-n/d) in Hausdorff distance".

Open, for anyone who continues: (1) prove (H) or its variant at every Misiurewicz point; (2) prove the upper bound
O(r^(1/d)) in Hausdorff distance; (3) read Eckmann and Epstein (1985) for its error terms; (4) prove or kill the
r^(gamma + 1/d) energy heuristic with a dedicated measurement at higher degree.

The split itself combines known ideas: the Reynolds operator, canonical coordinates, Fourier-Mellin, and discrete
scale invariance.
