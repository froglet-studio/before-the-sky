/* Living land lab — the world: the land (either kind), its water, the gravity field, the prototype's own craft,
   24 foes, and the kit's five casts. Deterministic: a fixed step, seeded, no Math.random, no DOM.

     const W = TO.LL.World.make({ kind: "strata" | "volume", seed, foes: 24, rules })
     TO.LL.World.cast(W, kind)                 cast from the craft: ramp, fill, pour (Mass); trench, bore (Space)
     TO.LL.World.castAt(W, kind, x, z, yaw, y) cast from anywhere (the bars use this)
     TO.LL.World.step(W, input, dt)            input: { throttle, steer, pitch, handbrake, hop }
     W.log                                     every cast as a small record: { s, k, x, z, yaw, y } (the network
                                               would send these, not the land)
     TO.LL.World.replay(kind, rules, seed, log, steps)   the land those casts make, with no craft, foes or water

   The craft is src/sim/craft.js, unchanged. It was written for a heightfield and g = 9.81, so the lab hands it a
   land whose h(x, z) answers "the floor under the craft" (so it can drive in a tunnel) and sets TO.G to the field's
   g where it is before each step. That it needs both tricks is ENGINE.md F2's warning, confirmed. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const { V } = TO;
  const KINDS = ["ramp", "fill", "pour", "trench", "bore"];

  function make(o) {
    const rules = o.rules || TO.LL.RULES;
    const seed = o.seed || 1;
    const land = TO.LL.Land.make(o.kind || "strata", rules, seed);
    const field = TO.LL.Land.field(rules);
    const water = TO.LL.Water.make(land, field, rules);
    const start = o.start || [64, 0, 62];
    start[1] = land.ground(start[0], 99, start[2]) + 1.2;
    const craft = TO.Craft.make(o.spec || {}, start, o.yaw || 0);
    const W = {
      rules,
      seed,
      land,
      field,
      water,
      craft,
      foes: [],
      casts: [], // under way: { op, t, dur }
      log: [],
      steps: 0,
      cd: {}, // cooldowns by kind
      rngs: { foes: seed * 977 + 1 },
      surf: null,
      times: { craft: 0, foes: 0, water: 0, land: 0 },
    };
    // the land as the craft reads it: the floor under the craft, wherever the craft is
    let probe = 0;
    W.surf = {
      h: (x, z) => W.land.ground(x, probe, z),
      normal: (x, z) => W.land.normal(x, probe, z),
      water: -Infinity,
      setProbe: (y) => (probe = y),
    };
    const F = rules.foes;
    for (let q = 0; q < (o.foes == null ? 24 : o.foes); q++) {
      const a = (q / 24) * Math.PI * 2;
      const x = 64 + Math.cos(a) * (18 + (q % 3) * 6);
      const z = 60 + Math.sin(a) * (14 + (q % 3) * 4);
      W.foes.push({
        p: [x, land.ground(x, 99, z) + F.r, z],
        v: [0, 0, 0],
        hopT: TO.draw(W, "foes") * F.hopEvery,
        apex: 0,
        y0: 0,
      });
    }
    return W;
  }

  /* ── casting ── */
  function castAt(W, k, x, z, yaw, y) {
    const R = W.rules.kit[k];
    const op = { k, x, z, yaw, y };
    W.log.push({ s: W.steps, k, x, z, yaw, y });
    if (k === "pour") {
      W.casts.push({ op, t: 0, dur: R.dur, pour: true });
      return op;
    }
    Object.assign(op, { len: R.len, w: R.w, h: R.h });
    if (k === "ramp" && W.land.hold.conserve) {
      // a conserving ramp borrows from troughs beside it what the hold cannot pay for
      const need =
        rampVolume(op) * W.rules.ledger.borrowSpare -
        W.land.hold.total() / TO.LL.Land.MM;
      if (need > 0) {
        const bw = W.rules.ledger.borrowWidth;
        const b = Object.assign({}, op, {
          k: "borrow",
          bw,
          d: need / (2 * bw * (op.len + 3)),
        });
        W.casts.push({ op: b, t: 0, dur: R.dur * 0.8 });
      }
    }
    W.casts.push({ op, t: 0, dur: R.dur });
    return op;
  }
  /** m3 a ramp lays on flat ground (summed over its columns, as the land will). */
  function rampVolume(op) {
    const sh = TO.LL.Land.SHAPES.ramp;
    const reach = sh.reach(op);
    let v = 0;
    for (let j = Math.floor(op.z - reach); j <= Math.ceil(op.z + reach); j++)
      for (
        let i = Math.floor(op.x - reach);
        i <= Math.ceil(op.x + reach);
        i++
      ) {
        const iv = sh.col(op, i, j, 1);
        if (iv) v += iv[1] - op.y;
      }
    return v;
  }
  /** Cast from the craft: the shape starts ahead of it (further at speed), level with the ground under it. */
  function cast(W, k) {
    if ((W.cd[k] || 0) > 0) return null;
    const R = W.rules.kit[k];
    const c = W.craft;
    const f = TO.Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(f[0], f[2]);
    const sp = Math.max(0, V.dot(c.v, [Math.sin(yaw), 0, Math.cos(yaw)]));
    const ahead = R.ahead + (R.lead || 0) * sp;
    const x = c.p[0] + Math.sin(yaw) * ahead;
    const z = c.p[2] + Math.cos(yaw) * ahead;
    const y = W.land.ground(c.p[0], c.p[1] + 1, c.p[2]);
    W.cd[k] = R.cd;
    return castAt(W, k, x, z, yaw, y);
  }

  function advanceCasts(W, dt) {
    if (!W.casts.length) return;
    const land = W.land;
    const before = land.dirty;
    land.dirty = null;
    // Space cuts before Mass lays in a step, so a ramp can be paid for by its own troughs
    const order = W.casts
      .slice()
      .sort(
        (a, b) =>
          (TO.LL.Land.SHAPES[a.op.k] ? +TO.LL.Land.SHAPES[a.op.k].add : 2) -
          (TO.LL.Land.SHAPES[b.op.k] ? +TO.LL.Land.SHAPES[b.op.k].add : 2),
      );
    for (const ca of order) {
      const t0 = ca.t;
      ca.t = Math.min(ca.dur, ca.t + dt);
      if (ca.pour) {
        const R = W.rules.kit.pour;
        TO.LL.Water.pour(
          W.water,
          ca.op.x,
          ca.op.z,
          R.r,
          (R.vol * (ca.t - t0)) / ca.dur,
        );
      } else land.edit(ca.op, ca.t / ca.dur);
    }
    W.casts = W.casts.filter((ca) => ca.t < ca.dur);
    if (land.dirty) TO.LL.Water.landChanged(W.water, land.dirty);
    if (before) {
      const d = land.dirty;
      land.dirty = d
        ? [
            Math.min(d[0], before[0]),
            Math.min(d[1], before[1]),
            Math.max(d[2], before[2]),
            Math.max(d[3], before[3]),
          ]
        : before;
    }
  }

  /* ── the craft, in the field ── */
  function stepCraft(W, input, dt) {
    const c = W.craft;
    const land = W.land;
    W.surf.setProbe(c.p[1] + 1);
    const wl = W.water.level(c.p[0], c.p[2]);
    W.surf.water = wl;
    const G = TO.G;
    TO.G = W.field.g(c.p[0], c.p[2]);
    // a hop: the same launch speed at every g, so it rises v^2 / 2g
    if (input.hop && c.air < 0.05) c.v[1] += W.rules.hop;
    TO.Craft.step(c, W.surf, input, dt);
    TO.G = G;
    // the arena's edge: a wall of force, as high as the sky (strikingly aphysical: at 0.1 g a hop clears any
    // rim of earth, so the edge cannot be earth). It stops what crosses it and gives back a little bounce.
    keepIn(W, c.p, c.v, 0.3);
    // never under the land: if the craft ends up deep inside solid ground, lift it out on top
    const under = land.ground(c.p[0], c.p[1] + 1, c.p[2]);
    if (c.p[1] < under - 1.5 || c.p[1] < -5) {
      c.p[1] = land.ground(c.p[0], 999, c.p[2]) + 1.5;
      c.v = [0, 0, 0];
      c.w = [0, 0, 0];
    }
    // the roof of a tunnel (the prototype's craft knows only floors)
    const roof = land.ceil(c.p[0], c.p[1], c.p[2]);
    if (c.p[1] + 0.85 > roof) {
      c.p[1] = roof - 0.85;
      if (c.v[1] > 0) c.v[1] = 0;
    }
  }

  /** Hold a point inside the arena's wall of force (EDGE m in from the last column). */
  const EDGE = 4;
  function keepIn(W, p, v, bounce) {
    const hi = W.land.n - 1 - EDGE;
    for (const a of [0, 2]) {
      if (p[a] < EDGE) {
        p[a] = EDGE;
        if (v[a] < 0) v[a] = -v[a] * bounce;
      } else if (p[a] > hi) {
        p[a] = hi;
        if (v[a] > 0) v[a] = -v[a] * bounce;
      }
    }
  }

  /* ── the foes: balls that chase the craft and hop, under the same field ── */
  function stepFoes(W, dt) {
    const F = W.rules.foes;
    const land = W.land;
    const c = W.craft;
    for (const f of W.foes) {
      const gg = W.field.g(f.p[0], f.p[2]);
      const gy = land.ground(f.p[0], f.p[1] + 0.5, f.p[2]);
      const onGround = f.p[1] - F.r <= gy + 0.02;
      const dx = c.p[0] - f.p[0];
      const dz = c.p[2] - f.p[2];
      const dl = Math.hypot(dx, dz) || 1;
      if (onGround) {
        f.v[0] += (dx / dl) * F.push * dt;
        f.v[2] += (dz / dl) * F.push * dt;
        const sp = Math.hypot(f.v[0], f.v[2]);
        if (sp > F.speed) {
          f.v[0] *= F.speed / sp;
          f.v[2] *= F.speed / sp;
        }
        f.hopT -= dt;
        if (f.hopT <= 0) {
          f.v[1] = F.hop;
          f.hopT = F.hopEvery * (0.6 + 0.8 * TO.draw(W, "foes"));
          f.y0 = f.p[1];
          f.apex = f.p[1];
          f.g = gg;
        }
      }
      f.v[1] -= gg * dt;
      const v0 = f.v[1];
      f.p[0] += f.v[0] * dt;
      f.p[2] += f.v[2] * dt;
      f.p[1] += (v0 + gg * dt * 0.5) * dt; // exact for constant g: the mean of the old and new speeds
      if (f.p[1] > f.apex) f.apex = f.p[1];
      // blocked by a wall: step back
      const ng = land.ground(f.p[0], f.p[1] + 0.5, f.p[2]);
      if (ng - (f.p[1] - F.r) > 1.2) {
        f.p[0] -= f.v[0] * dt;
        f.p[2] -= f.v[2] * dt;
        f.v[0] *= -0.3;
        f.v[2] *= -0.3;
      } else if (f.p[1] - F.r < ng) {
        f.p[1] = ng + F.r;
        if (f.v[1] < 0) f.v[1] = 0;
        f.v[0] *= 1 - 2 * dt;
        f.v[2] *= 1 - 2 * dt;
      }
      keepIn(W, f.p, f.v, 0.3);
      const roof = land.ceil(f.p[0], f.p[1], f.p[2]);
      if (f.p[1] + F.r > roof) {
        f.p[1] = roof - F.r;
        if (f.v[1] > 0) f.v[1] = 0;
      }
    }
  }

  const now = () =>
    typeof performance !== "undefined" ? performance.now() : Date.now();
  function step(W, input, dt, timed) {
    for (const k in W.cd) W.cd[k] = Math.max(0, W.cd[k] - dt);
    let t = timed ? now() : 0;
    const lap = (name) => {
      if (!timed) return;
      const t1 = now();
      W.times[name] += t1 - t;
      t = t1;
    };
    advanceCasts(W, dt);
    lap("land");
    stepCraft(W, input || {}, dt);
    lap("craft");
    stepFoes(W, dt);
    lap("foes");
    TO.LL.Water.step(W.water, dt);
    lap("water");
    W.steps++;
  }

  /** The land a cast log makes on its own (what a client receiving only the log would build). */
  function replay(kind, rules, seed, log, steps, dt) {
    const W = make({ kind, rules, seed, foes: 0 });
    let q = 0;
    for (let s = 0; s < steps; s++) {
      while (q < log.length && log[q].s === s) {
        const r = log[q++];
        if (r.k !== "pour") castAt(W, r.k, r.x, r.z, r.yaw, r.y);
      }
      advanceCasts(W, dt);
      W.steps++;
    }
    return W.land;
  }

  /** Swap the land for the other representation, built by replaying every cast so far onto fresh country. */
  function switchLand(W, kind) {
    W.land = replay(kind, W.rules, W.seed, W.log, W.steps, 1 / 120);
    W.water.land = W.land;
    TO.LL.Water.landChanged(W.water, [0, 0, W.land.n - 1, W.land.n - 1]);
    W.land.dirty = [0, 0, W.land.n - 1, W.land.n - 1];
  }

  /** A cast as bytes on the wire: step (u32), kind (u8), x, z, yaw, y (f32 each). */
  function pack(r) {
    const b = new DataView(new ArrayBuffer(21));
    b.setUint32(0, r.s);
    b.setUint8(4, KINDS.indexOf(r.k));
    b.setFloat32(5, r.x);
    b.setFloat32(9, r.z);
    b.setFloat32(13, r.yaw);
    b.setFloat32(17, r.y);
    return b.buffer;
  }

  /** Everything that should be the same on two machines given the same casts and inputs. */
  function hash(W) {
    const c = W.craft;
    let h = 0;
    for (let i = 0; i < W.water.d.length; i += 3)
      h += W.water.d[i] * ((i % 17) + 1);
    return TO.hash({
      land: W.land.hash(),
      water: h,
      p: c.p,
      v: c.v,
      q: c.q,
      foes: W.foes.map((f) => f.p),
    });
  }

  TO.LL.World = {
    EDGE,
    make,
    cast,
    castAt,
    step,
    replay,
    switchLand,
    pack,
    hash,
    KINDS,
    rampVolume,
  };
})(typeof window !== "undefined" ? window : globalThis);
