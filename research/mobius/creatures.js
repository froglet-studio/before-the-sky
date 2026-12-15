/* Copied from froglet-studio/TumultTTG PR 205 (prototypes/landfall/research/basis-evo/eigen/creatures.js); only this line is new.
 A corpus of creature silhouettes, made procedurally from signed distance fields so it can be large and original.
   Each body plan is a handful of round cones and ellipses joined with a smooth minimum; a seed jitters its
   proportions. All face right and stand upright, as eigenfaces need faces looking the same way.
   Exports: PLANS (names), make(plan, seed) -> sdf(x, y), outline(sdf, n) -> n points evenly spaced, CCW. */
'use strict';

function rng(seed) { // mulberry32
  let a = seed >>> 0;
  return () => { a = (a + 0x6d2b79f5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}
const smin = (a, b, k) => { const h = Math.max(k - Math.abs(a - b), 0) / k; return Math.min(a, b) - h * h * k * 0.25; };
/* round cone from a (radius ra) to b (radius rb) */
function cone(ax, ay, ra, bx, by, rb) {
  return (x, y) => {
    const dx = bx - ax, dy = by - ay, L2 = dx * dx + dy * dy || 1e-9;
    const h = Math.max(0, Math.min(1, ((x - ax) * dx + (y - ay) * dy) / L2));
    return Math.hypot(x - ax - dx * h, y - ay - dy * h) - (ra + (rb - ra) * h);
  };
}
function ell(cx, cy, rx, ry, rot = 0) { // approximate ellipse distance (good near the boundary)
  const c = Math.cos(rot), s = Math.sin(rot);
  return (x, y) => { const u = (x - cx) * c + (y - cy) * s, v = -(x - cx) * s + (y - cy) * c, k = Math.hypot(u / rx, v / ry); return (k - 1) * Math.min(rx, ry); };
}
const polar = (x, y, len, deg) => [x + len * Math.cos(deg * Math.PI / 180), y + len * Math.sin(deg * Math.PI / 180)];
function join(parts, k) { return (x, y) => { let d = parts[0](x, y); for (let i = 1; i < parts.length; i++) d = smin(d, parts[i](x, y), k); return d; }; }
/* a limb of segments: start, list of [length, angle, end radius] */
function limb(parts, x, y, r, segs) { for (const [len, deg, r2] of segs) { const [x2, y2] = polar(x, y, len, deg); parts.push(cone(x, y, r, x2, y2, r2)); x = x2; y = y2; r = r2; } return [x, y]; }

const PLANS = {
  quadruped(R) { // dogs, horses, giraffes, elephants, rhinos
    const P = [], L = 0.5 + R() * 0.25, H = 0.18 + R() * 0.12, leg = 0.3 + R() * 0.35, lt = 0.04 + R() * 0.08;
    const neck = R() < 0.25 ? 0.5 + R() * 0.35 : 0.08 + R() * 0.3, nang = 35 + R() * 45, trunk = R() < 0.2;
    P.push(ell(0, 0, L, H));
    for (const fx of [L * 0.7, -L * 0.7]) for (const o of [-0.06, 0.07]) limb(P, fx + o, -H * 0.4, lt * 1.2, [[leg * 0.55, -90 + (R() - 0.5) * 20, lt], [leg * 0.5, -90 + (R() - 0.5) * 16, lt * 0.85]]);
    const [nx, ny] = limb(P, L * 0.75, H * 0.4, H * 0.55, [[neck, nang, H * 0.4]]);
    const hr = 0.1 + R() * 0.08;
    P.push(ell(nx + hr * 0.5, ny, hr * 1.4, hr, -0.3));
    if (trunk) limb(P, nx + hr * 1.4, ny - hr * 0.2, hr * 0.45, [[0.2, -80, hr * 0.3], [0.2, -100, hr * 0.22]]);
    else limb(P, nx + hr, ny - hr * 0.1, hr * 0.5, [[hr * 0.9, -25, hr * 0.35]]);
    if (R() < 0.5) limb(P, nx, ny + hr * 0.5, 0.03, [[0.12 + R() * 0.1, 70 + R() * 40, 0.015]]); // ears or horns
    limb(P, -L * 0.95, H * 0.3, 0.04, [[0.15 + R() * 0.35, -120 - R() * 60 + (R() < 0.3 ? 140 : 0), 0.015]]);
    return join(P, 0.06);
  },
  biped(R) { // people and apes
    const P = [], T = 0.35 + R() * 0.15, W = 0.13 + R() * 0.1, leg = 0.45 + R() * 0.25, arm = 0.35 + R() * 0.3, la = R() * 50;
    P.push(cone(0, 0, W, 0, T, W * 1.05));
    P.push(ell(R() * 0.05, T + 0.18 + W * 0.3, 0.12 + R() * 0.04, 0.14 + R() * 0.03));
    for (const s of [-1, 1]) {
      limb(P, s * W * 0.5, 0, W * 0.55, [[leg * 0.5, -90 + s * (5 + R() * 15), W * 0.4], [leg * 0.5, -90 + s * 3, W * 0.32]]);
      limb(P, s * W * 0.95, T, W * 0.45, [[arm * 0.5, -90 + s * (20 + la), W * 0.33], [arm * 0.5, -90 + s * (10 + la * 1.3) + (R() < 0.3 ? s * 120 : 0), W * 0.28]]);
    }
    return join(P, 0.05);
  },
  bird(R) {
    const P = [], L = 0.32 + R() * 0.15, H = 0.16 + R() * 0.06, up = R() < 0.55, wing = 0.45 + R() * 0.4;
    P.push(ell(0, 0, L, H, 0.25));
    const [nx, ny] = limb(P, L * 0.7, H * 0.6, H * 0.5, [[0.12 + R() * 0.25, 60 + R() * 30, 0.08]]);
    P.push(ell(nx + 0.03, ny, 0.1, 0.085));
    limb(P, nx + 0.08, ny - 0.01, 0.035, [[0.12 + R() * 0.2, -10 - R() * 30, 0.008]]);
    if (up) for (const d of [95 + R() * 20, 130 + R() * 25]) limb(P, -0.02, H * 0.6, 0.08, [[wing * 0.55, d, 0.06], [wing * 0.5, d + 15, 0.02]]);
    else limb(P, 0.1, H * 0.4, 0.09, [[wing * 0.8, 195 + R() * 10, 0.03]]);
    for (const o of [-0.05, 0.06]) limb(P, o, -H * 0.8, 0.025, [[0.25 + R() * 0.25, -90 + (R() - 0.5) * 20, 0.015]]);
    for (const d of [190, 205, 220]) limb(P, -L * 0.9, -0.02, 0.05, [[0.2 + R() * 0.15, d - 10 + R() * 15, 0.03]]);
    return join(P, 0.05);
  },
  fish(R) {
    const P = [], L = 0.55 + R() * 0.3, H = 0.15 + R() * 0.2, fin = 0.15 + R() * 0.2;
    P.push(ell(0, 0, L, H));
    for (const s of [-1, 1]) limb(P, -L * 0.85, 0, H * 0.3, [[fin + 0.1, 180 - s * (30 + R() * 20), 0.03]]);
    limb(P, -L * 0.1, H * 0.8, 0.08, [[fin, 110 + R() * 30, 0.02]]);
    if (R() < 0.6) limb(P, L * 0.1, -H * 0.8, 0.05, [[fin * 0.7, -120 - R() * 20, 0.015]]);
    if (R() < 0.3) limb(P, L * 0.9, -0.02, 0.04, [[0.2 + R() * 0.2, 0, 0.012]]); // a bill
    return join(P, 0.05);
  },
  snake(R) {
    const P = [], amp = 0.15 + R() * 0.2, w = 2 + R() * 2, r = 0.06 + R() * 0.05, ph = R() * 6;
    let px = -0.9, py = amp * Math.sin(ph);
    for (let i = 1; i <= 24; i++) {
      const x = -0.9 + (1.7 * i) / 24, y = amp * Math.sin(ph + (w * Math.PI * i) / 24), rr = r * (0.35 + 0.65 * Math.min(1, i / 8));
      P.push(cone(px, py, rr * 0.95, x, y, rr)); px = x; py = y;
    }
    P.push(ell(px + 0.06, py, r * 2, r * 1.4));
    return join(P, 0.04);
  },
  insect(R) { // ants, beetles, spiders
    const P = [], n = R() < 0.4 ? 4 : 3, segs = R() < 0.5 ? 3 : 2, leg = 0.35 + R() * 0.3;
    const xs = segs === 3 ? [-0.45, 0.02, 0.33] : [-0.25, 0.3], rs = segs === 3 ? [0.3, 0.14, 0.12] : [0.36, 0.17];
    xs.forEach((x, i) => P.push(ell(x, 0.1, rs[i] * (1 + R() * 0.3), rs[i] * 0.75)));
    for (let i = 0; i < n; i++) { // side view: knee up and out, foot down on the ground
      const bx = (segs === 3 ? 0.02 : -0.1) + (i - (n - 1) / 2) * 0.06, dx = (i - (n - 1) / 2) * (0.22 + R() * 0.12);
      const kx = bx + dx * 0.6, ky = 0.18 + R() * 0.15, fx = bx + dx * 1.3 + (R() - 0.5) * 0.1, fy = -leg;
      P.push(cone(bx, 0.05, 0.035, kx, ky, 0.025), cone(kx, ky, 0.025, fx, fy, 0.012));
    }
    if (R() < 0.7) for (const d of [40, 70]) limb(P, xs[xs.length - 1] + 0.08, 0.18, 0.015, [[0.3 + R() * 0.2, d, 0.006]]);
    return join(P, 0.03);
  },
  crab(R) {
    const P = [], W = 0.35 + R() * 0.2, H = 0.18 + R() * 0.08, claw = 0.25 + R() * 0.2;
    P.push(ell(0, 0, W, H));
    for (const s of [-1, 1]) {
      const [cx, cy] = limb(P, s * W * 0.7, H * 0.5, 0.05, [[claw * 0.6, 90 - s * 40, 0.05], [claw * 0.5, 90 - s * 5, 0.07]]);
      P.push(ell(cx, cy + 0.05, 0.1, 0.08, s * 0.4));
      for (let i = 0; i < 3; i++) {
        const bx = s * W * (0.75 - i * 0.2), kx = s * (W + 0.08 + i * 0.06), ky = 0.02 + R() * 0.08, fx = s * (W + 0.18 + i * 0.12), fy = -0.35 - R() * 0.1;
        P.push(cone(bx, -H * 0.3, 0.035, kx, ky, 0.03), cone(kx, ky, 0.03, fx, fy, 0.012));
      }
    }
    for (const s of [-1, 1]) limb(P, s * 0.07, H, 0.02, [[0.12, 85, 0.03]]);
    return join(P, 0.035);
  },
  octopus(R) { // octopuses and jellyfish: a bell over hanging arms
    const P = [], B = 0.28 + R() * 0.15, n = 4 + Math.floor(R() * 3), arm = 0.6 + R() * 0.35, wav = (R() - 0.5) * 60;
    P.push(ell(0, 0.3, B, B * (1 + R() * 0.4)));
    for (let i = 0; i < n; i++) {
      const x = -B * 0.8 + (1.6 * B * i) / (n - 1), d = -90 + (x / B) * 30;
      limb(P, x, 0.1, 0.07, [[arm * 0.35, d + wav, 0.05], [arm * 0.35, d - wav, 0.035], [arm * 0.3, d + wav * 0.8 + (x / B) * 30, 0.015]]);
    }
    return join(P, 0.06);
  },
  raptor(R) { // two legs and a long balancing tail: dinosaurs, kangaroos, birds that run
    const P = [], L = 0.32 + R() * 0.12, H = 0.17 + R() * 0.08, leg = 0.45 + R() * 0.2, tail = 0.5 + R() * 0.4;
    P.push(ell(0, 0.05, L, H, 0.2));
    const [nx, ny] = limb(P, L * 0.75, H * 0.6, H * 0.6, [[0.15 + R() * 0.2, 50 + R() * 30, 0.08]]);
    P.push(ell(nx + 0.1, ny, 0.16 + R() * 0.06, 0.09, -0.15));
    limb(P, L * 0.6, -H * 0.3, 0.035, [[0.15 + R() * 0.1, -60, 0.02]]);
    for (const o of [-0.08, 0.04]) limb(P, o, -H * 0.4, 0.1, [[leg * 0.45, -60 - R() * 20, 0.06], [leg * 0.45, -110, 0.04], [0.12, -10, 0.025]]);
    limb(P, -L * 0.9, 0, H * 0.6, [[tail * 0.5, 190 + R() * 15, H * 0.3], [tail * 0.5, 195 + (R() - 0.5) * 50, 0.02]]);
    return join(P, 0.05);
  },
  whale(R) { // seals, whales, slugs: one long tapering body
    const P = [], L = 0.65 + R() * 0.25, H = 0.17 + R() * 0.12, up = (R() - 0.3) * 40;
    limb(P, L * 0.6, 0, H, [[L * 1.1, 180, H * 0.7], [L * 0.6, 180 + up, 0.04]]);
    const [tx, ty] = polar(polar(L * 0.6, 0, L * 1.1, 180)[0], 0, L * 0.6, 180 + up);
    for (const s of [-1, 1]) limb(P, tx, ty, 0.04, [[0.18 + R() * 0.1, 180 + up + s * 50, 0.02]]);
    limb(P, L * 0.25, -H * 0.6, 0.06, [[0.2 + R() * 0.15, -120 + R() * 30, 0.025]]);
    P.push(ell(L * 0.7, 0, H * 1.2, H * 0.9));
    return join(P, 0.06);
  },
};

/* the outer boundary of sdf < 0 by marching squares on a g x g grid over [-1.4, 1.4]^2, then n points spaced
   evenly along it, anticlockwise */
function outline(sdf, n, g = 240) {
  const lo = -1.4, h = 2.8 / g, V = new Float64Array((g + 1) * (g + 1));
  for (let j = 0; j <= g; j++) for (let i = 0; i <= g; i++) V[j * (g + 1) + i] = sdf(lo + i * h, lo + j * h);
  const segs = [], key = (x, y) => Math.round(x * 1e5) + ',' + Math.round(y * 1e5);
  const lerp = (i0, j0, i1, j1) => { const a = V[j0 * (g + 1) + i0], b = V[j1 * (g + 1) + i1], t = a / (a - b); return [lo + (i0 + t * (i1 - i0)) * h, lo + (j0 + t * (j1 - j0)) * h]; };
  for (let j = 0; j < g; j++) for (let i = 0; i < g; i++) {
    const c = [[i, j], [i + 1, j], [i + 1, j + 1], [i, j + 1]], ins = c.map(([a, b]) => V[b * (g + 1) + a] < 0);
    const e = [];
    for (let k = 0; k < 4; k++) if (ins[k] !== ins[(k + 1) % 4]) e.push(lerp(...c[k], ...c[(k + 1) % 4]));
    if (e.length === 2) segs.push(e);
    else if (e.length === 4) { segs.push([e[0], e[1]]); segs.push([e[2], e[3]]); }
  }
  const adj = new Map();
  segs.forEach((s, ix) => s.forEach((p) => { const k = key(...p); if (!adj.has(k)) adj.set(k, []); adj.get(k).push(ix); }));
  const used = new Uint8Array(segs.length);
  let best = [];
  for (let s0 = 0; s0 < segs.length; s0++) {
    if (used[s0]) continue;
    used[s0] = 1;
    const loop = [segs[s0][0], segs[s0][1]];
    for (;;) {
      const end = loop[loop.length - 1], nb = (adj.get(key(...end)) || []).find((ix) => !used[ix]);
      if (nb === undefined) break;
      used[nb] = 1;
      const s = segs[nb];
      loop.push(key(...s[0]) === key(...end) ? s[1] : s[0]);
    }
    if (loop.length > best.length) best = loop;
  }
  let A = 0;
  for (let i = 0; i < best.length; i++) { const p = best[i], q = best[(i + 1) % best.length]; A += p[0] * q[1] - q[0] * p[1]; }
  if (A < 0) best.reverse();
  return resample(best, n);
}
function resample(poly, n) {
  const P = poly.concat([poly[0]]), L = [];
  let tot = 0;
  for (let i = 0; i < poly.length; i++) { const d = Math.hypot(P[i + 1][0] - P[i][0], P[i + 1][1] - P[i][1]); L.push(d); tot += d; }
  const out = [];
  let seg = 0, acc = 0;
  for (let j = 0; j < n; j++) {
    const s = (j / n) * tot;
    while (seg < L.length - 1 && acc + L[seg] < s) { acc += L[seg]; seg++; }
    const f = L[seg] ? (s - acc) / L[seg] : 0;
    out.push([P[seg][0] + f * (P[seg + 1][0] - P[seg][0]), P[seg][1] + f * (P[seg + 1][1] - P[seg][1])]);
  }
  return out;
}
function make(plan, seed) { return PLANS[plan](rng(seed * 7919 + plan.length * 104729)); }
module.exports = { PLANS: Object.keys(PLANS), make, outline, resample, rng };
