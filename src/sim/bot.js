/* Tumult: Overland — the autopilot: plays a mission with the same inputs a player has.

     const b = TO.Bot.make()
     const input = TO.Bot.input(b, m, dt)     what it would press this step

   It is the measuring stick for the "winnable" and "not trivial" bars, so it plays plainly: it drives to the
   nearest unlit post, waits beside it for the downbeat, steps out of planted marks, and spends dice when a
   simple rule says so. It never reads the dice to come. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const { clamp, wrapAngle } = TO;

  const make = () => ({ stuck: 0, backing: 0, target: null, cool: 0 });

  function input(b, m, dt) {
    const c = m.craft;
    const M = TO.Mission;
    const fwd = TO.Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(fwd[0], fwd[2]);
    const speed = TO.V.dot(c.v, fwd);
    const tBeat = m.beat.t / M.BEAT;
    const toDown = M.BEAT - m.beat.t;
    const out = { throttle: 0, steer: 0, handbrake: false, act: null };
    b.cool = Math.max(0, b.cool - dt);
    if (c.flipped && Math.hypot(c.v[0], c.v[2]) < 3)
      return Object.assign(out, { act: "right" });

    let unlit = m.posts.filter((p) => !p.lit);
    if (!unlit.length) return out;
    // the boss last: its anchors first
    if (unlit.some((p) => p.kind !== "boss"))
      unlit = unlit.filter((p) => p.kind !== "boss");
    // the post: the nearest, counting a turn as distance
    const cost = (p) => {
      const d = Math.hypot(p.x - c.p[0], p.z - c.p[2]);
      const turn = Math.abs(
        wrapAngle(Math.atan2(p.x - c.p[0], p.z - c.p[2]) - yaw),
      );
      return d + turn * 25;
    };
    const post = m.convoy
      ? m.posts[m.convoy.next] || unlit[0]
      : m.rally
      ? m.posts[m.rally.next] || unlit[0]
      : unlit.slice().sort((a, z) => cost(a) - cost(z))[0];
    let tx = post.x;
    let tz = post.z;
    if (m.convoy) {
      // ride a little ahead of the convoy, on its way to the waystone, and sweep the foes in front of it
      const v = m.convoy;
      const lx = post.x - v.x;
      const lz = post.z - v.z;
      const l = Math.hypot(lx, lz) || 1;
      // first a foe whose mark lies on the convoy's road (felling it clears the mark), else the nearest to it
      const onRoad = (f) =>
        m.zones.some(
          (zn) =>
            zn.by === f.id &&
            Math.hypot(zn.x - v.x, zn.z - v.z) < 50 &&
            Math.hypot(zn.x - c.p[0], zn.z - c.p[2]) > zn.r + 3,
        );
      const foe =
        m.foes
          .filter(
            (f) =>
              f.alive &&
              f.type !== "nest" &&
              Math.hypot(f.x - v.x, f.z - v.z) < 55 &&
              onRoad(f),
          )
          .sort(
            (a, z) =>
              Math.hypot(a.x - c.p[0], a.z - c.p[2]) -
              Math.hypot(z.x - c.p[0], z.z - c.p[2]),
          )[0] ||
        m.foes
          .filter(
            (f) =>
              f.alive &&
              f.type !== "nest" &&
              Math.hypot(f.x - v.x, f.z - v.z) < 30,
          )
          .sort(
            (a, z) =>
              Math.hypot(a.x - v.x, a.z - v.z) -
              Math.hypot(z.x - v.x, z.z - v.z),
          )[0];
      tx = foe ? foe.x : v.x + (lx / l) * 16;
      tz = foe ? foe.z : v.z + (lz / l) * 16;
      if (Math.hypot(tx - v.x, tz - v.z) > 55) {
        tx = v.x + (lx / l) * 16;
        tz = v.z + (lz / l) * 16;
      }
    }
    const dPost = Math.hypot(post.x - c.p[0], post.z - c.p[2]);
    // a big foe is rammed from a run-up: too close, drive off to the side and come again
    if (post.foe && post.kind === "boss") {
      if (dPost < 13 && !b.runup) b.runup = 2.6;
      if (b.runup > 0) {
        b.runup = Math.max(0, b.runup - dt);
        tx = c.p[0] + (c.p[0] - post.x) * 3 + (post.z - c.p[2]) * 0.8;
        tz = c.p[2] + (c.p[2] - post.z) * 3 - (post.x - c.p[0]) * 0.8;
      }
    }
    const waits = post.kind === "post"; // a post is lit at the downbeat; anything else is driven into
    const near = waits && dPost < M.POST_R + 4;

    // a planted mark it stands in: find the nearest spot clear of every mark (inside the post's circle if near)
    const inMark = (x, z) =>
      m.zones.some((zn) => Math.hypot(x - zn.x, z - zn.z) < zn.r + 2.5);
    const look = Math.min(toDown, 1.2);
    const marked =
      m.beat.planted &&
      (inMark(c.p[0], c.p[2]) ||
        inMark(c.p[0] + c.v[0] * look, c.p[2] + c.v[2] * look));
    if (marked) {
      let best = null;
      for (let k = 0; k < 16; k++) {
        const a = (k / 16) * Math.PI * 2;
        for (const r of [6, 10, 14, 20]) {
          const x =
            (near ? post.x : c.p[0]) +
            Math.cos(a) * (near ? Math.min(r, M.POST_R - 2) : r);
          const z =
            (near ? post.z : c.p[2]) +
            Math.sin(a) * (near ? Math.min(r, M.POST_R - 2) : r);
          if (inMark(x, z)) continue;
          const d = Math.hypot(x - c.p[0], z - c.p[2]);
          if (!best || d < best.d) best = { x, z, d };
        }
      }
      if (best) {
        tx = best.x;
        tz = best.z;
      }
    }

    // a full weapon crate close by and roughly on the way is worth the detour
    if (!m.relic && m.relics && !m.rally) {
      const gx = tx - c.p[0];
      const gz = tz - c.p[2];
      const gl = Math.hypot(gx, gz) || 1;
      for (const r of m.relics) {
        if (r.back > m.t) continue;
        const rx = r.x - c.p[0];
        const rz = r.z - c.p[2];
        const rl = Math.hypot(rx, rz);
        if (rl > 34 || rl > gl) continue;
        if ((rx * gx + rz * gz) / (rl * gl || 1) < 0.4) continue;
        if (inMark(r.x, r.z)) continue;
        tx = r.x;
        tz = r.z;
        break;
      }
    }
    let dx = tx - c.p[0];
    let dz = tz - c.p[2];
    const dist = Math.hypot(dx, dz);
    // steer around heavy foes (brutes, nests) that lie ahead: ramming them hurts the craft too
    for (const f of m.foes) {
      if (
        !f.alive ||
        (f.type !== "brute" &&
          f.type !== "nest" &&
          !M.FOES[f.type].boss &&
          f.type !== "shellback") ||
        f.id === post.foe
      )
        continue;
      const fx = f.x - c.p[0];
      const fz = f.z - c.p[2];
      const fd = Math.hypot(fx, fz);
      if (fd > 26 || fd > dist + 4) continue;
      const ahead = (fx * dx + fz * dz) / (fd * dist || 1);
      if (ahead < 0.3) continue;
      // push the aim sideways, away from the foe, harder the closer it is
      const side = Math.sign(fx * dz - fz * dx) || 1; // > 0: the foe lies along (dz, -dx)
      const w = ((26 - fd) / 26) * 1.4;
      const ox = dx;
      dx += -side * dz * w;
      dz += side * ox * w;
    }
    const err = wrapAngle(Math.atan2(dx, dz) - yaw);
    out.steer = clamp(-err * 2.2, -1, 1);
    if (near && !marked) {
      // beside the post: settle and wait for the downbeat
      out.throttle = speed > 3 ? -1 : dist > 5 ? 0.4 : 0;
    } else {
      // brake to arrive: slow for the turn, and for the stop if the downbeat is close
      const turnSlow = Math.abs(err) > 0.9 ? 0.25 : 1;
      out.throttle = speed > 30 * turnSlow + 6 ? -0.6 : 1;
      if (waits && dist < 30 && speed > 18 && !marked) out.throttle = -1;
      if (Math.abs(err) > 1.4 && speed > 12) out.handbrake = true;
    }

    // unstick: no progress while driving, so back up with the wheel turned
    if (out.throttle > 0 && Math.abs(speed) < 1.2) b.stuck += dt;
    else b.stuck = Math.max(0, b.stuck - dt);
    if (b.stuck > 1.8) {
      b.backing = 1.4;
      b.stuck = 0;
    }
    if (b.backing > 0) {
      b.backing -= dt;
      out.throttle = -1;
      out.steer = -out.steer || 1;
      out.handbrake = false;
    }

    // a hop timed to the drum lifts the craft clear of a mark it cannot leave
    if (
      marked &&
      toDown < 0.75 &&
      toDown > 0.45 &&
      m.hops > 0 &&
      c.air === 0 &&
      inMark(c.p[0] + c.v[0] * toDown, c.p[2] + c.v[2] * toDown)
    ) {
      out.act = "hop";
      return out;
    }
    // Overdrive when it would land on a crowd, or on the Maw
    if (m.od >= 1 && !b.cool) {
      const near = m.foes.filter(
        (f) => f.alive && Math.hypot(f.x - c.p[0], f.z - c.p[2]) < 30,
      );
      if (near.length >= 3 || near.some((f) => TO.Mission.FOES[f.type].boss)) {
        out.act = "od";
        b.cool = 0.5;
        return out;
      }
    }
    // the dice
    if (!b.cool) {
      const foes = m.foes.filter((f) => f.alive && f.type !== "nest");
      const within = (r) =>
        foes.filter((f) => Math.hypot(f.x - c.p[0], f.z - c.p[2]) < r).length;
      const can = (el) => TO.Mission.can(m, el);
      let a = null;
      if (marked && toDown < 1.4 && speed > 14 && can("M") && !near) a = "M";
      else if (within(45) >= 2 && can("C")) a = "C";
      else if (m.beat.planted && within(40) >= 3 && can("T")) a = "T";
      else if (!near && dPost > 70 && Math.abs(err) < 0.15 && can("S")) a = "S";
      else if (
        !near &&
        dPost > 90 &&
        Math.abs(err) < 0.2 &&
        speed > 12 &&
        c.boost <= 0 &&
        m.held.filter((x) => x === "A").length >= 2
      )
        a = "boost";
      else if (within(25) >= 1 && can("C") && tBeat > 0.4) a = "C";
      if (a) {
        out.act = a;
        b.cool = 0.5;
      }
    }
    return out;
  }

  TO.Bot = { make, input };
})(typeof window !== "undefined" ? window : globalThis);
