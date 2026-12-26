"""Pack a cache directory of lead_score.py or lead_soft.py (one file per arm and picture) into one JSON for the
repository:  python3 lead_pack.py <cache dir> <out.json>.  lead_table.py and lead_soft_table.py read either form."""
import sys, json, glob, os


def rnd(x): return [rnd(v) for v in x] if isinstance(x, list) else {k: rnd(v) for k, v in x.items()} if isinstance(x, dict) else round(x, 4) if isinstance(x, float) else x


def load(path):
    """{"N": {picture: maps}, "arms": {arm: {picture: scores}}} from a cache directory or a packed file."""
    if os.path.isfile(path): return json.load(open(path))
    out = dict(N={}, arms={})
    for f in sorted(glob.glob(os.path.join(path, "*.json"))):
        r = json.load(open(f)); out["N"][r["name"]] = r["N"]; out["arms"].setdefault(r["arm"], {})[r["name"]] = r.get("score", r.get("v"))
    return out


if __name__ == "__main__":
    json.dump(rnd(load(sys.argv[1])), open(sys.argv[2], "w"), separators=(",", ":"))
