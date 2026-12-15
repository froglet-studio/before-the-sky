"""The two bases written out: self-similar atoms and self-dissimilar atoms, which together span everything.

Under one Möbius map g (fixed points p, q, multiplier k), in the map's own coordinate w = log((z - q)/(z - p)) the map
is a shift. On a band of M turns closed into a torus, with s along the spiral (0..1 over M turns) and t around it,
every atom
        e_{n,l}(z) = exp(2 pi i (n s + l t))
is an eigenvector of g, with eigenvalue exp(2 pi i n / M). There are two kinds:

  self-similar      n = M n'         eigenvalue 1: g leaves the atom unchanged (the "cosines")
  self-dissimilar   n = M n' + j     eigenvalue exp(2 pi i j/M), j = 1..M-1 (the "sines", M-1 kinds of them)

and every dissimilar atom is a self-similar atom times a turn character, e_{Mn'+j} = e_{Mn'} * chi_j with
chi_j = exp(2 pi i j s): the same pattern, its phase stepping by j/M of a cycle from one turn to the next (Bloch,
or Floquet, form). For M = 2 and g = -z this is exactly even and odd functions; on the line, cosines and sines.
Real atoms are the real and imaginary parts, as cos and sin are of exp.

Why a torus: a function that repeats under g forever is not square-integrable on the whole spiral, so the
self-similar subspace only exists as a subspace once the band is closed into M turns. On the open spiral the same
atoms appear as Mellin frequencies, and the self-similar ones are the lattice tau a + l phi in 2 pi Z.

    python3 basis.py check    orthonormal, complete, exact eigenvalues, Floquet factorisation, equals decompose.split
    python3 basis.py fern     expand the fern (and the edited fern) in both bases; atom pictures -> results/basis.json
"""
import base64, io, json, math, sys
import numpy as np
from PIL import Image
import decompose as d


def atoms(M, NU, NV):
    """All M*NU*NV atoms on the band grid, as the columns of a matrix, with their class j = n mod M."""
    i = np.arange(M * NU)[:, None, None, None]
    jv = np.arange(NV)[None, :, None, None]
    n = np.fft.fftfreq(M * NU, 1 / (M * NU)).astype(int)[None, None, :, None]
    l = np.fft.fftfreq(NV, 1 / NV).astype(int)[None, None, None, :]
    E = np.exp(2j * np.pi * (n * i / (M * NU) + l * jv / NV)) / math.sqrt(M * NU * NV)
    E = E.reshape(M * NU * NV, M * NU * NV)
    cls = np.repeat(np.mod(n.ravel(), M), NV)
    return E, cls


def coeffs(F, M):
    """Coefficients of a band picture (M*NU x NV) on every atom: one 2-D FFT (orthonormal)."""
    return np.fft.fft2(F, norm="ortho")


def classes(C, M):
    """Energy of the coefficients by class j = n mod M (j = 0 self-similar)."""
    n = np.fft.fftfreq(C.shape[0], 1 / C.shape[0]).astype(int)
    e = (np.abs(C) ** 2).sum(axis=1)
    return np.array([e[np.mod(n, M) == j].sum() for j in range(M)])


def check():
    M, NU, NV = 4, 6, 8
    E, cls = atoms(M, NU, NV)
    N = E.shape[0]
    out = {"dimension": N, "atoms": int(E.shape[1]),
           "self_similar_atoms": int((cls == 0).sum()), "dissimilar_atoms": int((cls != 0).sum())}
    out["orthonormality_error"] = float(np.abs(E.conj().T @ E - np.eye(N)).max())
    out["rank"] = int(np.linalg.matrix_rank(E))
    # g acts on band pictures as a roll by NU along u (one turn)
    G = np.roll(np.eye(N).reshape(M * NU, NV, N), NU, axis=0).reshape(N, N)
    lam = np.exp(-2j * np.pi * np.fft.fftfreq(M * NU, 1 / (M * NU)).astype(int) / M)
    lam = np.repeat(lam, NV)
    out["eigen_error"] = float(np.abs(G @ E - E * lam[None, :]).max())
    # Floquet: atom(Mn'+j) = atom(Mn') * chi_j
    nn = np.fft.fftfreq(M * NU, 1 / (M * NU)).astype(int)
    s = np.arange(M * NU)[:, None] / (M * NU)
    worst = 0
    A = E.reshape(M * NU, NV, M * NU, NV)
    for a_ in range(M * NU):
        n = nn[a_]; j = n % M; base = n - j
        b_ = list(nn).index(base) if base in nn else None
        if b_ is None:
            continue
        chi = np.exp(2j * np.pi * j * s)
        worst = max(worst, float(np.abs(A[:, :, a_, 3] - A[:, :, b_, 3] * chi).max()))
    out["floquet_error"] = worst
    # the expansion reproduces decompose.split on a random picture
    rng = np.random.default_rng(1)
    F = rng.standard_normal((M * NU, NV))
    d.NU, d.NV = NU, NV
    S, D = d.split(F, M)
    C = coeffs(F, M)
    n = np.fft.fftfreq(M * NU, 1 / (M * NU)).astype(int)
    Cs = C * (np.mod(n, M) == 0)[:, None]
    Ss = np.real(np.fft.ifft2(Cs, norm="ortho"))
    out["split_match_error"] = float(np.abs(Ss - S).max())
    out["parseval_error"] = float(abs((np.abs(C) ** 2).sum() - (F ** 2).sum()) / (F ** 2).sum())
    # M = 2 and g = -z: even and odd
    out["note"] = "M = 2 with g = -z reduces to even/odd (decompose.py check)"
    print(json.dumps(out, indent=1))
    return out


def atom_png(n, l, M, p, q, k, u0, ext, px=220, real=True):
    """Draw atom e_{n,l} in the plane over the band (outside it: background)."""
    a, phi = -math.log(abs(k)), -math.atan2(k.imag, k.real)
    x0, x1, y0, y1 = ext
    y, x = np.mgrid[y1:y0:px * 1j, x0:x1:px * 1j]
    z = x + 1j * y
    S = (z - q) if p is None else (z - q) / (z - p)
    w = np.log(S)
    u, v = w.real, w.imag
    s = (u - u0) / (M * a)
    t = (v - phi * (u - u0) / a) / (2 * np.pi)
    val = np.cos(2 * np.pi * (n * s + l * t)) if real else np.sin(2 * np.pi * (n * s + l * t))
    inside = (s >= 0) & (s < 1)
    tt = np.clip(val, -1, 1)
    bg = np.array([10, 12, 14]); pos = np.array([236, 235, 230]); neg = np.array([79, 193, 198])
    rgb = np.where(tt[..., None] > 0, pos * tt[..., None] + bg * (1 - tt[..., None]), neg * (-tt[..., None]) + bg * (1 + tt[..., None]))
    rgb[~inside] = np.array([22, 24, 27])
    b = io.BytesIO(); Image.fromarray(rgb.astype(np.uint8)).save(b, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(b.getvalue()).decode()


def fern():
    import fern as fe
    d.NU, d.NV = 24, 512
    M = 8
    a = -math.log(abs(fe.K))
    r_out = abs(fe.MAPS[0](np.array([0j]))[0] - fe.TIP)
    u0 = math.log(r_out) - a * M
    z, side, cnt = fe.chaos(3_000_000)
    R = {"M": M, "NU": d.NU, "NV": d.NV}
    for name, zz in (("fern", z), ("edited", fe.enlarge(z, side, cnt, 3, 4))):
        F = fe.split_band(zz, M, u0)
        F = F - F.mean()
        C = coeffs(F, M)
        e = classes(C, M)
        flow = float((np.abs(C[0]) ** 2).sum())  # n = 0: constant along the spiral (inside class 0)
        tot = e.sum()
        # atoms needed for 90% of each class's energy
        n = np.fft.fftfreq(C.shape[0], 1 / C.shape[0]).astype(int)
        need = {}
        for lab, mask in (("similar", np.mod(n, M) == 0), ("dissimilar", np.mod(n, M) != 0)):
            v = np.sort((np.abs(C[mask]) ** 2).ravel())[::-1]
            need[lab] = int(np.searchsorted(np.cumsum(v), 0.9 * v.sum()) + 1) if v.sum() > 0 else 0
        R[name] = {"class_share": (e / tot).tolist(), "flow_share": flow / tot, "atoms_90": need,
                   "similar_atoms": int(C.shape[1] * (np.mod(n, M) == 0).sum()), "dissimilar_atoms": int(C.shape[1] * (np.mod(n, M) != 0).sum())}
        print(name, json.dumps({k2: (np.round(v2, 4).tolist() if isinstance(v2, list) else v2) for k2, v2 in R[name].items()}))
    R0 = r_out * 1.04
    ext = (fe.TIP.real - R0, fe.TIP.real + R0, fe.TIP.imag - R0, fe.TIP.imag + R0)
    pics = []
    for n_, l_, cap in ((0, 6, "self-similar, n = 0 (constant along the spiral)"), (M, 6, "self-similar, n = M"),
                        (M * 2, 8, "self-similar, n = 2M"), (1, 6, "dissimilar, j = 1: phase steps 1/8 a turn"),
                        (M // 2, 6, "dissimilar, j = M/2: flips sign every turn"), (M * 2 + 1, 8, "dissimilar, n = 2M + 1 = (2M atom) x turn character")):
        pics.append([atom_png(n_, l_, M, None, fe.TIP, fe.K, u0, ext), cap])
    R["pics"] = pics
    json.dump(R, open("results/basis.json", "w"))


if __name__ == "__main__":
    if sys.argv[1] == "check":
        json.dump(check(), open("results/basis_check.json", "w"))
    elif sys.argv[1] == "fern":
        fern()


def mandel_spectrum():
    """Class spectrum of the Mandelbrot set at c = i over 8 turns from radius 0.05: a slow drift, not a local edit."""
    import mandel_rate as mr
    d.NU, d.NV = 40, 256
    M = 8
    c0 = 1j; rho = 4 * (1 + 1j)
    a = math.log(abs(rho)); u0 = math.log(0.05) - a * M
    Zb = d.band(None, c0, 1 / rho, M, u0)
    F = mr.mfield(Zb, c0); F = F - F.mean()
    e = classes(coeffs(F, M), M)
    return (e / e.sum()).tolist()


if __name__ == "__main__" and sys.argv[1] == "mandel":
    R = json.load(open("results/basis.json"))
    R["mandel_i"] = mandel_spectrum()
    print(np.round(R["mandel_i"], 4))
    json.dump(R, open("results/basis.json", "w"))
