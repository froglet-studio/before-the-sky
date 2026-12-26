"""Diagnostic for the decode of their optimised codes: is the frame right?  For a sample of pictures, their decoded
maps are drawn, mapped onto the true window as lead_score.py does, and then a similarity (scale, shift) and the eight
flips/turns of the square are searched for the best F1 at 512.  If a small change of frame lifts F1 a lot, the
decode's frame is wrong; if not, the gap to their published number is not a frame error.  Also scores uniform map
probabilities instead of |det|.

  python3 lead_align.py <gt_codes.json> <their_codes.json> <out.json> [stride]"""
import os, sys
os.environ["OMP_NUM_THREADS"] = "1"
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import json
import numpy as np
import transform as T, af_bench as AF, lead_arms as L, lead_score as S


def cloud(maps, rng, uniform=False, walkers=20000, steps=140):
    q = np.array([m[0] for m in maps]); A = np.array([m[1] for m in maps]); B = np.array([m[2] for m in maps])
    w = np.ones(len(maps)) if uniform else np.maximum(np.abs(np.abs(A) ** 2 - np.abs(B) ** 2), 1e-3); cum = np.cumsum(w / w.sum())
    z = rng.standard_normal(walkers) * 0.1 + 0j; out = []
    for s in range(steps):
        i = np.minimum(np.searchsorted(cum, rng.random(walkers)), len(maps) - 1); d = z - q[i]; z = q[i] + A[i] * d + B[i] * np.conj(d)
        if s >= 40: out.append(z.copy())
    return np.concatenate(out)


def occ(z, win, g):
    x0, y0, side = win; ix = np.floor((z.real - x0) / side * g).astype(np.int64); iy = np.floor((z.imag - y0) / side * g).astype(np.int64)
    ok = (ix >= 0) & (ix < g) & (iy >= 0) & (iy < g); o = np.zeros(g * g, bool); o[iy[ok] * g + ix[ok]] = True; return o.reshape(g, g)


def f1(a, b): return AF.strict(a, b)[0]


def main():
    gts = json.load(open(sys.argv[1])); th = {c["name"]: c for c in json.load(open(sys.argv[2]))}; stride = int(sys.argv[4]) if len(sys.argv) > 4 else 5
    res = []
    for gt in gts[2::stride]:
        k = int(gt["name"].split("_")[1]); win = gt["window"]; c = complex(win[0] + win[2] / 2, win[1] + win[2] / 2); side = win[2]
        ref = {g: occ(cloud(L.to_qab(gt["maps"]), np.random.default_rng(k), walkers=40000, steps=140), win, g) for g in (256, 512)}
        code = th[gt["name"]]; m = S.into(L.to_qab(code["maps"]), code["window"], win)
        z = cloud(m, np.random.default_rng(k + 1), walkers=40000, steps=140); zu = cloud(m, np.random.default_rng(k + 1), uniform=True, walkers=40000, steps=140)
        row = dict(name=gt["name"], N=gt["N"], decoded=f1(ref[512], occ(z, win, 512)), uniform=f1(ref[512], occ(zu, win, 512)))
        zs = z[::4]; best = (-1, None)
        flips = [lambda w: w, lambda w: np.conj(w), lambda w: -w, lambda w: -np.conj(w), lambda w: 1j * w, lambda w: -1j * w, lambda w: 1j * np.conj(w), lambda w: -1j * np.conj(w)]
        row["flips"] = [f1(ref[256], occ(c + fl(zs - c), win, 256)) for fl in flips]
        for s in np.arange(0.86, 1.1401, 0.02):
            for dx in np.arange(-0.08, 0.0801, 0.02):
                for dy in np.arange(-0.08, 0.0801, 0.02):
                    v = f1(ref[256], occ(c + s * (zs - c) + side * complex(dx, dy), win, 256))
                    if v > best[0]: best = (v, (s, dx, dy))
        s0, dx0, dy0 = best[1]; fine = (-1, None)
        for s in s0 + np.arange(-0.015, 0.0151, 0.005):
            for dx in dx0 + np.arange(-0.015, 0.0151, 0.005):
                for dy in dy0 + np.arange(-0.015, 0.0151, 0.005):
                    v = f1(ref[512], occ(c + s * (z - c) + side * complex(dx, dy), win, 512))
                    if v > fine[0]: fine = (v, (float(s), float(dx), float(dy)))
        row["aligned"] = fine[0]; row["shift"] = fine[1]; res.append(row)
        print(row["name"], row["N"], "decoded %.3f uniform p %.3f best frame %.3f at scale %.3f shift %.3f %.3f | best flip %d %.3f" % (row["decoded"], row["uniform"], row["aligned"], *row["shift"], int(np.argmax(row["flips"])), max(row["flips"])), flush=True)
        json.dump(res, open(sys.argv[3], "w"))
    a = np.array([[r["decoded"], r["uniform"], r["aligned"]] for r in res]); print("mean decoded %.3f  uniform p %.3f  best frame %.3f  (n=%d)" % (*a.mean(0), len(a)))


if __name__ == "__main__":
    main()
