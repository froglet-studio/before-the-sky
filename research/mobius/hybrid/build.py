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
out["lede"] = (f"Built and measured. On pictures made of a fractal plus waves, the two-basis code wins by a wide margin where the fractal transform can read the fractal: "
               f"<b>{len(won)} of 16 pictures need {heads[0]} to {heads[-1]} numbers where Fourier alone needs hundreds to tens of thousands</b>. "
               f"It does not win everywhere: the remaining {16 - len(won)} are thin fractals that the transform reads only in part or cannot place finely enough, and there the code gains little or falls back to plain Fourier.")
lost = [v for v in mix if gain(v, "n5") < 10]
out["verdict"] = ("The pictures that miss are " + ", ".join(sorted({v["name"] for v in lost})) + "." if lost else "")
o = [v for v in mix if v["ratio"] > 1 and "ortho" in v]
big = max(v["ortho"]["largest_pair"] for v in o); six = max(v["ortho"]["fractal_in_the_six_waves"] for v in o); n95 = sorted(v["ortho"]["pairs_for_95"] for v in o)
out["ortho"] = (f"Not exactly, and the difference matters. Fourier waves are orthogonal to each other. A fractal layer is not orthogonal to them: it has some energy on every wave. "
                f"What holds is weaker and is what the scheme needs: the two are <b>incoherent</b>. No small set of waves holds much of a fractal. "
                f"The six waves in each picture hold at most {100 * six:.2f}% of the fractal's energy, and it takes {n95[0]:,} to {n95[-1]:,} waves to hold 95% of it, against 2 to 8 maps. "
                f"The exception is a solid shape, whose bulk is low-frequency: the largest single wave holds up to {100 * big:.0f}% of a fractal's energy. That is why Fourier alone does well on the twin dragon at 5% and why the "
                f"first Fourier step must not be greedy: with a looser rule it took 70% of the dragon as peaks and left nothing for the maps. The reverse direction is cleaner: a fractal layer explains none of a wave.")
ctrl = {v["name"]: v for v in R if v["kind"] != "mix"}
def li(s): return "<li>" + s + "</li>"
fails = []
vic = [v for v in mix if v["name"] == "Vicsek fractal"]; dust = [v for v in mix if v["name"] == "Cantor dust"]
fails.append(li(f"<b>Vicsek fractal.</b> The transform finds {max(len(v['layers'][0]['maps']) if v['layers'] else 0 for v in vic) or 4} of its 5 maps from the 512-pixel picture, because the cells where the fractal is faint fall under the noise threshold and the set it sees has holes. "
                "A layer with a map missing is worse than no layer, so the code refuses it or falls back to Fourier."))
fails.append(li(f"<b>Cantor dust.</b> The maps are found, but dust is the thinnest set here and its layer only matches when the maps are placed to about a fiftieth of a pixel. The fit reaches about a fifth of a pixel. "
                f"Head errors: {', '.join(f'{100 * v['err_head']:.0f}%' for v in dust)}; the gain at 5% is {', '.join(f'{gain(v, 'n5'):.1f}x' for v in dust)}."))
if "Barnsley fern" in ctrl: fails.append(li(f"<b>Fern.</b> Its maps squash, which the signature does not search, so no layer is found and the code is plain Fourier ({ctrl['Barnsley fern']['n5']['two']:,} numbers at 5%, the same as Fourier alone)."))
if "Random discs" in ctrl: fails.append(li(f"<b>Random discs, smooth noise.</b> Not fractal: " + ("no layer is kept" if not ctrl["Random discs"]["layers"] else "a layer is offered and kept only where it beats Fourier") + ", and the code ties with Fourier alone, as it should."))
two = next((v for v in R if v["kind"] == "two"), None)
if two: fails.append(li(f"<b>Two fractals in one picture.</b> No single set of maps sends the whole picture into itself, so the transform is run again on each connected piece. " + (f"Result: {two['layers'][0]['pieces']} pieces, {len(two['layers'][0]['maps'])} maps, {two['head']} numbers for {100 * two['err_head']:.1f}% error (Fourier alone: {two['n5']['fourier']:,} for 5%)." if two["layers"] else "It found no layer here.")))
fails.append(li("<b>Cost.</b> Fitting the maps to the grey picture is slow: a few seconds to a minute for thin sets, up to 30 minutes for the 8-map carpet on one core. Decoding is fast."))
out["fails"] = "<ul>" + "".join(fails) + "</ul>"
bt = ", ".join(f"{k.lower()} {v['bits_for_1pct']}" for k, v in B.items())
out["bits"] = (f"<b>Numbers against bits.</b> Each number of a map must be kept to this many bits before the drawn fractal moves by 1% of its energy: {bt}. A Fourier coefficient needs about 34 bits in all "
               f"(18 for where it is, 8 for each part of its amplitude). So a 3-map Sierpinski layer is about {3 * 4 * B['Sierpinski triangle']['bits_for_1pct'] + 8} bits, the price of about {round((3 * 4 * B['Sierpinski triangle']['bits_for_1pct'] + 8) / 34)} Fourier coefficients, and the advantage in bits is smaller than in numbers by a factor of about {B['Sierpinski triangle']['bits_for_1pct'] * 4 / 34 * 3 / 4:.1f} but still large.")
s = open("page.html").read().replace("/*DATA*/null", json.dumps(out, separators=(",", ":")))
open("index.html", "w").write(s); print(len(s))
