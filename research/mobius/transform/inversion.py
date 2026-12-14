"""Amplitude against inversion: the pole p of a Möbius map, found from the picture.

Near its attracting fixed point q a Möbius map looks like the similarity z -> q + k (z - q), so the similarity signature
finds q and k. Farther out the picture bends; in the coordinate w = (z - q)/(z - p) the map is exactly w -> k w, so we
redo the chart in w for every candidate pole p and ask where the repeat is best."""
import json, math, sys
import numpy as np
import transform as T

def mob_pic(maps, seed=0, walkers=40000, steps=700):
    rng = np.random.default_rng(seed)
    q = np.array([m[0] for m in maps]); p = np.array([m[1] for m in maps]); k = np.array([m[2] for m in maps])
    def run(nw, st):
        z = q[rng.integers(len(maps), size=nw)] + 0j
        for s in range(st):
            i = rng.integers(len(maps), size=nw); w = k[i] * (z - q[i]) / (z - p[i]); z = (q[i] - p[i] * w) / (1 - w)
            if s >= 30: yield z
    z = np.concatenate(list(run(2000, 150))); z = z[np.isfinite(z)]
    cx, cy = (z.real.min() + z.real.max()) / 2, (z.imag.min() + z.imag.max()) / 2
    side = 1.25 * max(z.real.max() - z.real.min(), z.imag.max() - z.imag.min()); x0, y0 = cx - side / 2, cy - side / 2
    occ = np.zeros(T.RES * T.RES, bool); keep = []
    for s, z in enumerate(run(walkers, steps)):
        ix = np.floor((z.real - x0) / side * T.RES).astype(np.int64); iy = np.floor((z.imag - y0) / side * T.RES).astype(np.int64)
        ok = (ix >= 0) & (ix < T.RES) & (iy >= 0) & (iy < T.RES); occ[iy[ok] * T.RES + ix[ok]] = True
        if s % 60 == 0: keep.append(z[:20000].copy())
    return T.Pic(occ.reshape(T.RES, T.RES), x0, y0, side, np.concatenate(keep))

def mob_score(pic, q, poles, NU=T.NU):
    """Best repeat (over zoom and turn) in the chart w = (z - q)/(z - p), for each pole."""
    px = pic.side / T.RES; th = np.exp(2j * np.pi * np.arange(T.NT) / T.NT); out = np.zeros(len(poles)); arg = np.zeros((len(poles), 2))
    for n, p in enumerate(poles):
        d_out = min(0.24 * pic.side, 0.7 * abs(q - p)); C = np.zeros((NU, T.NT), np.float32)
        for j in range(NU):
            w = d_out / abs(q - p) * math.exp(-j * T.DU) * th * (q - p) / abs(q - p)  # so that for a far pole this is the plain log-polar chart
            z = (q - p * w) / (1 - w); fp = np.abs(w) * 2 * np.pi / T.NT * abs(q - p) / np.abs(1 - w) ** 2 / px
            lam = np.clip(np.log2(np.maximum(fp, 1e-9)), 0, T.NLEV - 1.001); l0 = np.floor(lam).astype(int); t = lam - l0; v = np.zeros(T.NT, np.float32)
            for L in np.unique(l0):
                s = l0 == L; v[s] = (1 - t[s]) * pic.look(pic.mean[L], z[s]) + t[s] * pic.look(pic.mean[L + 1], z[s])
            C[j] = v
        m = C.mean(-1, keepdims=True); c = C - m; nrm = np.sqrt((c ** 2).sum(-1, keepdims=True))
        valid = (nrm[:, 0] > 0.05 * np.sqrt(T.NT) * np.maximum(m[:, 0], 1e-6)) & (m[:, 0] > 1e-5); pn = np.where(valid[:, None], c / np.maximum(nrm, 1e-12), 0); P = np.fft.rfft(pn, axis=-1)
        best = 0
        for k in range(T.KMIN, T.KMAX + 1):
            npair = (valid[:NU - k] & valid[k:]).sum()
            if npair < 8: continue
            s = np.fft.irfft((np.conj(P[:NU - k]) * P[k:]).sum(0), T.NT) / npair
            if s.max() > best: best = float(s.max()); arg[n] = [math.exp(-k * T.DU), 360 * s.argmax() / T.NT]
        out[n] = best
    return out, arg

if __name__ == "__main__":
    res = {}
    for name in ["Apollonian gasket", "Indra's pearls"]:
        P = json.load(open(T.GEN + "/presets.json"))[name]
        maps = [(complex(*m["q"]), complex(*m["p"]), complex(*m["A"])) for m in P["maps"]]
        pic = mob_pic(maps); rows = []
        # 1. the similarity signature: are the true fixed points among its strongest points?
        n = 128; occ = pic.mean[5]; iy, ix = np.nonzero(occ > 0); rng = np.random.default_rng(0)
        if len(iy) > 4000: s = rng.choice(len(iy), 4000, replace=False); iy, ix = iy[s], ix[s]
        qs = (pic.x0 + (ix + 0.5) / n * pic.side) + 1j * (pic.y0 + (iy + 0.5) / n * pic.side)
        S, Sm = T.signature(pic, qs); best = S.max((1, 2)); rank = np.argsort(-best)
        for qt, pt, kt in maps:
            near = np.abs(qs - qt) < 2.0 * pic.side / n
            if not near.any(): rows.append(dict(q=[qt.real, qt.imag], found=False)); continue
            i = np.nonzero(near)[0][np.argmax(best[near])]; kk, aa = np.unravel_index(S[i].argmax(), S[i].shape)
            # 2. the pole scan about the scan's own point, first tightened on a sub-grid (far pole = plain similarity chart)
            sub = [qs[i] + (a + 1j * b) * pic.side / n / 4 for a in range(-4, 5) for b in range(-4, 5)]
            far = [mob_score(pic, s_, [s_ + 1e6 * pic.side])[0][0] for s_ in sub]; q0 = sub[int(np.argmax(far))]
            G = 41; ext = 1.6 * pic.side; gx = np.linspace(pic.x0 + pic.side / 2 - ext, pic.x0 + pic.side / 2 + ext, G); gy = np.linspace(pic.y0 + pic.side / 2 - ext, pic.y0 + pic.side / 2 + ext, G)
            poles = np.array([x + 1j * y for y in gy for x in gx]); ok = np.abs(poles - q0) > 0.05 * pic.side
            sc = np.zeros(len(poles)); a_ = np.zeros((len(poles), 2)); sc[ok], a_[ok] = mob_score(pic, q0, poles[ok])
            j = int(np.argmax(sc)); pb = poles[j]
            # refine the pole on a finer grid about the best
            fine = np.array([pb + (a + 1j * b) * (gx[1] - gx[0]) / 5 for a in range(-5, 6) for b in range(-5, 6)]); fs, fa = mob_score(pic, q0, fine); jf = int(np.argmax(fs)); pf = fine[jf]
            inf_score = max(far)
            rows.append(dict(q=[qt.real, qt.imag], p=[pt.real, pt.imag], k=[abs(kt), math.degrees(np.angle(kt))], found=True, rank=int(np.nonzero(rank == i)[0][0]) + 1,
                             q_found=[q0.real, q0.imag], q_err=abs(q0 - qt) / pic.side, sim_scale=math.exp(-kk * T.DU), sim_angle=360 * aa / T.NT,
                             p_found=[pf.real, pf.imag], p_err=abs(pf - pt) / abs(qt - pt), score_pole=float(fs[jf]), k_found=fa[jf].tolist(), score_inf=float(inf_score),
                             grid=dict(x=[gx[0], gx[-1]], y=[gy[0], gy[-1]], n=G, v=np.round(sc, 3).tolist())))
            r = rows[-1]; print(name, "q", np.round(r["q"], 3), "rank", r["rank"], "q err %.4f" % r["q_err"], "| similarity reads", round(r["sim_scale"], 3), r["sim_angle"], "true k", np.round(r["k"], 3),
                                "| pole true", np.round(r["p"], 3), "found", np.round(r["p_found"], 3), "err %.3f" % r["p_err"], "score %.3f vs no inversion %.3f" % (r["score_pole"], r["score_inf"]), "k", np.round(r["k_found"], 3), flush=True)
        res[name] = dict(rows=rows, frame=[pic.x0, pic.y0, pic.side], png=T.png(pic.any[4]))
    json.dump(res, open("inversion.json", "w"), separators=(",", ":"))
