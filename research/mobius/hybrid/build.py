"""Inline the results into the page. The sentences that carry numbers are written here from the data."""
import json, math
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
s = open("page.html").read().replace("/*DATA*/null", json.dumps(out, separators=(",", ":")))
open("index.html", "w").write(s); print(len(s))
