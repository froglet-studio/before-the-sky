/* A candidate fractal code drawn the way the benchmark's renderer draws it, fast enough to sit inside a search's loss.
 *
 * The published evaluation (Djeacoumar and others 2025, base/system/model_inference.py and scripts/scale_space_eval.py)
 * starts 25,000 walkers at uniform points of [-5, 5]^2, picks a map at each step with probability |det| + 0.01
 * (normalised), drops the first 51 steps, takes the box of steps 51 to 249 as the code's own frame, and then draws
 * points until 50 million lie in the view; a pixel is on if any point lands in it. judge_draw does the same with its
 * own random numbers and a chosen number of drawn steps, and lays the code's box onto a target box (centre tcx, tcy,
 * longer side te, in a frame [-1, 1]^2 of G x G pixels), which is how the benchmark compares it with the true picture.
 * Plain IEEE double arithmetic, no fast-math, no library calls in the loop: the same input gives the same picture on
 * any machine.
 *
 *   cc -O2 -ffp-contract=off -fPIC -shared -o judge_draw.so judge_draw.c -lm
 *
 * M: n rows [a, b, c, d, e, f] (x' = a x + b y + e, y' = c x + d y + f). occ: G * G bytes, set to 0 or 1.
 * Returns the number of pixels turned on; ext_out receives the longer side of the code's own box (0 if it has none). */
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

static inline uint64_t next(uint64_t *s) { uint64_t x = *s; x ^= x >> 12; x ^= x << 25; x ^= x >> 27; *s = x; return x * 0x2545F4914F6CDD1DULL; }
static inline uint64_t mix64(uint64_t z) { z += 0x9E3779B97F4A7C15ULL; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ULL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBULL; return z ^ (z >> 31); }

long judge_draw(const double *M, int n, int walkers, int steps, uint64_t seed, double tcx, double tcy, double te, int G, uint8_t *occ, double *ext_out) {
    uint32_t cum[64]; double w[64], tot = 0; int i, k, s; long on = 0;
    if (n < 1 || n > 64) return -1;
    for (i = 0; i < n; i++) { w[i] = fabs(M[6 * i] * M[6 * i + 3] - M[6 * i + 1] * M[6 * i + 2]) + 0.01; tot += w[i]; }
    { double c = 0; for (i = 0; i < n; i++) { c += w[i] / tot; cum[i] = c >= 1.0 ? 0xFFFFFFFFu : (uint32_t)(c * 4294967296.0); } cum[n - 1] = 0xFFFFFFFFu; }
    double *X = malloc(sizeof(double) * 2 * walkers); uint64_t *S = malloc(sizeof(uint64_t) * walkers);
    double x0 = INFINITY, x1 = -INFINITY, y0 = INFINITY, y1 = -INFINITY;
    for (k = 0; k < walkers; k++) {
        uint64_t st = mix64(seed + 0x1000003ULL * (uint64_t)k) | 1ULL; double x = (double)(next(&st) >> 11) / 9007199254740992.0 * 10 - 5, y = (double)(next(&st) >> 11) / 9007199254740992.0 * 10 - 5;
        for (s = 0; s < 250; s++) {
            uint32_t r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); const double *m = M + 6 * i; double nx = m[0] * x + m[1] * y + m[4]; y = m[2] * x + m[3] * y + m[5]; x = nx;
            if (s >= 51) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        }
        X[2 * k] = x; X[2 * k + 1] = y; S[k] = st;
    }
    memset(occ, 0, (size_t)G * G);
    double ext = (x1 - x0 > y1 - y0) ? x1 - x0 : y1 - y0; *ext_out = ext;
    if (!(ext > 1e-9) || !isfinite(ext)) { free(X); free(S); *ext_out = 0; return 0; }
    double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, sc = te / ext * G / 2, ox = (tcx + 1) * G / 2, oy = (tcy + 1) * G / 2;
    for (k = 0; k < walkers; k++) {
        uint64_t st = S[k]; double x = X[2 * k], y = X[2 * k + 1];
        for (s = 0; s < steps; s++) {
            uint32_t r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); const double *m = M + 6 * i; double nx = m[0] * x + m[1] * y + m[4]; y = m[2] * x + m[3] * y + m[5]; x = nx;
            double px = (x - cx) * sc + ox, py = (y - cy) * sc + oy;
            if (px >= 0 && py >= 0 && px < G && py < G) occ[(long)py * G + (long)px] = 1;
        }
    }
    for (long j = 0; j < (long)G * G; j++) on += occ[j];
    free(X); free(S); return on;
}

/* Pixels on in both pictures (for F1 and IoU). */
long both_on(const uint8_t *a, const uint8_t *b, long n) { long t = 0; for (long j = 0; j < n; j++) t += a[j] & b[j]; return t; }

/* The collage of a picture under a code: every "on" pixel of the picture (P: np points x, y in the frame [-1, 1]^2)
 * sent through every map, drawn on a G x G grid. By the collage theorem a code whose collage of the picture equals
 * the picture has the picture as its attractor. Exact: no random numbers and no sampling. Returns pixels turned on. */
long collage(const double *M, int n, const double *P, long np, int G, uint8_t *occ) {
    long on = 0; double h = G / 2.0; memset(occ, 0, (size_t)G * G);
    for (int i = 0; i < n; i++) { const double *m = M + 6 * i;
        for (long j = 0; j < np; j++) { double x = P[2 * j], y = P[2 * j + 1], px = (m[0] * x + m[1] * y + m[4] + 1) * h, py = (m[2] * x + m[3] * y + m[5] + 1) * h;
            if (px >= 0 && py >= 0 && px < G && py < G) occ[(long)py * G + (long)px] = 1; } }
    for (long j = 0; j < (long)G * G; j++) on += occ[j];
    return on;
}

/* The attractor as the searches' own loss draws it (lead2.FLoss), in C so that a search can afford many more
 * evaluations: W walkers start on fixed points of the maps (which lie on the attractor), a map is picked at each step
 * with the benchmark's weights, the first `burn` steps are dropped and `take` steps are drawn; the cloud is placed by
 * its own box (centre, longer side) onto the target box, as the benchmark places a code. Returns pixels turned on. */
long attr_draw(const double *M, int n, int W, int burn, int take, uint64_t seed, double tcx, double tcy, double te, int G, uint8_t *occ, double *buf) {
    uint32_t cum[64]; double w[64], tot = 0, fx[64], fy[64]; int i, k, s; long on = 0, np = 0;
    if (n < 1 || n > 64) return -1;
    for (i = 0; i < n; i++) { const double *m = M + 6 * i; w[i] = fabs(m[0] * m[3] - m[1] * m[2]) + 0.01; tot += w[i];
        double a = 1 - m[0], b = -m[1], c = -m[2], d = 1 - m[3], det = a * d - b * c; fx[i] = (d * m[4] - b * m[5]) / det; fy[i] = (a * m[5] - c * m[4]) / det; }
    { double c = 0; for (i = 0; i < n; i++) { c += w[i] / tot; cum[i] = c >= 1.0 ? 0xFFFFFFFFu : (uint32_t)(c * 4294967296.0); } cum[n - 1] = 0xFFFFFFFFu; }
    double x0 = INFINITY, x1 = -INFINITY, y0 = INFINITY, y1 = -INFINITY;
    for (k = 0; k < W; k++) {
        uint64_t st = mix64(seed + 0x1000003ULL * (uint64_t)k) | 1ULL; uint32_t r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); double x = fx[i], y = fy[i];
        for (s = 0; s < burn + take; s++) {
            r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); const double *m = M + 6 * i; double nx = m[0] * x + m[1] * y + m[4]; y = m[2] * x + m[3] * y + m[5]; x = nx;
            if (s >= burn && isfinite(x) && isfinite(y)) { buf[2 * np] = x; buf[2 * np + 1] = y; np++; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        }
    }
    memset(occ, 0, (size_t)G * G);
    double ext = (x1 - x0 > y1 - y0) ? x1 - x0 : y1 - y0;
    if (np == 0 || !(ext > 1e-9) || !isfinite(ext)) return 0;
    double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, sc = te / ext * G / 2, ox = (tcx + 1) * G / 2, oy = (tcy + 1) * G / 2;
    for (long j = 0; j < np; j++) { double px = (buf[2 * j] - cx) * sc + ox, py = (buf[2 * j + 1] - cy) * sc + oy; if (px >= 0 && py >= 0 && px < G && py < G) occ[(long)py * G + (long)px] = 1; }
    for (long j = 0; j < (long)G * G; j++) on += occ[j];
    return on;
}

/* The attractor's exact bounding box, with no sampling. The support function h(u) = max over the attractor of p.u
 * obeys h(u) = max_i [ t_i.u + h(L_i^T u) ], and h(v) = |v| h(v / |v|); on D directions, iterated up from the maps'
 * fixed points (which lie on the attractor) until it stops moving. box = x0, x1, y0, y1. Returns the iterations used,
 * or -1. A far point that a random walk meets once in a million steps is inside this box all the same. */
#define HD 360
int exact_box(const double *M, int n, int iters, double *box) {
    static const double TWO_PI = 6.283185307179586;
    double h[HD], g[HD], ux[HD], uy[HD]; int i, d, it;
    if (n < 1 || n > 64) return -1;
    double *tu = malloc(sizeof(double) * n * HD), *rr = malloc(sizeof(double) * n * HD), *fr = malloc(sizeof(double) * n * HD); int *ix = malloc(sizeof(int) * n * HD);
    for (d = 0; d < HD; d++) { ux[d] = cos(TWO_PI * d / HD); uy[d] = sin(TWO_PI * d / HD); h[d] = -INFINITY; }
    for (i = 0; i < n; i++) { const double *m = M + 6 * i; double a = 1 - m[0], b = -m[1], c = -m[2], e = 1 - m[3], det = a * e - b * c, px = (e * m[4] - b * m[5]) / det, py = (a * m[5] - c * m[4]) / det;
        for (d = 0; d < HD; d++) { double vx = m[0] * ux[d] + m[2] * uy[d], vy = m[1] * ux[d] + m[3] * uy[d], r = sqrt(vx * vx + vy * vy), ph = atan2(vy, vx); if (ph < 0) ph += TWO_PI; double q = ph / TWO_PI * HD; int k = (int)q; if (k >= HD) k = HD - 1;
            tu[i * HD + d] = m[4] * ux[d] + m[5] * uy[d]; rr[i * HD + d] = r; ix[i * HD + d] = k; fr[i * HD + d] = q - k; double s = px * ux[d] + py * uy[d]; if (isfinite(s) && s > h[d]) h[d] = s; } }
    for (d = 0; d < HD; d++) if (!isfinite(h[d])) h[d] = 0;
    for (it = 0; it < iters; it++) { double mv = 0, big = 0;
        for (d = 0; d < HD; d++) { double best = -INFINITY; for (i = 0; i < n; i++) { int j = i * HD + d, k = ix[j]; double v = tu[j] + rr[j] * ((1 - fr[j]) * h[k] + fr[j] * h[k + 1 < HD ? k + 1 : 0]); if (v > best) best = v; } g[d] = best; }
        for (d = 0; d < HD; d++) { double dv = fabs(g[d] - h[d]); if (dv > mv) mv = dv; if (fabs(g[d]) > big) big = fabs(g[d]); h[d] = g[d]; }
        if (!(big < 1e12)) { it = -1; break; }
        if (mv < 1e-9 * (big + 1e-12)) break; }
    box[0] = -h[HD / 2]; box[1] = h[0]; box[2] = -h[3 * HD / 4]; box[3] = h[HD / 4];
    free(tu); free(rr); free(fr); free(ix); return it;
}

/* attr_draw, but placed by a given box (x0, x1, y0, y1) in place of the cloud's own: with exact_box, the candidate is
 * placed as a drawing of unlimited length would place it. */
long attr_draw_box(const double *M, int n, int W, int burn, int take, uint64_t seed, double tcx, double tcy, double te, int G, uint8_t *occ, const double *box) {
    uint32_t cum[64]; double w[64], tot = 0, fx[64], fy[64]; int i, k, s; long on = 0;
    if (n < 1 || n > 64) return -1;
    for (i = 0; i < n; i++) { const double *m = M + 6 * i; w[i] = fabs(m[0] * m[3] - m[1] * m[2]) + 0.01; tot += w[i];
        double a = 1 - m[0], b = -m[1], c = -m[2], d = 1 - m[3], det = a * d - b * c; fx[i] = (d * m[4] - b * m[5]) / det; fy[i] = (a * m[5] - c * m[4]) / det; }
    { double c = 0; for (i = 0; i < n; i++) { c += w[i] / tot; cum[i] = c >= 1.0 ? 0xFFFFFFFFu : (uint32_t)(c * 4294967296.0); } cum[n - 1] = 0xFFFFFFFFu; }
    memset(occ, 0, (size_t)G * G);
    double ext = (box[1] - box[0] > box[3] - box[2]) ? box[1] - box[0] : box[3] - box[2];
    if (!(ext > 1e-9) || !isfinite(ext)) return 0;
    double cx = (box[0] + box[1]) / 2, cy = (box[2] + box[3]) / 2, sc = te / ext * G / 2, ox = (tcx + 1) * G / 2, oy = (tcy + 1) * G / 2;
    for (k = 0; k < W; k++) {
        uint64_t st = mix64(seed + 0x1000003ULL * (uint64_t)k) | 1ULL; uint32_t r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); double x = fx[i], y = fy[i];
        for (s = 0; s < burn + take; s++) {
            r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); const double *m = M + 6 * i; double nx = m[0] * x + m[1] * y + m[4]; y = m[2] * x + m[3] * y + m[5]; x = nx;
            if (s >= burn) { double px = (x - cx) * sc + ox, py = (y - cy) * sc + oy; if (px >= 0 && py >= 0 && px < G && py < G) occ[(long)py * G + (long)px] = 1; }
        }
    }
    for (long j = 0; j < (long)G * G; j++) on += occ[j];
    return on;
}

/* The benchmark's first batch, for its box alone (the same walkers and random numbers as judge_draw with this seed):
 * ext4 = x0, x1, y0, y1 of steps 51 to 249, and for each of the four the walker (who) and step (when) that made it,
 * so that walker's path can be retraced (walker_path) and a gradient sent back along it. Returns 0, or -1. */
int box_walk(const double *M, int n, int walkers, uint64_t seed, double *ext4, int *who, int *when) {
    uint32_t cum[64]; double w[64], tot = 0; int i, k, s;
    if (n < 1 || n > 64) return -1;
    for (i = 0; i < n; i++) { w[i] = fabs(M[6 * i] * M[6 * i + 3] - M[6 * i + 1] * M[6 * i + 2]) + 0.01; tot += w[i]; }
    { double c = 0; for (i = 0; i < n; i++) { c += w[i] / tot; cum[i] = c >= 1.0 ? 0xFFFFFFFFu : (uint32_t)(c * 4294967296.0); } cum[n - 1] = 0xFFFFFFFFu; }
    double x0 = INFINITY, x1 = -INFINITY, y0 = INFINITY, y1 = -INFINITY; for (i = 0; i < 4; i++) { who[i] = 0; when[i] = 51; }
    for (k = 0; k < walkers; k++) {
        uint64_t st = mix64(seed + 0x1000003ULL * (uint64_t)k) | 1ULL; double x = (double)(next(&st) >> 11) / 9007199254740992.0 * 10 - 5, y = (double)(next(&st) >> 11) / 9007199254740992.0 * 10 - 5;
        for (s = 0; s < 250; s++) {
            uint32_t r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); const double *m = M + 6 * i; double nx = m[0] * x + m[1] * y + m[4]; y = m[2] * x + m[3] * y + m[5]; x = nx;
            if (s >= 51) { if (x < x0) { x0 = x; who[0] = k; when[0] = s; } if (x > x1) { x1 = x; who[1] = k; when[1] = s; } if (y < y0) { y0 = y; who[2] = k; when[2] = s; } if (y > y1) { y1 = y; who[3] = k; when[3] = s; } }
        }
    }
    ext4[0] = x0; ext4[1] = x1; ext4[2] = y0; ext4[3] = y1; return 0;
}

/* Walker k of that batch: its starting point and the maps it picks at steps 0 to upto (picks: upto + 1 ints). */
int walker_path(const double *M, int n, uint64_t seed, int k, int upto, int *picks, double *start) {
    uint32_t cum[64]; double w[64], tot = 0; int i, s;
    if (n < 1 || n > 64) return -1;
    for (i = 0; i < n; i++) { w[i] = fabs(M[6 * i] * M[6 * i + 3] - M[6 * i + 1] * M[6 * i + 2]) + 0.01; tot += w[i]; }
    { double c = 0; for (i = 0; i < n; i++) { c += w[i] / tot; cum[i] = c >= 1.0 ? 0xFFFFFFFFu : (uint32_t)(c * 4294967296.0); } cum[n - 1] = 0xFFFFFFFFu; }
    uint64_t st = mix64(seed + 0x1000003ULL * (uint64_t)k) | 1ULL; start[0] = (double)(next(&st) >> 11) / 9007199254740992.0 * 10 - 5; start[1] = (double)(next(&st) >> 11) / 9007199254740992.0 * 10 - 5;
    for (s = 0; s <= upto; s++) { uint32_t r = (uint32_t)(next(&st) >> 32); for (i = 0; r > cum[i]; i++); picks[s] = i; }
    return 0;
}

/* The two heavy halves of grad.py's loss, in C; the picture arithmetic between them stays in Python.
 *
 * walk_splat: the walkers' paths for rows x (K rows t.re, t.im, A.re, A.im, B.re, B.im: z' = t + A z + B conj z) with
 * the uniforms U ((S + 1) rows of W, row-major: U[s * W + k]) deciding the picks by the benchmark's weights, each
 * walker starting on the fixed point of its first pick; points of steps burn + 1 to S are placed (u = (z - c) * sc + tc)
 * and counted into a G x G grid with bilinear weights. The picks and points are kept (idx, zr, zi: W rows of S + 1,
 * walker-major) for walk_back. Returns 0, or -1 if a point is not finite. */
int walk_splat(const double *x, int K, const double *U, int W, int S, int burn, double cre, double cim, double sc, double tcre, double tcim, int G, uint8_t *idx, double *zr, double *zi, double *C) {
    double cum[64], w[64], tot = 0, fxr[64], fxi[64]; int i, k, s; if (K < 1 || K > 64) return -1;
    for (i = 0; i < K; i++) { const double *m = x + 6 * i; double tr = m[0], ti = m[1], ar = m[2], ai = m[3], br = m[4], bi = m[5];
        w[i] = fabs(ar * ar + ai * ai - br * br - bi * bi) + 0.01; tot += w[i];
        double den = (1 - ar) * (1 - ar) + ai * ai - br * br - bi * bi;                       /* fixed point ((1 - conj A) t + B conj t) / (|1 - A|^2 - |B|^2) */
        fxr[i] = ((1 - ar) * tr - ai * ti + br * tr + bi * ti) / den; fxi[i] = ((1 - ar) * ti + ai * tr + bi * tr - br * ti) / den; }
    { double c = 0; for (i = 0; i < K; i++) { c += w[i] / tot; cum[i] = c; } }
    memset(C, 0, sizeof(double) * (size_t)G * G); int bad = 0; double h = G / 2.0;
    for (k = 0; k < W; k++) { uint8_t *id = idx + (size_t)k * (S + 1); double *pr = zr + (size_t)k * (S + 1), *pi = zi + (size_t)k * (S + 1), zre, zim;
        { double u = U[k]; for (i = 0; i < K - 1 && cum[i] < u; i++); id[0] = (uint8_t)i; zre = fxr[i]; zim = fxi[i]; pr[0] = zre; pi[0] = zim; }
        for (s = 1; s <= S; s++) { double u = U[(size_t)s * W + k]; for (i = 0; i < K - 1 && cum[i] < u; i++); id[s] = (uint8_t)i; const double *m = x + 6 * i;
            double nr = m[0] + m[2] * zre - m[3] * zim + m[4] * zre + m[5] * zim, ni = m[1] + m[2] * zim + m[3] * zre + m[5] * zre - m[4] * zim; zre = nr; zim = ni; pr[s] = zre; pi[s] = zim;
            if (s > burn) { if (!isfinite(zre) || !isfinite(zim)) { bad = 1; continue; }
                double qx = ((zre - cre) * sc + tcre + 1) * h - 0.5, qy = ((zim - cim) * sc + tcim + 1) * h - 0.5, fx0 = floor(qx), fy0 = floor(qy);
                if (fx0 >= 0 && fx0 < G - 1 && fy0 >= 0 && fy0 < G - 1) { long b = (long)fy0 * G + (long)fx0; double fx = qx - fx0, fy = qy - fy0; C[b] += (1 - fx) * (1 - fy); C[b + 1] += fx * (1 - fy); C[b + G] += (1 - fx) * fy; C[b + G + 1] += fx * fy; } } } }
    return bad ? -1 : 0;
}

/* walk_back: with H = dL/dC, the gradient back along every walker's path. out: gt, gA, gB as K (re, im) pairs each
 * (dL/d re + i dL/d im), then sum of gu (re, im) and sum of gu . (z - c), where gu = dL/du of a drawn point: the
 * three sums the placement's own gradient needs. */
void walk_back(const double *x, int K, int W, int S, int burn, double cre, double cim, double sc, double tcre, double tcim, int G, const uint8_t *idx, const double *zr, const double *zi, const double *H, double *gt, double *gA, double *gB, double *sums) {
    double h = G / 2.0, sur = 0, sui = 0, sdot = 0; int k, s; memset(gt, 0, sizeof(double) * 2 * K); memset(gA, 0, sizeof(double) * 2 * K); memset(gB, 0, sizeof(double) * 2 * K);
    for (k = 0; k < W; k++) { const uint8_t *id = idx + (size_t)k * (S + 1); const double *pr = zr + (size_t)k * (S + 1), *pi = zi + (size_t)k * (S + 1); double gr = 0, gi = 0;
        for (s = S; s >= 1; s--) {
            if (s > burn) { double zre = pr[s], zim = pi[s], qx = ((zre - cre) * sc + tcre + 1) * h - 0.5, qy = ((zim - cim) * sc + tcim + 1) * h - 0.5, fx0 = floor(qx), fy0 = floor(qy);
                if (fx0 >= 0 && fx0 < G - 1 && fy0 >= 0 && fy0 < G - 1) { long b = (long)fy0 * G + (long)fx0; double fx = qx - fx0, fy = qy - fy0, h00 = H[b], h10 = H[b + 1], h01 = H[b + G], h11 = H[b + G + 1];
                    double ur = ((1 - fy) * (h10 - h00) + fy * (h11 - h01)) * h, ui = ((1 - fx) * (h01 - h00) + fx * (h11 - h10)) * h; sur += ur; sui += ui; sdot += ur * (zre - cre) + ui * (zim - cim); gr += sc * ur; gi += sc * ui; } }
            int i = id[s]; const double *m = x + 6 * i; double zpr = pr[s - 1], zpi = pi[s - 1];
            gt[2 * i] += gr; gt[2 * i + 1] += gi; gA[2 * i] += zpr * gr + zpi * gi; gA[2 * i + 1] += zpr * gi - zpi * gr; gB[2 * i] += zpr * gr - zpi * gi; gB[2 * i + 1] += zpr * gi + zpi * gr;
            double nr = m[2] * gr + m[3] * gi + m[4] * gr + m[5] * gi, ni = m[2] * gi - m[3] * gr + m[5] * gr - m[4] * gi; gr = nr; gi = ni; } }
    sums[0] = sur; sums[1] = sui; sums[2] = sdot;
}
