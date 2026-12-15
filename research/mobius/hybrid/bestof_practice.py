"""Practice checks for bestof.py on the cameraman photograph: a planted pattern in one chart, the screen and the search (development only)."""
import numpy as np, time, sys, bestof as S, bench as B, hybrid as H
import run_bench as RB
from scipy.ndimage import gaussian_filter
img,_ = RB.photo("camera"); I = img.astype(float)
TRUE = {"polar": (301.3, 214.6, 0.0), "loglog": (140.2, 380.7, 0.01), "inv": (256.0, -420.0, 0.0)}
def control(kind):
    u, v, ok = S.uv(kind, S.canon(kind, TRUE[kind])) if kind != "plane" else S.uv("plane", (0, 0, 0))
    pat = 11 * np.cos(2*np.pi*(22*u)) + 10 * np.cos(2*np.pi*(15*u + 18*v) + 1.0) + 10 * np.cos(2*np.pi*(30*v) + 2.0)
    return np.clip(np.rint(0.6 * I + 50 + pat * ok), 0, 255).astype(np.uint8), float((pat * ok).var())
if __name__ == "__main__":
    for kind in sys.argv[1:]:
        J, pv = control(kind); R = J.astype(float) - J.mean()
        if kind != "plane":
            print(kind, "at truth:", round(S.full(R, kind, TRUE[kind])[0], 4), "peaks", S.full(R, kind, TRUE[kind])[2][:6], "planted share", round(pv / R.var(), 4))
            cand = S.candidates(kind); t = time.time(); sc = S.screen(gaussian_filter(R, 1.5), kind, cand); d = [abs(complex(c[0] - TRUE[kind][0], c[1] - TRUE[kind][1])) + 200 * abs(c[2] - TRUE[kind][2]) for c in cand]; j = int(np.argmin(d))
            print("  screen", len(cand), round(time.time() - t, 1), "s; nearest cand", [round(float(x), 2) for x in cand[j]], "rank", int((sc > sc[j]).sum()), "score", round(sc[j], 1), "top", round(sc.max(), 1))
        t = time.time(); r = S.search(R, kind, verbose=True); print("  search", round(time.time() - t, 1), "s removes", round(r[0], 4), "par", r[1], "peaks", r[2][:6], flush=True)
