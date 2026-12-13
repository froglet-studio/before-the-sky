"""Pictures of the split for the page: each target, its self-similar part and its self-dissimilar part, drawn back in
the plane over the band the split was made on. Writes results/decompose_figs.json (PNG data URIs).

    python3 decompose_figs.py
"""
import base64
import io
import json

import numpy as np
from PIL import Image

import decompose as d

PX = 200


def to_png(Z, F, lo, hi):
    img = np.zeros((PX, PX))
    cnt = np.zeros((PX, PX))
    x = ((Z.real + 1) / 2 * (PX - 1)).round().astype(int)
    y = ((Z.imag + 1) / 2 * (PX - 1)).round().astype(int)
    ok = (x >= 0) & (y >= 0) & (x < PX) & (y < PX)
    np.add.at(img, (y[ok], x[ok]), F[ok])
    np.add.at(cnt, (y[ok], x[ok]), 1)
    seen = cnt > 0
    img[seen] /= cnt[seen]
    t = np.clip((img - lo) / (hi - lo + 1e-12), 0, 1)
    rgb = np.zeros((PX, PX, 3))
    # ink on dark: value ramp from slate to warm white; outside the band stays the page's canvas colour
    rgb[...] = np.array([10, 12, 14])
    ramp = np.stack([30 + 222 * t, 34 + 201 * t, 38 + 192 * t], -1)
    rgb[seen] = ramp[seen]
    buf = io.BytesIO()
    Image.fromarray(rgb[::-1].astype(np.uint8)).save(buf, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def main():
    d.NU, d.NV = 96, 768  # dense enough to draw
    M = 4
    tg = d.targets()
    scan = json.load(open("results/decompose_scan.json"))
    out = []
    for name in ("shell", "terrain", "craters", "creature"):
        img, true = tg[name]
        if true is None:
            b = scan[name]["scan_best_map"]
            p = None if b["p"] is None else complex(*b["p"])
            q = complex(*b["q"])
            k = b["k"][0] * np.exp(1j * b["k"][1])
        else:
            p, q, k = true["p"], true["q"], true["k"]
        a = -np.log(abs(k))
        Zb = None
        for u_out in np.linspace(1.5, -3.5, 81):
            Zt = d.band(p, q, k, M, u_out - a * M)
            if d.sample(img, Zt) is not None:
                Zb = Zt
                break
        F = d.sample(img, Zb)
        S, D = d.split(F - F.mean(), M)
        lo, hi = float(F.min()), float(F.max())
        span = hi - lo
        out.append({"name": name, "map": {"p": None if p is None else [p.real, p.imag], "q": [q.real, q.imag], "k": abs(k),
                                          "turn": float(np.angle(k))},
                    "share": d.energy(F, M), "pics": [to_png(Zb, F, lo, hi), to_png(Zb, S + F.mean(), lo, hi),
                                                      to_png(Zb, D, -span / 2, span / 2)]})
        print(name, round(out[-1]["share"], 3))
    json.dump(out, open("results/decompose_figs.json", "w"))


if __name__ == "__main__":
    main()
