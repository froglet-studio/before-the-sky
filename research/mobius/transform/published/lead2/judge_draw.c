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
