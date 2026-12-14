"""The full set: 8 fractals x 2 strengths of the periodic layer, pure cases, controls, and a picture of two fractals. Bars are in the README."""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, math, time, io, base64, pickle
import numpy as np
from multiprocessing import Pool
import hybrid as H, transform as T

FRACTALS = ["Cantor dust", "Sierpinski triangle", "Sierpinski carpet", "Vicsek fractal", "Koch snowflake", "Twin dragon", "Pentaflake", "Heighway dragon"]
SEED = 1  # the peak rule was chosen on seed 0; the reported run uses other waves and other noise
JOBS = [("mix", nm, r) for nm in FRACTALS for r in (0.25, 4.0)] + [("pure fractal", "Sierpinski triangle", 0.0), ("pure fractal", "Twin dragon", 0.0), ("pure periodic", "six waves", 1.0),
        ("control", "Random discs", 1.0), ("control", "Barnsley fern", 1.0), ("control", "Smooth noise", 0.0), ("two", "Sierpinski triangle + Vicsek fractal", 1.0)]

def discs(rng):
    y, x = np.mgrid[0:H.N, 0:H.N] / H.N; occ = np.zeros((H.N, H.N), bool)
    for _ in range(40):
        cx, cy, r = rng.uniform(0.15, 0.85), rng.uniform(0.15, 0.85), rng.uniform(0.01, 0.07); occ |= (x - cx) ** 2 + (y - cy) ** 2 < r * r
    return occ.astype(np.float32)
def smooth_noise(rng):
    F = np.fft.rfft2(rng.standard_normal((H.N, H.N))); k = np.maximum(H.radius(H.N), 1); return np.fft.irfft2(F / k ** 1.5, s=(H.N, H.N))
def picture(kind, name, ratio):
    rng = np.random.default_rng(SEED + 100); maps = None
    if kind in ("mix", "pure fractal"): maps = [H.place(T.load_maps(name))]; fill = H.render(maps[0])
    elif name == "Random discs": fill = discs(rng)
    elif name == "Barnsley fern": maps = [H.place(T.load_maps(name))]; fill = H.render(maps[0])
    elif kind == "two": maps = [H.place(T.load_maps("Sierpinski triangle"), 0.42, 0.27 + 0.5j), H.place(T.load_maps("Vicsek fractal"), 0.42, 0.74 + 0.5j)]; fill = np.maximum(H.render(maps[0]), H.render(maps[1]))
    elif name == "Smooth noise": s = smooth_noise(rng); return s / s.std(), dict(fractal=None, periodic=np.zeros((H.N, H.N)), waves=[]), None
    else: fill = None
    I, tr = H.mixture(fill, ratio, seed=SEED); return I, tr, maps

def png(a, lo, hi, n=256):
    from PIL import Image
    f = a.shape[0] // n; a = a.reshape(n, f, n, f).mean((1, 3)); im = Image.fromarray(np.clip((a[::-1] - lo) / (hi - lo) * 255, 0, 255).astype(np.uint8)); bio = io.BytesIO(); im.save(bio, "JPEG", quality=82); return base64.b64encode(bio.getvalue()).decode()  # the page shows them as pictures only

def thin(curve, top=60000):
    n, e = curve; keep = np.unique(np.round(np.geomspace(1, len(n), 160)).astype(int) - 1); return [[int(n[i]), float(e[i])] for i in keep if n[i] <= top]

def job(j):
    kind, name, ratio = j; t0 = time.time(); I, tr, maps = picture(kind, name, ratio); I0 = I - I.mean(); total = float((I0 * I0).mean())
    (nf, ef), (nh, eh) = H.baselines(I); enc = H.encode(I, seed=SEED)
    out = dict(kind=kind, name=name, ratio=ratio, head=enc["head"], err_head=enc["err_head"], peaks=enc["peaks"], order=enc["order"], log=enc["log"],
               layers=[dict(numbers=l["numbers"], pieces=l.get("pieces", 1), coverage=l["coverage"], gain=l["gain"] / total, gain_before_polish=l["gain_before_polish"] / total,
                            maps=[dict(q=[m[0].real, m[0].imag], A=[m[1].real, m[1].imag], B=[m[2].real, m[2].imag]) for m in l["maps"]]) for l in enc["layers"]],
               fourier=thin((nf, ef)), haar=thin((nh, eh)), two=thin(enc["curve"]), seconds=round(time.time() - t0, 1))
    sel = H.best_of(enc["curve"], (nf, ef)); out["two_or_fourier"] = thin(sel)
    for tgt in (0.2, 0.05, 0.02, 0.01): out[f"n{int(tgt * 100)}"] = dict(fourier=H.numbers_for((nf, ef), tgt), haar=H.numbers_for((nh, eh), tgt), two_raw=H.numbers_for(enc["curve"], tgt), two=H.numbers_for(sel, tgt))
    # how well the fractal itself came back, and the floor set by the noise
    if tr["fractal"] is not None:
        Ft = tr["fractal"]; F0 = Ft - Ft.mean(); out["fractal_share"] = float((F0 * F0).mean() / total); L = enc["L"]
        out["set_match"] = T.f1(L > 0.02 * max(float(L.max()), 1e-9), Ft > 0.02) if enc["layers"] else 0.0
        out["layer_error"] = float(((L - L.mean() - F0) ** 2).mean() / (F0 * F0).mean()) if enc["layers"] else 1.0
        P0 = tr["periodic"] - tr["periodic"].mean(); out["floor"] = float(((I0 - P0 - F0) ** 2).mean() / total)
        # orthogonality: where the fractal's energy sits in the Fourier basis, and how much of each layer the other basis can take
        Ef = H.fourier(F0)[1]; es = np.sort(Ef.ravel())[::-1]; cs = np.cumsum(es) / es.sum()
        out["ortho"] = dict(largest_pair=float(es[0] / es.sum()), pairs_for_half=int(np.searchsorted(cs, 0.5) + 1), pairs_for_95=int(np.searchsorted(cs, 0.95) + 1))
        if P0.any():
            Ep = H.fourier(P0)[1]; on = Ep > 1e-9 * Ep.sum(); out["ortho"]["fractal_in_the_six_waves"] = float(Ef[on].sum() / Ef.sum())
            out["ortho"]["cosine2"] = float((F0 * P0).mean() ** 2 / ((F0 * F0).mean() * (P0 * P0).mean()))
    # pictures: input, Fourier alone with the head's count of numbers, the two-basis head, its two layers
    lo, hi = np.percentile(I, 0.5), np.percentile(I, 99.5); E = H.fourier(I0)[1]; F = np.fft.rfft2(I0); k = max(1, (enc["head"] - 1) // 3); idx = np.argsort(-E.ravel())[:k]
    fo = H.fourier_keep(F, idx) + I.mean(); out["fourier_same_numbers_err"] = float(((I - fo) ** 2).mean() / total)
    out["png"] = dict(input=png(I, lo, hi), fourier=png(fo, lo, hi), two=png(enc["P"] + enc["L"] + I.mean(), lo, hi), periodic=png(enc["P"], -(hi - lo) / 2, (hi - lo) / 2), fractal=png(enc["L"], enc["L"].min(), max(enc["L"].max(), enc["L"].min() + 1e-6)))
    print(f"{kind:13s} {name[:22]:22s} ratio {ratio:4} order {str(enc['order']):13s} head {enc['head']:4d} err {enc['err_head']:.4f} | 5%: F {out['n5']['fourier']} H {out['n5']['haar']} two {out['n5']['two']} (raw {out['n5']['two_raw']}) | 2%: F {out['n2']['fourier']} two {out['n2']['two']} (raw {out['n2']['two_raw']}) | set {out.get('set_match', -1):.3f} | {out['seconds']} s", flush=True)
    return out

def job_saved(i):
    f = f"parts/{i:02d}.json"
    if os.path.exists(f): return json.load(open(f))
    out = job(JOBS[i]); json.dump(out, open(f, "w"), separators=(",", ":")); return out

if __name__ == "__main__":
    os.makedirs("parts", exist_ok=True); order = sorted(range(len(JOBS)), key=lambda i: 0 if JOBS[i][1] in ("Sierpinski carpet", "Koch snowflake", "Heighway dragon") else 1)  # the slow ones first, one per core
    with Pool(4) as p: res = dict(zip(order, p.map(job_saved, order, chunksize=1)))
    json.dump([res[i] for i in range(len(JOBS))], open("results.json", "w"), separators=(",", ":"))
