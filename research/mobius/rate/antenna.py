"""c0 = -2, where everything is explicit: psi(w) = 2 cosh(sqrt(w)), X = (-inf, 0], rho(c) = 1 + sqrt(1 - 4c).

1. Centres c_k of the last-appearing windows (period k + 2):  c_k + 2 = eps_k [1 - k sigma eps_k + tau eps_k + ...],
   eps_k = (3 pi^2 / 32) 4^{-k}, sigma = rho'(-2)/rho(-2) = -1/6.  Slope test at 120 digits, nothing fitted:
   4^k D_k / E^2 is linear in k with slope -sigma (1 - 1/4) = 1/8, where D_k = 4^k (c_k+2) - 4^{k+1} (c_{k+1}+2).
2. Decorations: Misiurewicz parameters f_c^{k+3}(c) = beta(c) beside c_k, off the real axis, at
   Im c = +-(3 pi^2 / 64) 8^{-k} (1 + o(1)).  The limit model X is the real ray, so they are at rescaled distance
   (pi^2 / 8) 2^{-k} ~ r^{1/2} from it."""
import json
from mpmath import mp, mpf, mpc, pi, sqrt, nstr

mp.dps = 120


def newton(c, n, target=None):
    for _ in range(80):
        z = c; dz = mpf(1)
        for _ in range(n):
            dz = 2 * z * dz + 1; z = z * z + c
        if target is None:
            F, dF = z, dz
        else:
            b = (1 + sqrt(1 - 4 * c)) / 2
            F, dF = z - b, dz + 1 / sqrt(1 - 4 * c)
        s = F / dF; c -= s
        if abs(s) < mpf(10) ** (-110): break
    return c


E = 3 * pi ** 2 / 32
sigma = mpf(-1) / 6
rows = []; prev = None; prevD = None
for k in range(3, 61):
    c = newton(mpc(-2 + E * mpf(4) ** (-k)), k + 1)          # f_c^{k+1}(c) = 0
    d = c.real + 2
    row = {"k": k, "r": float(d)}
    if prev is not None:
        Dk = (prev * mpf(4) ** (k - 1) - d * mpf(4) ** k) * mpf(4) ** (k - 1) / E ** 2
        if prevD is not None:
            row["slope_minus_eighth"] = float(abs((Dk - prevD) - mpf(1) / 8))
        prevD = Dk
    prev = d
    cp = newton(c + 1j * (3 * pi ** 2 / 64) * mpf(8) ** (-k), k + 3, target=True)   # f_c^{k+3}(c) = beta(c)
    row["decor_im_times_8k"] = float(cp.imag * mpf(8) ** k)
    row["decor_rescaled"] = float(abs(cp - c) * mpf(8) / 3 * mpf(4) ** k)
    rows.append(row)
    if k % 6 == 0:
        print(f"k={k:2d} r={float(d):.2e}  |slope - 1/8| = {row.get('slope_minus_eighth', float('nan')):.1e}"
              f"   Im c' 8^k = {row['decor_im_times_8k']:.12f}  (3 pi^2/64 = {float(3 * pi ** 2 / 64):.12f})")
json.dump(rows, open("antenna.json", "w"))
