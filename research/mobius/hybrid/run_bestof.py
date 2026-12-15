"""The best-of run: 14 standard photographs and 12 planted controls, every reversible set, every standard codec.

  python3 run_bestof.py            all 26 pictures, four at a time, one file each in bestof_parts/
  python3 bestof_table.py          -> bestof.json

A control is a photograph (none of them the one the method was built on) at 60% contrast plus a three-wave pattern planted in one set's chart,
about 7% of the picture's variance: the set that matches should be chosen, its centre found, and the file should shrink."""
import os, sys, json, math, time
import numpy as np
from multiprocessing import Pool
import bestof as S, bench as B, run_bench as RB

OUT = "bestof_parts"; CACHE = os.environ.get("BENCH_PARTS", "bench_parts"); TARGETS = [float(t) for t in range(28, 45, 2)]
CTL_PHOTOS = ["astronaut", "coins", "moon"]

def control(photo, kind, seed):
    rng = np.random.default_rng(seed); img, _ = RB.photo(photo); I = img.astype(float); N = S.N
    if kind == "plane": par = (0.0, 0.0, 0.0)
    elif kind == "polar": par = (float(rng.uniform(100, 412)), float(rng.uniform(100, 412)), 0.0)
    elif kind == "loglog": par = (float(rng.uniform(100, 412)), float(rng.uniform(100, 412)), float(rng.choice([0.0, math.pi / 4]) + rng.uniform(-0.03, 0.03)) % (math.pi / 2))
    else: d = rng.uniform(1.2, 2.5) * N; a = rng.uniform(0, 2 * math.pi); par = (N / 2 + d * math.cos(a), N / 2 + d * math.sin(a), 0.0)
    par = S.canon(kind, par); u, v, ok = S.uv(kind, par); f = [int(x) for x in rng.integers(15, 31, 4)]; ph = rng.uniform(0, 2 * math.pi, 3)
    pat = 11 * np.cos(2 * np.pi * f[0] * u + ph[0]) + 10 * np.cos(2 * np.pi * (f[1] * u + f[2] * v) + ph[1]) + 10 * np.cos(2 * np.pi * f[3] * v + ph[2])
    J = np.clip(np.rint(0.6 * I + 50 + pat * ok), 0, 255).astype(np.uint8)
    return J, dict(photo=photo, kind=kind, par=list(par), freqs=[(0, f[0]), (f[2], f[1]), (f[3], 0)], planted_share=float((pat * ok).var() / J.astype(float).var()))

def compose(alone, heads):
    """At each PSNR: the best standard codec, and the smallest of everything the composite may send (a codec alone plus the byte that says so,
    or a head plus a codec). Also the composite restricted to each codec against that codec alone."""
    rows = []; per = {c: [] for c in B.CODECS}
    for t in TARGETS:
        std = {c: B.bytes_at(alone[c], t) for c in B.CODECS}; std = {c: x for c, x in std.items() if x}
        if not std: continue
        cb = min(std, key=std.get); ours = [(x + 1, "codec alone", c) for c, x in std.items()]
        for h in heads:
            for c in B.CODECS:
                x = B.bytes_at(h["with_head"][c], t)
                if x: ours.append((x, h["label"], c))
        o = min(ours); rows.append(dict(psnr=t, std_bytes=std[cb], std_codec=cb, ours_bytes=o[0], ours_head=o[1], ours_codec=o[2]))
        for c in std:
            xs = [std[c] + 1] + [x for x in (B.bytes_at(h["with_head"][c], t) for h in heads) if x]; per[c].append(math.log(min(xs) / std[c]))
    return dict(rows=rows, vs_best=float(math.exp(np.mean([math.log(r["ours_bytes"] / r["std_bytes"]) for r in rows])) - 1) if rows else None,
                per_codec={c: (float(math.exp(np.mean(v)) - 1) if v else None) for c, v in per.items()})

def job(j):
    name = j[0] + "_" + "_".join(str(x) for x in j[1:]); path = os.path.join(OUT, name + ".json")
    if os.path.exists(path): return
    print("start", name, flush=True); t0 = time.time()
    if j[0] == "photo":
        img, _ = RB.photo(j[1]); truth = None; cached = os.path.join(CACHE, "photo_" + j[1] + ".json")
        old = json.load(open(cached)) if os.path.exists(cached) else None; alone = {c: [tuple(x) for x in old["alone"][c]] for c in B.CODECS} if old else {c: B.rd_alone(img, c) for c in B.CODECS}
    else:
        img, truth = control(j[1], j[2], j[3]); old = None; alone = {c: B.rd_alone(img, c) for c in B.CODECS}
    a = S.analyse(img); heads = []
    for kind, v in a["singles"].items():
        if v["layers"]: h = S.curves(img, a["mean"], v["layers"], alone); h["label"] = kind; h["kinds"] = [kind]; h["peaks"] = v["kept"]; heads.append(h)
    for n in range(2, len(a["chain"]) + 1):
        h = S.curves(img, a["mean"], a["chain"][:n], alone); h["label"] = "chain of %d" % n; h["kinds"] = [d["kind"] for d in a["chain"][:n]]; h["peaks"] = sum(len(d["peaks"]) for d in a["chain"][:n]); heads.append(h)
    if old and old.get("with_head") and (old.get("info", {}).get("maps") or old.get("info", {}).get("peaks")):   # the earlier head (plane peaks and fractal maps), where it kept anything
        heads.append(dict(label="maps (earlier run)", kinds=["maps"], peaks=None, bytes=old["head_bytes"], psnr=old.get("head_psnr"), with_head=old["with_head"], bd=old.get("bd")))
    out = dict(name=name, job=list(j), truth=truth, alone=alone, mean=a["mean"], singles=a["singles"], chain=a["chain"], chain_log=a["chain_log"], heads=heads, compose=compose(alone, heads),
               seconds=round(time.time() - t0, 1), search_seconds=a["seconds"])
    json.dump(out, open(path, "w")); c = out["compose"]
    print("done", name, round(time.time() - t0), "s; kept", {k: v["kept"] for k, v in a["singles"].items()}, "chain", [l["kind"] for l in a["chain_log"]], "vs best codec", None if c["vs_best"] is None else round(c["vs_best"], 4), flush=True)

JOBS = [("ctl", p, k, 2000 + 100 * i + n) for i, p in enumerate(CTL_PHOTOS) for n, k in enumerate(S.KINDS)] + [("photo", p) for p in RB.PHOTOS]
if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    with Pool(4) as p: p.map(job, JOBS, chunksize=1)
