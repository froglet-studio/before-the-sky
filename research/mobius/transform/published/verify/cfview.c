/* cfview: a CPU stand-in for the view renderer of the published benchmark (Djeacoumar and others 2025).

   It follows their scripts/scale_space_eval.py and system/model_inference.py step for step, in float32 as they run it:
     - 25,000 walkers start uniform in [-5, 5]^2; one "forward" is 250 steps of the chaos game with map k drawn with
       probability (|det M_k| + 0.01) / sum, and the first 51 steps of every forward are dropped;
     - the first forward's kept points set the frame once: scale = min(1.5 / width, 1.5 / height) of their box, shift = its centre;
     - ten more forwards pass unused (their first 50 million points are never drawn);
     - then, for every view (scale s, shift tx, ty; a point p is drawn at (s p.x - tx, s p.y + ty) in [-1, 1]^2), points are
       generated until 50 million have fallen inside that view, and each is drawn as one pixel of an 8192 grid that is then
       averaged 8 x 8 and stored with 8 bits; their metric asks only whether a 1024 pixel is above zero, so the stored
       picture reduces to "did any point fall in this 1024 pixel", which is what is written here.
   Where this departs from their script: all views of one code are filled from one stream of points (each view still takes
   its first 50 million points), and a cap on the stream replaces their endless loop when a view receives too few points.

   stdin:  seed n V target cap
           n lines  m00 m01 m10 m11 t0 t1
           n values of the cumulative distribution of the map probabilities
           V lines  s tx ty
   argv[1]: output file, V * 1024 * 1024 bytes of 0 / 1 (row = y pixel from the bottom, column = x pixel)
   stdout: one line of JSON (frame, points in each view, points generated, flags). */
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <string.h>
#include <math.h>

#define B 25000
#define STEPS 250
#define DROP 51
#define R 1024
#define MAXN 64
#define MAXV 64

static uint64_t st[4];
static inline uint64_t rotl(uint64_t x, int k) { return (x << k) | (x >> (64 - k)); }
static inline uint64_t nxt(void) {
    uint64_t r = rotl(st[0] + st[3], 23) + st[0], t = st[1] << 17;
    st[2] ^= st[0]; st[3] ^= st[1]; st[1] ^= st[2]; st[0] ^= st[3]; st[2] ^= t; st[3] = rotl(st[3], 45); return r;
}
static uint64_t sm(uint64_t *x) { uint64_t z = (*x += 0x9e3779b97f4a7c15ULL); z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9ULL; z = (z ^ (z >> 27)) * 0x94d049bb133111ebULL; return z ^ (z >> 31); }
static inline double u01(void) { return (double)(nxt() >> 11) * (1.0 / 9007199254740992.0); }

int main(int argc, char **argv) {
    uint64_t seed; int n, V; long long target, cap;
    if (argc < 2 || scanf("%llu %d %d %lld %lld", (unsigned long long *)&seed, &n, &V, &target, &cap) != 5 || n > MAXN || V > MAXV) return 2;
    float m[MAXN][6]; double cdf[MAXN]; float vs[MAXV], vx[MAXV], vy[MAXV];
    for (int i = 0; i < n; i++) for (int j = 0; j < 6; j++) if (scanf("%f", &m[i][j]) != 1) return 2;
    for (int i = 0; i < n; i++) if (scanf("%lf", &cdf[i]) != 1) return 2;
    for (int i = 0; i < V; i++) if (scanf("%f %f %f", &vs[i], &vx[i], &vy[i]) != 3) return 2;
    for (int i = 0; i < 4; i++) st[i] = sm(&seed);
    static float px[B], py[B];
    for (int c = 0; c < B; c++) { px[c] = (float)u01() * 10.0f - 5.0f; py[c] = (float)u01() * 10.0f - 5.0f; }
    unsigned char *img = calloc((size_t)V * R * R, 1); long long cnt[MAXV]; int act[MAXV], nact = V; memset(cnt, 0, sizeof cnt);
    for (int i = 0; i < V; i++) act[i] = i;
    float mnx = INFINITY, mxx = -INFINITY, mny = INFINITY, mxy = -INFINITY, fx0 = 0, fy0 = 0; int bad = 0;
    /* forward 1: the frame */
    for (int c = 0; c < B; c++) {
        float x = px[c], y = py[c];
        for (int s = 0; s < STEPS; s++) {
            double u = u01(); int k = 0; while (k < n - 1 && u >= cdf[k]) k++;
            float nx = m[k][0] * x + m[k][1] * y + m[k][4], ny = m[k][2] * x + m[k][3] * y + m[k][5]; x = nx; y = ny;
            if (s >= DROP) {
                if (!isfinite(x) || !isfinite(y)) bad = 1;
                if (x < mnx) mnx = x; if (x > mxx) mxx = x; if (y < mny) mny = y; if (y > mxy) mxy = y;
                if (c == 0 && s == DROP) { fx0 = x; fy0 = y; }
            }
        }
        px[c] = x; py[c] = y;
    }
    float sx = 1.5f / (mxx - mnx), sy = 1.5f / (mxy - mny), sc = sx < sy ? sx : sy, trx = (mxx + mnx) / 2, try_ = (mxy + mny) / 2;
    if (!isfinite(sc) || !isfinite(trx) || !isfinite(try_) || sc <= 0) bad = 1;
    long long gen = 0, steps_done = STEPS;
    if (!bad) {
        /* their carried first point is drawn in every view it falls in */
        float ax = (fx0 - trx) * sc, ay = (fy0 - try_) * sc;
        for (int j = 0; j < V; j++) {
            float fx = (vs[j] * ax - vx[j] + 1.0f) * 512.0f, fy = (vs[j] * ay + vy[j] + 1.0f) * 512.0f;
            if (fx >= 0 && fx < R && fy >= 0 && fy < R) img[(size_t)j * R * R + (size_t)(int)fy * R + (int)fx] = 1;
        }
        /* forwards 2 to 11: generated and never drawn in their script */
        for (int f = 0; f < 10; f++) for (int c = 0; c < B; c++) {
            float x = px[c], y = py[c];
            for (int s = 0; s < STEPS; s++) {
                double u = u01(); int k = 0; while (k < n - 1 && u >= cdf[k]) k++;
                float nx = m[k][0] * x + m[k][1] * y + m[k][4], ny = m[k][2] * x + m[k][3] * y + m[k][5]; x = nx; y = ny;
            }
            px[c] = x; py[c] = y;
        }
        steps_done += 10 * STEPS;
        while (nact > 0 && gen < cap) {
            for (int c = 0; c < B && nact > 0; c++) {
                float x = px[c], y = py[c];
                for (int s = 0; s < STEPS; s++) {
                    double u = u01(); int k = 0; while (k < n - 1 && u >= cdf[k]) k++;
                    float nx = m[k][0] * x + m[k][1] * y + m[k][4], ny = m[k][2] * x + m[k][3] * y + m[k][5]; x = nx; y = ny;
                    if (s < DROP) continue;
                    float ax = (x - trx) * sc, ay = (y - try_) * sc;
                    if (!(ax >= -1.0f && ax <= 1.0f && ay >= -1.0f && ay <= 1.0f)) continue;
                    for (int a = 0; a < nact; a++) {
                        int j = act[a];
                        float fx = (vs[j] * ax - vx[j] + 1.0f) * 512.0f, fy = (vs[j] * ay + vy[j] + 1.0f) * 512.0f;
                        if (fx >= 0 && fx < R && fy >= 0 && fy < R) {
                            img[(size_t)j * R * R + (size_t)(int)fy * R + (int)fx] = 1;
                            if (++cnt[j] >= target) { act[a] = act[--nact]; a--; }
                        }
                    }
                }
                px[c] = x; py[c] = y;
            }
            gen += (long long)B * (STEPS - DROP);
        }
    }
    FILE *f = fopen(argv[1], "wb"); if (!f) return 3; fwrite(img, 1, (size_t)V * R * R, f); fclose(f);
    printf("{\"bad\":%d,\"scale\":%.9g,\"shift\":[%.9g,%.9g],\"generated\":%lld,\"in_view\":[", bad, sc, trx, try_, gen);
    for (int j = 0; j < V; j++) printf("%lld%s", cnt[j], j < V - 1 ? "," : "");
    printf("]}\n");
    return 0;
}
