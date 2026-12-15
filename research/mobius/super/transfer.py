"""Is there one super transform? Part 2: one operator for a whole set of maps of mixed classes.

T takes a picture to the union of its copies: T rho = sum p_i (rho carried by map i). It is linear whatever classes the maps are, and affine maps
send polynomials of degree n to degree n, so on the orthonormal polynomials of the square it is block triangular and its eigenvalues come straight
from the maps: degree n gives the eigenvalues of sum p_i Sym^n(L_i). Coefficients of a picture on its eigenvectors, c:
  the fractal:   c = 0 on every eigenvector but the first (T rho = rho)
  anything else: c_k is multiplied by lambda_k at each application of the maps.
Checked: calibration on the four quarters of a square (eigenvalues 2^-n, n + 1 times: Bernoulli polynomials); the fractal as a single peak against an
edited fractal, a wrong map set and a non-fractal; the decay rates; and whether going back from the coefficients is well conditioned."""
import json, math
import numpy as np
from numpy.polynomial import legendre as Lg
out = {}
def index(D): return [(a, n - a) for n in range(D + 1) for a in range(n, -1, -1)]
def feval(x, y, D):
    Vx = Lg.legvander(x, D) * np.sqrt(2 * np.arange(D + 1) + 1); Vy = Lg.legvander(y, D) * np.sqrt(2 * np.arange(D + 1) + 1)
    return np.stack([Vx[:, a] * Vy[:, b] for a, b in index(D)], 1)
def koopman(maps, p, D):
    """K[a, b] = <phi_a, K phi_b> on the square, K f = sum p_i f(g_i x); exact by Gauss-Legendre quadrature."""
    n = D + 2; t, w = Lg.leggauss(n); X, Y = np.meshgrid(t, t); W = np.outer(w, w).ravel() / 4; X = X.ravel(); Y = Y.ravel(); Phi = feval(X, Y, D); KP = 0
    for (L, s), pi in zip(maps, p): KP = KP + pi * feval(L[0, 0] * X + L[0, 1] * Y + s[0], L[1, 0] * X + L[1, 1] * Y + s[1], D)
    return Phi.T @ (W[:, None] * KP)
def chaos(maps, p, n, seed, start=None, steps=60):
    rng = np.random.default_rng(seed); z = rng.uniform(-0.5, 0.5, (n, 2)) if start is None else start.copy(); Ls = np.array([m[0] for m in maps]); ts = np.array([m[1] for m in maps])
    for _ in range(steps):
        i = rng.choice(len(maps), n, p=p); z = np.einsum("nij,nj->ni", Ls[i], z) + ts[i]
    return z
def fit_square(maps, p, margin=1.25):
    z = chaos(maps, p, 200000, 0); c = (z.max(0) + z.min(0)) / 2; h = (z.max(0) - z.min(0)).max() / 2 * margin
    return [(L, (L @ c + s - c) / h) for L, s in maps]
def coeffs(z, D): return sum(feval(z[i:i + 250000, 0], z[i:i + 250000, 1], D).sum(0) for i in range(0, len(z), 250000)) / len(z)   # the mean of each basis polynomial over the picture
def degrees(K, D):
    idx = index(D); deg = np.array([a + b for a, b in idx]); lam = {}
    for n in range(D + 1): sel = deg == n; lam[n] = np.linalg.eigvals(K[np.ix_(sel, sel)])
    return lam
def eigen(K, D):
    w, V = np.linalg.eig(K.T); V = V / np.linalg.norm(V, axis=0); lam = degrees(K, D); dg = np.array([min(lam, key=lambda n: np.abs(lam[n] - x).min()) for x in w]); o = np.lexsort((-np.abs(w), dg))
    return w[o], V[:, o], dg[o]
R = lambda t: np.array([[math.cos(t), -math.sin(t)], [math.sin(t), math.cos(t)]])
# ---------- calibration: the four quarters of the square ----------
quart = [(np.eye(2) / 2, np.array([a, b])) for a in (-0.5, 0.5) for b in (-0.5, 0.5)]; K = koopman(quart, [0.25] * 4, 8); lam = degrees(K, 8)
out["calibration"] = dict(worst_eigenvalue_error=float(max(np.abs(lam[n] - 2.0 ** -n).max() for n in lam)), multiplicities_ok=all(len(lam[n]) == n + 1 for n in lam),
                          bernoulli=float(np.abs(K @ np.linalg.lstsq(feval(*np.random.default_rng(0).uniform(-1, 1, (2, 400)), 8), (lambda x: ((x + 1) / 2) ** 2 - (x + 1) / 2 + 1 / 6)(np.random.default_rng(0).uniform(-1, 1, (2, 400))[0]), rcond=None)[0]
                                                 - 0.25 * np.linalg.lstsq(feval(*np.random.default_rng(0).uniform(-1, 1, (2, 400)), 8), (lambda x: ((x + 1) / 2) ** 2 - (x + 1) / 2 + 1 / 6)(np.random.default_rng(0).uniform(-1, 1, (2, 400))[0]), rcond=None)[0]).max()))
# ---------- two map sets of mixed classes ----------
FERN = [(0.85, 0.04, -0.04, 0.85, 0.0, 1.6, 0.85), (0.2, -0.26, 0.23, 0.22, 0.0, 1.6, 0.07), (-0.15, 0.28, 0.26, 0.24, 0.0, 0.44, 0.07), (0.0, 0.0, 0.0, 0.16, 0.0, 0.0, 0.01)]
SETS = {"Barnsley fern": ([(np.array([[a, b], [c, d]]), np.array([e, f])) for a, b, c, d, e, f, _ in FERN], [m[6] for m in FERN],
                          ["zoom and turn (angles kept)", "slight squash", "mirror and squash", "flat (onto a line)"]),
        "One map of each class": ([(0.5 * R(0.5), np.array([-0.5, -0.4])), (0.45 * R(2.0) @ np.diag([1.0, -1.0]), np.array([0.5, -0.3])), (R(0.4) @ np.diag([0.62, 0.3]) @ R(-0.4), np.array([0.1, 0.5])),
                                   (np.array([[0.4, 0.3], [0.0, 0.4]]), np.array([-0.3, 0.3]))], [0.25] * 4, ["zoom and turn (angles kept)", "mirror, zoom and turn", "squash (areas scaled, angles not kept)", "shear and zoom (neither)"])}
D = 6; N = 2000000
import base64, io
from PIL import Image
def hist(z, n=220):
    H = np.histogram2d(-z[:, 1], z[:, 0], n, [[-1, 1], [-1, 1]])[0]; H = (H / H.max()) ** 0.35; b = io.BytesIO(); Image.fromarray((255 * H).astype(np.uint8)).save(b, "PNG", optimize=True); return base64.b64encode(b.getvalue()).decode()
def by_degree(c, dg): return [float(np.sqrt(np.mean(np.abs(c[dg == n]) ** 2))) for n in range(1, D + 1)]
for name, (maps0, p, kinds) in SETS.items():
    maps = fit_square(maps0, p); K = koopman(maps, p, D); w, V, dg = eigen(K, D); Vi = np.linalg.inv(V); Vi = Vi / np.linalg.norm(Vi, axis=1)[:, None]; res = dict(kinds=kinds, weights=p)   # rows of Vi: the eigen-polynomials, each of unit size on the square
    # eigenvalues against the closed form at degree 1: the eigenvalues of the mean linear part
    mean_lin = np.linalg.eigvals(sum(pi * L for (L, s), pi in zip(maps, p))); res["degree1_formula_error"] = float(max(np.abs(w[dg == 1] - x).min() for x in mean_lin))
    res["eigenvalues"] = {int(n): sorted([float(abs(x)) for x in w[dg == n]], reverse=True) for n in range(D + 1)}
    F = chaos(maps, p, N, 1); F2 = chaos(maps, p, N, 2); rng = np.random.default_rng(5)
    cF = Vi @ coeffs(F, D); cF2 = Vi @ coeffs(F2, D); res["eigenvector_1_is_the_fractal"] = float(abs(np.vdot(V[:, 0], coeffs(F, D))) / np.linalg.norm(coeffs(F, D)))
    noise = np.abs(cF - cF2) / math.sqrt(2) + 1e-12
    # an edited fractal: 10% of the mass moved into one disc
    th = rng.uniform(0, 2 * np.pi, N // 10); rr = 0.1 * np.sqrt(rng.random(N // 10)); E = np.r_[F[: N - N // 10], np.c_[0.55 + rr * np.cos(th), -0.55 + rr * np.sin(th)]]
    wrong = [(L + rng.normal(0, 0.03, (2, 2)), s) for L, s in maps]; Wp = chaos(wrong, p, N, 3); U = rng.uniform(-0.8, 0.8, (N, 2))
    pics = {"the fractal": cF, "edited: 10% of it moved into one disc": Vi @ coeffs(E, D), "fractal of maps 3% off": Vi @ coeffs(Wp, D), "not a fractal (a square)": Vi @ coeffs(U, D)}
    res["noise_floor"] = by_degree((cF - cF2) / math.sqrt(2), dg); res["spectrum"] = {k: by_degree(c, dg) for k, c in pics.items()}; res["first"] = {k: float(abs(c[0])) for k, c in pics.items()}
    # decay: apply the maps to the square, step by step
    z = U; cs = [Vi @ coeffs(z, D)]
    for step in range(6):
        i = rng.choice(len(maps), N, p=p); Ls = np.array([m[0] for m in maps]); ts = np.array([m[1] for m in maps]); z = np.einsum("nij,nj->ni", Ls[i], z) + ts[i]; cs.append(Vi @ coeffs(z, D))
    cs = np.array(cs); rows = []
    for k in np.nonzero((dg >= 1) & (dg <= 2))[0]:
        if abs(cs[0, k]) > 100 * noise[k]: rows.append(dict(degree=int(dg[k]), predicted=[float(w[k].real), float(w[k].imag)], measured=[float((cs[1, k] / cs[0, k]).real), float((cs[1, k] / cs[0, k]).imag)], error=float(abs(cs[1, k] / cs[0, k] - w[k]) / abs(w[k]))))
    res["decay"] = rows; res["decay_worst"] = max(r["error"] for r in rows) if rows else None
    res["distance_by_step"] = [float(np.linalg.norm(c[1:])) for c in cs]
    # going back: how well conditioned is the eigenbasis?
    res["condition"] = {}
    for DD in (4, 8, 12, 16):
        Kd = koopman(maps, p, DD); wd, Vd = np.linalg.eig(Kd.T); Vd = Vd / np.linalg.norm(Vd, axis=0); res["condition"][DD] = float(np.linalg.cond(Vd))
    res["figs"] = {k: hist(z) for k, z in (("the fractal", F), ("edited", E), ("maps 3% off", Wp))}
    out[name] = res
Kq = {DD: float(np.linalg.cond((lambda V: V / np.linalg.norm(V, axis=0))(np.linalg.eig(koopman(quart, [0.25] * 4, DD).T)[1]))) for DD in (4, 8, 12, 16)}; out["calibration"]["condition"] = Kq
json.dump(out, open("transfer.json", "w"), indent=1); print({k: v.get("decay_worst") for k, v in out.items()})
