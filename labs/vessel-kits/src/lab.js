/* Vessel kits lab — the sim. Built on the prototype's land (src/sim/terrain.js) and craft (src/sim/craft.js),
   which it reads and never changes. Same laws: plain data, a fixed step, seeded, no Math.random, no DOM.

     const L = TO.Lab.make(seed, { vessel: "hauler" | "racer", land, at: { x, z, yaw }, free })
     TO.Lab.step(L, input, dt)     input: { throttle, steer, pitch, handbrake, act }
                                   act: "C" | "M" | "S" | "T" (a slot), "swap", "right", "free"
     TO.Lab.cast(L, el)            cast the vessel's slot now; returns true if it went off
     TO.Lab.volume(L)              { added, removed }: m³ the land stands above and below how it began
     TO.Lab.hash(L)                for the determinism bar
     L.events                      what happened this step, for the page (the reader clears it)

   Every ability is Terminal magic (aphysical) and pays the Ledger in crystals; the body under it drives on the
   prototype's exact physics. Every cast also pours its element into the land it touches (src/ether.js). */
(function (g) {
  "use strict";
  const TO = g.TO;
  const { V, Q, clamp } = TO;
  const K = () => TO.KITS;
  const DT = 1 / 120;
  const ELS = ["C", "M", "S", "T"];

  /* ── making ── */

  function findStart(land, seed) {
    // the flattest dry ground near the middle, searched in a seeded spiral
    const r = TO.rng(seed * 31 + 7);
    let best = null;
    for (let k = 0; k < 400; k++) {
      const rad = 10 + (k / 400) * 150;
      const a = r() * Math.PI * 2;
      const x = 256 + Math.cos(a) * rad;
      const z = 256 + Math.sin(a) * rad;
      const h = land.h(x, z);
      if (h < land.water + 2.5) continue;
      let flat = 1;
      for (const [dx, dz] of [[0, 0], [8, 0], [-8, 0], [0, 8], [0, -8]])
        flat = Math.min(flat, land.normal(x + dx, z + dz)[1]);
      if (!best || flat > best.flat) best = { x, z, flat, yaw: r() * Math.PI * 2 };
      if (flat > 0.995) break;
    }
    return best || { x: 256, z: 256, yaw: 0 };
  }

  function bodySpec(id) {
    const v = K().vessels[id];
    const s = Object.assign({}, TO.Craft.SPEC, TO.Craft.VEHICLES[v.body] || {});
    const kt = v.kit.T;
    // the Clamp's body: the same craft with its grip and pull multiplied (aphysical, so it is a plain swap)
    const clampSpec =
      kt.id === "clamp"
        ? Object.assign({}, s, {
            mu: s.mu * kt.grip,
            muSlide: s.muSlide * kt.grip,
            force: s.force * kt.pull,
            power: s.power * kt.pull,
          })
        : null;
    return { s, clampSpec };
  }

  function make(seed, opts) {
    opts = opts || {};
    const land = opts.land || TO.Land.make(seed);
    land.casts = land.casts || [];
    const at = opts.at || findStart(land, seed);
    const L = {
      seed,
      t: 0,
      land,
      home: { x: at.x, z: at.z, yaw: at.yaw || 0 },
      vessel: null,
      craft: null,
      body: null,
      tanks: {},
      free: !!opts.free,
      fx: { clamp: 0, surge: 0 },
      ops: [],
      rigs: [],
      spires: [],
      ledger: {
        spent: { C: 0, M: 0, S: 0, T: 0 },
        casts: { C: 0, M: 0, S: 0, T: 0 },
        refused: 0,
        added: 0,
        removed: 0,
        taken: 0,
        dmg: 0,
        reactions: {},
        springs: 0,
      },
      ether: TO.Ether.make(land),
      walls: null, // the Strider's Walls while they rise: { t, next }
      tether: null, // the Runner's Harpoon: { id, t }
      hist: [], // the vessel's last few seconds, for Rewind: [t, p, v, q, w] every 0.1 s
      input: {},
      trail: 0,
      last: { C: -9, M: -9, S: -9, T: -9 },
      upside: 0,
      events: [],
      rngs: { rigs: seed * 7 + 1, spires: seed * 11 + 3 },
    };
    for (const e of ELS) L.tanks[e] = K().ledger.start;
    mount(L, opts.vessel || "hauler", [at.x, land.h(at.x, at.z) + 1.3, at.z], at.yaw || 0);
    if (opts.rigs !== false) makeRigs(L);
    if (opts.spires !== false) makeSpires(L);
    return L;
  }

  /** Put the pilot in a vessel at p facing yaw (keeping velocity if a craft is already moving). */
  function mount(L, id, p, yaw) {
    const old = L.craft;
    L.vessel = id;
    L.body = bodySpec(id);
    const c = TO.Craft.make(L.body.s, p, yaw);
    if (old) {
      c.q = old.q.slice();
      c.v = old.v.slice();
      c.w = old.w.slice();
      c.p[1] = Math.max(c.p[1], L.land.h(c.p[0], c.p[2]) + 1.5);
    }
    L.craft = c;
    L.fx.clamp = 0;
    L.fx.surge = 0;
    L.walls = null;
    L.tether = null;
    L.hist = [];
  }

  function makeRigs(L) {
    const R = K().rigs;
    for (let i = 0; i < R.n; i++) {
      const d = () => TO.draw(L, "rigs");
      const rad = R.ring[0] + d() * (R.ring[1] - R.ring[0]);
      const sp = R.speed[0] + d() * (R.speed[1] - R.speed[0]);
      L.rigs.push({
        id: i,
        ax: L.home.x,
        az: L.home.z,
        rad,
        w: (sp / rad) * (d() < 0.5 ? -1 : 1),
        ang: d() * Math.PI * 2,
        rate: 1,
        shock: 0,
        stuck: 0,
        hp: R.hp,
        alive: true,
        down: 0,
        ox: 0,
        oz: 0,
        vx: 0,
        vz: 0,
        x: 0,
        y: 0,
        z: 0,
      });
    }
    stepRigs(L, 0);
  }

  /** A still practice rig at x, z (for the bars). */
  function rig(L, x, z) {
    const r = {
      id: L.rigs.length,
      ax: x,
      az: z,
      rad: 0,
      w: 0,
      ang: 0,
      rate: 1,
      shock: 0,
      stuck: 0,
      hp: K().rigs.hp,
      alive: true,
      down: 0,
      ox: 0,
      oz: 0,
      vx: 0,
      vz: 0,
      x,
      y: L.land.h(x, z),
      z,
    };
    L.rigs.push(r);
    return r;
  }

  function makeSpires(L) {
    const S = K().ledger;
    const land = L.land;
    for (const el of ELS)
      for (let i = 0; i < S.spires; i++) {
        for (let tries = 0; tries < 60; tries++) {
          const a = TO.draw(L, "spires") * Math.PI * 2;
          const rad = S.spread[0] + TO.draw(L, "spires") * (S.spread[1] - S.spread[0]);
          const x = clamp(L.home.x + Math.cos(a) * rad, 50, 462);
          const z = clamp(L.home.z + Math.sin(a) * rad, 50, 462);
          if (land.h(x, z) < land.water + 1) continue;
          if (L.spires.some((s) => Math.hypot(s.x - x, s.z - z) < 18)) continue;
          L.spires.push({ el, x, z, y: land.h(x, z), ready: true, t: 0 });
          break;
        }
      }
  }

  /* ── the land: the lab's own reshaping, toward a target surface, laid in over dur ── */

  const yawOf = (c) => TO.Craft.yawOf(c);

  /** Every cell in the box round the strip from `a0` to `a1` metres ahead, `w` either side; calls f(i, j, along, side). */
  function cellsAhead(land, x, z, yaw, a0, a1, w, f) {
    const s = Math.sin(yaw);
    const c = Math.cos(yaw);
    const pts = [
      [a0, -w],
      [a0, w],
      [a1, -w],
      [a1, w],
    ].map(([a, sd]) => [x + s * a + c * sd, z + c * a - s * sd]);
    const xs = pts.map((p) => p[0]);
    const zs = pts.map((p) => p[1]);
    const N = land.n;
    const CELL = land.cell;
    const i0 = Math.max(1, Math.floor(Math.min(...xs) / CELL));
    const i1 = Math.min(N - 2, Math.ceil(Math.max(...xs) / CELL));
    const j0 = Math.max(1, Math.floor(Math.min(...zs) / CELL));
    const j1 = Math.min(N - 2, Math.ceil(Math.max(...zs) / CELL));
    for (let j = j0; j <= j1; j++)
      for (let i = i0; i <= i1; i++) {
        const dx = i * CELL - x;
        const dz = j * CELL - z;
        const along = dx * s + dz * c;
        const side = dx * c - dz * s;
        if (along < a0 || along > a1 || Math.abs(side) > w) continue;
        f(i, j, along, side);
      }
  }

  /** Begin moving cells toward targets: `list` is [[k, target], ...]. Returns { added, removed } in m³. */
  function reshape(L, list, dur, now) {
    const land = L.land;
    const lim = K().land;
    const idx = [];
    const dh = [];
    let added = 0;
    let removed = 0;
    let i0 = 1e9;
    let j0 = 1e9;
    let i1 = -1;
    let j1 = -1;
    const area = land.cell * land.cell;
    for (const [k, target] of list) {
      const t = clamp(target, land.base[k] - lim.dig, land.base[k] + lim.raise);
      const d = t - land.hts[k];
      if (Math.abs(d) < 1e-4) continue;
      idx.push(k);
      dh.push(d);
      if (d > 0) added += d * area;
      else removed -= d * area;
      const i = k % land.n;
      const j = (k / land.n) | 0;
      i0 = Math.min(i0, i);
      i1 = Math.max(i1, i);
      j0 = Math.min(j0, j);
      j1 = Math.max(j1, j);
    }
    if (idx.length && now) {
      // at once: for a vessel that must not spend a step inside the hill it lands in
      for (let n = 0; n < idx.length; n++) land.hts[idx[n]] += dh[n];
      markDirty(land, [i0, j0, i1, j1]);
    } else if (idx.length)
      L.ops.push({
        idx: Int32Array.from(idx),
        dh: Float32Array.from(dh),
        t: 0,
        dur: Math.max(dur, 1e-3),
        box: [i0, j0, i1, j1],
      });
    L.ledger.added += added;
    L.ledger.removed += removed;
    return { added, removed, cells: idx };
  }

  function markDirty(land, b) {
    const d = land.dirty;
    land.dirty = d
      ? [Math.min(d[0], b[0]), Math.min(d[1], b[1]), Math.max(d[2], b[2]), Math.max(d[3], b[3])]
      : b.slice();
  }

  function stepOps(L, dt) {
    if (!L.ops.length) return;
    const hts = L.land.hts;
    for (const o of L.ops) {
      const t0 = o.t;
      o.t = Math.min(o.dur, o.t + dt);
      const a = (o.t - t0) / o.dur;
      if (a <= 0) continue;
      for (let n = 0; n < o.idx.length; n++) hts[o.idx[n]] += o.dh[n] * a;
      markDirty(L.land, o.box);
    }
    L.ops = L.ops.filter((o) => o.t < o.dur);
  }

  /* ── the abilities: one function per ability id; each returns a little data for the event ── */

  const smooth = (t) => t * t * (3 - 2 * t);

  const ABILITY = {
    // Mass: a raised road, filled up to a surface referenced to the ground under the vessel
    causeway(L, a) {
      const c = L.craft;
      const land = L.land;
      const yaw = yawOf(c);
      const h0 = land.h(c.p[0], c.p[2]);
      const end = a.start + a.len;
      const w = a.half + a.rise / a.shoulder + 1;
      const list = [];
      cellsAhead(land, c.p[0], c.p[2], yaw, a.start, end + a.rise / a.shoulder + 1, w, (i, j, al, sd) => {
        let top = h0 + a.rise * smooth(clamp((al - a.start) / a.ramp, 0, 1));
        top -= Math.max(0, al - end) * a.shoulder;
        top -= Math.max(0, Math.abs(sd) - a.half) * a.shoulder;
        const k = j * land.n + i;
        if (top > land.hts[k]) list.push([k, top]);
      });
      return reshape(L, list, a.dur);
    },
    // Mass: the prototype's ramp, laid on top of the land as it is
    kicker(L, a) {
      const c = L.craft;
      const land = L.land;
      const yaw = yawOf(c);
      const op = {
        x: c.p[0] + Math.sin(yaw) * a.ahead,
        z: c.p[2] + Math.cos(yaw) * a.ahead,
        yaw,
        r: a.r,
        h: a.h,
        len: a.len,
      };
      const list = [];
      cellsAhead(land, op.x, op.z, yaw, 0, a.len + 3, a.r + 2, (i, j) => {
        const dh = TO.Land.SHAPES.ramp(op, i * land.cell, j * land.cell);
        const k = j * land.n + i;
        if (dh > 0) list.push([k, land.hts[k] + dh]);
      });
      return reshape(L, list, a.dur);
    },
    // Space: everything ahead cut down to a surface just below the ground under the vessel
    bore(L, a) {
      const c = L.craft;
      const land = L.land;
      const yaw = yawOf(c);
      const h0 = land.h(c.p[0], c.p[2]);
      const end = a.start + a.len;
      const list = [];
      cellsAhead(land, c.p[0], c.p[2], yaw, 0.5, end + 12, a.half + 12, (i, j, al, sd) => {
        let floor = h0 - a.depth;
        floor += Math.max(0, Math.abs(sd) - a.half) * a.shoulder;
        floor += Math.max(0, a.start - al) * a.shoulder;
        floor += Math.max(0, al - end) * a.shoulder;
        const k = j * land.n + i;
        if (floor < land.hts[k]) list.push([k, floor]);
      });
      return reshape(L, list, a.dur);
    },
    // Space: a round bite ahead, a bowl whose rim is the vessel's own level
    scoop(L, a) {
      const c = L.craft;
      const land = L.land;
      const yaw = yawOf(c);
      const h0 = land.h(c.p[0], c.p[2]);
      const cx = c.p[0] + Math.sin(yaw) * a.ahead;
      const cz = c.p[2] + Math.cos(yaw) * a.ahead;
      const list = [];
      cellsAhead(land, cx, cz, yaw, -a.r, a.r, a.r, (i, j, al, sd) => {
        const d2 = (al * al + sd * sd) / (a.r * a.r);
        if (d2 > 1) return;
        const floor = h0 - a.depth * (1 - d2);
        const k = j * land.n + i;
        if (floor < land.hts[k]) list.push([k, floor]);
      });
      return Object.assign(reshape(L, list, a.dur), { x: cx, z: cz, r: a.r });
    },
    // Time: the wheels lock to the land
    clamp(L, a) {
      L.fx.clamp = a.dur;
      return {};
    },
    // Time: the vessel's own clock runs fast
    surge(L, a) {
      L.fx.surge = a.dur;
      return {};
    },
    // Charge: a cone of lightning
    lance(L, a) {
      const c = L.craft;
      const yaw = yawOf(c);
      const hits = [];
      for (const r of L.rigs) {
        if (!r.alive) continue;
        const dx = r.x - c.p[0];
        const dz = r.z - c.p[2];
        const d = Math.hypot(dx, dz);
        if (d > a.range) continue;
        const off = Math.abs(TO.wrapAngle(Math.atan2(dx, dz) - yaw));
        if (off > (a.cone * Math.PI) / 180) continue;
        hurt(L, r, a.dmg);
        r.vx += (dx / (d || 1)) * a.shove;
        r.vz += (dz / (d || 1)) * a.shove;
        hits.push(r.id);
      }
      // the ground in the cone is left charged
      const cells = [];
      const half = (a.cone * Math.PI) / 180;
      cellsAhead(L.land, c.p[0], c.p[2], yaw, 2, a.range, a.range, (i, j, al, sd) => {
        if (Math.hypot(al, sd) <= a.range && Math.abs(Math.atan2(sd, al)) <= half) cells.push(j * L.land.n + i);
      });
      return { hits, yaw, range: a.range, cone: a.cone, cells };
    },
    // Charge: a bolt that leaps once
    bolt(L, a) {
      const c = L.craft;
      const yaw = yawOf(c);
      let best = null;
      let bd = a.range;
      for (const r of L.rigs) {
        if (!r.alive) continue;
        const dx = r.x - c.p[0];
        const dz = r.z - c.p[2];
        const d = Math.hypot(dx, dz);
        const off = Math.abs(TO.wrapAngle(Math.atan2(dx, dz) - yaw));
        if (d < bd && off <= (a.cone * Math.PI) / 180) {
          bd = d;
          best = r;
        }
      }
      const path = [];
      if (best) {
        path.push([best.x, best.y + 1, best.z]);
        hurt(L, best, a.dmg);
        let next = null;
        let nd = a.chain;
        for (const r of L.rigs) {
          if (!r.alive || r === best) continue;
          const d = Math.hypot(r.x - best.x, r.z - best.z);
          if (d < nd) {
            nd = d;
            next = r;
          }
        }
        if (next) {
          path.push([next.x, next.y + 1, next.z]);
          hurt(L, next, a.chainDmg);
        }
      }
      const cells = [];
      for (const p of path) cells.push(...TO.Ether.disc(L.land, p[0], p[2], 4));
      return { path, hits: path.length, cells };
    },

    // Mass (Strider): berms rise either side of the track while it drives (laid in step, by layWalls)
    walls(L, a) {
      L.walls = { t: a.dur, next: 0 };
      return {};
    },
    // Mass (Runner): a column shoots up under the vessel
    pillar(L, a) {
      const c = L.craft;
      const land = L.land;
      const h0 = land.h(c.p[0], c.p[2]);
      const list = [];
      for (const k of TO.Ether.disc(land, c.p[0], c.p[2], a.r + 2)) {
        const d = Math.hypot((k % land.n) * land.cell - c.p[0], ((k / land.n) | 0) * land.cell - c.p[2]);
        const top = h0 + a.rise - Math.max(0, d - a.r) * 2;
        if (top > land.hts[k]) list.push([k, top]);
      }
      return reshape(L, list, a.dur);
    },
    // Space (Strider): a pit under the nearest rig ahead, which is stuck in it
    sinkhole(L, a) {
      const c = L.craft;
      const land = L.land;
      const yaw = yawOf(c);
      let best = null;
      let bd = a.range;
      for (const r of L.rigs) {
        if (!r.alive) continue;
        const dx = r.x - c.p[0];
        const dz = r.z - c.p[2];
        const d = Math.hypot(dx, dz);
        if (d < bd && Math.abs(TO.wrapAngle(Math.atan2(dx, dz) - yaw)) <= (a.cone * Math.PI) / 180) {
          bd = d;
          best = r;
        }
      }
      const x = best ? best.x : c.p[0] + Math.sin(yaw) * a.ahead;
      const z = best ? best.z : c.p[2] + Math.cos(yaw) * a.ahead;
      const g0 = land.h(x, z);
      const list = [];
      for (const k of TO.Ether.disc(land, x, z, a.r)) {
        const d2 = (((k % land.n) * land.cell - x) ** 2 + (((k / land.n) | 0) * land.cell - z) ** 2) / (a.r * a.r);
        const floor = g0 - a.depth * (1 - d2);
        if (floor < land.hts[k]) list.push([k, floor]);
      }
      if (best) best.stuck = 4;
      return Object.assign(reshape(L, list, a.dur), { x, z, r: a.r, rig: best ? best.id : -1 });
    },
    // Space (Runner): fold ahead through anything; the space left behind is taken out of the land
    blink(L, a) {
      const c = L.craft;
      const land = L.land;
      const yaw = yawOf(c);
      const h0 = land.h(c.p[0], c.p[2]);
      const from = c.p.slice();
      const bowl = (x, z, lvl) => {
        const out = [];
        for (const k of TO.Ether.disc(land, x, z, a.r)) {
          const d2 = (((k % land.n) * land.cell - x) ** 2 + (((k / land.n) | 0) * land.cell - z) ** 2) / (a.r * a.r);
          const floor = lvl - a.depth * (1 - d2);
          if (floor < land.hts[k]) out.push([k, floor]);
        }
        return out;
      };
      const tx = clamp(c.p[0] + Math.sin(yaw) * a.dist, 42, 470);
      const tz = clamp(c.p[2] + Math.cos(yaw) * a.dist, 42, 470);
      const exitUp = land.h(tx, tz) > h0 + 1;
      // where it leaves, and (if it comes out inside a hill) a pocket at the vessel's own level where it lands
      const list = bowl(from[0], from[2], h0).concat(exitUp ? bowl(tx, tz, h0 + a.depth) : []);
      const out = reshape(L, list, a.dur, true);
      const g1 = land.h(tx, tz);
      c.p = [tx, Math.max(c.p[1] - h0 + g1, g1 + 1.2), tz];
      c.wheels.forEach((w) => (w.anchor = null));
      L.events.push({ t: "fold", from, to: c.p.slice() });
      return Object.assign(out, { cells: out.cells.concat(TO.Ether.disc(land, from[0], from[2], 5)) });
    },
    // Time (Strider): back to where it was a few seconds ago
    rewind(L, a) {
      const c = L.craft;
      const want = L.t - a.back;
      let h = L.hist[0];
      for (const e of L.hist) if (e[0] <= want) h = e;
      const from = c.p.slice();
      if (h) {
        c.p = h[1].slice();
        c.v = h[2].slice();
        c.q = h[3].slice();
        c.w = h[4].slice();
        c.wheels.forEach((w) => (w.anchor = null));
      }
      L.hist = [];
      L.events.push({ t: "fold", from, to: c.p.slice(), el: "T" });
      return { cells: TO.Ether.disc(L.land, from[0], from[2], 5) };
    },
    // Time (Runner): a turn on the spot, every bit of speed kept
    pivot(L, a) {
      const c = L.craft;
      const st = L.input.steer || 0;
      const ang = Math.abs(st) < 0.3 ? Math.PI : (-Math.sign(st) * a.angle * Math.PI) / 180;
      const qy = Q.yaw(ang);
      const mul = (p, q) => [
        p[3] * q[0] + p[0] * q[3] + p[1] * q[2] - p[2] * q[1],
        p[3] * q[1] - p[0] * q[2] + p[1] * q[3] + p[2] * q[0],
        p[3] * q[2] + p[0] * q[1] - p[1] * q[0] + p[2] * q[3],
        p[3] * q[3] - p[0] * q[0] - p[1] * q[1] - p[2] * q[2],
      ];
      c.q = mul(qy, c.q);
      c.v = Q.rot(qy, c.v);
      c.w = Q.rot(qy, c.w);
      c.steer = 0;
      c.wheels.forEach((w) => (w.anchor = null));
      return { turn: ang, cells: TO.Ether.disc(L.land, c.p[0], c.p[2], 4) };
    },
    // Charge (Strider): a pulse all round
    overload(L, a) {
      const c = L.craft;
      const hits = [];
      for (const r of L.rigs) {
        if (!r.alive) continue;
        const dx = r.x - c.p[0];
        const dz = r.z - c.p[2];
        const d = Math.hypot(dx, dz);
        if (d > a.r) continue;
        hurt(L, r, a.dmg);
        r.vx += (dx / (d || 1)) * a.shove;
        r.vz += (dz / (d || 1)) * a.shove;
        hits.push(r.id);
      }
      return { hits, r: a.r, cells: TO.Ether.disc(L.land, c.p[0], c.p[2], a.r * 0.75) };
    },
    // Charge (Runner): spear a rig and drag it in
    harpoon(L, a) {
      const c = L.craft;
      const yaw = yawOf(c);
      let best = null;
      let bd = a.range;
      for (const r of L.rigs) {
        if (!r.alive) continue;
        const dx = r.x - c.p[0];
        const dz = r.z - c.p[2];
        const d = Math.hypot(dx, dz);
        if (d < bd && Math.abs(TO.wrapAngle(Math.atan2(dx, dz) - yaw)) <= (a.cone * Math.PI) / 180) {
          bd = d;
          best = r;
        }
      }
      if (!best) return { hits: 0, cells: [] };
      hurt(L, best, a.dmg);
      L.tether = { id: best.id, t: a.dur, shock: 0 };
      return { hits: 1, rig: best.id, cells: TO.Ether.disc(L.land, best.x, best.z, 3) };
    },
  };

  /** The Strider's Walls: a stretch of berm either side of the track, every `every` seconds while they last. */
  function layWalls(L, a) {
    const c = L.craft;
    const land = L.land;
    const yaw = yawOf(c);
    const h0 = land.h(c.p[0], c.p[2]);
    const list = [];
    for (const side of [-1, 1]) {
      const x = c.p[0] + Math.cos(yaw) * a.off * side;
      const z = c.p[2] - Math.sin(yaw) * a.off * side;
      cellsAhead(land, x, z, yaw, -a.len / 2, a.len / 2, a.half + a.rise, (i, j, al, sd) => {
        const top = h0 + a.rise - Math.max(0, Math.abs(sd) - a.half) * 1.1;
        const k = j * land.n + i;
        if (top > land.hts[k]) list.push([k, top]);
      });
    }
    const out = reshape(L, list, 0.2);
    TO.Ether.pour(L, "M", out.cells, 1);
  }

  function hurt(L, r, n) {
    if (!r.alive) return;
    const d = Math.min(r.hp, n);
    r.hp -= d;
    L.ledger.dmg += d;
    L.events.push({ t: "hit", x: r.x, y: r.y, z: r.z, n: d });
    if (r.hp <= 0) {
      r.alive = false;
      r.down = K().rigs.respawn;
      L.events.push({ t: "down", x: r.x, y: r.y, z: r.z });
    }
  }

  /** Cast slot `el` of the vessel now. The Ledger: no crystal, no cast. */
  function cast(L, el) {
    const kit = K().vessels[L.vessel].kit;
    const a = kit[el];
    if (!a) return false;
    if (L.t - L.last[el] < K().ledger.gap) return false;
    const cost = K().ledger.cost;
    if (!L.free && L.tanks[el] < cost) {
      L.ledger.refused++;
      L.events.push({ t: "no", el, why: `${a.name} needs a ${K().elements[el].name} crystal.` });
      return false;
    }
    if (!L.free) L.tanks[el] -= cost;
    L.ledger.spent[el] += L.free ? 0 : cost;
    L.ledger.casts[el]++;
    L.last[el] = L.t;
    const c = L.craft;
    const at = { x: c.p[0], y: c.p[1], z: c.p[2] };
    const out = ABILITY[a.id](L, a) || {};
    const cells = out.cells;
    delete out.cells;
    L.events.push(Object.assign({ t: "cast", el, id: a.id, name: a.name }, at, out));
    // the matter the cast touched is left energized in its element; what was there already may react
    if (cells && cells.length) TO.Ether.pour(L, el, cells, 1);
    return true;
  }

  /* ── the world ── */

  function stepRigs(L, dt) {
    const land = L.land;
    for (const r of L.rigs) {
      if (!r.alive) {
        r.down -= dt;
        if (r.down <= 0) {
          r.alive = true;
          r.hp = K().rigs.hp;
          r.ox = r.oz = r.vx = r.vz = 0;
        }
      }
      // a shove carries a rig off its round and fades; it drifts back
      r.ox += r.vx * dt;
      r.oz += r.vz * dt;
      const f = Math.exp(-2.5 * dt);
      r.vx *= f;
      r.vz *= f;
      r.ox *= Math.exp(-0.3 * dt);
      r.oz *= Math.exp(-0.3 * dt);
      r.stuck = Math.max(0, r.stuck - dt);
      if (!r.stuck) r.ang += r.w * r.rate * dt;
      const ang = r.ang;
      r.x = clamp(r.ax + Math.cos(ang) * r.rad + r.ox, 45, 467);
      r.z = clamp(r.az + Math.sin(ang) * r.rad + r.oz, 45, 467);
      r.y = Math.max(land.h(r.x, r.z), land.water);
    }
  }

  function stepSpires(L, dt) {
    const S = K().ledger;
    const c = L.craft;
    for (const s of L.spires) {
      if (!s.ready) {
        s.t -= dt;
        if (s.t <= 0) s.ready = true;
        continue;
      }
      s.y = L.land.h(s.x, s.z);
      if (L.tanks[s.el] >= S.tank) continue;
      if (Math.hypot(c.p[0] - s.x, c.p[2] - s.z) > S.reach || Math.abs(c.p[1] - s.y) > 6) continue;
      s.ready = false;
      s.t = S.regrow;
      L.tanks[s.el]++;
      L.ledger.taken++;
      L.events.push({ t: "take", el: s.el, x: s.x, y: s.y, z: s.z });
    }
  }

  function step(L, input, dt) {
    dt = dt || DT;
    input = input || {};
    const act = input.act;
    L.input = input;
    if (act && ELS.includes(act)) cast(L, act);
    else if (act === "swap") {
      const c = L.craft;
      const ids = Object.keys(K().vessels);
      mount(L, ids[(ids.indexOf(L.vessel) + 1) % ids.length], c.p, yawOf(c));
      L.events.push({ t: "swap", vessel: L.vessel });
    } else if (act === "right") TO.Craft.right(L.craft, L.land);
    else if (act === "free") L.free = !L.free;

    const c = L.craft;
    const kit = K().vessels[L.vessel].kit;
    // Time: the Clamp swaps in a gripping body; the Surge steps the vessel on its own faster clock
    c.spec = L.fx.clamp > 0 && L.body.clampSpec ? L.body.clampSpec : L.body.s;
    const n = L.fx.surge > 0 ? kit.T.rate || 1 : 1;
    let touching = 0;
    for (let k = 0; k < n; k++) touching = TO.Craft.step(c, L.land, input, dt);
    if (L.fx.clamp > 0 && touching) {
      const up = Q.rot(c.q, [0, 1, 0]);
      V.addTo(c.v, up, -kit.T.pin * TO.G * dt);
    }
    // a Time manoeuvre leaves a trail of slowed time behind the vessel
    L.trail = (L.trail || 0) - dt;
    if ((L.fx.clamp > 0 || L.fx.surge > 0) && L.trail <= 0) {
      TO.Ether.pour(L, "T", TO.Ether.disc(L.land, c.p[0], c.p[2], 3), 0.6);
      L.trail = K().ether.tick;
    }
    L.fx.clamp = Math.max(0, L.fx.clamp - dt);
    L.fx.surge = Math.max(0, L.fx.surge - dt);
    if (L.walls) {
      L.walls.t -= dt;
      L.walls.next -= dt;
      if (L.walls.next <= 0) {
        layWalls(L, kit.M);
        L.walls.next = kit.M.every;
      }
      if (L.walls.t <= 0) L.walls = null;
    }
    if (L.tether) {
      const r = L.rigs[L.tether.id];
      const a = kit.C;
      L.tether.t -= dt;
      if (!r || !r.alive || L.tether.t <= 0 || !a || a.id !== "harpoon") L.tether = null;
      else {
        const dx = c.p[0] - r.x;
        const dz = c.p[2] - r.z;
        const d = Math.hypot(dx, dz);
        if (d > 5) {
          r.vx = (dx / d) * a.pull * 3;
          r.vz = (dz / d) * a.pull * 3;
        }
        L.tether.shock += a.dps * dt;
        if (L.tether.shock >= 1) {
          hurt(L, r, 1);
          L.tether.shock -= 1;
        }
      }
    }
    // the last few seconds, for Rewind
    if (!L.hist.length || L.t - L.hist[L.hist.length - 1][0] >= 0.1) {
      L.hist.push([L.t, c.p.slice(), c.v.slice(), c.q.slice(), c.w.slice()]);
      if (L.hist.length > 60) L.hist.shift();
    }

    // a vessel on its roof or side, all but still, for 1.5 s is put back on its wheels (no wheel touches there,
    // so its air time keeps counting: speed is the test, not air)
    L.upside = c.flipped && TO.V.len(c.v) < 3 ? L.upside + dt : 0;
    if (L.upside > 1.5) {
      TO.Craft.right(c, L.land);
      L.upside = 0;
    }

    stepOps(L, dt);
    TO.Ether.step(L, dt);
    stepRigs(L, dt);
    stepSpires(L, dt);
    L.t += dt;
  }

  /** m³ of material the land stands above (added) and below (removed) how it began, cell by cell. */
  function volume(L) {
    const { hts, base } = L.land;
    const area = L.land.cell * L.land.cell;
    let added = 0;
    let removed = 0;
    for (let k = 0; k < hts.length; k++) {
      const d = hts[k] - base[k];
      if (d > 0) added += d * area;
      else removed -= d * area;
    }
    return { added, removed };
  }

  function hash(L) {
    const c = L.craft;
    return TO.hash({
      p: c.p,
      v: c.v,
      q: c.q,
      tanks: L.tanks,
      ledger: L.ledger,
      rigs: L.rigs.map((r) => [r.x, r.z, r.hp]),
      land: TO.Land.sum(L.land),
      ether: TO.Ether.total(L),
    });
  }

  TO.Lab = { make, step, cast, mount, rig, hurt, volume, hash, DT, ELS, ABILITY };
})(typeof window !== "undefined" ? window : globalThis);
