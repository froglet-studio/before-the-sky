/* Tumult: Overland — the land: a heightfield you drive on and reshape.

     const land = TO.Land.make(seed)        a 512 m square of country, 2 m cells
     land.h(x, z)                           height in metres (bilinear)
     land.normal(x, z)                      the ground's unit normal
     TO.Land.cast(land, op)                 begin a reshaping: { kind, x, z, yaw, r, h, len, dur }
     TO.Land.step(land, dt)                 advance the reshapings that are under way
     land.dirty                             [x0, z0, x1, z1] in cells, or null: what the view must rebuild

   Reshaping is spread over op.dur seconds so a ramp rises under a wheel instead of appearing inside it. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const SIZE = 512; // metres a side
  const N = 257; // vertices a side
  const CELL = SIZE / (N - 1);
  const DIG = 2.2; // the deepest the land can be dug below how it began, m
  const RAISE = 8; // the highest it can be raised, m

  function noise2(seed) {
    // value noise on a lattice of seeded values, smoothly interpolated
    const P = 256;
    const r = TO.rng(seed);
    const val = new Float32Array(P * P);
    for (let i = 0; i < val.length; i++) val[i] = r();
    const at = (i, j) => val[((j & (P - 1)) * P + (i & (P - 1))) | 0];
    const s = (t) => t * t * (3 - 2 * t);
    return (x, y) => {
      const i = Math.floor(x);
      const j = Math.floor(y);
      const fx = s(x - i);
      const fy = s(y - j);
      const a = at(i, j);
      const b = at(i + 1, j);
      const c = at(i, j + 1);
      const d = at(i + 1, j + 1);
      return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    };
  }

  function make(seed) {
    const n = noise2(seed * 7 + 3);
    const m = noise2(seed * 13 + 5);
    const hts = new Float32Array(N * N);
    for (let j = 0; j < N; j++)
      for (let i = 0; i < N; i++) {
        const x = i * CELL;
        const z = j * CELL;
        // broad country: hills of 60 to 120 m, finer swells, and mesas cut in terraces
        let f = 0;
        let amp = 1;
        let fr = 1 / 110;
        for (let o = 0; o < 5; o++) {
          f += amp * (n(x * fr + o * 17.3, z * fr - o * 9.1) - 0.5);
          amp *= 0.48;
          fr *= 2.05;
        }
        let h = 14 + f * 24;
        const mesa = m(x / 90, z / 90);
        if (mesa > 0.6) {
          // flat tops whose sides a craft can climb at speed; their rims are ledges to jump from
          const k = TO.clamp((mesa - 0.6) / 0.2, 0, 1);
          h += k * k * (3 - 2 * k) * 9;
        }
        // the edges rise into a rim, so the country is a bowl you cannot drive out of
        const ex = Math.min(x, SIZE - x);
        const ez = Math.min(z, SIZE - z);
        const e = Math.min(ex, ez);
        if (e < 40) h += ((40 - e) / 40) ** 2 * 45;
        hts[j * N + i] = h;
      }
    const land = {
      seed,
      size: SIZE,
      n: N,
      cell: CELL,
      hts,
      base: Float32Array.from(hts),
      water: 6,
      casts: [],
      dirty: [0, 0, N - 1, N - 1],
      h: null,
      normal: null,
    };
    bind(land);
    return land;
  }

  function bind(land) {
    const { hts } = land;
    land.h = (x, z) => {
      const fx = TO.clamp(x / CELL, 0, N - 1.0001);
      const fz = TO.clamp(z / CELL, 0, N - 1.0001);
      const i = fx | 0;
      const j = fz | 0;
      const tx = fx - i;
      const tz = fz - j;
      const k = j * N + i;
      const a = hts[k];
      const b = hts[k + 1];
      const c = hts[k + N];
      const d = hts[k + N + 1];
      return a + (b - a) * tx + (c - a) * tz + (a - b - c + d) * tx * tz;
    };
    land.normal = (x, z) => {
      const e = CELL * 0.5;
      const dx = land.h(x + e, z) - land.h(x - e, z);
      const dz = land.h(x, z + e) - land.h(x, z - e);
      return TO.V.norm([-dx, 2 * e, -dz]);
    };
  }

  /* ── reshaping: each kind is a shape (a target change at each point) laid in over dur seconds ── */
  const SHAPES = {
    // a ramp ahead: rises along its length to h, then drops away (a jump), soft at its sides
    ramp(op, x, z) {
      const c = Math.cos(op.yaw);
      const s = Math.sin(op.yaw);
      const dx = x - op.x;
      const dz = z - op.z;
      const along = dx * s + dz * c; // yaw 0 faces +z
      const side = dx * c - dz * s;
      const w = op.r;
      if (along < 0 || along > op.len + 3 || Math.abs(side) > w + 2) return 0;
      const edge = TO.clamp((w + 2 - Math.abs(side)) / 2, 0, 1);
      const up = along <= op.len ? along / op.len : 1 - (along - op.len) / 3;
      return op.h * up * edge * edge * (3 - 2 * edge);
    },
    // a round rise or (h < 0) a pit
    bump(op, x, z) {
      const d2 = ((x - op.x) ** 2 + (z - op.z) ** 2) / (op.r * op.r);
      return d2 > 4 ? 0 : op.h * Math.exp(-d2 * 1.6);
    },
    // a crater: a bowl with a lip
    crater(op, x, z) {
      const d = Math.hypot(x - op.x, z - op.z) / op.r;
      if (d > 1.6) return 0;
      if (d < 1) return -op.h * (1 - d * d);
      return op.h * 0.35 * Math.sin(((d - 1) / 0.6) * Math.PI);
    },
    // a trench along yaw
    trench(op, x, z) {
      const c = Math.cos(op.yaw);
      const s = Math.sin(op.yaw);
      const dx = x - op.x;
      const dz = z - op.z;
      const along = dx * s + dz * c;
      const side = dx * c - dz * s;
      if (Math.abs(along) > op.len / 2 || Math.abs(side) > op.r) return 0;
      const k = 1 - (side / op.r) ** 2;
      const end = TO.clamp((op.len / 2 - Math.abs(along)) / 3, 0, 1);
      return -op.h * k * end;
    },
  };
  const REACH = {
    ramp: (op) => op.len + op.r + 6,
    bump: (op) => op.r * 2,
    crater: (op) => op.r * 1.6,
    trench: (op) => op.len / 2 + op.r,
  };

  /** Begin reshaping the land. Returns the cast (plain data). */
  function cast(land, op) {
    const o = Object.assign({ yaw: 0, r: 6, h: 3, len: 10, dur: 0.6 }, op, {
      t: 0,
    });
    if (!SHAPES[o.kind]) return null;
    land.casts.push(o);
    return o;
  }

  function markDirty(land, x0, z0, x1, z1) {
    const d = land.dirty;
    if (!d) land.dirty = [x0, z0, x1, z1];
    else
      land.dirty = [
        Math.min(d[0], x0),
        Math.min(d[1], z0),
        Math.max(d[2], x1),
        Math.max(d[3], z1),
      ];
  }

  function step(land, dt) {
    if (!land.casts.length) return;
    for (const o of land.casts) {
      const t0 = o.t;
      o.t = Math.min(o.dur, o.t + dt);
      const a = (o.t - t0) / o.dur; // the share of the whole change laid in this step
      if (a <= 0) continue;
      const reach = REACH[o.kind](o);
      const cx = o.kind === "ramp" ? o.x + Math.sin(o.yaw) * (o.len / 2) : o.x;
      const cz = o.kind === "ramp" ? o.z + Math.cos(o.yaw) * (o.len / 2) : o.z;
      const i0 = Math.max(1, Math.floor((cx - reach) / CELL));
      const i1 = Math.min(N - 2, Math.ceil((cx + reach) / CELL));
      const j0 = Math.max(1, Math.floor((cz - reach) / CELL));
      const j1 = Math.min(N - 2, Math.ceil((cz + reach) / CELL));
      const f = SHAPES[o.kind];
      for (let j = j0; j <= j1; j++)
        for (let i = i0; i <= i1; i++) {
          const dh = f(o, i * CELL, j * CELL);
          // scars add up, but only so far from the land as it was: no pit too deep to drive out of
          const k = j * N + i;
          if (dh)
            land.hts[k] = TO.clamp(
              land.hts[k] + dh * a,
              land.base[k] - DIG,
              land.base[k] + RAISE,
            );
        }
      markDirty(land, i0, j0, i1, j1);
    }
    land.casts = land.casts.filter((o) => o.t < o.dur);
  }

  /** A whole-land checksum for the determinism bar. */
  const sum = (land) => {
    let s = 0;
    for (let i = 0; i < land.hts.length; i += 7)
      s += land.hts[i] * ((i % 13) + 1);
    return s;
  };

  TO.Land = { make, cast, step, bind, sum, SIZE, N, CELL, SHAPES };
})(typeof window !== "undefined" ? window : globalThis);
/* A test land: flat at height h, or tilted by `deg` degrees rising toward +z. No rim, no water. */
(function (g) {
  const TO = g.TO;
  TO.Land.flat = function (h, deg) {
    const N = TO.Land.N;
    const CELL = TO.Land.CELL;
    const hts = new Float32Array(N * N);
    const k = Math.tan(((deg || 0) * Math.PI) / 180);
    for (let j = 0; j < N; j++)
      for (let i = 0; i < N; i++) hts[j * N + i] = h + k * (j * CELL - 256);
    const land = {
      seed: 0,
      size: TO.Land.SIZE,
      n: N,
      cell: CELL,
      hts,
      base: Float32Array.from(hts),
      water: -999,
      casts: [],
      dirty: null,
    };
    TO.Land.bind(land);
    return land;
  };
})(typeof window !== "undefined" ? window : globalThis);
