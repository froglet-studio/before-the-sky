"""Slider positions (eigen data) for classic fractals.

Every map of an IFS is written z -> q + A (z - q) + B conj(z - q) for affine maps (q fixed point, A conformal part,
B anti-conformal part), or, with a finite repelling fixed point p, T(g z) = A T(z) with T(z) = (z - q)/(z - p)."""
import json, math, cmath
import numpy as np

def from_affine(a, b, c, d, e, f):
    """x' = a x + b y + e, y' = c x + d y + f  ->  q, A, B."""
    A = complex((a + d) / 2, (c - b) / 2)
    B = complex((a - d) / 2, (c + b) / 2)
    M = np.array([[a, b], [c, d]]); t = np.array([e, f])
    q = np.linalg.solve(np.eye(2) - M, t)
    return complex(q[0], q[1]), A, B

def sim(A, t):  # z -> A z + t
    q = t / (1 - A)
    return q, A, 0j

def apply_aff(m, z):
    q, A, B = m
    w = z - q
    return q + A * w + B * np.conj(w)

def mob(q, p, A, z):
    T = (z - q) / (z - p); w = A * T
    return (q - p * w) / (1 - w)

def mob_from_matrix(Mx):
    a, b, c, d = Mx
    det = a * d - b * c; s = cmath.sqrt(det); a, b, c, d = a / s, b / s, c / s, d / s
    tr = a + d; lam = (tr + cmath.sqrt(tr * tr - 4)) / 2
    if abs(lam) < 1: lam = 1 / lam
    # fixed points: c z^2 + (d - a) z - b = 0
    disc = cmath.sqrt((d - a) ** 2 + 4 * b * c)
    z1 = (-(d - a) + disc) / (2 * c); z2 = (-(d - a) - disc) / (2 * c)
    der = lambda z: 1 / (c * z + d) ** 2
    q, p = (z1, z2) if abs(der(z1)) < 1 else (z2, z1)
    return q, p, der(q)

P = {}
def put(name, maps, view, note, group=False):
    P[name] = dict(kind="maps", note=note, view=view, group=group, maps=[
        dict(q=[m[0].real, m[0].imag], A=[m[1].real, m[1].imag], B=[m[2].real, m[2].imag],
             p=None if len(m) < 4 or m[3] is None else [m[3].real, m[3].imag]) for m in maps])

r3 = math.sqrt(3)
put("Cantor set", [sim(1/3, 0), sim(1/3, 2/3)], [0.5, 0, 0.6], "Two maps, each a third; the line is kept by the anti-conformal part being zero.")
put("Cantor dust", [sim(1/3, complex(x, y)) for x in (0, 2/3) for y in (0, 2/3)], [0.5, 0.5, 0.6], "Four thirds at the corners of a square.")
tri = [0, 1, complex(0.5, r3 / 2)]
put("Sierpinski triangle", [sim(0.5, v / 2) for v in tri], [0.5, 0.42, 0.6], "Three halves, fixed at the corners.")
put("Sierpinski carpet", [sim(1/3, complex(x, y) / 3) for x in range(3) for y in range(3) if (x, y) != (1, 1)], [0.5, 0.5, 0.6], "Eight thirds round the square; the middle one is missing.")
put("Vicsek fractal", [sim(1/3, complex(x, y) / 3) for x, y in [(1, 1), (0, 0), (2, 0), (0, 2), (2, 2)]], [0.5, 0.5, 0.6], "Five thirds: the centre and the four corners.")
w = cmath.exp(1j * math.pi / 3)
koch = [sim(1/3, 0), sim(w / 3, 1/3), sim(1 / (3 * w), complex(0.5, r3 / 6)), sim(1/3, 2/3)]
put("Koch curve", koch, [0.5, 0.15, 0.6], "Four thirds; the middle two turn by plus and minus 60 degrees.")

# Koch snowflake: centre copy turned 30 degrees and shrunk by sqrt 3, six thirds round it (positions fitted below)
def koch_poly(n):
    pts = [0j, 1 + 0j, cmath.exp(-1j * math.pi / 3)]  # clockwise triangle so bumps point out
    pts = [1j * cmath.exp(2j * math.pi * k / 3) for k in range(3)]
    for _ in range(n):
        out = []
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]; d = (b - a) / 3
            out += [a, a + d, a + d + d * cmath.exp(-1j * math.pi / 3), a + 2 * d]
        pts = out
    return np.array(pts)
poly = koch_poly(4)
if np.sum(np.imag(np.conj(poly) * np.roll(poly, -1))) < 0: pass
class Path:
    def __init__(self, P): self.x, self.y = P[:, 0], P[:, 1]
    def contains_points(self, Q):
        x, y = self.x, self.y; x2, y2 = np.roll(x, -1), np.roll(y, -1); res = np.zeros(len(Q), bool)
        for i in range(0, len(Q), 4000):
            px, py = Q[i:i+4000, 0:1], Q[i:i+4000, 1:2]
            c = ((y > py) != (y2 > py)) & (px < (x2 - x) * (py - y) / (y2 - y + 1e-300) + x)
            res[i:i+4000] = np.sum(c, 1) % 2 == 1
        return res
pth = Path(np.c_[poly.real, poly.imag])
rng = np.random.default_rng(0); S = rng.uniform(-1.2, 1.2, (12000, 2)); inS = pth.contains_points(S)
area = np.mean(inS)
def snow_maps(dist, ang):
    ms = [sim(cmath.exp(1j * math.pi / 6) / r3, 0)]
    for k in range(6):
        ms.append(sim(1/3, dist * cmath.exp(1j * (ang + k * math.pi / 3))))
    return ms
def score(dist, ang):
    ms = snow_maps(dist, ang); cov = np.zeros(len(S), bool)
    for q, A, B in ms:
        z = (S[:, 0] + 1j * S[:, 1] - q) / A + q  # preimage
        cov |= pth.contains_points(np.c_[z.real, z.imag])
    return np.mean(cov == inS)
best = (score(2 / 3, math.pi / 6), 2 / 3, math.pi / 6)
print("snowflake fit", best)
put("Koch snowflake", snow_maps(best[1], best[2]), [0, 0, 1.15], "A centre copy turned 30 degrees and shrunk by root 3, and six thirds round it.")

put("Heighway dragon", [sim((1 + 1j) / 2, 0), sim(-(1 - 1j) / 2, 1)], [0.35, 0.3, 0.95], "Two maps, each a turn of 45 degrees and a shrink of root 2.")
put("Twin dragon", [sim(1 / (1 + 1j), 0), sim(1 / (1 + 1j), 1 / (1 + 1j))], [0.5, -0.1, 0.8], "Two copies under one turn, side by side; the pair tiles the plane.")
put("Lévy C curve", [sim((1 - 1j) / 2, 0), sim((1 + 1j) / 2, 1 - (1 + 1j) / 2)], [0.5, -0.35, 0.95], "Two maps turning in opposite directions by 45 degrees.")
r5 = (3 - math.sqrt(5)) / 2
pent = [cmath.exp(1j * (math.pi / 2 + 2 * math.pi * k / 5)) for k in range(5)]
put("Pentaflake", [sim(r5, v * (1 - r5)) for v in pent], [0, 0.05, 1.1], "Five copies shrunk by 1 over the golden ratio squared.")
fern = [from_affine(0.85, 0.04, -0.04, 0.85, 0, 1.6), from_affine(0.2, -0.26, 0.23, 0.22, 0, 1.6),
        from_affine(-0.15, 0.28, 0.26, 0.24, 0, 0.44), from_affine(0, 0, 0, 0.16, 0, 0)]
put("Barnsley fern", fern, [0.2, 5.0, 5.4], "Four affine maps: one nearly a similarity, one mirrored, one squashed flat into the stem.")
tree = [from_affine(0, 0, 0, 0.5, 0, 0), from_affine(0.42, -0.42, 0.42, 0.42, 0, 0.2),
        from_affine(0.42, 0.42, -0.42, 0.42, 0, 0.2), from_affine(0.1, 0, 0, 0.1, 0, 0.2)]
put("Fractal tree", tree, [0, 0.3, 0.42], "A trunk squashed flat, two branches turned 45 degrees, a small bud.")
phi = (1 + math.sqrt(5)) / 2; rg = (1 / phi) ** (1 / phi)
put("Golden dragon", [sim(rg * cmath.exp(1j * math.radians(32.893818)), 0),
                      sim(rg ** 2 * cmath.exp(1j * math.radians(180 - 133.0140178)), 1)], [0.45, 0.2, 0.75],
    "Two shrinks in the golden ratio, r and r squared with r = (1/phi)^(1/phi).")

# Kleinian: Grandma's recipe
def grandma(ta, tb):
    tab = (ta * tb - cmath.sqrt(ta * ta * tb * tb - 4 * ta * ta - 4 * tb * tb)) / 2
    z0 = (tab - 2) * tb / (tb * tab - 2 * ta + 2j * tab)
    a = [ta / 2, (ta * tab - 2 * tb + 4j) / ((2 * tab + 4) * z0), (ta * tab - 2 * tb - 4j) * z0 / (2 * tab - 4), ta / 2]
    b = [(tb - 2j) / 2, tb / 2, tb / 2, (tb + 2j) / 2]
    return a, b
inv = lambda m: [m[3], -m[1], -m[2], m[0]]
ga, gb = grandma(1.87 + 0.1j, 1.87 - 0.1j)
kl = []
for Mx in (ga, inv(ga), gb, inv(gb)):
    q, p, k = mob_from_matrix(Mx); kl.append((q, k, 0j, p))
print("klein", [(abs(k), q, p) for q, k, _, p in kl])
put("Indra's pearls", kl, [0, 0, 1.9], "A Kleinian group (Grandma's recipe, traces 1.87 +- 0.1i): four Möbius maps, each with both fixed points. Its limit set repeats along a strip forever.", group=True)

# Apollonian gasket of one curvilinear triangle: three loxodromic Möbius maps onto the three sub-triangles
r = 2 * r3 - 3; cen = [(1 - r) * cmath.exp(1j * (math.pi / 2 + 2 * math.pi * k / 3)) for k in range(3)]
tp = lambda c1, r1, c2, r2: c1 + (c2 - c1) * r1 / (r1 + r2)
tAB, tBC, tCA = tp(cen[0], r, cen[1], r), tp(cen[1], r, cen[2], r), tp(cen[2], r, cen[0], r)
rD = r * (2 - r3) / (r3) if False else None
# inner circle D: tangent to the three equal circles, centred at 0: radius |cen| - r
rD = (1 - r) - r
tAD, tBD, tCD = [tp(c, r, 0j, rD) for c in cen]
def mob3(z, w):  # Möbius map sending z1,z2,z3 -> w1,w2,w3, as a matrix
    def to01inf(a, b, c):  # matrix sending a->0, b->1, c->inf
        return np.array([[b - c, -a * (b - c)], [b - a, -c * (b - a)]], complex)
    M1 = to01inf(*z); M2 = to01inf(*w)
    Mx = np.linalg.inv(M2) @ M1
    return [Mx[0, 0], Mx[0, 1], Mx[1, 0], Mx[1, 1]]
src = (tAB, tBC, tCA)
import itertools
rs = np.random.default_rng(1); Z = rs.uniform(-0.6, 0.6, 20000) + 1j * rs.uniform(-0.6, 0.6, 20000)
def inTri(z):
    s_ = [np.imag(np.conj(cen[(i + 1) % 3] - cen[i]) * (z - cen[i])) for i in range(3)]
    return (np.all([x > 0 for x in s_], 0)) | (np.all([x < 0 for x in s_], 0))
inDelta = lambda z: np.all([np.abs(z - c) > r for c in cen], 0) & inTri(z)
Z = Z[inDelta(Z)]
apo = []
for sub in ((tAB, tAD, tBD), (tBC, tBD, tCD), (tCA, tCD, tAD)):
    best = None
    for dst in itertools.permutations(sub):
        Mx = mob3(src, dst); q, p, k = mob_from_matrix(Mx)
        a_, b_, c_, d_ = Mx; W = (a_ * Z + b_) / (c_ * Z + d_)
        ok = np.mean(inDelta(W) & (np.abs(W) > rD))
        if ok > 0.99 and abs(k) < 0.999 and (best is None or abs(k) < best[0]): best = (abs(k), (q, k, 0j, p))
    apo.append(best[1])
print("apollonian", [(round(abs(k), 3), round(cmath.phase(k), 3)) for q, k, _, p in apo])
put("Apollonian gasket", apo, [0, 0, 0.55], "One curvilinear triangle between three touching circles, mapped by three Möbius maps onto its three corners.")

def quad(name, d, variant, julia, c, view, note):
    P[name] = dict(kind="quad", d=d, variant=variant, julia=julia, c=c, view=view, note=note)
quad("Mandelbrot set", 2, "plain", False, [0, 0], [-0.6, 0, 1.6], "z -> z^2 + c, coloured by escape, over every c.")
quad("Douady rabbit", 2, "plain", True, [-0.1226, 0.7449], [0, 0, 1.5], "The Julia set of z^2 + c at c = -0.1226 + 0.7449i.")
quad("Burning ship", 2, "ship", False, [0, 0], [-0.5, 0.45, 1.7], "z -> (|x| + i|y|)^2 + c, folding each step into the first quadrant; drawn with the imaginary axis flipped, as is usual.")
quad("Tricorn", 2, "conj", False, [0, 0], [-0.3, 0, 1.6], "z -> conj(z)^2 + c: the Mandelbrot set's anti-conformal twin.")
FAMS = {"Fractal tree": ("tree", {}), "Lévy C curve": ("curve", {"kind": 0, "ax": 0.5, "ay": 0.5}),
        "Heighway dragon": ("curve", {"kind": 2, "ax": 0.5, "ay": 0.5}), "Koch curve": ("curve", {"kind": 1, "ax": 0.5, "ay": r3 / 6}),
        "Twin dragon": ("twin", {"ax": 0.5, "ay": -0.5, "cj": 0}), "Sierpinski triangle": ("flake", {"n": 3}),
        "Pentaflake": ("flake", {"n": 5}), "Douady rabbit": ("julia", {"cx": -0.1226, "cy": 0.7449})}
for k, (t, p) in FAMS.items():
    P[k]["family"] = {"type": t, "p": p}
P["Douady rabbit"]["kind"] = "maps"; P["Douady rabbit"]["maps"] = []
P["Douady rabbit"]["note"] = "The Julia set of z^2 + c at c = -0.1226 + 0.7449i, made by two maps, plus and minus the square root of (z - c). Its chart over c is the Mandelbrot set."
P["Koch curve"]["note"] = "Two anti-conformal maps meeting at the corner a = 1/2 + i root(3)/6 (the four-map version gives the same curve)."
P["Mandelbrot set"]["note"] = "z -> z^2 + c over every c. It is the chart of the c slider of the two square-root maps: pick Douady rabbit to see that chart beside its Julia set."
# the Mandelbrot set drawn only from basis atoms, placed right after the escape-time one
Q = {}
for k, v in P.items():
    Q[k] = v
    if k == "Mandelbrot set":
        Q["Mandelbrot set (from the basis)"] = dict(kind="atoms", view=[-0.55 + 1.9246610631862937, 0, 1.55], note="The Mandelbrot set rebuilt only from atoms of the Möbius basis about a spiral point on its mirror line, c = -1.9247 (rho = 6.74): self-similar atoms for the limit pattern, dissimilar atoms for the rest of the shape. Slide the atom count; dive into the centre; switch to c = i to compare.")
P = Q
json.dump(P, open("presets.json", "w"), indent=0)
print(len(P), list(P))
