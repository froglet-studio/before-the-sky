import json, glob, sys
R = [json.load(open(f)) for f in sorted(glob.glob("parts/*.json"))] if len(sys.argv) > 1 else json.load(open("results.json"))
f = lambda n: "none" if n is None else f"{n:,}"
print("| picture | waves | Fourier 5% | Haar 5% | two-basis 5% | fewer by | Fourier 2% | two-basis 2% | fractal found | maps | head numbers, error | order kept |\n|---|---|---|---|---|---|---|---|---|---|---|---|")
for v in R:
    b = min(v["n5"]["fourier"] or 10**9, v["n5"]["haar"] or 10**9); t = v["n5"]["two"]; g = b / t if t else 0
    w = ("weak" if v["ratio"] < 1 else "strong") if v["kind"] == "mix" else v["kind"]
    print(f"| {v['name']} | {w} | {f(v['n5']['fourier'])} | {f(v['n5']['haar'])} | {f(t)} | {g:.0f}x | {f(v['n2']['fourier'])} | {f(v['n2']['two'])} | {100 * v.get('set_match', 0):.0f}% | {sum(len(l['maps']) for l in v['layers'])} | {v['head']}, {100 * v['err_head']:.1f}% | {v['order']} |")
