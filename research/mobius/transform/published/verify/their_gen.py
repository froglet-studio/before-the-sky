"""Check of cfview.c against the authors' own point generator, run unchanged on a CPU.

Their ModelInfer (system/model_inference.py) is imported from their repository and called as their evaluation script calls
it: the first forward sets the frame, ten more pass unused, then points are kept while they fall inside a view (their box
test, copied from ScaleRender.compute_box_verts) until a target count, and drawn as their vertex shader places them.
Only their GPU drawing is replaced (a pixel is on when a point falls in it), and all views share one stream of points.
Two modules their utilities import but the generator never uses (tensorboard logging, matplotlib) are stubbed.

  python3 their_gen.py <their repo> <torch dir> <codes.json> <picture> <target> <out.npz> [seed]"""
import json, sys, types
import numpy as np
repo, tdir, codes, k, target, out = sys.argv[1], sys.argv[2], sys.argv[3], int(sys.argv[4]), int(sys.argv[5]), sys.argv[6]
seed = int(sys.argv[7]) if len(sys.argv) > 7 else 1
sys.path.insert(0, tdir); sys.path.insert(0, repo + "/base")
for name in ("cf", "cf.tools", "cf.tools.train_tools", "matplotlib", "matplotlib.pyplot"): sys.modules[name] = types.ModuleType(name)
sys.modules["cf.tools.train_tools"].TrainingLog = None
import torch
from system.model_inference import ModelInfer
from utils.optim_utils import make_points2d
import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import verify
torch.manual_seed(seed); np.random.seed(seed); torch.set_num_threads(1)
rows = json.load(open(codes))[k]["maps"]
code = dict(ifs_m=[[[r[0], r[1]], [r[2], r[3]]] for r in rows], ifs_t=[[r[4], r[5]] for r in rows])
model = ModelInfer(code, lf=False, naive=True)
first = make_points2d(model.forward()); carried = first[0:1].numpy().copy()
for _ in range(10): model.forward()                       # their batch_point_gen: 50 million points that are never drawn
vws = verify.views(k); R = verify.RES; img = np.zeros((len(vws), R, R), bool); cnt = [0] * len(vws); gen = 0

def box(s, tx, ty):                                        # ScaleRender.compute_box_verts
    cx, cy = tx / s, -ty / s; d = 1 / s; return cx - d, cx + d, cy - d, cy + d
def draw(j, p):                                            # point_rast_simple.vert: (s x - tx, s y + ty) in [-1, 1]^2, one pixel
    s, tx, ty = (np.float32(a) for a in vws[j]); fx = (s * p[:, 0] - tx + 1) * np.float32(512); fy = (s * p[:, 1] + ty + 1) * np.float32(512)
    ok = (fx >= 0) & (fx < R) & (fy >= 0) & (fy < R); img[j][fy[ok].astype(int), fx[ok].astype(int)] = True
for j in range(len(vws)): draw(j, carried)
while min(cnt) < target and gen < 60 * target:
    p = make_points2d(model.forward()).numpy(); gen += len(p)
    for j, v in enumerate(vws):
        if cnt[j] >= target: continue
        x0, x1, y0, y1 = box(*v); q = p[(p[:, 0] >= x0) & (p[:, 0] <= x1) & (p[:, 1] >= y0) & (p[:, 1] <= y1)][: target - cnt[j]]
        cnt[j] += len(q); draw(j, q)
meta = dict(scale=float(model.full_scale), shift=[float(x) for x in model.full_translation], in_view=cnt, generated=gen, views=vws, torch=torch.__version__)
np.savez_compressed(out, bits=np.packbits(img, axis=None), meta=json.dumps(meta)); print(json.dumps(meta))
