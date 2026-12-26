"""Step 4: our frozen method on their 100 pictures. Input: THEIR picture only (grey > 0, rows flipped to y up), upsampled to the 4096 Pic
(each pixel a 4 x 4 block), framed in the true code's window so the maps come out in the code's plane. Then T.analyse, signature_start and
search with the repository's defaults, as refine_set.job does for the "both" arm (12,000 evaluations); no signature map -> random_start.
One result file per picture (a restart resumes).   python3 run.py <data dir> <runs dir> [workers]"""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, time, warnings
warnings.filterwarnings("ignore")
from multiprocessing import Pool
import numpy as np
import pub, transform as T, refine_set as RS
EVALS = 12000

def rows_of(maps):
    out = []
    for q, A, B in maps:
        t = q - A * q - B * np.conj(q); out.append([A.real + B.real, B.imag - A.imag, A.imag + B.imag, A.real - B.real, t.real, t.imag])
    return out

def job(arg):
    D, runs, k = arg; f = f"{runs}/fdb_{k}.json"
    if os.path.exists(f): return
    print("start", k, flush=True); seed = 30000 + k; t0 = time.time()
    r, _ = pub.rows_gt(D, k); win = pub.window(pub.to_maps(r))          # the frame only; the method never sees the code
    pic = pub.pic_from_occ(pub.picture(D, k, 0, True), win, seed=seed)
    res = T.analyse(pic, f"fdb_{k}", None, seed=seed + 1, verbose=False)
    found = [(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for m in res["maps"]]; t_sig = time.time() - t0
    rng = np.random.default_rng(seed + 77); loss = RS.Loss(pic, seed + 5); t1 = time.time()
    if found: x, fb = RS.search(loss, RS.signature_start(RS.norm_maps(pic, found), rng), 0.03, EVALS, seed + 2); start = "signature"
    else: x, fb = RS.search(loss, RS.random_start(rng), 0.2, EVALS, seed + 1); start = "random"
    ours = RS.plane_maps(pic, x)
    out = dict(name=f"fdb_{k}", N=len(r), n_found=len(found), start=start, window=list(win), loss=fb, seconds_signature=round(t_sig, 1), seconds_search=round(time.time() - t1, 1),
               seconds=round(time.time() - t0, 1), found=rows_of(found), ours=rows_of(ours))
    json.dump(out, open(f + ".tmp", "w")); os.replace(f + ".tmp", f)
    print("done", k, "N", len(r), "found", len(found), start, round(time.time() - t0), "s", flush=True)

if __name__ == "__main__":
    D, runs = sys.argv[1], sys.argv[2]; os.makedirs(runs, exist_ok=True); w = int(sys.argv[3]) if len(sys.argv) > 3 else os.cpu_count()
    with Pool(w) as P: P.map(job, [(D, runs, k) for k in pub.K_ALL], chunksize=1)
