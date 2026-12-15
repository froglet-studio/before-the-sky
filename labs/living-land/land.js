/* Living land lab — the land, two ways, behind one interface.

     const land = TO.LL.Land.make("strata" | "volume", rules, seed)
     land.ground(x, y, z)   height of the floor a body at height y stands on (bilinear over four columns), m
     land.ceil(x, y, z)     the underside of whatever is above y, m (Infinity if open sky)
     land.top(i, j)         the column's topmost surface, m (what water lies on)
     land.normal(x, y, z)   the floor's unit normal
     land.edit(op, f)       lay the op's shape in at fraction f of its size (idempotent: repeat f is free)
     land.totals()          material in the land, by material id, in mm x m2 (integers: 1000 = 1 m3)
     land.density(i, j, k)  share of voxel (i, j, k) that is solid, 0..1 (for the mesher)
     land.dirty             [i0, j0, i1, j1] columns changed since the view last looked, or null

   A column is a list of solid spans [lo, hi, material] in integer millimetres. Both representations edit columns
   with the same span algebra, so they answer the same question with the same shapes:
   - "strata", the layered heightfield: the spans themselves, at most rules.strata.spans a column. An edit that
     would need more is refused (and counted).
   - "volume", the voxel grid: 1 m voxels, each holding how many mm of it are solid and of what. It has no span cap,
     but two surfaces inside one voxel merge (it keeps the amount, not the shape). Collision reads a column cache
     decoded from the voxels: what a vehicle needs from a volume turns out to be columns again.
   Units: metres in the interface, integer mm inside, so the material ledger is exact. */
(function (g) {
  "use strict";
  const TO = g.TO;
  TO.LL = TO.LL || {};
  const MM = 1000;
  const NONE = -1e9;

  /* ── the gravity field ── */
  function field(rules) {
    const R = rules.gravity;
    const a = Math.log10(R.pole);
    const b = Math.log10(R.rim);
    const G0 = 9.81;
    const gAt = (x) => {
      const t = TO.clamp((x - R.from) / (R.to - R.from), 0, 1);
      return G0 * Math.pow(10, a + (b - a) * t);
    };
    return { g: (x /*, z */) => gAt(x), G0 };
  }

  /* ── shapes: each gives, for the column at (x, z), the interval [lo, hi] in metres it covers at fraction f ──
     All extend from the op's origin along its yaw (yaw 0 faces +z). op.y is the ground under the caster. A bore
     is level with it (a tunnel you can drive into); a ramp and a fill are laid level from it; a trench and a
     borrow trough follow the land (`follow`: they are given each column's top as it was when the cast began).
     lo = -Infinity means "rest on the floor below hi" (Mass lays onto what is there and never fills a tunnel
     beneath). */
  const local = (op, x, z) => {
    const c = Math.cos(op.yaw);
    const s = Math.sin(op.yaw);
    const dx = x - op.x;
    const dz = z - op.z;
    return [dx * s + dz * c, dx * c - dz * s]; // along, side
  };
  const smooth = (t) => t * t * (3 - 2 * t);
  const SHAPES = {
    ramp: {
      add: true,
      reach: (o) => o.len + o.w + 6,
      col(o, x, z, f) {
        const [al, sd] = local(o, x, z);
        if (al < 0 || al > o.len + 3 || Math.abs(sd) > o.w + 1.5) return null;
        const edge = smooth(TO.clamp((o.w + 1.5 - Math.abs(sd)) / 1.5, 0, 1));
        const up = al <= o.len ? al / o.len : 1 - (al - o.len) / 3;
        const top = o.y + o.h * f * up * edge;
        return top > o.y + 0.005 ? [-Infinity, top] : null;
      },
    },
    fill: {
      add: true,
      reach: (o) => o.len + o.w + 2,
      col(o, x, z, f) {
        const [al, sd] = local(o, x, z);
        if (al < 0 || al > o.len || Math.abs(sd) > o.w) return null;
        return [-Infinity, o.y - (1 - f) * 2.5];
      },
    },
    trench: {
      add: false,
      follow: true,
      reach: (o) => o.len + o.w + 2,
      col(o, x, z, f, top) {
        const [al, sd] = local(o, x, z);
        if (al < 0 || al > o.len || Math.abs(sd) > o.w) return null;
        const end = TO.clamp(Math.min(al, o.len - al) / 1.5, 0, 1);
        const d = o.h * f * (1 - (sd / o.w) ** 2) * (0.35 + 0.65 * end);
        return d > 0.005 ? [top - d, top + 0.001] : null;
      },
    },
    bore: {
      add: false,
      reach: (o) => o.len + o.w + 2,
      col(o, x, z, f) {
        const [al, sd] = local(o, x, z);
        if (al < 0 || al > o.len * f || Math.abs(sd) > o.w) return null;
        const lo = o.y - 0.05;
        return [lo, lo + o.h * Math.sqrt(1 - (sd / o.w) ** 2)];
      },
    },
    // the troughs a conserving ramp borrows its earth from, one each side of it
    borrow: {
      add: false,
      follow: true,
      reach: (o) => o.len + o.w + o.bw + 6,
      col(o, x, z, f, top) {
        const [al, sd] = local(o, x, z);
        const a = Math.abs(sd) - (o.w + 1.5);
        if (al < 0 || al > o.len + 3 || a < 0 || a > o.bw) return null;
        const k = Math.sin((a / o.bw) * Math.PI);
        const d = o.d * f * k * 1.5708; // the sine's mean is 2/pi, so the mean depth is d
        return d > 0.005 ? [top - d, top + 0.001] : null;
      },
    },
  };

  /* ── the span algebra (integer mm), shared by both representations ── */
  // spans are flat arrays [lo0, hi0, m0, lo1, hi1, m1, ...], sorted, non-overlapping, touching spans of one
  // material merged
  function norm(sp) {
    const out = [];
    for (let i = 0; i < sp.length; i += 3) {
      const lo = sp[i];
      const hi = sp[i + 1];
      const m = sp[i + 2];
      if (hi <= lo) continue;
      const n = out.length;
      if (n && out[n - 2] === lo && out[n - 1] === m) out[n - 2] = hi;
      else out.push(lo, hi, m);
    }
    return out;
  }
  /** Cut [a, b) out of the spans; removed[m] += what was cut. */
  function cut(sp, a, b, removed) {
    const out = [];
    for (let i = 0; i < sp.length; i += 3) {
      const lo = sp[i];
      const hi = sp[i + 1];
      const m = sp[i + 2];
      if (hi <= a || lo >= b) {
        out.push(lo, hi, m);
        continue;
      }
      const c0 = Math.max(lo, a);
      const c1 = Math.min(hi, b);
      removed[m] = (removed[m] || 0) + (c1 - c0);
      if (lo < c0) out.push(lo, c0, m);
      if (c1 < hi) out.push(c1, hi, m);
    }
    return out;
  }
  /** The highest floor at or below y (mm): the top of the span y is inside, or of the highest span under it. */
  function floorOf(sp, y) {
    let best = NONE;
    for (let i = 0; i < sp.length; i += 3) {
      if (sp[i] > y) break;
      best = sp[i + 1];
      if (sp[i + 1] > y) break; // y is inside this span: its top
    }
    return best;
  }
  /** Fill the air in [a, b) from the bottom up, drawing on take(want) → [mat, got]. */
  function lay(sp, a, b, take) {
    if (a === -Infinity) {
      const f = floorOf(sp, b);
      if (f >= b) return sp; // already solid there
      a = f === NONE ? 0 : f;
    }
    const out = sp.slice();
    let y = a;
    let i = 0;
    while (y < b) {
      // the next span at or above y
      while (i < sp.length && sp[i + 1] <= y) i += 3;
      if (i < sp.length && sp[i] <= y) {
        y = sp[i + 1];
        continue;
      }
      const gapTop = Math.min(b, i < sp.length ? sp[i] : Infinity);
      while (y < gapTop) {
        // lay what the span below is made of if there is any, so a layer grows instead of striping
        let under = 0;
        for (let q = 0; q < out.length; q += 3)
          if (out[q + 1] === y) under = out[q + 2];
        const [m, got] = take(gapTop - y, under);
        if (!got) return norm(sortSpans(out));
        out.push(y, y + got, m);
        y += got;
      }
    }
    return norm(sortSpans(out));
  }
  function sortSpans(sp) {
    const idx = [];
    for (let i = 0; i < sp.length; i += 3) idx.push(i);
    idx.sort((p, q) => sp[p] - sp[q]);
    const out = [];
    for (const i of idx) out.push(sp[i], sp[i + 1], sp[i + 2]);
    return out;
  }

  /* ── the country both representations start from: rock, soil over it, a sand basin, a ridge, a rim ── */
  function country(rules, seed) {
    const N = rules.arena.n;
    const r = TO.rng(seed * 31 + 7);
    const P = 64;
    const val = new Float64Array(P * P);
    for (let i = 0; i < val.length; i++) val[i] = r();
    const at = (i, j) => val[(j & (P - 1)) * P + (i & (P - 1))];
    const noise = (x, y) => {
      const i = Math.floor(x);
      const j = Math.floor(y);
      const fx = smooth(x - i);
      const fy = smooth(y - j);
      const a = at(i, j);
      const b = at(i + 1, j);
      const c = at(i, j + 1);
      const d = at(i + 1, j + 1);
      return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    };
    const cols = [];
    for (let j = 0; j < N; j++)
      for (let i = 0; i < N; i++) {
        let top =
          12 +
          (noise(i / 24, j / 24) - 0.5) * 3 +
          (noise(i / 9 + 5, j / 9) - 0.5) * 1.2;
        // a ridge across the arena (along x, so it crosses every g) to tunnel through
        const rd = Math.abs(j - 96);
        if (rd < 16) top += 12 * smooth(TO.clamp((16 - rd) / 9, 0, 1));
        // a basin (along x too) for water: a sand bed
        const bd = Math.abs(j - 30);
        let sand = 0;
        if (bd < 12) {
          const k = smooth((12 - bd) / 12);
          top -= 4.5 * k;
          sand = 1.2 * k;
        }
        // the rim: no driving out of the arena
        const e = Math.min(i, j, N - 1 - i, N - 1 - j);
        if (e < 6) top += ((6 - e) / 6) ** 2 * 14;
        const rock = Math.max(
          2,
          top - 3 - (noise(i / 14 + 9, j / 14) - 0.5) * 2 - sand,
        );
        const T = Math.round(top * MM);
        const Rk = Math.round(rock * MM);
        const S = Math.round((top - sand) * MM);
        const sp = [0, Rk, 1];
        if (S > Rk) sp.push(Rk, S, 2);
        if (T > S) sp.push(Math.max(S, Rk), T, 3);
        cols.push(norm(sp));
      }
    return cols;
  }

  /* ── queries on a flat span store (lo, hi, mt, cnt, S): shared by strata and the volume's collision cache ── */
  function queries(land, N) {
    const S = () => land.S;
    const floorAt = (c, y) => {
      const s = S();
      const n = land.cnt[c];
      const b = c * s;
      let best = NONE;
      for (let q = 0; q < n; q++) {
        const lo = land.lo[b + q];
        if (lo > y) break;
        best = land.hi[b + q];
        if (best > y) break;
      }
      return best;
    };
    const ceilAt = (c, y) => {
      const s = S();
      const n = land.cnt[c];
      const b = c * s;
      for (let q = 0; q < n; q++) {
        const lo = land.lo[b + q];
        if (lo > y) return lo;
        if (land.hi[b + q] > y) return Infinity; // inside: no ceiling to speak of
      }
      return Infinity;
    };
    const ci = (v) => TO.clamp(v, 0, N - 1.0001);
    land.ground = (x, y, z) => {
      const fx = ci(x);
      const fz = ci(z);
      const i = fx | 0;
      const j = fz | 0;
      const tx = fx - i;
      const tz = fz - j;
      const ym = y * MM;
      const c = j * N + i;
      const a = floorAt(c, ym);
      const b = floorAt(c + 1, ym);
      const d = floorAt(c + N, ym);
      const e = floorAt(c + N + 1, ym);
      return (a + (b - a) * tx + (d - a) * tz + (a - b - d + e) * tx * tz) / MM;
    };
    land.ceil = (x, y, z) => {
      const i = Math.round(ci(x));
      const j = Math.round(ci(z));
      return ceilAt(j * N + i, y * MM) / MM;
    };
    land.top = (i, j) => {
      const c = j * N + i;
      const n = land.cnt[c];
      return n ? land.hi[c * S() + n - 1] / MM : 0;
    };
    // signed vertical distance from y (m) to the nearest surface in column (i, j): + inside solid, - in air
    land.vdist = (i, j, y) => {
      // spans that touch are one solid here (a rock/soil boundary is not a surface)
      const c = j * N + i;
      const s = S();
      const ym = y * MM;
      let best = -Infinity;
      let q = 0;
      const n = land.cnt[c];
      while (q < n) {
        const lo = land.lo[c * s + q];
        let hi = land.hi[c * s + q];
        while (q + 1 < n && land.lo[c * s + q + 1] === hi)
          hi = land.hi[c * s + ++q];
        q++;
        if (ym >= lo && ym < hi)
          return Math.min(lo === 0 ? Infinity : ym - lo, hi - ym) / MM;
        const d = -Math.min(Math.abs(ym - lo), Math.abs(ym - hi));
        if (d > best) best = d;
      }
      return best / MM;
    };
    // the material at (or just under) height y in the column nearest (x, z)
    land.matAt = (x, y, z) => {
      const c = Math.round(ci(z)) * N + Math.round(ci(x));
      const s = S();
      const ym = y * MM;
      let m = 0;
      for (let q = 0; q < land.cnt[c]; q++) {
        if (land.lo[c * s + q] > ym) break;
        m = land.mt[c * s + q];
      }
      return m || (land.cnt[c] ? land.mt[c * s] : 0);
    };
    land.normal = (x, y, z) => {
      const e = 0.5;
      const dx = land.ground(x + e, y, z) - land.ground(x - e, y, z);
      const dz = land.ground(x, y, z + e) - land.ground(x, y, z - e);
      return TO.V.norm([-dx, 2 * e, -dz]);
    };
  }
  function readSpans(land, c) {
    const s = land.S;
    const out = [];
    for (let q = 0; q < land.cnt[c]; q++)
      out.push(land.lo[c * s + q], land.hi[c * s + q], land.mt[c * s + q]);
    return out;
  }
  function writeSpans(land, c, sp) {
    const s = land.S;
    land.cnt[c] = sp.length / 3;
    for (let q = 0; q * 3 < sp.length; q++) {
      land.lo[c * s + q] = sp[q * 3];
      land.hi[c * s + q] = sp[q * 3 + 1];
      land.mt[c * s + q] = sp[q * 3 + 2];
    }
  }

  /* ── an edit, the same for both: for each column the shape touches, cut or lay, then store ── */
  function editWith(land, op, f, store) {
    const N = land.n;
    const sh = SHAPES[op.k];
    const reach = sh.reach(op);
    const i0 = Math.max(1, Math.floor(op.x - reach));
    const i1 = Math.min(N - 2, Math.ceil(op.x + reach));
    const j0 = Math.max(1, Math.floor(op.z - reach));
    const j1 = Math.min(N - 2, Math.ceil(op.z + reach));
    if (sh.follow && !op.base) {
      // the land's top under the shape as the cast began, so a cut that follows the land is idempotent
      op.base = {
        i0,
        j0,
        w: i1 - i0 + 1,
        top: new Float64Array((i1 - i0 + 1) * (j1 - j0 + 1)),
      };
      for (let j = j0; j <= j1; j++)
        for (let i = i0; i <= i1; i++)
          op.base.top[(j - j0) * op.base.w + (i - i0)] = land.top(i, j);
    }
    let touched = false;
    let di0 = N;
    let dj0 = N;
    let di1 = -1;
    let dj1 = -1;
    for (let j = j0; j <= j1; j++)
      for (let i = i0; i <= i1; i++) {
        const iv = sh.col(
          op,
          i,
          j,
          f,
          op.base
            ? op.base.top[(j - op.base.j0) * op.base.w + (i - op.base.i0)]
            : 0,
        );
        if (!iv) continue;
        const c = j * N + i;
        const sp = store.read(c);
        const a =
          iv[0] === -Infinity ? -Infinity : Math.max(0, Math.round(iv[0] * MM));
        const b = Math.min(land.height * MM, Math.round(iv[1] * MM));
        if (!(b > (a === -Infinity ? 0 : a))) continue;
        let out;
        if (sh.add) {
          const drawn = {};
          const take = (want, prefer) => {
            const [m, got] = land.hold.take(want, prefer);
            if (got) drawn[m] = (drawn[m] || 0) + got;
            return [m, got];
          };
          out = lay(sp, a, b, take);
          if (out.length / 3 > store.cap) {
            for (const m in drawn) land.hold.put(+m, drawn[m]);
            land.refused++;
            continue;
          }
          if (!Object.keys(drawn).length) continue;
          for (const m in drawn) land.sum[m] += drawn[m];
        } else {
          const removed = {};
          out = norm(cut(sp, a, b, removed));
          if (!Object.keys(removed).length) continue;
          if (out.length / 3 > store.cap) {
            land.refused++;
            continue;
          }
          for (const m in removed) {
            land.hold.put(+m, removed[m]);
            land.sum[m] -= removed[m];
          }
        }
        store.write(c, out);
        land.spansMax = Math.max(land.spansMax, out.length / 3);
        touched = true;
        if (i < di0) di0 = i;
        if (i > di1) di1 = i;
        if (j < dj0) dj0 = j;
        if (j > dj1) dj1 = j;
      }
    if (touched) {
      const d = land.dirty;
      land.dirty = d
        ? [
            Math.min(d[0], di0),
            Math.min(d[1], dj0),
            Math.max(d[2], di1),
            Math.max(d[3], dj1),
          ]
        : [di0, dj0, di1, dj1];
      land.edits++;
    }
  }

  /* ── the hold: what Space has cut and Mass may lay, by material (integers, mm x m2) ── */
  function hold(rules, mats) {
    const h = {
      amt: new Array(mats).fill(0),
      conjured: 0,
      conserve: rules.ledger.conserve,
    };
    h.total = () => h.amt.reduce((a, b) => a + b, 0);
    h.put = (m, v) => (h.amt[m] += v);
    h.take = (want, prefer) => {
      // lay the preferred material if the hold has it, else the one there is most of; conjure soil if not
      // conserving
      let m = 0;
      if (prefer && h.amt[prefer] > 0) m = prefer;
      else
        for (let q = 1; q < h.amt.length; q++)
          if (h.amt[q] > (m ? h.amt[m] : 0)) m = q;
      if (!m || !h.amt[m]) {
        if (h.conserve) return [0, 0];
        h.conjured += want;
        return [prefer || 2, want];
      }
      const got = Math.min(want, h.amt[m]);
      h.amt[m] -= got;
      return [m, got];
    };
    return h;
  }

  function base(kind, rules, seed) {
    const N = rules.arena.n;
    const mats = rules.materials.length;
    const land = {
      kind,
      n: N,
      height: rules.arena.height,
      seed,
      hold: hold(rules, mats),
      sum: new Array(mats).fill(0), // the ledger's running count of the land, by material
      refused: 0,
      edits: 0,
      spansMax: 0,
      dirty: [0, 0, N - 1, N - 1],
    };
    return land;
  }

  /* ── the layered heightfield ── */
  function makeStrata(rules, seed) {
    const land = base("strata", rules, seed);
    const N = land.n;
    const S = rules.strata.spans;
    land.S = S;
    land.lo = new Int32Array(N * N * S);
    land.hi = new Int32Array(N * N * S);
    land.mt = new Uint8Array(N * N * S);
    land.cnt = new Uint8Array(N * N);
    country(rules, seed).forEach((sp, c) => writeSpans(land, c, sp));
    queries(land, N);
    const store = {
      cap: S,
      read: (c) => readSpans(land, c),
      write: (c, sp) => writeSpans(land, c, sp),
    };
    land.edit = (op, f) => editWith(land, op, f, store);
    land.columnSpans = (c) => readSpans(land, c);
    land.density = (i, j, k) => {
      const c = j * N + i;
      let s = 0;
      const a = k * MM;
      const b = a + MM;
      for (let q = 0; q < land.cnt[c]; q++) {
        const lo = land.lo[c * S + q];
        const hi = land.hi[c * S + q];
        if (lo >= b) break;
        if (hi > a) s += Math.min(hi, b) - Math.max(lo, a);
      }
      return s / MM;
    };
    land.materialAt = (i, j, k) => {
      const c = j * N + i;
      const y = k * MM + 500;
      let best = 0;
      for (let q = 0; q < land.cnt[c]; q++) {
        if (land.lo[c * S + q] > y + 500) break;
        best = land.mt[c * S + q];
      }
      return best;
    };
    land.bytes = () =>
      land.lo.byteLength * 2 + land.mt.byteLength + land.cnt.byteLength;
    land.recount = () => {
      const t = new Array(land.sum.length).fill(0);
      for (let c = 0; c < N * N; c++)
        for (let q = 0; q < land.cnt[c]; q++)
          t[land.mt[c * S + q]] += land.hi[c * S + q] - land.lo[c * S + q];
      return t;
    };
    finish(land);
    return land;
  }

  /* ── the voxel volume: per voxel, mm of solid (0..1000) and a material; a column cache for collision ── */
  function makeVolume(rules, seed) {
    const land = base("volume", rules, seed);
    const N = land.n;
    const H = land.height;
    land.fill = new Uint16Array(N * N * H);
    land.vmat = new Uint8Array(N * N * H);
    // the collision cache: decoded spans per column (the volume itself has no cap; the cache grows if it must)
    land.S = 16;
    land.lo = new Int32Array(N * N * land.S);
    land.hi = new Int32Array(N * N * land.S);
    land.mt = new Uint8Array(N * N * land.S);
    land.cnt = new Uint8Array(N * N);
    const encode = (c, sp) => {
      const b = c * H;
      for (let k = 0; k < H; k++) {
        land.fill[b + k] = 0;
        land.vmat[b + k] = 0;
      }
      // each voxel holds the sum of the spans' overlap with it, and the material that overlaps most
      const best = new Int32Array(H);
      for (let q = 0; q < sp.length; q += 3) {
        const lo = sp[q];
        const hi = sp[q + 1];
        for (
          let k = Math.floor(lo / MM);
          k < Math.min(H, Math.ceil(hi / MM));
          k++
        ) {
          const ov = Math.min(hi, (k + 1) * MM) - Math.max(lo, k * MM);
          if (ov <= 0) continue;
          land.fill[b + k] += ov;
          if (ov > best[k]) {
            best[k] = ov;
            land.vmat[b + k] = sp[q + 2];
          }
        }
      }
    };
    const decode = (c) => {
      // a part-full voxel is solid from the bottom if the voxel below is solid (or it is the lowest), else from
      // the top if the voxel above is solid; the amount is always kept, so the ledger stays exact
      const b = c * H;
      const sp = [];
      for (let k = 0; k < H; k++) {
        const v = land.fill[b + k];
        if (!v) continue;
        const below = k === 0 || land.fill[b + k - 1] > 0;
        const above = k < H - 1 && land.fill[b + k + 1] > 0;
        if (below || !above) sp.push(k * MM, k * MM + v, land.vmat[b + k]);
        else sp.push((k + 1) * MM - v, (k + 1) * MM, land.vmat[b + k]);
      }
      return norm(sp);
    };
    const cache = (c, sp) => {
      if (sp.length / 3 > land.S) throw new Error("volume cache overflow"); // a finding if it ever fires
      writeSpans(land, c, sp);
    };
    country(rules, seed).forEach((sp, c) => {
      encode(c, sp);
      cache(c, decode(c));
    });
    queries(land, N);
    const store = {
      cap: Infinity,
      read: decode,
      write: (c, sp) => {
        encode(c, sp);
        cache(c, decode(c));
      },
    };
    land.edit = (op, f) => editWith(land, op, f, store);
    land.columnSpans = decode;
    land.density = (i, j, k) => land.fill[(j * N + i) * H + k] / MM;
    land.materialAt = (i, j, k) => land.vmat[(j * N + i) * H + k];
    land.bytes = () => land.fill.byteLength + land.vmat.byteLength; // the cache is extra: see cacheBytes
    land.cacheBytes = () =>
      land.lo.byteLength * 2 + land.mt.byteLength + land.cnt.byteLength;
    land.recount = () => {
      const t = new Array(land.sum.length).fill(0);
      for (let q = 0; q < land.fill.length; q++)
        t[land.vmat[q]] += land.fill[q];
      return t;
    };
    finish(land);
    return land;
  }

  function finish(land) {
    land.sum = land.recount();
    land.start = land.sum.slice();
    land.hash = () => {
      let h = 2166136261;
      const N = land.n;
      for (let c = 0; c < N * N; c++) {
        const sp = land.columnSpans(c);
        for (const v of sp) h = Math.imul(h ^ v, 16777619);
      }
      return (h >>> 0).toString(16);
    };
  }

  function make(kind, rules, seed) {
    return kind === "volume"
      ? makeVolume(rules, seed)
      : makeStrata(rules, seed);
  }

  TO.LL.Land = { make, field, SHAPES, MM, _: { norm, cut, lay, floorOf } };
})(typeof window !== "undefined" ? window : globalThis);
