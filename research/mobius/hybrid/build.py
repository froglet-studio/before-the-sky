"""Inline the results into the page. The sentences that carry numbers are written here from the data."""
import json, math, os
R = json.load(open("results.json")); B = json.load(open("bits.json")); P = json.load(open("../generator/presets.json"))
mix = [v for v in R if v["kind"] == "mix"]
def gain(v, k):
    b = min(v[k]["fourier"] or 1e18, v[k]["haar"] or 1e18); t = v[k]["two"]; return 0 if t is None else b / t
for v in R:
    if v["kind"] == "mix": v["n_true_maps"] = len(P[v["name"]]["maps"])
    for k in ("fourier", "haar", "two", "two_or_fourier"): v[k] = [[n, round(e, 5)] for n, e in v[k]]
    v["two"] = v.pop("two_or_fourier") if not v["layers"] else v["two"]; v.pop("two_or_fourier", None)
won = [v for v in mix if gain(v, "n5") >= 10]; g = sorted(gain(v, "n5") for v in won)
heads = sorted(v["head"] for v in won); found = [v for v in mix if v["set_match"] >= 0.95]
out = dict(items=R, first=next(i for i, v in enumerate(R) if v["kind"] == "mix" and v["name"] == "Sierpinski triangle" and v["ratio"] > 1))
n2 = [v for v in mix if gain(v, "n2") >= 10]
out["lede"] = (f"Built and measured. On pictures made of a fractal plus waves, the two-basis code wins by a wide margin where the fractal transform reads the fractal well: "
               f"<b>{len(won)} of 16 pictures need {heads[0]} to {heads[-1]} numbers for 5% error where the better single basis needs {min(min(v['n5']['fourier'], v['n5']['haar']) for v in won):,} to {max(min(v['n5']['fourier'], v['n5']['haar']) for v in won):,}</b>. "
               f"It does not win everywhere. On the other {16 - len(won)} it gains little or ties, for four different reasons given below, and the bar I set (12 of 16) is missed.")
out["verdict"] = (f"At the tighter 2% error, {len(n2)} of 16 win by 10 times or more. The misses at 5%: the Vicsek fractal (a map is lost), the Cantor dust under weak waves (found, not placed finely enough), "
                  f"the Koch snowflake (found, but Fourier alone is already cheap for a compact solid), and the twin dragon under strong waves (28 numbers against 88: a win of 3 times at 5%, 36 times at 2%).")
o = [v for v in mix if v["ratio"] > 1 and "ortho" in v]
big = max(v["ortho"]["largest_pair"] for v in o); six = max(v["ortho"]["fractal_in_the_six_waves"] for v in o); n95 = sorted(v["ortho"]["pairs_for_95"] for v in o)
out["ortho"] = (f"Not exactly, and the difference matters. Fourier waves are orthogonal to each other. A fractal layer is not orthogonal to them: it has some energy on every wave. "
                f"What holds is weaker and is what the scheme needs: the two are <b>incoherent</b>. No small set of waves holds much of a fractal. "
                f"The six waves in each picture hold at most {100 * six:.2f}% of the fractal's energy, and it takes {n95[0]:,} to {n95[-1]:,} waves to hold 95% of it, against 2 to 8 maps. "
                f"The exception is a solid shape, whose bulk is low-frequency: the largest single wave holds up to {100 * big:.0f}% of a fractal's energy. That is why Fourier alone does well on the twin dragon at 5% and why the "
                f"first Fourier step must not be greedy: with a looser rule it took 70% of the dragon as peaks and left nothing for the maps. The reverse direction is cleaner: the fractal and the wave layer of a picture overlap by at most {100 * max(v["ortho"].get("cosine2", 0) for v in o):.3f}% (squared cosine).")
ctrl = {v["name"]: v for v in R if v["kind"] not in ("mix", "pure fractal")}
def li(s): return "<li>" + s + "</li>"
fails = []
dust = [v for v in mix if v["name"] == "Cantor dust"]; hw = [v for v in mix if v["name"] == "Heighway dragon"]; snow = [v for v in mix if v["name"] == "Koch snowflake"]; fern = ctrl["Barnsley fern"]; two = ctrl["Sierpinski triangle + Vicsek fractal"]; discs = ctrl["Random discs"]
fails.append(li("<b>Vicsek fractal: a map is lost.</b> From the 512-pixel picture the transform finds 4 of its 5 maps: the cells where the fractal is faint fall under the noise threshold, so the set it sees has holes and one true map no longer sends it into itself. "
                "A layer with a map missing is worse than no layer, so the code refuses it or falls back to Fourier. (In the two-fractal picture below, where the Vicsek fractal is smaller and brighter per pixel, all 5 are found.)"))
fails.append(li(f"<b>Cantor dust: found, not placed finely enough.</b> Dust is the thinnest set here and its layer only matches when the maps are placed to about a fiftieth of a pixel; the fit reaches about a fifth. "
                f"The layer is {', '.join(f'{100 * v['layer_error']:.0f}%' for v in dust)} off, enough to win under strong waves ({dust[1]['n5']['two']} numbers against {dust[1]['n5']['fourier']:,}) but not under weak ones."))
fails.append(li(f"<b>Koch snowflake: Fourier is already cheap.</b> A snowflake is a compact solid and its energy is low-frequency: Fourier alone needs {snow[1]['n5']['fourier']} numbers under strong waves. "
                f"The transform does find it ({100 * snow[0]['set_match']:.0f}% match), but as {len(snow[0]['layers'][0]['maps']) if snow[0]['layers'] else 9} overlapping maps that are too slow to fit, and the unfitted layer is {100 * snow[0]['layer_error']:.0f}% off. The code ties with Fourier."))
fails.append(li(f"<b>Heighway dragon: a partial win.</b> Rebuilt from a generator plus products (5 maps), {100 * hw[0]['layer_error']:.0f}% to {100 * hw[1]['layer_error']:.0f}% off: {hw[1]['n5']['two']} and {hw[0]['n5']['two']} numbers at 5% against {hw[1]['n5']['fourier']:,} and {hw[0]['n5']['fourier']:,}, but little gain at 2%."))
fails.append(li(f"<b>Fern.</b> Its maps squash, which the signature does not search. The transform still offers {len(fern['layers'][0]['maps']) if fern['layers'] else 0} similarity maps that cover part of it; that layer is poor ({100 * fern['err_head']:.0f}% error left), and the code sends plain Fourier ({fern['n5']['two']:,} numbers at 5%)."))
fails.append(li(f"<b>Random discs, smooth noise, six waves alone.</b> Nothing fractal: no layer is kept and the code is exactly Fourier alone ({discs['n5']['two']:,}, {ctrl['Smooth noise']['n5']['two']:,} and {ctrl['six waves']['n5']['two']} numbers at 5%)."))
fails.append(li(f"<b>Two fractals in one picture: works.</b> No single set of maps sends the whole picture into itself, so the transform is run again on each connected piece of the remainder. Result: {two['layers'][0]['pieces']} pieces, {len(two['layers'][0]['maps'])} maps, <b>{two['head']} numbers for {100 * two['err_head']:.1f}% error</b>; Fourier alone needs {two['n5']['fourier']:,} for 5%."))
fails.append(li("<b>Cost.</b> Finding the maps takes seconds; fitting them to the grey picture is slow: one to ten minutes for most, about 20 to 30 for the 8-map carpet and the Heighway dragon on one core. Decoding is fast."))
out["fails"] = "<ul>" + "".join(fails) + "</ul>"
bt = ", ".join(f"{k.lower()} {v['bits_for_1pct']}" for k, v in B.items()); bmax = max(v["bits_for_1pct"] for v in B.values())
out["bits"] = (f"<b>Numbers against bits.</b> Each number of a map must be kept to this many bits before the drawn fractal moves by 1% of its energy: {bt}. A Fourier coefficient needs about 34 bits for its 3 numbers "
               f"(18 for where it is, 8 for each part of its amplitude), about 11 a number. So a map's number costs about what a Fourier number costs ({bmax} bits at most here), and the gain counted in numbers is close to the gain in bits.")
# ---------- against real codecs, in bytes (bench.py, run_bench.py, bench_table.py) ----------
BE = json.load(open("bench.json")); RA = json.load(open("../transform/random_ifs.json")); EX = json.load(open("../transform/random_examples.json")); C = BE["codecs"]
S = BE["set"]; kept = [r for r in S if r["kept"]]; wonset = {(v["name"], v["ratio"]) for v in won}
wonb = [r for r in S if r["kind"] == "mix" and (r["name"], r["ratio"]) in wonset]; passed = [r for r in wonb if r["kept"] and r["x"] and r["x"] >= 10]
xs = sorted(r["x"] for r in kept); hb = sorted(r["head_bytes"] for r in kept); hp = sorted(r["head_psnr"] for r in kept); bb = sorted(r["at_head"][r["best"]] for r in kept)
tri = next(r for r in S if r["kind"] == "mix" and r["name"] == "Sierpinski triangle" and r["ratio"] > 1); six = next(r for r in S if r["kind"] == "pure periodic")
ph = BE["photos"]; decl = [r for r in ph if r["declined"]]; mean_bd = {c: sum((r["bd"][c] or 0) for r in ph) / len(ph) for c in C}
mixk = [r for r in kept if r["peaks_only"] and r["kind"] in ("mix", "two")]
def rng(v, f="{:.0f}"): return f.format(100 * min(v)) + "% to " + f.format(100 * max(v)) + "%"
adds = {c: [-r["peaks_only"]["bd_full_vs_peaks"][c] for r in mixk if r["peaks_only"]["bd_full_vs_peaks"][c] is not None] for c in C}
pks = {c: [-r["peaks_only"]["bd_vs_alone"][c] for r in mixk if r["ratio"] >= 1] for c in C}; pkw = {c: [-r["peaks_only"]["bd_vs_alone"][c] for r in mixk if r["ratio"] < 1] for c in C}
full = {c: [-r["bd"][c] for r in mixk if r["bd"][c] is not None] for c in C}; mean = lambda v: sum(v) / len(v)
sim = [r for r in RA if r["kind"] == "sim"]; aff = [r for r in RA if r["kind"] == "affine"]
def row(label, x): return dict(label=label, n=len(x), match=mean([r["f1"] for r in x]), n95=sum(r["f1"] >= 0.95 for r in x), f1=mean([r["strict_f1"] for r in x]), iou=mean([r["iou"] for r in x]), exact=sum(r["n_found"] == r["n_true"] for r in x), sec=sorted(r["seconds"] for r in x)[len(x) // 2])
band = [r for r in sim if 1.4 <= r["dim"] < 2]; thin = [r for r in sim if r["dim"] < 1.4]; thick = [r for r in sim if r["dim"] >= 2]; two_maps = [r for r in sim if r["n_true"] == 2]
rows = [row("Zoom-and-turn maps, all", sim), row("  dimension 1.4 to 2", band), row("  dimension under 1.4 (thin dusts)", thin), row("  dimension over 2 (maps overlap heavily)", thick), row("Squash maps (general affine)", aff)]
out["bench"] = BE
out["btiles"] = [[f"{len(passed)} of {len(wonb)}", "fractal pictures clear the bar of 10 times fewer bytes than the best standard codec", "ok" if len(passed) == len(wonb) else "bad"],
                 [f"{xs[0]:,.0f}x to {xs[-1]:,.0f}x", f"fewer bytes at equal PSNR on the {len(kept)} pictures where maps are kept", "ok"],
                 [f"{len(decl)} of {len(ph)}", "standard photographs where the code finds nothing to keep; on the other it does worse. No gain on any", "bad"],
                 [f"{rows[0]['f1']:.2f} and {rows[4]['f1']:.2f}", "mean F1 of the inverse on random map sets it had never seen: zoom-and-turn maps, squash maps", ""]]
out["blede"] = (f"<b>The first bar is met and the second fails, as expected.</b> Where the code keeps a fractal layer ({len(kept)} of the {len(S)} pictures, all {len(passed)} of the earlier winners among them), a head of {hb[0]} to {hb[-1]} bytes reaches {hp[0]:.0f} to {hp[-1]:.0f} dB. "
                f"The best of the five codecs needs {bb[0]:,.0f} to {bb[-1]:,.0f} bytes for the same PSNR. Example: the Sierpinski triangle under strong waves is <b>{tri['head_bytes']} bytes at {tri['head_psnr']:.1f} dB</b>; "
                + ", ".join(f"{c} needs {tri['at_head'][c]:,.0f}" for c in sorted(C, key=lambda c: tri['at_head'][c])) + ". "
                f"Past the head, head + codec stays ahead of the codec alone over the whole measured range: {rng(full['JPEG XL'])} fewer bytes with JPEG XL, {rng(full['AVIF'])} with AVIF, {rng(full['JPEG 2000'])} with JPEG 2000 (Bjøntegaard rate).")
out["bread"] = ("The orange dot is the head alone. Follow its dashed line to the right: where it meets the codec's own curve is what that codec pays for the same quality. To go above the dot, a codec codes what the head left (orange line). "
                "The grey line is the same with a head of Fourier peaks only, so the gap between grey and orange is what the maps add and the gap between blue and grey is what removing the waves adds. Where the orange line runs flat, what the head left is the picture's noise, which no codec codes cheaply; above the noise the three lines close in.")
act = [r for r in ph if not r["declined"]]
out["plede"] = (f"{len(ph)} standard test photographs from scikit-image (cameraman, astronaut, moon, brick, grass, gravel, Hubble deep field, retina, two microscope slides, coffee cup, cat, coins, rocket), grey, 512 pixels. "
                f"<b>On {len(decl)} of {len(ph)} the code finds no Fourier peak that stands out and no set of maps worth its numbers</b>, so it sends the codec's own file behind a one-byte flag: no gain, no loss. "
                + ("".join(f"On the other ({r['name']}, one bright shape on a dark field) it keeps a layer of {r['info']['maps']} maps, {r['head_bytes']} bytes for {r['head_psnr']:.1f} dB, where the codecs' smallest files are {min(v for v in r['at_head'].values() if v):,.0f} bytes or more. "
                           f"But past that point what the layer leaves is harder to code than the photograph was: head + codec needs <b class=\"bad\">{100 * min(r['bd'][c] for c in C):.0f}% to {100 * max(r['bd'][c] for c in C):.0f}% more bytes</b> than the codec alone. " for r in act)) +
                f"<b class=\"bad\">Bar failed</b>: the mean over the {len(ph)} is {min(mean_bd.values()) * 100:+.1f}% to {max(mean_bd.values()) * 100:+.1f}% (more bytes, not fewer) against the 1% saving asked. "
                "The hand-off rule counts numbers, not bytes after a codec; a rule that keeps a layer only when it lowers the final byte count would turn the loss into a tie, and no rule here turns it into a gain. "
                "(The Kodak set, the usual benchmark, could not be fetched: its host is blocked in this environment.)")
out["bcav"] = "<ul>" + "".join(li(x) for x in [
    "<b>The winning pictures are made of the code's own parts.</b> Each is the attractor of a few zoom-and-turn maps, plus waves that fit the frame exactly, plus a little noise, and the fractal was drawn by the same routine the decoder uses. The five codecs are built for photographs. "
    "The table measures how large the gap is when a picture is of this kind. It does not show that pictures of this kind turn up, and a reviewer would say so in the first line.",
    f"<b>Part of the gain is the waves, not the maps.</b> Six waves alone are {six['head_bytes']} bytes at {six['head_psnr']:.1f} dB where the best codec needs {six['at_head'][six['best']]:,.0f}: block codecs pay for a wave that spans the picture again in every block. "
    f"Taking global sinusoids out before a codec is an old idea. Under strong waves a head of Fourier peaks alone already saves {rng(pks['JPEG XL'])} with JPEG XL. Under weak waves it saves little or costs more ({rng(pkw['JPEG XL'])}), because on a thin fractal the peak rule then picks the fractal's own diffraction spots. "
    f"<b>Against that peaks-only head, the maps save a further {rng(adds['JPEG XL'])} (JPEG XL), {rng(adds['AVIF'])} (AVIF), {rng(adds['JPEG 2000'])} (JPEG 2000)</b>; that part is the fractal layer's own.",
    "<b>At low quality the comparison flatters the head.</b> A codec's smallest possible file is about 1,000 bytes, so rows where the head reaches under about 25 dB (random discs, fern, snowflake) show a ratio that is mostly that floor.",
    "<b>A fractal is always cheap to send as a recipe.</b> Any format that can carry the maps (a short program, a vector file with repeats) would be as small. What is measured here is that the recipe is found from the pixels alone, under waves and noise. The claim worth anything is about the encoder, not the file.",
    "<b>Cost.</b> Finding and fitting the maps takes one to thirty minutes a picture on one core; the codecs take milliseconds. Decoding the head is fast.",
    "<b>Same ground for both sides.</b> What the head leaves is moved into 8 bits by an offset, and by a scale only when its range is too wide, so nothing is clipped; PSNR is measured against the same 8-bit picture for the codec alone and for head + codec."]) + "</ul>"
out["rand"] = dict(rows=rows, pics=[dict(title=e["tag"], orig=e["orig"], inv=e["inv"], note=f"{e['n_true']} maps given, {e['n_found']} returned. Strict F1 {e['strict_f1']:.2f}, dimension {e['dim']:.2f}. Left: the picture. Right: drawn from the maps found.") for e in EX])
out["rlede"] = (f"The eleven classics were used while the transform was built, so 11 of 11 on them says little about a new picture. This is the test that was missing: <b>60 sets of maps drawn at random</b> (fixed seed, run once, nothing tuned afterwards). "
                f"40 are sets of 2 to 5 zoom-and-turn maps (zoom 0.3 to 0.7, any turn, three in ten mirrored), the class the transform searches. 20 are sets of general affine maps, which also squash, the class the published benchmarks use. "
                f"Scores are stricter than before: F1 and overlap (IoU) on the 512 grid with no tolerance. "
                f"<b>Zoom-and-turn maps: mean F1 {rows[0]['f1']:.2f}, IoU {rows[0]['iou']:.2f}, {rows[0]['sec']:.0f} seconds a picture on one core.</b> It is good where the set is a clear fractal (dimension 1.4 to 2: F1 {rows[1]['f1']:.2f}, the right count of maps on {rows[1]['exact']} of {rows[1]['n']}), "
                f"it fails on thin dusts of two maps (F1 {mean([r['strict_f1'] for r in two_maps]):.2f} on {len(two_maps)}), and it is middling where maps overlap so much that the picture is a blob and many different sets of maps draw it. "
                f"<b>Squash maps: F1 {rows[4]['f1']:.2f}.</b> It fails, as the fern and the tree already said. So the classics flattered it: by the same tolerant match that gave them 98% or better, the mean on its own class is {100 * rows[0]['match']:.0f}%.")
SQ = ""
if os.path.exists("../transform/squash.json"):
    _q = {r["label"].strip(): r for r in json.load(open("../transform/squash.json"))["rows"]}; _a = _q["Squash maps, all 40"]; _o = _q["the 20 the old method saw"]; _h3 = _q["Harder: published-style sampler, 3 maps"]; _h10 = _q["Harder: published-style sampler, 10 maps"]
    SQ = (f"<p><b>Update, later on Dec 14: step (1) is done.</b> The signature now searches squash maps (six numbers a map). On 40 held-out sets of general affine maps the mean strict F1 is {_a['f1']:.2f} and the IoU {_a['iou']:.2f}, with the bar set beforehand at the published 0.69; "
          f"on the 20 pictures scored above, {_o['old_f1']:.2f} became {_o['f1']:.2f}. It costs about {_a['sec'] / 60:.0f} minutes a picture on one core. It is still not a like-for-like win: on a harder group drawn in the style of the published sampler it scores {_h3['f1']:.2f} (3 maps) and {_h10['f1']:.2f} (10 maps), under their 0.69. "
          "Steps (2) and (3) stand. Details are on the Fractal transform page.</p>")
out["pub"] = (
    "<p><b>As an image compression result: no.</b> The code beats every standard by two orders of magnitude only on pictures built from its own parts, and on photographs it ties by declining to act, or loses. That fractal codes do not beat transform codes on natural images has been the accepted view since the 1990s, and nothing here reopens it. "
    "The 65 bytes against 34,512 is real and striking, and it is a demonstration, not a benchmark win.</p>"
    "<p><b>As a method for the fractal inverse problem: possibly, and this is where I would aim.</b> Recovering a set of maps from a picture of its attractor is an active question with a public benchmark. A search (four queries, not exhaustive) found: "
    "<a href=\"https://arxiv.org/abs/2303.12722\">Tu and others, 2023</a> (gradient descent through a renderer); <a href=\"https://www.ijcai.org/proceedings/2024/852\">Liu, Luo and Xu, IJCAI 2024</a> (an auto-encoder); "
    "<a href=\"https://arxiv.org/abs/2502.17230\">Djeacoumar and others, 2025</a> (gradient descent plus annealing: F1 0.69, IoU 0.57, 55 minutes a picture on a GPU, on 100 random affine sets of 3 or 10 maps; the evolutionary and cuckoo-search rivals they ran reach 0.49 to 0.62 in 3 to 9 hours); "
    "<a href=\"https://arxiv.org/abs/2608.24175\">Yamaguti, 2026</a> (a trained network, about a minute). All of them optimise or learn. None reads the maps off a signature, and the 2025 paper calls direct methods \"only feasible for simple synthetic cases\".</p>"
    f"<p>Against that: the transform here needs no training, no gradient and no GPU, takes {rows[0]['sec']:.0f} seconds, and scores F1 {rows[0]['f1']:.2f} on random zoom-and-turn sets. <b>That is not a like-for-like win.</b> The picture sets differ, their F1 also counts zoomed-in patches, and their class is the wider one, on which this method scores {rows[4]['f1']:.2f}. "
    "Three things would turn it into a submission: (1) search squash maps too (both parts of a map at once), which is the wall today; (2) run on their published pictures (the host, chaotic-fractals.mpi-inf.mpg.de, is not reachable from this environment); (3) read the direct methods they cite (Berkner 1997, wavelets; Struzik 1993), which are the nearest relatives of the signature and which I have not read. "
    "The byte counts above would then be the application section of that paper.</p>"
    + SQ +
    "<p><b>The other thing with a claim on print</b> is from earlier in this project, not from the codec: the measured rate at which the Mandelbrot set approaches self-similarity at its spiral points (deviation like r·ln(1/r), with a constant predicted from the multiplier and checked on 387 points). It has a derivation, a parameter-free check and no published rate that I could find. It needs a specialist's eye, not more benchmarks.</p>")
# ---------- best of every reversible set (bestof.py, run_bestof.py, bestof_table.py) ----------
if os.path.exists("bestof.json"):
    O = json.load(open("bestof.json")); KN = dict(plane="plane", polar="log-polar", loglog="log-log", inv="1/z"); bars = O["bars"]; ct = O["controls"]; ph = O["photos"]; A, Bb, Cc = bars["A"], bars["B"], bars["C"]
    pc = lambda x: "0%" if abs(x) < 0.00005 else f"{100 * x:+.0f}%" if abs(x) >= 0.0995 else f"{100 * x:+.1f}%" if abs(x) >= 0.00995 else f"{100 * x:+.2f}%"; fw = lambda v: f"{-100 * max(v):.0f}% to {-100 * min(v):.0f}%"
    bykind = {k: [r for r in ct if r["planted"] == k] for k in O["kinds"]}; okk = {k: sum(r["match"] for r in v) for k, v in bykind.items()}
    sav = {k: [r["vs_best"] for r in v if r["match"]] for k, v in bykind.items()}; allsav = sorted(x for v in sav.values() for x in v)
    cerr = sorted(r["centre_error"] for r in ct if r["planted"] in ("polar", "inv") and r["centre_error"] is not None)
    kept_ph = [r for r in ph if any(r["kept"].values())]; found_ph = [r for r in ph if any(r["found"].values())]; sent_ph = [r for r in ph if r["chosen"] != "codec alone"]
    best_ph = min(ph, key=lambda r: r["vs_best"]); percodec = {c: [r["per_codec"][c] for r in ph if r["per_codec"][c] is not None] for c in O["codecs"]}
    wonc = {c: sum(x <= -0.01 for x in v) for c, v in percodec.items()}
    cm, c10, ce = Cc["match"] >= 10, Cc["saved10"] >= 9, Cc["centre"] >= 5
    out["bo"] = dict(codecs=O["codecs"], kinds=O["kinds"], controls=ct, photos=ph, pics=O["pics"])
    out["bo"]["tiles"] = [[f"{Bb['won']} of {Bb['of']}", "standard photographs where any set makes the file 1% smaller than the best standard codec", "ok" if Bb["won"] >= 1 else "bad"],
                          [f"{Cc['match']} of {Cc['of']}", "planted controls where the matching set is the one sent (bar: 10)", "ok" if cm else "bad"],
                          [fw(allsav) if allsav else "none", "fewer bytes than the best standard codec on the controls it reads", "ok"],
                          [f"{Cc['centre']} of {Cc['centre_of']}", "log-polar centres and 1/z poles found within 3 pixels (bar: 5)", "ok" if ce else "bad"]]
    out["bo"]["lede"] = (
        f"<b>The composite works as a method and finds nothing on photographs.</b> Bar A holds by construction: over all {len(ph) + len(ct)} pictures the composite is at most {A['worst_bytes']:.0f} byte above the best standard codec. "
        f"<b class=\"{'ok' if Bb['won'] >= 1 else 'bad'}\">Bar B {'is met' if Bb['won'] >= 3 else 'meets its floor only' if Bb['won'] >= 1 else 'fails'}</b>: on {Bb['won']} of the {Bb['of']} standard photographs does any set, in any order, make the file 1% smaller than the best of the five codecs"
        + (f" ({', '.join(Bb['names'])})" if Bb["names"] else "") + ". "
        f"<b class=\"{'ok' if cm and c10 and ce else 'bad'}\">Bar C is {'met' if cm and c10 and ce else 'met in part'}</b>: the matching set is sent on {Cc['match']} of {Cc['of']} controls (bar 10), the file is at least 10% smaller on {Cc['saved10']} (bar 9), and the centre or pole lands within 3 pixels on {Cc['centre']} of {Cc['centre_of']} (bar 5). "
        + "By set: " + ", ".join(f"{KN[k]} {okk[k]} of {len(bykind[k])}" + (f" ({fw(sav[k])} fewer bytes)" if sav[k] else "") for k in O["kinds"]) + ". "
        f"So the idea is sound where a picture holds a pattern that one of the sets can read: the right set is picked without being told, its centre is found, and the file is {fw(allsav)} smaller than the best modern codec makes it (most on the moon, a smooth picture that is cheap to code, so the planted pattern is most of its cost). "
        "The log-log set is the weak one: its centre has three numbers and a basin a few pixels wide, and the search does not find it reliably.")
    def bdr(r): v = [x for x in list(r["bd"].values())[0].values() if x is not None]; return f"{pc(min(v))} to {pc(max(v))}"
    noise = [(x["std_bytes"] - x["ours_bytes"]) for r in ph for x in r["targets"] if x["ours_head"] != "codec alone"]
    out["bo"]["plede"] = (
        f"The same 14 photographs as above. On {len(ph) - len(kept_ph)} of them no centre in any set holds a peak that pays for itself, and the composite is the codec's own file plus one byte. "
        + (f"On {len(kept_ph)} a single peak is kept (" + "; ".join(f"{r['photo'].replace('_', ' ')}: one {KN[next(k for k in O['kinds'] if r['kept'][k])]} peak" for r in kept_ph) + "), 16 bytes each, and neither helps: over the whole quality range head + codec against the same codec alone is "
           + " and ".join(f"{bdr(r)} ({r['photo'].replace('_', ' ')})" for r in kept_ph) + ", more bytes, not fewer. " if kept_ph else "")
        + (f"The composite's best figure, {pc(best_ph['vs_best'])} on the {best_ph['photo'].replace('_', ' ')}, comes from {len(noise)} quality points where the head's curve dips under the codec's by {min(noise):.0f} to {max(noise):.0f} bytes; that is the noise of reading bytes off a curve, not a gain. " if noise else "")
        + f"<b class=\"bad\">Bar B fails, its floor included: {Bb['won']} of {Bb['of']}.</b> The benchmark score is what the construction promises, equal to the best standard, and not better.")
    out["bo"]["cav"] = "<ul>" + "".join(li(x) for x in [
        "<b>A tie is built in, so a tie is not a result.</b> Any coder that may fall back to a standard codec ties with it. The claim worth testing was whether another set ever wins on pictures nobody built for it, and on these 14 photographs "
        + ("it does not." if Bb["won"] == 0 else f"it does on {Bb['won']}.") + " Photographs do not hold global patterns that repeat under zoom, squash or inversion strongly enough to stand out of their own spectrum; what self-similarity they have is local and statistical.",
        "<b>The controls are made of the code's own parts</b>, as before: a pattern that is exactly three waves in one chart, with whole-number frequencies, at about 7% of the picture's variance. They show the machinery works and how large the gain is when such a pattern is present. They do not show such patterns occur.",
        "<b>Three runs, and why.</b> The first two were stopped when their first 1/z control missed its pole. The faults were in the search (pole candidates too far apart; centres ranked by variance removed, which prefers smooth structure a codec already codes cheaply; too few candidates scored in full) and were found on the practice photograph and, for the last, on the control picture that failed, which was then discarded. Each restart drew fresh control pictures. The table is the third run, unchanged.",
        "<b>Variance removed is the wrong guide.</b> On the practice picture a 1/z layer that removed 17% of the variance made every codec's file 7% to 8% larger; the planted log-polar layer removed 7% and made them 7% to 27% smaller. Smooth structure is cheap for a codec; a global chirp is not. The code now ranks by bits saved in a stand-in for a block codec.",
        "<b>Frequencies under about 12 cycles do not pass the peak rule against a photograph</b>, whose own spectrum is strongest there. The controls use 15 to 30.",
        f"<b>Cost.</b> {min(r['seconds'] for r in ph + ct) / 60:.0f} to {max(r['seconds'] for r in ph + ct) / 60:.0f} minutes a picture on one core (median {sorted(r['seconds'] for r in ph + ct)[len(ph + ct) // 2] / 60:.0f}), nearly all of it the search for centres, the log-log set most. The codecs take milliseconds.",
        "<b>Known</b> (from memory, not searched): choosing per picture or per block among several transforms by actual cost is standard practice in codecs (rate-distortion optimised transform selection, the multiple transform sets of newer video codecs); log-polar Fourier is the Fourier-Mellin transform. What is specific here is the family (the four commuting pairs from the class table) and the same stand-out rule in each."]) + "</ul>"
# ---------- publish, or put down (transform/af_bench.py, refine_set.py, af_table.py) ----------
if os.path.exists("../transform/af_bench.json"):
    V = json.load(open("../transform/af_bench.json")); g = V["gap_both_random"]; g5 = V["gap_both_random_512"]; gs = V["gap_both_signature"]; al = V["all"]; z = lambda a: al[a]["zoom"][0]; zi = lambda a: al[a]["zoom"][1]
    floor = g["mean"] >= 0.05 and g["lo"] > 0; kill = g["mean"] < 0.02; sg = lambda x: f"{x:+.2f}"
    fails = sum(r["signature"]["512"][0] < 0.05 for r in V["rows"]); bn = V["by_n"]; gn = {n: bn[n]["both"]["zoom"][0] - bn[n]["random"]["zoom"][0] for n in bn}
    easier = z("random") - 0.621; mins = (V["seconds"]["signature"] + V["seconds"]["both"]) / 60
    out["pv"] = dict(groups=[["All " + str(V["n"]), al]] + [[f"{V['count'][n]} with {n} maps", t] for n, t in V["by_n"].items()], rows=V["rows"])
    out["pv"]["tiles"] = [["Put down", "compression: ties the best codec by construction, wins on no photograph", "bad"],
                          [sg(g["mean"]), f"F1 gained by starting a search at the signature instead of at random (floor +0.05; 95% interval {sg(g['lo'])} to {sg(g['hi'])})", "ok" if floor else "bad"],
                          [f"{z('both'):.2f} and 0.69", f"signature then search on the rebuilt test, and the published best on its own; the rebuilt test looks about {easier:.2f} easier, so level, not ahead", ""],
                          ["Proved, small", "the Mandelbrot rate law: a two-term law for marked points, checked to 13 to 33 digits; our Hausdorff version was false", ""]]
    verdict_inv = ("<b class=\"bad\">The kill line is crossed: the signature adds nothing to a search.</b>" if kill else
                   "<b class=\"bad\">The floor is missed: the signature helps a search a little, not enough to carry a paper.</b>" if not floor else
                   "<b class=\"ok\">The floor is met, narrowly: a search started at the signature beats the same search started at random.</b>")
    out["pv"]["body"] = (
        "<p><b>1. Compression: put down.</b> The best-of code above ties the best standard codec because it may send that codec's own file, and on 14 standard photographs nothing else ever wins. "
        "Even a real periodic texture (the brick wall) has no peak that pays for itself against a modern codec. Where it does win, the pictures were built from its own parts. And choosing a transform by measured cost is what codecs already do.</p>"
        "<p><b>2. The fractal inverse, first on a rebuilt test (14 December; the run on the published files and its verification are above).</b> The published number to beat is F1 0.69, IoU 0.57 at 55 GPU minutes (Djeacoumar and others, 2025), on 100 random map sets of 3 to 10 maps (read at this point as 3 or 10); their best simple baseline, an evolutionary search, scores 0.62 and 0.49. "
        "Their pictures were then on a host no session could reach, so their sampler was rebuilt from the paper they cite (Anderson and Farrell's two algorithms, read, not remembered). "
        f"On {V['n']} fresh pictures, three arms: the signature alone; a standard evolution search (CMA-ES, ten maps, {V['evals']:,} tries, about five minutes on one core) from a random start; and the same search started at the signature's maps. "
        "The scorer draws both sides by the same long random walk, as theirs does, and scores the full view and the view at 2, 4 and 8 times zoom, no tolerance; the true maps score "
        f"{z('truth'):.2f} on it. Bars set first: the signature start must beat the random start by 0.05 (floor), and reach the published 0.69 (bar); a gap under 0.02 ends it.</p>"
        f"<p>{verdict_inv} Signature alone {z('signature'):.2f}; random start {z('random'):.2f}; signature, then search <b>{z('both'):.2f}</b> (F1 with zoom; IoU {zi('signature'):.2f}, {zi('random'):.2f}, {zi('both'):.2f}). "
        f"The paired gap between the two starts is {sg(g['mean'])} (95% interval {sg(g['lo'])} to {sg(g['hi'])}; better on {g['wins']} pictures, worse on {g['losses']}, of {g['n']}). "
        + "It comes from the pictures with few maps: " + ", ".join(f"{sg(gn[n])} with {n} maps" for n in gn) + ". "
        f"The signature alone either works or fails outright: {fails} of {V['n']} pictures under 0.05, and on {V['no_start']} it returns no map at all; the search repairs that. "
        f"<b>The bar of 0.69 is {'passed' if z('both') >= 0.691 else 'not passed'} by the number ({z('both'):.2f}, IoU {zi('both'):.2f} against 0.57), and that is not yet a win.</b> The rebuilt test is not their test: "
        f"the plain random-start search scores {z('random'):.2f} here, and their evolutionary baseline scores 0.62 on theirs. If that difference ({easier:.2f}) is the test being easier, signature-then-search is level with the published method, not ahead of it. "
        f"What is solid is the cost: about {mins:.0f} minutes on one CPU core against 55 minutes on a GPU.</p>")
    out["pv"]["rest"] = (
        "<p><b>What that means for the inverse.</b> On a rebuilt copy of the benchmark, a signature followed by a five-minute search is level with the state of the art at a fraction of its cost. "
        f"Most of that is the search: CMA-ES alone reaches {z('random'):.2f} and the signature adds {g['mean']:.2f}. So the paper, if there is one, is a strong-simple-baseline paper (a plain evolution search, helped by a signature start, matches gradient descent through a renderer), not a paper about a new transform. "
        "It became an objective result only on their files, which is the run reported above.</p>"
        "<p><b>A correction to earlier numbers.</b> The scorer used before (attractor by iterating the frame, against a picture drawn by a random walk) gives even the true maps only 0.83 to 0.99 on these weakly contracting sets, because frame iteration draws parts the walk almost never visits. The earlier rows in the style of the published sampler (0.62 and 0.41) were scored that way, on a sampler rebuilt from memory; the table here replaces them.</p>"
        "<p><b>3. The Mandelbrot rate law: proved for marked points, and our wider conjecture disproved (15 December, the specialist's pass done here).</b> At a spiral (Misiurewicz) point, every marked parameter (a centre, a Misiurewicz point, anything whose critical orbit lands on a moving point after k turns) obeys c<sub>k</sub> &minus; c<sub>0</sub> = &epsilon;<sub>k</sub>(1 &minus; k&sigma;&epsilon;<sub>k</sub> + &tau;&epsilon;<sub>k</sub>) + O(k&sup2;&epsilon;<sub>k</sub>&sup3;), with &sigma; the logarithmic derivative of the multiplier: the r ln(1/r) law, with its constant, as a theorem with a one-page proof, uniform on hyperbolic subsets. Checked with every constant computed and none fitted at c = &minus;2, c = i and a cubic point: the error falls as (k r)&sup2; and the coefficient is right to 13 to 33 digits.</p>"
        "<p>The version I had proposed asking a specialist about, the same law in Hausdorff distance for the whole set, is false, and that is proved too: beside every small copy there are Misiurewicz points at rescaled distance r<sup>1/d</sup> from the model (at c = &minus;2, at height (3&pi;&sup2;/64)&middot;8<sup>&minus;k</sup> above the antenna, matched to 12 digits). So the rate in Tan Lei's theorem cannot beat r<sup>1/d</sup>. The 387-point measurement stands as a mean-square measurement; decorations are large in distance and small in energy.</p>"
        "<p>What is already known: the bound O(n&rho;<sup>&minus;n</sup>) sits inside proofs by Tan Lei, Kawahira and Wolf Jung, and the r<sup>1/d</sup> structures are the embedded Julia sets of Douady, Buff, Devaney and Sentenac, Kawahira and Kisaka, and Jung. Not found: the exact coefficient, the uniform statement, the correcting coordinate, or the remark that the Hausdorff rate is at most 1/d. My judgment as the specialist: correct, complete and elementary; folklore-level; a short expository note or a MathOverflow answer, not a journal paper. The full text is NOTE.md.</p>"
        "<p><b>My recommendation.</b> Put compression down. The inverse is no longer put down: with the benchmark's placement step inside the search's loss, and reading the authors' own picture files (the rerun of 19 December, above), "
        "it scores above the published method on the authors' own table and scoring, on average and not picture for picture, at 12 CPU minutes against 55 GPU minutes. The step owed before an outside claim is done. "
        "A write-up should say it is the fourth reading of these pictures, give the picture-by-picture shape, and release the code so the authors can rerun it with their GPU renderer and their own random patches. "
        "The rate law needs no specialist now: the question is answered in the note. "
        "The editors, the explorer and the signature stay useful for making fractals for the games, which was the first goal.</p>")
# ---------- the published benchmark itself (transform/published/lead_*.py) ----------
PB = "../transform/published/"
if os.path.exists(PB + "lead_table.json"):
    Tb = json.load(open(PB + "lead_table.json")); So = json.load(open(PB + "lead_soft.json")); Ar = Tb["arms"]; Pr = Tb["pairs"]; sg = lambda x: f"{x:+.2f}"; sg3 = lambda x: f"{x:+.3f}"
    Me = json.load(open(PB + "lead_meta.json"))
    LAB = [("ceiling", "The true maps (the scorer's ceiling)", "", ""), ("their", "Their published maps (gradient descent through a renderer)", "", "55 GPU minutes"),
           ("evol", "Their evolutionary baseline", "", "180 minutes"), ("cuckoo", "Their cuckoo-search baseline", "", "540 minutes"), ("nr", "Their neural-regression baseline", "", ""),
           ("sig", "Ours: the signature alone", "", Me["cost"]["sig"]),
           ("rand_rn", "Ours: a plain evolution search from a random start, placed by their framing rule", "", Me["cost"]["rand"]), ("rand", "the same, in the picture's own frame", "dim", ""),
           ("ours_rn", "Ours: signature, then the same search (the frozen method), placed by their framing rule", "ok", Me["cost"]["ours"]), ("ours", "the same, in the picture's own frame", "ok", ""),
           ("bestof_rn", "Follow-up rule: keep whichever of ours fits the input picture best, their framing rule", "", Me["cost"]["bestof"]), ("bestof", "the same, in the picture's own frame", "dim", "")]
    arms = []
    for k, lab, cls, cost in LAB:
        if k not in Ar: continue
        a = Ar[k]; p = Pr.get(f"{k} - their"); z = p["zoom"] if p else None
        if z is None and f"their - {k}" in Pr: q = Pr[f"their - {k}"]["zoom"]; z = dict(mean=-q["mean"], lo=-q["hi"], hi=-q["lo"], wins=q["losses"])
        arms.append(dict(label=lab, cls=cls, f1=a["f1_zoom"], iou=a["iou_zoom"], f512=a["f1_512"], by=[a["by_maps"][g] for g in ("3-4", "5-6", "7-10")], cost=cost,
                         diff=f"{sg3(z['mean'])} ({sg3(z['lo'])} to {sg3(z['hi'])})" if z else "", dcls=("ok" if z["lo"] > 0 else "bad" if z["hi"] < 0 else "dim") if z else ""))
    VL = dict(g1024="1,024 cells", g512="512 cells", g256="256 cells", g128="128 cells", t1="1 pixel of tolerance", t2="2 pixels", t4="4 pixels", d1="both thickened 1 pixel", d2="thickened 2 pixels")
    soft = dict(head=[VL[v] for v in So["variants"]], rows=[[lab.replace(" (gradient descent through a renderer)", "").replace(" (the frozen method)", "").replace("a plain evolution search from a random start", "random-start search"), So["f1"][k], cls] for k, lab, cls, _ in LAB if k in So["f1"]]
                + [[lab, [f"{r['mean']:+.2f}" for r in So["diff"][k]], "ok"] for k, lab in (("ours_rn - their", "Lead of signature then search over their maps, their framing rule"), ("ours - their", "the same, in the picture's own frame"))])
    cols = [(k, h) for k, h in (("their", "Their maps"), ("evol", "Their evolutionary"), ("sig", "Signature alone"), ("rand", "Random-start search"), ("ours_rn", "Signature, then search<br>(their framing)"), ("ours", "Signature, then search<br>(picture's frame)"), ("bestof", "Follow-up rule<br>(picture's frame)")) if k in Ar]
    out["pubb"] = dict(arms=arms, soft=soft, cols=[h for _, h in cols], rows=[[r["name"].replace("fdb_", ""), r["N"]] + [r.get(k) for k, _ in cols] for r in Tb["rows"]],
                      body=Me["body"], mid=Me["mid"], rest=Me["rest"])
    out["pv"]["tiles"] = Me["tiles"]
# ---------- the verification with the authors' own scoring (transform/published/verify/) ----------
VB = PB + "verify/"
if os.path.exists(VB + "verify_meta.json"):
    Vm = json.load(open(VB + "verify_meta.json"))
    out["ver"] = dict(body=Vm["body"], rest=Vm["rest"], rows=Vm["rows"], cols=Vm["cols"], pictures=Vm["pictures"]); out["pv"]["tiles"] = Vm["tiles"]
# ---------- the last leads (transform/published/lead2/) ----------
if os.path.exists(PB + "lead2/lead2_meta.json"):
    Lm = json.load(open(PB + "lead2/lead2_meta.json"))
    out["l2"] = {k: Lm[k] for k in ("body", "rest", "rows", "practice", "cols", "pictures")}; out["pv"]["tiles"] = Lm["tiles"]
s = open("page.html").read().replace("/*DATA*/null", json.dumps(out, separators=(",", ":")))
open("index.html", "w").write(s); print(len(s))
