"""Fresh practice pictures for the last leads: new random codes from the benchmark authors' own sampler.

Their generator (base/utils/improved_pretraining.py: sample_system, after Anderson and Farrell) is loaded from a clone
of their repository and run as written, with our random numbers; their own draw was not seeded, so the benchmark's
100 codes cannot be regenerated, but these come from the same distribution. The number of maps follows the
benchmark's own mix (21, 21, 14, 15, 8, 6, 8, 7 pictures with 3 to 10 maps).

  python3 fresh.py <their repo> <out codes.json> [count=24] [seed0=31000] [first name number=1000]
Entries: name fdb_<first+i>, N, maps [a, b, c, d, e, f] (x' = a x + b y + e, y' = c x + d y + f), window [x0, y0, side]
(the cloud's box, longer side 75% of the picture, as the benchmark frames its pictures)."""
import ast, json, os, sys
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import pub
repo, out = sys.argv[1], sys.argv[2]; count = int(sys.argv[3]) if len(sys.argv) > 3 else 24; seed0 = int(sys.argv[4]) if len(sys.argv) > 4 else 31000; first = int(sys.argv[5]) if len(sys.argv) > 5 else 1000
path = os.path.join(repo, "base", "utils", "improved_pretraining.py"); tree = ast.parse(open(path).read())
ns = dict(np=np); exec(compile(ast.Module([n for n in tree.body if getattr(n, "name", None) in ("sample_svs", "sample_system")], []), path, "exec"), ns)
MIX = [21, 21, 14, 15, 8, 6, 8, 7]; quota = np.floor(np.array(MIX) * count / 100 + 0.5).astype(int)
while quota.sum() > count: quota[np.argmax(quota)] -= 1
while quota.sum() < count: quota[np.argmax(np.array(MIX) * count / 100 - quota)] += 1
Ns = [n for n, q in zip(range(3, 11), quota) for _ in range(q)]; np.random.default_rng(seed0 - 1).shuffle(Ns); res = []
for i, n in enumerate(Ns):
    m = ns["sample_system"](n, rng=np.random.default_rng(seed0 + i)).astype(np.float32)        # their codes are stored as float32
    rows = [[float(m[j, 0, 0]), float(m[j, 0, 1]), float(m[j, 1, 0]), float(m[j, 1, 1]), float(m[j, 0, 2]), float(m[j, 1, 2])] for j in range(n)]
    res.append(dict(name=f"fdb_{first + i}", N=n, seed=seed0 + i, maps=rows, window=[float(x) for x in pub.window(pub.to_maps(rows))]))
json.dump(res, open(out, "w")); print("wrote", out, "maps:", [e["N"] for e in res])
