"""Two-term law for marked parameters at a Misiurewicz point of z^d + c, checked at high precision.

Setting. c0 is Misiurewicz: a(c) = f_c^m(c) lands at c = c0 on a repelling cycle point alpha0 of period p, multiplier rho0.
alpha(c), rho(c): the continued cycle point and multiplier.  psi_c: the Poincare (inverse Koenigs) function,
psi_c(0) = alpha(c), psi_c'(0) = 1, f_c^p(psi_c(w)) = psi_c(rho(c) w).  u(c): psi_c(u(c)) = a(c), u(c0) = 0, A = u'(c0).
A marked point is a holomorphic xi(c) with psi_c(xi(c)) = z(c), z a holomorphically moving point (here z = 0, the
critical point, so the parameters are centres; or z = alpha, xi = 0 at the second level).

Theorem A.  The equation rho(c)^k u(c) = xi(c) has one solution c_k near c0 + eps_k, eps_k = xi0 / (A rho0^k), and
    c_k - c0 = eps_k [ 1 - k sigma eps_k + tau eps_k + O(k^2 eps_k^2) ],
    sigma = rho'(c0) / rho0,   tau = xi'(c0)/xi0 - u''(c0) / (2 A).
Every constant below is computed from its definition; nothing is fitted.
"""
import sys, json
from mpmath import mp, mpf, mpc, pi, sqrt, exp, log, nstr, fabs, findroot

mp.dps = 90


class Mis:
    def __init__(self, d, c0, m, p):
        self.d, self.m, self.p = d, m, p
        self.c0 = mpc(c0)
        # polish c0: f^{m+p}(c) = f^m(c)
        for _ in range(200):
            F, dF = self._pre(self.c0)
            s = F / dF
            self.c0 -= s
            if abs(s) < mpf(10) ** (-mp.dps + 8): break
        self.alpha0 = self.it(self.c0, self.c0, m)
        self.rho0 = self.rho(self.c0)

    def it(self, c, z, n):
        for _ in range(n): z = z ** self.d + c
        return z

    def _pre(self, c):
        z = c; dz = mpf(1); za = None
        for j in range(self.m + self.p):
            if j == self.m: za, dza = z, dz
            dz = self.d * z ** (self.d - 1) * dz + 1; z = z ** self.d + c
        return z - za, dz - dza

    def alpha(self, c):
        """the cycle point continued from alpha0 (Newton on f_c^p(z) = z)"""
        z = self.alpha0 if c == self.c0 else self.it(c, c, self.m)
        for _ in range(200):
            w = z; dw = mpf(1)
            for _ in range(self.p):
                dw = self.d * w ** (self.d - 1) * dw; w = w ** self.d + c
            s = (w - z) / (dw - 1); z -= s
            if abs(s) < mpf(10) ** (-mp.dps + 8): break
        return z

    def rho(self, c):
        z = self.alpha(c) if hasattr(self, "alpha0") else self.it(c, c, self.m)
        r = mpf(1)
        for _ in range(self.p):
            r *= self.d * z ** (self.d - 1); z = z ** self.d + c
        return r

    def psi(self, c, w, deriv=False):
        al, rh = self.alpha(c), self.rho(c)
        N = int(mp.dps * 0.5 * 2.302585 / float(log(abs(self.rho0)))) + 2
        s = rh ** (-N)
        z = al + w * s; dz = s
        for _ in range(self.p * N):
            dz = self.d * z ** (self.d - 1) * dz; z = z ** self.d + c
        return (z, dz) if deriv else z

    def solve_psi(self, c, target, w):
        for _ in range(200):
            z, dz = self.psi(c, w, True)
            s = (z - target) / dz; w -= s
            if abs(s) < mpf(10) ** (-mp.dps // 2 + 6) * max(1, abs(w)): break
        return w

    def u(self, c):
        a = self.it(c, c, self.m)
        return self.solve_psi(c, a, a - self.alpha(c))

    def diff(self, f, h=mpf(10) ** -12):
        c0 = self.c0
        fp, fm, f0 = f(c0 + h), f(c0 - h), f(c0)
        return f0, (fp - fm) / (2 * h), (fp - 2 * f0 + fm) / h ** 2

    def centre(self, k, guess, extra=0, target=None):
        """parameter with f_c^{m + k p + extra}(c) = target(c) (default 0: a centre), by Newton from guess"""
        c = mpc(guess); n = self.m + k * self.p + extra
        for _ in range(100):
            z = c; dz = mpf(1)
            for _ in range(n):
                dz = self.d * z ** (self.d - 1) * dz + 1; z = z ** self.d + c
            if target is None:
                F, dF = z, dz
            else:
                h = mpf(10) ** -(mp.dps // 3)
                F = z - target(c)
                dF = dz - (target(c + h) - target(c - h)) / (2 * h)
            s = F / dF; c -= s
            if abs(s) < mpf(10) ** (-mp.dps + 10) * abs(c - self.c0): break
        return c


def first_zero(M):
    """the zero of psi_{c0} of smallest modulus found from a coarse scan"""
    import mpmath
    best = None
    R = float(abs(M.rho0))
    old = mp.dps; mp.dps = 30
    cands = []
    for r in [0.3 * R ** (j / 6.0) for j in range(0, 19)]:
        for a in range(24):
            w = mpc(r * mpmath.cos(2 * pi * a / 24), r * mpmath.sin(2 * pi * a / 24))
            try:
                for _ in range(40):
                    z, dz = M.psi(M.c0, w, True)
                    s = z / dz; w -= s
                    if abs(s) < mpf(10) ** -12: break
                if abs(M.psi(M.c0, w)) < mpf(10) ** -8 and abs(w) < 40 * R ** 3:
                    cands.append(w)
            except Exception:
                pass
    mp.dps = old
    cands.sort(key=lambda w: abs(w))
    return M.solve_psi(M.c0, 0, cands[0])


def run(name, d, c0, m, p, kmax):
    M = Mis(d, c0, m, p)
    out = {"name": name, "d": d, "m": m, "p": p}
    rho0 = M.rho0
    _, rp, _ = M.diff(M.rho)
    sigma = rp / rho0
    _, A, u2 = M.diff(M.u)
    xi0 = first_zero(M)
    xi = lambda c: M.solve_psi(c, 0, xi0)
    _, xip, _ = M.diff(xi)
    tau = xip / xi0 - u2 / (2 * A)
    E = xi0 / A
    print(f"\n== {name}: d={d} c0={nstr(M.c0, 20)} m={m} p={p}")
    print("   rho0 =", nstr(rho0, 20), " sigma =", nstr(sigma, 20), " A =", nstr(A, 15))
    print("   xi0 =", nstr(xi0, 20), " tau =", nstr(tau, 15), "  psi'(xi0) =", nstr(M.psi(M.c0, xi0, True)[1], 12))
    out.update(c0=[float(M.c0.real), float(M.c0.imag)], rho0=[float(rho0.real), float(rho0.imag)],
               sigma=[float(sigma.real), float(sigma.imag)], tau=[float(tau.real), float(tau.imag)],
               E=[float(E.real), float(E.imag)], rows=[])
    prevD = None; prev = None
    for k in range(2, kmax + 1):
        eps = E * rho0 ** (-k)
        pred2 = eps * (1 - k * sigma * eps + tau * eps)
        c = M.centre(k, M.c0 + pred2)
        dlt = c - M.c0
        e1 = abs(dlt / eps - 1)                      # error of the one-term (Tan Lei) prediction
        e2 = abs(dlt / pred2 - 1)                    # error of the two-term prediction
        slope = None
        if prev is not None:
            Dk = (prev[1] * rho0 ** prev[0] - dlt * rho0 ** k) * rho0 ** prev[0] / E ** 2
            if prevD is not None: slope = Dk - prevD
            prevD = Dk
        prev = (k, dlt)
        row = dict(k=k, r=float(abs(dlt)), one=float(e1), two=float(e2),
                   one_over_kr=float(e1 / (k * abs(eps))), two_over_k2r2=float(e2 / (k * k * abs(eps) ** 2)))
        if slope is not None:
            target = -sigma * (1 - 1 / rho0)
            row["slope_err"] = float(abs(slope - target) / abs(target))
        out["rows"].append(row)
        if k % 4 == 0 or k == kmax:
            print(f"   k={k:3d} r={float(abs(dlt)):.2e}  one-term err {float(e1):.2e} (/(k r) = {row['one_over_kr']:.4f})"
                  f"  two-term err {float(e2):.2e} (/(k r)^2 = {row['two_over_k2r2']:.3f})"
                  + (f"  slope rel err {row['slope_err']:.1e}" if slope is not None else ""))
    out["predicted_one_over_kr"] = float(abs(sigma * A / xi0 * xi0 / A))  # |sigma| (the limit of one/(k eps))
    return M, out, dict(xi0=xi0, A=A, sigma=sigma, tau=tau, E=E)


if __name__ == "__main__":
    import mpmath
    w3 = mpmath.exp(2j * pi / 3)
    cases = [("c = -2 (tip of the antenna)", 2, -2, 1, 1, 40),
             ("c = i", 2, 1j, 1, 2, 22),
             ("cubic, c^2 = e^{2 pi i/3} - 1", 3, mpmath.sqrt(w3 - 1), 1, 1, 30)]
    res = []
    for cs in cases:
        M, out, _ = run(*cs)
        res.append(out)
    json.dump(res, open("law.json", "w"))
