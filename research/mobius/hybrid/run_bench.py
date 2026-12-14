"""Run the byte-level comparison: (A) standard photographs, (B) the fractal-content pictures of run_set.py."""
import os
os.environ["OMP_NUM_THREADS"] = "1"; os.environ["OPENBLAS_NUM_THREADS"] = "1"
import sys, json, time, itertools
import numpy as np
from multiprocessing import Pool
from PIL import Image
import hybrid as H, bench as B, run_set as R

PHOTOS = ["camera", "astronaut", "moon", "brick", "grass", "gravel", "hubble_deep_field", "retina", "immunohistochemistry", "cell", "coffee", "chelsea", "coins", "rocket"]
def photo(name):
    import skimage.data as d
    a = getattr(d, name)(); im = Image.fromarray(a).convert("L"); w, h = im.size; s = 512 / min(w, h)
    if s > 1 or min(w, h) > 1024: im = im.resize((max(512, round(w * s)), max(512, round(h * s))), Image.LANCZOS); w, h = im.size   # small ones are enlarged, very large ones reduced
    l, t = (w - 512) // 2, (h - 512) // 2; return np.array(im.crop((l, t, l + 512, t + 512)))[::-1].copy(), (s > 1)

def job_photo(name):
    f = f"bench_parts/photo_{name}.json"
    if os.path.exists(f): return json.load(open(f))
    t0 = time.time(); print("start photo", name, flush=True); img, enlarged = photo(name); enc = H.encode(img.astype(np.float64), seed=1)
    pm = [l.get("piece_maps", [l["maps"]]) for l in enc["layers"]]; pm = [p for group in pm for p in group]
    data, head, info = B.make_head(img, pm); out = B.evaluate(img, data, head, info, name); out.update(kind="photo", enlarged=bool(enlarged), log=enc["log"], seconds=round(time.time() - t0, 1))
    data2, head2, info2 = B.make_head(img, [], use_peaks=True); out["peaks_only"] = dict(bytes=len(data2), psnr=B.psnr(np.clip(np.rint(head2), 0, 255), img), n=info2["peaks"])
    json.dump(out, open(f, "w")); print("photo", name, "layers", len(enc["layers"]), info, "head", len(data), "bytes", round(out["head_psnr"], 2), "dB | BD", {k: (None if v is None else round(100 * v[0], 1)) for k, v in out["bd"].items()}, out["seconds"], "s", flush=True); return out

def job_set(i):
    f = f"bench_parts/set_{i:02d}.json"
    if os.path.exists(f): return json.load(open(f))
    t0 = time.time(); kind, name, ratio = R.JOBS[i]; print("start", i, name, ratio, flush=True); I, tr, maps = R.picture(kind, name, ratio); res = json.load(open(f"parts/{i:02d}.json")); img = B.to8(I)
    allm = [(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for l in res["layers"] for m in l["maps"]]; pieces = sum(l["pieces"] for l in res["layers"]); pm = []
    if allm and res["n5"]["two_raw"] is not None and res["n5"]["two_raw"] <= (res["n5"]["fourier"] or 10 ** 9):   # the layer was kept by the codec
        if len(res["layers"]) == 1 and pieces == 2:   # two pieces were saved as one list: find the cut that fits best
            best = None
            def apart(a, b):   # the pieces are separate connected parts, so the boxes of their fixed points do not meet
                bx = lambda g: (min(m[0].real for m in g), max(m[0].real for m in g), min(m[0].imag for m in g), max(m[0].imag for m in g)); p, q = bx(a), bx(b)
                return p[1] < q[0] or q[1] < p[0] or p[3] < q[2] or q[3] < p[2]
            for k in range(2, len(allm) - 1):
                if not apart(allm[:k], allm[k:]): continue
                d, h, _ = B.make_head(img, [allm[:k], allm[k:]], use_peaks=False); e = float(((h - img) ** 2).mean())
                if best is None or e < best[0]: best = (e, k)
            pm = [allm[:best[1]], allm[best[1]:]]
        else: pm = [[(complex(*m["q"]), complex(*m["A"]), complex(*m["B"])) for m in l["maps"]] for l in res["layers"]]
    data, head, info = B.make_head(img, pm); out = B.evaluate(img, data, head, info, f"{name}|{ratio}"); out.update(kind=kind, name=name, ratio=ratio, kept=bool(pm), seconds=round(time.time() - t0, 1))
    if pm:   # what the maps add on top of the Fourier peaks alone
        d2, h2, i2 = B.make_head(img, [], use_peaks=True); po = dict(bytes=len(d2), psnr=B.psnr(np.clip(np.rint(h2), 0, 255), img), n=i2["peaks"], with_head={}, bd_vs_alone={}, bd_full_vs_peaks={})
        for c in B.CODECS:
            w2 = B.rd_with_head(img, h2, len(d2), c) if len(d2) > 3 else out["alone"][c]; po["with_head"][c] = w2; po["bd_vs_alone"][c] = B.bd_rate(w2, out["alone"][c]); po["bd_full_vs_peaks"][c] = B.bd_rate(out["with_head"][c], w2)
        out["peaks_only"] = po
    json.dump(out, open(f, "w")); best = min((v for v in out["at_head"].values() if v), default=None)
    print("set", name[:22], ratio, info, "head", len(data), "bytes", round(out["head_psnr"], 2), "dB | best codec at that PSNR", None if best is None else round(best), "| BD", {k: (None if v is None else round(100 * v[0], 1)) for k, v in out["bd"].items()}, out["seconds"], "s", flush=True); return out

if __name__ == "__main__":
    os.makedirs("bench_parts", exist_ok=True); which = sys.argv[1] if len(sys.argv) > 1 else "both"
    with Pool(4) as p:
        if which in ("set", "both"): p.map(job_set, sorted(range(len(R.JOBS)), key=lambda i: 0 if R.JOBS[i][1] in ("Heighway dragon", "Koch snowflake", "Sierpinski carpet") else 1), chunksize=1)
        if which in ("photo", "both"): p.map(job_photo, PHOTOS, chunksize=1)
