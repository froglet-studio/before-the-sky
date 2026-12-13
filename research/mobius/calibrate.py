"""Calibration: reproduce known results before claiming anything new."""
import json, math, sys, time
import numpy as np
import mobius as mb

R = {}
rng = np.random.default_rng(0)

# 1. eigenvectors are fixed points, and (p, q, k) round-trips
err_fp, err_rt = 0.0, 0.0
for _ in range(2000):
    M = mb.norm(rng.normal(size=(2, 2)) + 1j * rng.normal(size=(2, 2)))
    fps, k = mb.eigen(M)
    closed = mb.fixed_points_closed(M)
    err_fp = max(err_fp, min(abs(fps[0] - closed[0]) + abs(fps[1] - closed[1]), abs(fps[0] - closed[1]) + abs(fps[1] - closed[0])) / (1 + abs(fps[0]) + abs(fps[1])))
    for z in fps:
        err_fp = max(err_fp, abs(mb.apply(M, z) - z) / (1 + abs(z)))
    M2 = mb.from_eigen(fps[0], fps[1], k)
    # equal up to sign in PSL2C
    err_rt = max(err_rt, min(np.abs(M2 - M).max(), np.abs(M2 + M).max()))
R["eigenvector_is_fixed_point_max_err"] = err_fp
R["eigen_roundtrip_max_err"] = err_rt
print("fixed points", err_fp, "roundtrip", err_rt)

# 2. Apollonian packing exponent by circle counting (Boyd; McMullen delta = 1.305686729)
t = time.time()
k = mb.apollonian_curvatures(rmin=2e-5)
rs = np.logspace(-2.2, math.log10(2e-5), 12)
N = [np.sum(k <= 1 / r) for r in rs]
delta = np.polyfit(np.log(1 / rs), np.log(N), 1)[0]
# local slopes on the finest decade
loc = np.polyfit(np.log(1 / rs[-6:]), np.log(N[-6:]), 1)[0]
R["apollonian_circles"] = int(len(k))
R["apollonian_delta_count"] = float(delta)
R["apollonian_delta_count_fine"] = float(loc)
print("apollonian", len(k), delta, loc, time.time() - t)

# 3. same gasket as a limit set of a Kleinian group: Grandma's recipe at ta = tb = 2 is the Apollonian gasket
a, b = mb.grandma(2 + 0j, 2 + 0j)
C = np.array([[0, 1], [1, -10]], complex)  # z -> 1/(z - 10): conjugate so no fixed point is at infinity
Ci = np.linalg.inv(C)
G = mb.group_gens(mb.norm(C @ a @ Ci), mb.norm(C @ b @ Ci))
t = time.time()
P = mb.limit_points(G, eps=1e-4, max_leaves=300_000)
d, table = mb.box_dimension(P, scales=[2 ** -s for s in np.arange(3, 7.51, 0.5)])
R["gasket_limit_points"] = int(len(P))
R["gasket_box_dim"] = d
print("gasket box", len(P), d, time.time() - t)

# 4. a Fuchsian group (real traces, Fuchsian) has a circle (dimension 1) as limit set
a, b = mb.grandma(3 + 0j, 3 + 0j, plus=False)  # Markov triple (3, 3, 3): a Fuchsian punctured torus group
ta = np.trace(a); tb = np.trace(b); tab = np.trace(a @ b)
P = mb.limit_points(mb.group_gens(mb.norm(C @ a @ Ci), mb.norm(C @ b @ Ci)), eps=1e-6, max_leaves=3_000_000)
d1, _ = mb.box_dimension(P, scales=[2 ** -s for s in np.arange(3, 7.51, 0.5)])
R["fuchsian_traces"] = [str(ta), str(tb), str(tab)]
R["fuchsian_box_dim"] = d1
print("fuchsian?", ta, tb, tab, len(P), d1)
json.dump(R, open("results/calibration.json", "w"), indent=1)
