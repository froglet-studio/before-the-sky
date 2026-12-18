"""cfview.c against the authors' own generator (their_gen.py), view by view, at a reduced point count.
  python3 compare_gen.py <their repo> <torch dir> <codes.json> <work dir> <target> <picture> [<picture> ...]  -> JSON lines
For each view: F1 (their function, their crop) between their generator's picture and cfview's, beside the F1 between two
cfview pictures from different random numbers. The two should be the same size if cfview draws what their code draws."""
import json, os, subprocess, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import verify
repo, tdir, codes, work, target = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], int(sys.argv[5]); os.makedirs(work, exist_ok=True)
f1, iou = verify.their_metrics(repo); data = json.load(open(codes)); tag = os.path.basename(codes)[:-5]; C = verify.CROP; R = verify.RES
for k in map(int, sys.argv[6:]):
    t = f"{work}/{tag}_{k}_theirs.npz"
    if not os.path.exists(t): subprocess.run([sys.executable, f"{HERE}/their_gen.py", repo, tdir, codes, str(k), str(target), t], check=True, capture_output=True)
    for s in (1, 2):
        if not os.path.exists(f"{work}/{tag}_{k}_c{s}.npz"): verify.render(data[k]["maps"], verify.views(k), f"{work}/{tag}_{k}_c{s}", seed=777 * s + k, target=target, cap=60 * target)
    a, am = verify.load(t); b, bm = verify.load(f"{work}/{tag}_{k}_c1.npz"); c, cm = verify.load(f"{work}/{tag}_{k}_c2.npz")
    cut = lambda x: np.repeat(x[C:R - C, C:R - C, None], 3, 2).astype(np.float32)
    row = dict(codes=tag, picture=k, scale=[am["scale"], bm["scale"], cm["scale"]], shift=[am["shift"], bm["shift"], cm["shift"]],
               theirs_vs_cfview=[round(float(f1(cut(a[v]), cut(b[v]))), 4) for v in range(len(a))], cfview_vs_cfview=[round(float(f1(cut(c[v]), cut(b[v]))), 4) for v in range(len(a))],
               pixels=[[int(x[v][C:R - C, C:R - C].sum()) for x in (a, b, c)] for v in range(len(a))], points=[am["in_view"], bm["in_view"], cm["in_view"]])
    print(json.dumps(row), flush=True)
