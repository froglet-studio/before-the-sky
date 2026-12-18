"""Codes for verify.py from the benchmark's raw files (kept outside this repository).
  python3 prep.py <raw dir> <out dir>
<raw dir> holds verbatim copies of the authors' files: gt/, evol/, cuckoo/, nr/ (fdb_K.json with ifs_m, ifs_t) and
their_raw.json (the raw tensors of their method's checkpoints: au, av, psigmas, lbias for each of ten maps).

Their method's maps are decoded three ways, because the answer depends on which sign convention the QR step had on
the machine that trained them (system/blocks.py: U, _ = qr(au); V_transposed, _ = qr(av); w = U diag(sigmoid(psigmas)) V_transposed):
  their_code   Q exactly as LAPACK returns it (numpy and torch on a CPU; a Householder reflection): what their code computes here
  their_pos    Q with the diagonal of R made positive (Gram-Schmidt), second factor used as their code uses it (not transposed)
  their_old    Q with the diagonal of R made positive and the second factor transposed: the decode of our first run (pub.rows_theirs)
A map row is [m00, m01, m10, m11, t0, t1]."""
import json, os, sys
import numpy as np
RAW, OUT = sys.argv[1], sys.argv[2]; os.makedirs(OUT, exist_ok=True)
def rows(c): return [[*np.asarray(m, float).ravel().tolist(), *map(float, t)] for m, t in zip(c["ifs_m"], c["ifs_t"])]
for arm in ("gt", "evol", "cuckoo", "nr"):
    json.dump([dict(name=f"fdb_{k}", maps=rows(json.load(open(f"{RAW}/{arm}/fdb_{k}.json")))) for k in range(100)], open(f"{OUT}/{arm}.json", "w"))
def pos(a):
    q, r = np.linalg.qr(a); s = np.sign(np.diag(r)); s[s == 0] = 1; return q * s[None, :]
raw = json.load(open(f"{RAW}/their_raw.json")); out = dict(their_code=[], their_pos=[], their_old=[])
for k, e in enumerate(raw):
    assert e["name"] == f"fdb_{k}"; m = dict(their_code=[], their_pos=[], their_old=[])
    for f in e["functions"]:
        assert f["flags"]["use_qr"] and not f["flags"]["flip"] and f["opacity"] == 1.0
        au, av = np.array(f["au"], np.float32), np.array(f["av"], np.float32); s = np.diag(1 / (1 + np.exp(-np.array(f["psigmas"], np.float32)))); b = np.tanh(np.array(f["lbias"], np.float32))
        for name, w in (("their_code", np.linalg.qr(au)[0] @ s @ np.linalg.qr(av)[0]), ("their_pos", pos(au) @ s @ pos(av)), ("their_old", pos(au) @ s @ pos(av).T)):
            m[name].append([*np.asarray(w, float).ravel().tolist(), *b.astype(float).tolist()])
    for name in out: out[name].append(dict(name=f"fdb_{k}", maps=m[name]))
for name in out: json.dump(out[name], open(f"{OUT}/{name}.json", "w"))
det = lambda r: r[0] * r[3] - r[1] * r[2]
for name in out: print(name, "maps with a reflection:", sum(det(r) < 0 for e in out[name] for r in e["maps"]), "of", sum(len(e["maps"]) for e in out[name]))
a, b = out["their_code"], out["their_old"]
print("maps where their_code and their_old agree to 1e-4:", sum(np.allclose(x, y, atol=1e-4) for e, g in zip(a, b) for x, y in zip(e["maps"], g["maps"])))
print("maps where their_code is minus their_old's matrix:", sum(np.allclose(x[:4], -np.array(y[:4]), atol=1e-4) for e, g in zip(a, b) for x, y in zip(e["maps"], g["maps"])))
