"""Theorem B, checked: around the centre c_k (rescaled position xi0) there are Misiurewicz parameters at rescaled
distance |t_k| ~ |rho0|^{-k/d}:   t_k^d = -xi0 / (B psi'(xi0)^d rho0^k),  B = (f_{c0}^m)'(c0).
They are parameters whose critical orbit returns close to the critical point after k turns and then lands exactly on
the cycle: f_c^{2m + kp + 1}(c) = alpha(c).  The limit model X has no point there when -xi0 is not in X."""
import json, mpmath
from mpmath import mp, mpf, mpc, pi, nstr, log
import law

mp.dps = 90


def escapes(M, z, nmax=400):
    for n in range(nmax):
        z = z ** M.d + M.c0
        if abs(z) > 100: return n
    return None


def run(name, d, c0, m, p, kmax):
    M, out, K = law.run(name, d, c0, m, p, 6)
    xi0, A, E = K["xi0"], K["A"], K["E"]
    rho0 = M.rho0
    # B = (f^m)'(c0)
    z = M.c0; B = mpf(1)
    for _ in range(m):
        B *= d * z ** (d - 1); z = z ** d + M.c0
    psi_p = M.psi(M.c0, xi0, True)[1]
    target = -xi0 / (B * psi_p ** d)                    # predicted limit of t^d rho0^k
    esc = escapes(M, M.psi(M.c0, -xi0))
    print(f"   B = {nstr(B, 12)}  predicted t^d rho0^k -> {nstr(target, 15)}   psi(-xi0) escapes after {esc} steps"
          f" (so -xi0 is {'not ' if esc is not None else ''}in X)")
    rows = []
    for k in range(6, kmax + 1, 2):
        eps = E * rho0 ** (-k)
        ck = M.centre(k, M.c0 + eps * (1 - k * K["sigma"] * eps + K["tau"] * eps))
        t = (target * rho0 ** (-k)) ** (mpf(1) / d)
        best = None
        for j in range(d):
            tj = t * mpmath.exp(2j * pi * j / d)
            guess = ck + tj / (A * rho0 ** k)
            cp = M.centre(k, guess, extra=m + 1, target=M.alpha)
            T = (cp - ck) * A * rho0 ** k
            ratio = T ** d * rho0 ** k / target
            if best is None or abs(ratio - 1) < abs(best[1] - 1): best = (T, ratio, cp)
        T, ratio, cp = best
        r = abs(ck - M.c0)
        rows.append(dict(k=k, r=float(r), offset=float(abs(cp - ck)), rescaled=float(abs(T)),
                         ratio_err=float(abs(ratio - 1)),
                         exponent=float(log(abs(T)) / log(r))))
        print(f"   k={k:3d} r={float(r):.2e}  |c'-c_k| = {float(abs(cp-ck)):.3e}  rescaled offset |T| = {float(abs(T)):.3e}"
              f"  T^d rho0^k / predicted - 1 = {float(abs(ratio-1)):.1e}")
    # exponent from the last two rows
    import math
    a, b = rows[-3], rows[-1]
    expo = math.log(b["rescaled"] / a["rescaled"]) / math.log(b["r"] / a["r"])
    print(f"   rescaled offset ~ r^{expo:.5f}   (1/d = {1/d:.5f})")
    return dict(name=name, d=d, target=[float(target.real), float(target.imag)], minus_xi0_in_X=esc is None,
                exponent=expo, rows=rows)


if __name__ == "__main__":
    w3 = mpmath.exp(2j * pi / 3)
    res = [run("c = -2", 2, -2, 1, 1, 30), run("c = i", 2, 1j, 1, 2, 18),
           run("cubic", 3, mpmath.sqrt(w3 - 1), 1, 1, 24)]
    json.dump(res, open("decor.json", "w"))
