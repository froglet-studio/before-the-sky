"""Is there one super transform? Part 1: the motions sorted into four classes, which of them share eigenvectors, and which sets close into one finite group.

1. Ten motions of the plane (what Mobius and projective maps span together), sorted by what each keeps: lengths and angles; angles only; areas only;
   neither. Checked from the fields themselves (conformal: d v / d conj(z) = 0; area: divergence = 0). Gram matrix over the unit disc.
2. Two motions share eigenvectors exactly when they commute. The bracket table, and the commuting pairs: each pair is a chart in which both are
   shifts, and Fourier in that chart is a complete, reversible basis.
3. Closure. As operators on pictures a motion a d/dx + b d/dy is the phase-space function a p + b q, and the Fourier transform is a quarter turn of
   the oscillator (x^2 + y^2 + p^2 + q^2) / 2. Poisson brackets, dimension round by round."""
import json, math, itertools
import numpy as np
out = {}
# ---------- vector fields as {(a, b): c}: v = sum c z^a conj(z)^b ----------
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
def bracket(v, w): return add(mul(v, dz(w)), mul(conj(v), dzb(w)), scale(mul(w, dz(v)), -1), scale(mul(conj(w), dzb(v)), -1))
def inner(f, g):
    s = 0
    for (a, b), c in f.items():
        for (p, q), d in g.items():
            if a + q == b + p: s += (c * np.conj(d)).real * 2 / (a + b + p + q + 2)
    return s
def cos(f, g): return inner(f, g) / math.sqrt(inner(f, f) * inner(g, g))
Z = lambda a, b, c=1: {(a, b): c}
G = {"shift x": Z(0, 0), "shift y": Z(0, 0, 1j), "turn": Z(1, 0, 1j), "zoom": Z(1, 0), "inversion x": Z(2, 0), "inversion y": Z(2, 0, 1j), "squash +": Z(0, 1), "squash x": Z(0, 1, 1j),
     "bend x": add(Z(1, 1), Z(0, 0, -0.5)), "bend y": add(Z(1, 1, 1j), Z(0, 0, -0.5j))}   # bend = 2 perspective - inversion - shift / 2: the part of perspective that is not conformal
def keeps(v):
    conformal = not dzb(v); d = add(dz(v), conj(dz(v))); area = not d   # divergence = 2 Re dv/dz
    return "lengths and angles" if conformal and area else "angles only" if conformal else "areas only" if area else "neither"
names = list(G); cls = {n: keeps(G[n]) for n in names}; order = ["lengths and angles", "angles only", "areas only", "neither"]
out["classes"] = {c: [n for n in names if cls[n] == c] for c in order}
out["class_gram_worst"] = float(max(abs(cos(G[a], G[b])) for a in names for b in names if cls[a] != cls[b]))
out["within_class_worst"] = float(max(abs(cos(G[a], G[b])) for a in names for b in names if cls[a] == cls[b] and a != b))
persp = add(Z(2, 0, 0.5), Z(1, 1, 0.5)); rebuilt = add(scale(G["bend x"], 0.5), scale(G["inversion x"], 0.5), scale(G["shift x"], 0.25))
out["perspective_is"] = dict(error=float(inner(add(persp, scale(rebuilt, -1)), add(persp, scale(rebuilt, -1)))), parts="bend / 2 + inversion / 2 + shift / 4",
                             shares={k: round(inner(scale(G[k], s), scale(G[k], s)) / inner(persp, persp), 4) for k, s in (("bend x", 0.5), ("inversion x", 0.5), ("shift x", 0.25))})
# ---------- 2. who commutes with whom ----------
def nrm(f): return math.sqrt(inner(f, f)) if f else 0.0
C = [[nrm(bracket(G[a], G[b])) < 1e-12 for b in names] for a in names]
out["commute"] = dict(names=names, table=[[bool(x) for x in r] for r in C], pairs=[[a, b] for i, a in enumerate(names) for j, b in enumerate(names) if i < j and C[i][j]])
out["commute"]["count"] = len(out["commute"]["pairs"]); out["commute"]["of"] = len(names) * (len(names) - 1) // 2
# any three that all commute? (a plane has room for two)
out["commute"]["triples"] = [[names[i], names[j], names[k]] for i, j, k in itertools.combinations(range(len(names)), 3) if C[i][j] and C[i][k] and C[j][k]]
# ---------- 3. closure on pictures: polynomials in (x, y, p, q) with the Poisson bracket ----------
def padd(*fs):
    o = {}
    for f in fs:
        for k, c in f.items(): o[k] = o.get(k, 0) + c
    return {k: c for k, c in o.items() if abs(c) > 1e-12}
def pmul(f, g):
    o = {}
    for k, c in f.items():
        for l, d in g.items(): m = tuple(a + b for a, b in zip(k, l)); o[m] = o.get(m, 0) + c * d
    return o
def pd(f, i): return {k[:i] + (k[i] - 1,) + k[i + 1:]: c * k[i] for k, c in f.items() if k[i] > 0}
def pb(f, g): return padd(pmul(pd(f, 0), pd(g, 2)), {k: -c for k, c in pmul(pd(f, 2), pd(g, 0)).items()}, pmul(pd(f, 1), pd(g, 3)), {k: -c for k, c in pmul(pd(f, 3), pd(g, 1)).items()})
def mono(*e, c=1.0): return {tuple(e): c}
x, y, p, q = mono(1, 0, 0, 0), mono(0, 1, 0, 0), mono(0, 0, 1, 0), mono(0, 0, 0, 1)
def P(*terms): return padd(*terms)
def T(c, *fs):
    o = {(0, 0, 0, 0): c}
    for f in fs: o = pmul(o, f)
    return o
shift = [p, q]; lin = [P(T(1, x, p), T(1, y, q)), P(T(1, x, q), T(-1, y, p)), P(T(1, x, p), T(-1, y, q)), P(T(1, x, q), T(1, y, p))]   # zoom, turn, squash +, squash x
fourier = [P(T(0.5, x, x), T(0.5, y, y), T(0.5, p, p), T(0.5, q, q))]
inv = [P(T(1, x, x, p), T(-1, y, y, p), T(2, x, y, q)), P(T(2, x, y, p), T(1, y, y, q), T(-1, x, x, q))]
per = [P(T(1, x, x, p), T(1, x, y, q)), P(T(1, x, y, p), T(1, y, y, q))]
def deg(f): return max(sum(k) for k in f) if f else 0
def close(gens, rounds=5, maxdeg=6):
    basis = []; keys = {}; rows = []
    def vec(f):
        for k in f: keys.setdefault(k, len(keys))
        v = np.zeros(4000); v[[keys[k] for k in f]] = list(f.values()); return v
    def try_add(f):
        if not f or deg(f) > maxdeg: return False
        v = vec(f); M = np.array(rows + [v])
        if np.linalg.matrix_rank(M, tol=1e-8) > len(rows): rows.append(v); basis.append(f); return True
        return False
    for g in gens: try_add(g)
    dims = [len(basis)]; top = [max(deg(f) for f in basis)]
    for _ in range(rounds):
        n0 = len(basis); cur = list(basis); over = 0
        for a, b in itertools.combinations(cur, 2):
            f = pb(a, b)
            if f and deg(f) > maxdeg: over += 1
            try_add(f)
        dims.append(len(basis)); top.append(max(deg(f) for f in basis))
        if len(basis) == n0 and over == 0: return dict(dims=dims, closes=True, size=len(basis), top_degree=top[-1])
    return dict(dims=dims, closes=False, size=None, top_degree=top[-1], note=f"still growing; cut at degree {maxdeg}")
out["closure"] = {"affine maps (shift, zoom, turn, squash)": close(shift + lin), "affine maps and the Fourier transform": close(shift + lin + fourier),
                  "Mobius maps (shift, zoom, turn, inversion)": close(shift + lin[:2] + inv), "projective maps (affine and perspective)": close(shift + lin + per),
                  "Mobius maps and the Fourier transform": close(shift + lin[:2] + inv + fourier, rounds=3, maxdeg=5), "affine, inversion and Fourier": close(shift + lin + inv + fourier, rounds=3, maxdeg=5),
                  "Mobius and projective together": close(shift + lin + inv + per, rounds=3, maxdeg=5)}
json.dump(out, open("classes.json", "w"), indent=1); print(json.dumps(out, indent=1))
