"""Draws shape.svg for ../BENCHMARK_NOTE.md: the 100 paired differences (this note minus the published method, F1 a picture, the rerun on
the authors' picture files), sorted. Reads bench_png_scores.json only.   python3 shape_chart.py"""
import os, json
H = os.path.dirname(os.path.abspath(__file__)); S = json.load(open(os.path.join(H, "bench_png_scores.json")))["f1"]
d = sorted(a - b for a, b in zip(S["lead2png"], S["their_code"])); n = len(d); mean = sum(d) / n
far = sum(v > 0.1 for v in d); behind = sum(v < 0 for v in d); farb = sum(v < -0.1 for v in d)
L, T, B, lo, hi = 64, 96, 340, -0.15, 0.6; step = 680 / n
y = lambda v: B - (v - lo) / (hi - lo) * (B - T)
o = ['<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 760 392" font-family="system-ui, sans-serif" font-size="12">', '<rect width="760" height="392" fill="#ffffff"/>',
     '<text x="24" y="30" font-size="16" fill="#1a1a1a">The lead comes from a minority of large gains</text>',
     f'<text x="24" y="52" fill="#555">{far} of {n} pictures ahead by more than 0.1, {behind} behind, {farb} behind by more than 0.1</text>',
     '<text x="24" y="74" fill="#555">F1 a picture, this note minus the published method</text>']
for t in (-0.1, 0.1, 0.2, 0.3, 0.4, 0.5):
    o.append(f'<line x1="{L}" x2="{L + 680}" y1="{y(t):.1f}" y2="{y(t):.1f}" stroke="#e4e4e4"/><text x="{L - 8}" y="{y(t) + 4:.1f}" text-anchor="end" fill="#555">{t:+.1f}</text>')
for i, v in enumerate(d):
    o.append(f'<rect x="{L + i * step + 0.8:.1f}" y="{min(y(v), y(0)):.1f}" width="{step - 1.6:.1f}" height="{max(abs(y(v) - y(0)), 0.8):.1f}" fill="{"#2a78d6" if v > 0.1 else "#c4c2b6"}"/>')
o += [f'<line x1="{L}" x2="{L + 680}" y1="{y(0):.1f}" y2="{y(0):.1f}" stroke="#888"/><text x="{L - 8}" y="{y(0) + 4:.1f}" text-anchor="end" fill="#555">0</text>',
      f'<line x1="{L}" x2="{L + 680}" y1="{y(mean):.1f}" y2="{y(mean):.1f}" stroke="#666" stroke-dasharray="4 3"/><text x="{L + 6}" y="{y(mean) + 14:.1f}" fill="#1a1a1a">mean {mean:+.3f}</text>',
      f'<text x="{L}" y="372" fill="#555">The 100 benchmark pictures, sorted by the difference</text>', '</svg>']
open(os.path.join(H, "shape.svg"), "w").write("\n".join(o) + "\n"); print("shape.svg", n, f"{mean:+.4f}", far, behind, farb)
