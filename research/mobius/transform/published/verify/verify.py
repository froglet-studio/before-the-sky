"""The published benchmark's own scoring (Djeacoumar and others 2025), rebuilt on a CPU, for any set of fractal codes.

Their pipeline, read from their repository (github.com/sshadr/chaotic-fractals, commit 0e47513, MIT):
  scripts/scale_space_eval.py   seven views a picture: the full view and two random patches in each of the zoom ranges
                                1-2, 2-4 and 4-8; every method's code, and the true code, is drawn through the same
                                renderer, which first places the code by its own point cloud's box (1.5 / longer side)
  scripts/compute_metrics.py    each view is cut to its middle 768 of 1024 pixels, a pixel counts when it is above zero,
                                and F1 and IoU are averaged over all 700 pictures
What is theirs here: the F1 and IoU functions are loaded from their file and run unchanged (the file's sha256 is checked).
What is ours: cfview.c, which stands in for their GPU point renderer (it writes the same above-zero picture), and the
view sampler below, which copies theirs but with our own random numbers, because the views they drew were not published.

  python3 verify.py render <their repo> <out dir> <arm> <codes.json> [key=maps] [first=0] [count=100]
  python3 verify.py score  <their repo> <out dir> <arm> [<arm> ...]         -> <out dir>/scores_<arm>.json
Nothing of theirs is written into this repository."""
import ast, hashlib, json, os, subprocess, sys, time
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
METRICS_SHA = "35a8ebbf31191ba860ab17479c676112f2e2d84c19e4303fbabf490506449c75"   # their scripts/compute_metrics.py as read
VIEW_SEED = 20261216      # our draw of their random views (theirs were not published)
TARGET = 50_000_000       # their total_points_per_scale: points inside each view
CAP = 4_000_000_000       # ours: points generated for one code before giving up on a view (their loop has no end)
RES, CROP = 1024, 128     # their res and crop = int(0.125 * res)

def their_metrics(repo):
    """Their f1_score and IoU, taken from their file as written."""
    path = os.path.join(repo, "base", "scripts", "compute_metrics.py"); src = open(path, "rb").read()
    if hashlib.sha256(src).hexdigest() != METRICS_SHA: raise SystemExit("their compute_metrics.py is not the file that was read")
    tree = ast.parse(src.decode()); keep = [n for n in tree.body if getattr(n, "name", None) in ("IoU", "f1_score")]
    from sklearn.metrics import f1_score as sklearn_f1_score
    ns = dict(np=np, sklearn_f1_score=sklearn_f1_score); exec(compile(ast.Module(keep, []), path, "exec"), ns)
    return ns["f1_score"], ns["IoU"]()

def views(k, seed=VIEW_SEED):
    """Their sample: the identity, then two scales uniform in each of [1,2], [2,4], [4,8], each with a shift uniform in
    +-(1 - 1/scale) on both axes (ScaleRender.__init__ and sample_view). Returned as rows (scale, tx, ty), sorted by scale."""
    rng = np.random.default_rng([seed, k]); out = [(1.0, 0.0, 0.0)]
    scales = [s for lo, hi in ((1, 2), (2, 4), (4, 8)) for s in rng.uniform(lo, hi, 2)]
    for s in scales:
        d = 1 - 1 / s; x = rng.random() * 2 * d - d; y = rng.random() * 2 * d - d; out.append((float(s), float(x), float(-y)))
    out.sort(key=lambda v: v[0]); return [tuple(float(np.float32(a)) for a in v) for v in out]

def probabilities(rows):
    """ModelInfer.optimized_probs: |det| + 0.01, normalised, in float32; then numpy's choice turns it into a cumulative table."""
    m = np.asarray(rows, np.float32); det = m[:, 0] * m[:, 3] - m[:, 1] * m[:, 2]; p = np.abs(det) + np.float32(0.01); p = p / p.sum()
    c = np.cumsum(p.astype(np.float64)); return c / c[-1]

def render(rows, vws, out, seed, target=TARGET, cap=CAP):
    exe = os.environ.get("CFVIEW", os.path.join(HERE, "cfview"))     # gcc -O3 -march=native -o cfview cfview.c -lm
    rows = np.asarray(rows, np.float32); cdf = probabilities(rows)
    text = f"{seed} {len(rows)} {len(vws)} {target} {cap}\n" + "".join(" ".join(repr(float(x)) for x in r) + "\n" for r in rows)
    text += " ".join(repr(float(x)) for x in cdf) + "\n" + "".join(f"{s!r} {tx!r} {ty!r}\n" for s, tx, ty in vws)
    r = subprocess.run([exe, out + ".raw"], input=text, capture_output=True, text=True)
    if r.returncode: raise RuntimeError(f"cfview failed: {r.returncode} {r.stderr}")
    meta = json.loads(r.stdout); img = np.fromfile(out + ".raw", np.uint8).reshape(len(vws), RES, RES); os.remove(out + ".raw")
    np.savez_compressed(out, bits=np.packbits(img, axis=None), meta=json.dumps(dict(meta, views=vws, seed=seed)))
    return meta

def load(path):
    z = np.load(path); return np.unpackbits(z["bits"]).reshape(-1, RES, RES).astype(bool), json.loads(str(z["meta"]))

def main():
    cmd, repo, out = sys.argv[1:4]
    if cmd == "render":
        arm, codes = sys.argv[4:6]; key = sys.argv[6] if len(sys.argv) > 6 else "maps"; first = int(sys.argv[7]) if len(sys.argv) > 7 else 0
        count = int(sys.argv[8]) if len(sys.argv) > 8 else 100; data = json.load(open(codes)); os.makedirs(f"{out}/{arm}", exist_ok=True)
        for k in range(first, first + count):
            e = data[k]; assert e["name"] == f"fdb_{k}"; dst = f"{out}/{arm}/fdb_{k}.npz"
            if os.path.exists(dst): continue
            t = time.time(); meta = render(e[key], views(k), dst[:-4], seed=1000 * (k + 1) + sum(map(ord, arm)) % 997)
            print(arm, k, len(e[key]), f"{time.time() - t:.1f}s", "bad" if meta["bad"] else "", "generated", meta["generated"], "short views", sum(c < TARGET for c in meta["in_view"]), flush=True)
    elif cmd == "score":
        f1, iou = their_metrics(repo)
        for arm in sys.argv[4:]:
            rows = []
            for k in range(100):
                g, gm = load(f"{out}/gt/fdb_{k}.npz"); a, am = load(f"{out}/{arm}/fdb_{k}.npz"); assert gm["views"] == am["views"]
                per = []
                for v in range(len(g)):
                    # their pictures are float RGB in [0, 1]; a hit pixel is at least 3/255 in each channel
                    i1 = np.repeat(g[v][CROP:RES - CROP, CROP:RES - CROP, None], 3, 2).astype(np.float32)
                    i2 = np.repeat(a[v][CROP:RES - CROP, CROP:RES - CROP, None], 3, 2).astype(np.float32)
                    empty = not (i1.any() or i2.any())
                    per.append(dict(scale=gm["views"][v][0], f1=float(f1(i1, i2)), iou=None if empty else float(iou(i1, i2)),
                                    gt_pixels=int(g[v][CROP:RES - CROP, CROP:RES - CROP].sum()), points=am["in_view"][v], gt_points=gm["in_view"][v]))
                rows.append(dict(name=f"fdb_{k}", bad=am["bad"], views=per))
            json.dump(rows, open(f"{out}/scores_{arm}.json", "w"))
            F = np.array([[v["f1"] for v in r["views"]] for r in rows]); I = np.array([[np.nan if v["iou"] is None else v["iou"] for v in r["views"]] for r in rows])
            print(f"{arm:14s} F1 {F.mean():.4f}  IoU {np.nanmean(I):.4f}  full view F1 {F[:, 0].mean():.4f}  zoom views F1 {F[:, 1:].mean():.4f}  undefined IoU {int(np.isnan(I).sum())}", flush=True)

if __name__ == "__main__":
    main()
