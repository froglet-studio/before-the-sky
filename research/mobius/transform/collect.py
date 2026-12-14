"""What collects affine maps the way a Mobius map collects conformal ones, and how the two sit against each other.

1. The 3 x 3 matrix of an affine map (and of any projective map) has three eigenvectors. For an affine map they are the
   fixed point and two directions (fixed points on the line at infinity). In coordinates along the eigenvectors the map
   is a shift: the log-log chart for a real pair, the sheared log-polar chart for a complex pair. Checked on random maps.
2. Every linear map is a conformal part followed by a squash, L z = M(A z), M(w) = w + mu conj(w): checked.
3. Generators (vector fields on the plane): Mobius has 6, the projective group 8. Gram matrix over the unit disc:
   what they share, what is orthogonal, what they span together, and whether the two together close into a group."""
import json, math, itertools
import numpy as np
rng = np.random.default_rng(7); out = {}

# ---------- 1. eigen charts ----------
def affine_matrix(L, t): M = np.eye(3); M[:2, :2] = L; M[:2, 2] = t; return M
errs_real, errs_cplx, errs_proj = [], [], []
for trial in range(2000):
    L = rng.normal(size=(2, 2)) * 0.5; t = rng.normal(size=2); M = affine_matrix(L, t); w, V = np.linalg.eig(M)
    i1 = int(np.argmin(abs(w - 1))); q = (V[:2, i1] / V[2, i1]).real   # the eigenvector of eigenvalue 1 is the fixed point
    rest = [i for i in range(3) if i != i1]; lam = w[rest]; E = V[:2, rest]   # the other two lie on the line at infinity: directions
    assert abs(V[2, rest]).max() < 1e-9 * abs(V[:, rest]).max() + 1e-12
    z = rng.normal(size=2); fz = L @ z + t
    if abs(lam.imag).max() < 1e-12:
        E = E.real; u = np.linalg.solve(E, z - q); fu = np.linalg.solve(E, fz - q)
        errs_real.append(abs(np.log(abs(fu)) - np.log(abs(u)) - np.log(abs(lam.real))).max())   # a shift in (ln|u|, ln|v|)
    else:
        e = E[:, 0]; c = np.linalg.solve(np.c_[e.real, e.imag], z - q); fc = np.linalg.solve(np.c_[e.real, e.imag], fz - q)   # sheared frame: the map is a zoom-and-turn
        zc = complex(c[0], -c[1]); fzc = complex(fc[0], -fc[1]); errs_cplx.append(abs(fzc / zc - lam[0]))
for trial in range(2000):   # a projective map with three real fixed points: chart = logs of ratios of the eigen coordinates
    V = rng.normal(size=(3, 3)); lam = rng.uniform(0.2, 2.0, 3) * rng.choice([-1, 1], 3); M = V @ np.diag(lam) @ np.linalg.inv(V)
    x = np.r_[rng.normal(size=2), 1.0]; y = M @ x; cx = np.linalg.solve(V, x); cy = np.linalg.solve(V, y)
    errs_proj.append(abs(np.log(abs(cy[:2] / cy[2])) - np.log(abs(cx[:2] / cx[2])) - np.log(abs(lam[:2] / lam[2]))).max())
out["charts"] = dict(real_pair=dict(n=len(errs_real), worst=float(max(errs_real))), complex_pair=dict(n=len(errs_cplx), worst=float(max(errs_cplx))), projective=dict(n=len(errs_proj), worst=float(max(errs_proj))))

# ---------- 2. conformal part and squash ----------
e2 = []
for trial in range(2000):
    L = rng.normal(size=(2, 2)); A = complex(L[0, 0] + L[1, 1], L[1, 0] - L[0, 1]) / 2; B = complex(L[0, 0] - L[1, 1], L[1, 0] + L[0, 1]) / 2
    z = complex(*rng.normal(size=2)); Lz = complex(*(L @ [z.real, z.imag])); mu = B / np.conj(A); w = A * z
    s = np.linalg.svd(L, compute_uv=False); e2.append(max(abs(Lz - (A * z + B * np.conj(z))), abs(Lz - (w + mu * np.conj(w))), abs(abs(mu) - (s[0] - s[1]) / (s[0] + s[1])) if abs(A) > abs(B) else 0.0,
                                                       abs((abs(A) ** 2 + abs(B) ** 2) * 2 - (L ** 2).sum())))   # |A|^2 + |B|^2 = half the squared size of L: the two parts are orthogonal
out["squash"] = dict(n=len(e2), worst=float(max(e2)))

# ---------- 3. generators ----------
# a polynomial vector field is {(a, b): c}: v = sum c z^a conj(z)^b
def add(*fs):
    o = {}
    for f in fs:
        for k, c in f.items(): o[k] = o.get(k, 0) + c
    return {k: c for k, c in o.items() if abs(c) > 1e-12}
def scale(f, s): return {k: c * s for k, c in f.items()}
def conj(f): return {(b, a): np.conj(c) for (a, b), c in f.items()}
def mul(f, g):
    o = {}
    for (a, b), c in f.items():
        for (p, q), d in g.items(): o[(a + p, b + q)] = o.get((a + p, b + q), 0) + c * d
    return o
def dz(f): return {(a - 1, b): c * a for (a, b), c in f.items() if a > 0}
def dzb(f): return {(a, b - 1): c * b for (a, b), c in f.items() if b > 0}
def bracket(v, w): return add(mul(v, dz(w)), mul(conj(v), dzb(w)), scale(mul(w, dz(v)), -1), scale(mul(conj(w), dzb(v)), -1))   # [v, w] = (v.grad) w - (w.grad) v
def inner(f, g):   # real L2 inner product over the unit disc, divided by pi
    s = 0
    for (a, b), c in f.items():
        for (p, q), d in g.items():
            if a + q == b + p: s += (c * np.conj(d)).real * 2 / (a + b + p + q + 2)
    return s
Z = lambda a, b, c=1: {(a, b): c}
mob = {"translate x": Z(0, 0), "translate y": Z(0, 0, 1j), "zoom": Z(1, 0), "turn": Z(1, 0, 1j), "inversion x": Z(2, 0), "inversion y": Z(2, 0, 1j)}
proj = {"translate x": Z(0, 0), "translate y": Z(0, 0, 1j), "zoom": Z(1, 0), "turn": Z(1, 0, 1j), "squash +": Z(0, 1), "squash x": Z(0, 1, 1j),
        "perspective x": add(Z(2, 0, 0.5), Z(1, 1, 0.5)), "perspective y": add(Z(2, 0, -0.5j), Z(1, 1, 0.5j))}   # v = z Re(conj(a) z), a = 1 and a = i
anti = {"anti-inversion x": Z(0, 2), "anti-inversion y": Z(0, 2, 1j)}
def rank(fs, tol=1e-9):
    G = np.array([[inner(f, g) for g in fs] for f in fs]); return int((np.linalg.eigvalsh(G) > tol).sum())
def cos(f, g): return inner(f, g) / math.sqrt(inner(f, f) * inner(g, g))
M = list(mob.values()); P = list(proj.values()); out["ranks"] = dict(mobius=rank(M), projective=rank(P), together=rank(M + P), shared=rank(M) + rank(P) - rank(M + P), with_anti_mobius=rank(M + P + list(anti.values())),
                                                                      all_fields_to_second_order=12)
only_m = {k: mob[k] for k in ("inversion x", "inversion y")}; only_p = {k: proj[k] for k in ("squash +", "squash x", "perspective x", "perspective y")}
out["cosines"] = {f"{a} | {b}": round(cos(f, g), 4) for a, f in only_m.items() for b, g in only_p.items()}
out["squash_against_conformal"] = float(max(abs(cos(f, Z(n, 0, c))) for f in (proj["squash +"], proj["squash x"]) for n in range(6) for c in (1, 1j)))   # squash against every conformal field z^n
# the perspective field split into its Mobius half and the rest
px = proj["perspective x"]; half = Z(2, 0, 0.5); rest = add(px, scale(half, -1)); out["perspective_split"] = dict(share_that_is_inversion=round(inner(half, half) / inner(px, px), 4), rest_against_inversion=round(cos(rest, half), 6),
                                                                                                              rest_is="z conj(z) / 2", rest_against_translation=round(cos(rest, Z(0, 0)), 4))
# do the two together close into a finite group? Take brackets and count the dimension, degree by degree
def closure(gens, maxdeg, rounds=4):
    fs = list(gens); dims = []
    for _ in range(rounds):
        new = [bracket(f, g) for f, g in itertools.combinations(fs, 2)]; new = [f for f in new if f and max(a + b for a, b in f) <= maxdeg]
        basis = []
        for f in fs + new:
            if rank(basis + [f]) > len(basis): basis.append(f)
        fs = basis; dims.append(len(fs))
    return dims
out["closure"] = {"mobius alone": closure(M, 6)[-1], "projective alone": closure(P, 6)[-1], "both, fields up to degree 3": closure(M + P, 3)[-1], "both, up to degree 4": closure(M + P, 4)[-1], "both, up to degree 5": closure(M + P, 5)[-1],
                  "all fields up to degree 3, 4, 5": [2 * sum(d + 1 for d in range(D + 1)) for D in (3, 4, 5)]}
json.dump(out, open("collect.json", "w"), indent=1); print(json.dumps(out, indent=1))
