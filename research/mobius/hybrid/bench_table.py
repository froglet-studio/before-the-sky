"""Read bench_parts/ and print the byte-level tables; write bench.json for the page."""
import json, glob, sys, numpy as np
C = ["JPEG", "JPEG 2000", "WebP", "AVIF", "JPEG XL"]
def pct(v): return "n/a" if v is None else f"{100 * v[0]:+.1f}%"
S = [json.load(open(f)) for f in sorted(glob.glob("bench_parts/set_*.json"))]; P = [json.load(open(f)) for f in sorted(glob.glob("bench_parts/photo_*.json"))]
print("| Picture | Waves | Head | Head bytes | Head PSNR | Best standard codec at that PSNR | Ratio | Maps add (BD vs peaks-only head, best codec) |"); print("|---|---|---|---|---|---|---|---|")
rows = []
for r in S:
    ah = {k: v for k, v in r["at_head"].items() if v}; best = min(ah, key=ah.get) if ah else None; po = r.get("peaks_only")
    add = None if not po else {c: po["bd_full_vs_peaks"][c] for c in C}; addbest = None if not add or not best else add[best]
    w = {0.25: "weak", 4.0: "strong"}.get(r["ratio"], "none" if r["ratio"] == 0 else "six") if r["kind"] == "mix" else "-"
    kind = f'{r["info"]["maps"]} maps' + (f' + {r["info"]["peaks"]} peaks' if r["info"]["peaks"] else "") if r["kept"] else (f'{r["info"]["peaks"]} peaks only' if r["info"]["peaks"] else "mean only")
    ratio = None if not best else ah[best] / r["head_bytes"]
    print(f'| {r["name"]} | {w} | {kind} | {r["head_bytes"]} | {r["head_psnr"]:.1f} dB | ' + ("never reaches it" if not best else f'{ah[best]:,.0f} ({best})') + f' | {"" if ratio is None else f"{ratio:,.0f}x"} | {pct(addbest)} |')
    rows.append(dict(name=r["name"], kind=r["kind"], ratio=r["ratio"], kept=r["kept"], info=r["info"], head_bytes=r["head_bytes"], head_psnr=r["head_psnr"], at_head=r["at_head"], best=best, x=ratio,
                     bd={c: (None if r["bd"].get(c) is None else r["bd"][c][0]) for c in C}, alone=r["alone"], with_head=r["with_head"],
                     peaks_only=None if not po else dict(bytes=po["bytes"], psnr=po["psnr"], n=po["n"], with_head=po["with_head"], bd_vs_alone={c: (None if po["bd_vs_alone"][c] is None else po["bd_vs_alone"][c][0]) for c in C}, bd_full_vs_peaks={c: (None if add[c] is None else add[c][0]) for c in C})))
kept = [r for r in rows if r["kept"]]; mixk = [r for r in kept if r["kind"] == "mix"]
print("\nkept layers:", len(kept), "of", len(rows), "| >=10x fewer bytes than the best codec at the head's PSNR:", sum(1 for r in kept if r["x"] and r["x"] >= 10), "| median ratio", np.median([r["x"] for r in kept if r["x"]]) if kept else None)
for c in C:
    v = [r["peaks_only"]["bd_full_vs_peaks"][c] for r in kept if r["peaks_only"] and r["peaks_only"]["bd_full_vs_peaks"][c] is not None]
    v2 = [r["bd"][c] for r in kept if r["bd"][c] is not None]
    print(f"  {c}: maps add (full head vs peaks-only head) mean {100 * np.mean(v):+.1f}% median {100 * np.median(v):+.1f}% worst {100 * max(v):+.1f}% (n={len(v)}) | full head vs codec alone mean {100 * np.mean(v2):+.1f}%")
print("\n| Photograph | Layers kept | Peaks | Head bytes | " + " | ".join(C) + " |"); print("|---|---|---|---|" + "---|" * len(C))
ph = []
for r in P:
    r["declined"] = r["info"]["maps"] == 0 and r["info"]["peaks"] == 0
    if r["declined"]:   # nothing found: the code sends the codec's own file behind a one-byte flag (removing the mean and shifting to 128 would only clip a dark or bright photograph)
        r["with_head"] = {c: [[b + 1, p] for b, p in r["alone"][c]] for c in C}; r["bd"] = {c: [0.0, None] for c in C}; r["head_bytes"] = 1
    print(f'| {r["label"]} | {r["info"]["maps"]} maps | {r["info"]["peaks"]} | {r["head_bytes"]} | ' + " | ".join(pct(r["bd"].get(c)) for c in C) + " |")
    ph.append(dict(name=r["label"], declined=r["declined"], at_head=r["at_head"], info=r["info"], head_bytes=r["head_bytes"], head_psnr=r["head_psnr"], enlarged=r["enlarged"], bd={c: (None if r["bd"].get(c) is None else r["bd"][c][0]) for c in C}, alone=r["alone"], with_head=r["with_head"], seconds=r["seconds"], log=r.get("log")))
if ph:
    for c in C:
        v = [r["bd"][c] if r["bd"][c] is not None else 0.0 for r in ph]; print(f"  {c}: mean BD-rate {100 * np.mean(v):+.2f}%  (photographs with a non-empty head: {sum(1 for r in ph if r['head_bytes'] > 3)})")
json.dump(dict(set=rows, photos=ph, codecs=C), open("bench.json", "w"), separators=(",", ":"))
