"""bestof_parts/*.json -> bestof.json: the table of the best-of run, the bars, and a few small pictures for the page."""
import os, sys, json, math, io, base64
import numpy as np
from PIL import Image
import bestof as S, bench as B, run_bestof as RUN

def uri(a, size=256, q=82):
    im = Image.fromarray(np.clip(np.rint(a), 0, 255).astype(np.uint8)).resize((size, size), Image.LANCZOS); f = io.BytesIO(); im.save(f, "JPEG", quality=q); return "data:image/jpeg;base64," + base64.b64encode(f.getvalue()).decode()
def chosen(d):
    """Which head the composite sends, counted over the PSNR targets; the one sent most often."""
    cnt = {}
    for r in d["compose"]["rows"]: cnt[r["ours_head"]] = cnt.get(r["ours_head"], 0) + 1
    top = max(cnt, key=cnt.get) if cnt else "codec alone"; kinds = next((h["kinds"] for h in d["heads"] if h["label"] == top), []); return top, kinds, cnt
def row(d):
    top, kinds, cnt = chosen(d); s = d["singles"]; c = d["compose"]
    r = dict(name=d["name"], found={k: v["found"] for k, v in s.items()}, kept={k: v["kept"] for k, v in s.items()}, saved_bits={k: v["saved_bits"] for k, v in s.items()}, chain=[l["kind"] for l in d["chain_log"]],
             chain_peaks=[l["peaks"] for l in d["chain_log"]], chosen=top, chosen_kinds=kinds, chosen_counts=cnt, vs_best=c["vs_best"], per_codec=c["per_codec"], seconds=d["seconds"],
             head_bytes={h["label"]: h["bytes"] for h in d["heads"]}, bd={h["label"]: {c: (x[0] if isinstance(x, list) else x) for c, x in h["bd"].items()} for h in d["heads"]},
             best_codec=max(set(x["std_codec"] for x in c["rows"]), key=[x["std_codec"] for x in c["rows"]].count) if c["rows"] else None, targets=c["rows"])
    return r
parts = sorted(os.listdir(RUN.OUT)); D = [json.load(open(os.path.join(RUN.OUT, f))) for f in parts]
photos = [row(d) | dict(photo=d["job"][1]) for d in D if d["job"][0] == "photo"]; photos.sort(key=lambda r: RUN.RB.PHOTOS.index(r["photo"]))
ctl = []
for d in D:
    if d["job"][0] != "ctl": continue
    r = row(d); t = d["truth"]; k = t["kind"]; p = d["singles"][k]["par"]; r.update(photo=t["photo"], planted=k, truth=t["par"], planted_share=t["planted_share"], freqs=t["freqs"], found_par=p)
    r["centre_error"] = None if (k == "plane" or p is None) else float(math.hypot(p[0] - t["par"][0], p[1] - t["par"][1])); r["match"] = k in r["chosen_kinds"]; ctl.append(r)
ctl.sort(key=lambda r: (RUN.CTL_PHOTOS.index(r["photo"]), S.KINDS.index(r["planted"])))
pics = []
for d in D:
    if d["job"][0] == "ctl" and d["job"][1] == RUN.CTL_PHOTOS[0]:
        img, t = RUN.control(*d["job"][1:]); L = sum((S.draw(x) for x in d["chain"]), np.zeros((S.N, S.N))) if d["chain"] else None
        pics.append(dict(planted=t["kind"], pic=uri(img), layer=None if L is None else uri(128 + 4 * L), left=None if L is None else uri(img - L)))
pics.sort(key=lambda p: S.KINDS.index(p["planted"]))
won = [r for r in photos if r["vs_best"] is not None and r["vs_best"] <= -0.01]; cp = [r for r in ctl if r["planted"] in ("polar", "inv")]
bars = dict(A=dict(worst=max([r["vs_best"] for r in photos + ctl if r["vs_best"] is not None], default=None), worst_bytes=max((x["ours_bytes"] - x["std_bytes"] for r in photos + ctl for x in r["targets"]), default=None)),
            B=dict(won=len(won), of=len(photos), names=[r["photo"] for r in won], floor=1, stretch=3, any_kept=[r["photo"] for r in photos if any(r["kept"].values())]),
            C=dict(match=sum(r["match"] for r in ctl), of=len(ctl), saved10=sum(r["vs_best"] is not None and r["vs_best"] <= -0.10 for r in ctl), centre=sum(r["centre_error"] is not None and r["centre_error"] <= 3 for r in cp), centre_of=len(cp)))
json.dump(dict(codecs=list(B.CODECS), kinds=S.KINDS, photos=photos, controls=ctl, pics=pics, bars=bars), open("bestof.json", "w"), separators=(",", ":"))
print(json.dumps(bars)); 
for r in ctl: print(r["name"], "chosen", r["chosen"], "match", r["match"], "vs best", None if r["vs_best"] is None else round(r["vs_best"], 4), "centre err", None if r["centre_error"] is None else round(r["centre_error"], 2), "kept", r["kept"])
for r in photos: print(r["name"], "chosen", r["chosen"], "vs best", None if r["vs_best"] is None else round(r["vs_best"], 5), "kept", r["kept"], "found", r["found"], {c: round(v, 4) for c, v in r["per_codec"].items() if v is not None})
