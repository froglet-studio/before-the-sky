"""The lead session's arms on the published benchmark (Djeacoumar and others 2025), run from the 100 ground-truth
codes alone, because this session cannot download their pictures.  The worker session runs the main arm on their
pictures (run.py in this folder); this file adds

  rand   the plain CMA-ES search from a random start (refine_set.random_start, same budget), to say what the
         signature adds on their fractals.  Input: our own drawing of the true code in their window at their
         resolution (1024 px, each pixel a 4 x 4 block), a stand-in for their picture (the worker measured
         median F1 0.986 between the two).
  both   signature then search on the same stand-in, for a few pictures: a cross-check of the worker's pipeline.
  native signature then search on a 4096 px drawing: does more input detail help?  (written, not run)

  python3 lead_arms.py <codes.json> <out dir> <rand|both|native> [first] [count] [evals] [stride]
Nothing here was tuned on these pictures: the method and its settings are those of commit 58cfd4b."""
import os, sys
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import json, time, warnings
warnings.filterwarnings("ignore")
import numpy as np
from multiprocessing import Pool
import transform as T, af_bench as AF, refine_set as RS

SEED0 = 9100


def to_qab(maps):
    """[a, b, c, d, e, f] with x' = a x + b y + e, y' = c x + d y + f  ->  (fixed point, A, B), z' = A z + B conj z + t"""
    out = []
    for a, b, c, d, e, f in maps:
        A = complex(a + d, c - b) / 2; B = complex(a - d, c + b) / 2
        out.append(AF.fixed((complex(e, f), A, B)))
    return out


def draw(maps, window, res, seed, walkers=40000, steps=1000):
    x0, y0, side = window; rng = np.random.default_rng(seed)
    occ = np.zeros(res * res, bool); keep = []
    for s, z in enumerate(T.chaos(maps, walkers, steps, 40, rng)):
        ix = np.floor((z.real - x0) / side * res).astype(np.int64); iy = np.floor((z.imag - y0) / side * res).astype(np.int64)
        ok = (ix >= 0) & (ix < res) & (iy >= 0) & (iy < res); occ[iy[ok] * res + ix[ok]] = True
        if s % 96 == 0: keep.append(z[:20000].copy())
    return occ.reshape(res, res), np.concatenate(keep)


def picture(code, kind, seed):
    maps = to_qab(code["maps"]); x0, y0, side = code["window"]
    if kind == "native":
        occ, pts = draw(maps, code["window"], T.RES, seed)
    else:
        occ, pts = draw(maps, code["window"], 1024, seed)
        occ = np.kron(occ, np.ones((T.RES // 1024, T.RES // 1024), bool))
    return T.Pic(occ, x0, y0, side, pts), maps


def job(arg):
    code, out, kind, evals = arg; k = int(code["name"].split("_")[1]); seed = SEED0 + k
    f = os.path.join(out, code["name"] + ".json")
    if os.path.exists(f): return
    print("start", kind, code["name"], "N", code["N"], flush=True)
    pic, truth = picture(code, kind, seed)
    ref = T.Pic(draw(truth, code["window"], T.RES, seed + 1000)[0], *code["window"], pic.pts)   # the scoring reference: an independent 4096 drawing
    rng = np.random.default_rng(seed + 77); loss = RS.Loss(pic, seed + 5)
    res = dict(name=code["name"], N=code["N"], kind=kind, evals=evals, seed=seed, loss_truth=loss(RS.norm_maps(pic, truth)))
    t0 = time.time()
    if kind == "rand":
        x, fb = RS.search(loss, RS.random_start(rng), 0.2, evals, seed + 1); res["no_start"] = False
    else:
        r = T.analyse(pic, code["name"], truth, seed=seed + 1, verbose=False)
        found = [(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for m in r["maps"]]
        res["n_found"] = len(found); res["seconds_signature"] = round(time.time() - t0, 1); res["no_start"] = not found
        res["signature"] = RS.score(ref, found)
        res["found"] = [[m[0].real, m[0].imag, m[1].real, m[1].imag, m[2].real, m[2].imag] for m in found]   # the signature's maps, (q, A, B)
        if found: x, fb = RS.search(loss, RS.signature_start(RS.norm_maps(pic, found), rng), 0.03, evals, seed + 2)
        else: x, fb = RS.search(loss, RS.random_start(rng), 0.2, evals, seed + 1)
    pm = RS.plane_maps(pic, x)
    res["seconds"] = round(time.time() - t0, 1); res["loss"] = fb
    res["score"] = RS.score(ref, pm)
    res["maps"] = [[m[0].real, m[0].imag, m[1].real, m[1].imag, m[2].real, m[2].imag] for m in pm]   # (q, A, B) in the plane
    json.dump(res, open(f, "w"))
    print("done", kind, code["name"], "N", code["N"], "F1 512 / zoom", round(res["score"]["512"][0], 3), round(res["score"]["zoom"][0], 3), res["seconds"], "s", flush=True)


if __name__ == "__main__":
    codes = json.load(open(sys.argv[1])); out, kind = sys.argv[2], sys.argv[3]
    first = int(sys.argv[4]) if len(sys.argv) > 4 else 0; count = int(sys.argv[5]) if len(sys.argv) > 5 else len(codes)
    evals = int(sys.argv[6]) if len(sys.argv) > 6 else 12000; stride = int(sys.argv[7]) if len(sys.argv) > 7 else 1
    os.makedirs(out, exist_ok=True)
    with Pool(4) as p: p.map(job, [(c, out, kind, evals) for c in codes[first::stride][:count]], chunksize=1)
