/* Tumult: Overland — the craft: a rigid body on four sprung wheels, driven over the land.

     const c = TO.Craft.make(spec, [x, y, z], yaw)
     TO.Craft.step(c, land, input, dt)     input: { throttle -1..1, steer -1..1, handbrake, boost }
     TO.Craft.energy(c, land)              kinetic + potential + spring energy (for the bars)

   The model, in a sentence each (docs/PHYSICS.md has the numbers):
   - Each wheel casts a ray down the body's own down axis. Its spring and damper push along the body's up axis.
   - A tyre turns its slip into force: sideways it resists sliding (tanh of the slip speed), along its heading
     it carries the engine and the brakes; the two together never exceed mu times the load (friction circle).
   - Nearly still and not driven, a tyre holds an anchor on the ground (static friction), so a braked craft
     stays on a slope instead of creeping.
   - The chassis's corners are pushed out of the ground, so a flipped craft rests on its roof.
   - Positions advance by the mean of the old and new velocities: exact for a constant force.
   Everything is plain data; the same inputs always give the same motion. */
(function (g) {
  'use strict';
  const TO = g.TO;
  const { V, Q, clamp } = TO;

  const SPEC = {
    mass: 1200,
    inertia: [1900, 2400, 700], // about the body's x (pitch), y (yaw), z (roll)
    half: [1.0, 0.45, 2.0], // chassis half-extents
    wheels: [
      [0.95, -0.25, 1.35, 1], // x, y, z of the mount; 1 = front (steers)
      [-0.95, -0.25, 1.35, 1],
      [0.95, -0.25, -1.35, 0],
      [-0.95, -0.25, -1.35, 0],
    ],
    rest: 0.55, // suspension length at no load
    radius: 0.42,
    k: 35000, // spring, N/m a wheel
    c: 4200, // damper, N s/m a wheel
    mu: 1.15, // tyre grip
    muSlide: 0.55, // rear grip under the handbrake
    slip: 0.9, // m/s of slip for most of the sideways grip
    rollArm: 0.6, // tyre forces act this share of the way up toward the centre of mass
    power: 110000, // W
    force: 9600, // N, the most the engine pushes
    brake: 13000, // N
    rearShare: 0.6, // of the drive
    reverse: 12, // m/s, top speed backwards
    cd: 1.6, // drag: N per (m/s)^2
    crr: 0.015, // rolling resistance
    steer: 0.55, // radians at full lock
    steerFast: 0.16, // radians at full lock at top speed
    airYaw: 32000, // N·m, the most air control gives about the up axis
    airPitch: 24000, // and about the side axis
    airRate: 7.5, // rad/s the stick asks for in the air
    boostPower: 1.9,
    boostForce: 1.5,
  };

  function make(spec, pos, yaw) {
    const s = Object.assign({}, SPEC, spec || {});
    return {
      spec: s,
      p: pos.slice(),
      v: [0, 0, 0],
      q: Q.yaw(yaw || 0),
      w: [0, 0, 0],
      steer: 0,
      wheels: s.wheels.map(() => ({ comp: 0, contact: false, spin: 0, anchor: null, load: 0, slip: 0 })),
      boost: 0, // seconds of boost left
      air: 0, // seconds since any wheel touched
      landed: 0, // the impact speed of the last landing (for the camera and sound), cleared by the reader
      inWater: false,
      flipped: false,
    };
  }

  /** The world velocity of a point of the body. */
  const pointVel = (c, r) => V.add(c.v, V.cross(c.w, r));

  /** Where the ray from `o` along `d` meets the land, as a distance, or null within `max`. */
  function rayLand(land, o, d, max) {
    const f = (t) => o[1] + d[1] * t - land.h(o[0] + d[0] * t, o[2] + d[2] * t);
    if (f(0) < 0) return 0;
    if (f(max) > 0) return null;
    let a = 0;
    let b = max;
    for (let i = 0; i < 18; i++) {
      const m = (a + b) / 2;
      if (f(m) > 0) a = m;
      else b = m;
    }
    return (a + b) / 2;
  }

  function step(c, land, input, dt) {
    const s = c.spec;
    const up = Q.rot(c.q, [0, 1, 0]);
    const fwd = Q.rot(c.q, [0, 0, 1]);
    const F = [0, -TO.G * s.mass, 0];
    const T = [0, 0, 0];
    const push = (f, r) => {
      V.addTo(F, f, 1);
      V.addTo(T, V.cross(r, f), 1);
    };
    const speed = V.dot(c.v, fwd);
    const thr = clamp(input.throttle || 0, -1, 1);
    // steering eases toward the input, and narrows with speed so a fast craft does not spin out
    const lock = s.steer + (s.steerFast - s.steer) * clamp(Math.abs(speed) / 40, 0, 1);
    const want = -clamp(input.steer || 0, -1, 1) * lock;
    c.steer += clamp(want - c.steer, -3 * dt, 3 * dt);
    if (input.boost && c.boost <= 0) c.boost = 0; // a boost is started by the mission (it costs AP)
    const boosting = c.boost > 0;
    if (boosting) c.boost = Math.max(0, c.boost - dt);

    // what the engine and brakes ask of all four tyres together
    let drive = 0;
    let brake = 0;
    if (thr > 0) {
      if (speed < -0.5) brake = s.brake * thr;
      else drive = Math.min(s.force * (boosting ? s.boostForce : 1), (s.power * (boosting ? s.boostPower : 1)) / Math.max(Math.abs(speed), 1)) * thr;
    } else if (thr < 0) {
      if (speed > 0.5) brake = s.brake * -thr;
      else if (speed > -s.reverse) drive = -s.force * 0.6 * -thr;
    }
    const held = !thr || input.handbrake;
    let touching = 0;

    s.wheels.forEach((wd, i) => {
      const wh = c.wheels[i];
      const local = [wd[0], wd[1], wd[2]];
      const r = Q.rot(c.q, local);
      const mount = V.add(c.p, r);
      const down = V.mul(up, -1);
      const max = s.rest + s.radius;
      const t = rayLand(land, mount, down, max);
      if (t == null) {
        wh.contact = false;
        wh.comp = 0;
        wh.anchor = null;
        wh.load = 0;
        wh.spin *= 0.995;
        return;
      }
      touching++;
      wh.contact = true;
      const comp = max - t;
      const cp = V.add(mount, V.mul(down, t)); // the contact point
      const rc = V.sub(cp, c.p);
      const vp = pointVel(c, rc);
      const compRate = -V.dot(vp, up); // > 0 while compressing
      const load = Math.max(0, s.k * comp + s.c * compRate);
      wh.comp = comp;
      wh.load = load;
      push(V.mul(up, load), rc);

      // the tyre's frame on the ground
      const n = land.normal(cp[0], cp[2]);
      const st = wd[3] ? c.steer : 0;
      const head = Q.rot(c.q, [Math.sin(st), 0, Math.cos(st)]);
      let tf = V.sub(head, V.mul(n, V.dot(head, n)));
      tf = V.norm(tf);
      const ts = V.cross(n, tf);
      const vLong = V.dot(vp, tf);
      const vLat = V.dot(vp, ts);
      wh.spin += (vLong / s.radius) * dt;
      const rear = !wd[3];
      const mu = rear && input.handbrake ? s.muSlide : s.mu;
      const cap = mu * load;
      let fl = 0;
      let fs = 0;
      const still = Math.hypot(vLong, vLat) < 0.6;
      if (held && still && !(rear && input.handbrake && Math.abs(speed) > 2)) {
        // static friction: hold the spot where it stopped
        if (!wh.anchor) wh.anchor = cp.slice();
        const d = V.sub(cp, wh.anchor);
        const kA = 40000;
        const cA = 6000;
        fl = -kA * V.dot(d, tf) - cA * vLong;
        fs = -kA * V.dot(d, ts) - cA * vLat;
        const m = Math.hypot(fl, fs);
        if (m > cap) {
          fl *= cap / m;
          fs *= cap / m;
          wh.anchor = cp.slice(); // it slipped: hold from here
        }
      } else {
        wh.anchor = null;
        fs = -cap * Math.tanh(vLat / s.slip);
        const share = rear ? s.rearShare / 2 : (1 - s.rearShare) / 2;
        fl = drive * share;
        if (brake) fl -= Math.sign(vLong) * Math.min(brake / 4, cap) * Math.tanh(Math.abs(vLong) / 0.5);
        if (rear && input.handbrake) fl -= Math.sign(vLong) * Math.min(s.brake / 4, cap * 0.6) * Math.tanh(Math.abs(vLong) / 0.5);
        fl -= s.crr * load * Math.tanh(vLong / 0.5);
        // the friction circle: a tyre pushing hard along its heading grips less sideways
        const m = Math.hypot(fl, fs);
        if (m > cap) {
          fl *= cap / m;
          fs *= cap / m;
        }
      }
      wh.slip = Math.abs(vLat);
      // tyre forces act at a point raised toward the centre of mass (s.rollArm), as if the craft sat lower:
      // the game's one deliberate departure from the rigid body, so hard cornering slides instead of rolling
      const ra = V.add(rc, V.mul(up, -V.dot(rc, up) * s.rollArm));
      push(V.add(V.mul(tf, fl), V.mul(ts, fs)), ra);
    });

    // the chassis's corners and nose: pushed out of the land, with a scraping friction
    const [hx, hy, hz] = s.half;
    for (const sx of [-1, 1])
      for (const sy of [-1, 1])
        for (const sz of [-1, 1]) {
          const rc = Q.rot(c.q, [sx * hx, sy * hy, sz * hz]);
          const pt = V.add(c.p, rc);
          const gh = land.h(pt[0], pt[2]);
          const pen = gh - pt[1];
          if (pen <= 0) continue;
          const n = land.normal(pt[0], pt[2]);
          const vp = pointVel(c, rc);
          const vn = V.dot(vp, n);
          const fn = Math.max(0, 220000 * pen - 9000 * vn);
          const vt = V.sub(vp, V.mul(n, vn));
          const vtl = V.len(vt);
          const ft = vtl > 1e-6 ? V.mul(vt, (-0.6 * fn * Math.tanh(vtl / 0.5)) / vtl) : [0, 0, 0];
          push(V.add(V.mul(n, fn), ft), rc);
        }

    // air and water
    const sp = V.len(c.v);
    V.addTo(F, c.v, -s.cd * sp);
    const depth = land.water + 0.3 - c.p[1];
    c.inWater = depth > 0;
    if (depth > 0) {
      F[1] += Math.min(depth / 0.5, 2.5) * s.mass * TO.G; // floats with its canopy clear of the water
      V.addTo(F, c.v, -1800);
      V.addTo(T, c.w, -2500);
      // afloat, the wheels paddle: a slow push along the heading and a turn from the rudder
      const flat = V.norm([fwd[0], 0, fwd[2]]);
      V.addTo(F, flat, thr * s.mass * 3.2 * (boosting ? 1.6 : 1));
      T[1] += -clamp(input.steer || 0, -1, 1) * 5200 * Math.sign(speed || 1) * Math.min(1, Math.abs(speed) / 3 + 0.3);
      // and a floating craft rights itself
      V.addTo(T, V.cross(up, [0, 1, 0]), 9000);
    }
    // a little angular damping in the air keeps a tumbling craft readable
    if (!touching) V.addTo(T, c.w, -300);
    // air control: in the air the stick turns and tips the craft, for landing true or for tricks
    if (!touching && !c.inWater && c.air > 0.1) {
      // a reaction wheel: it drives the spin toward a rate the stick asks for, with a torque it cannot exceed
      const right = Q.rot(c.q, [1, 0, 0]);
      const wb = Q.inv(c.q, c.w);
      const wantYaw = -clamp(input.steer || 0, -1, 1) * s.airRate;
      const wantPitch = clamp(input.pitch || 0, -1, 1) * s.airRate;
      const ty = clamp((wantYaw - wb[1]) * s.inertia[1] * 6, -s.airYaw, s.airYaw);
      const tp = input.pitch ? clamp((wantPitch - wb[0]) * s.inertia[0] * 6, -s.airPitch, s.airPitch) : 0;
      V.addTo(T, up, input.steer ? ty : 0);
      V.addTo(T, right, tp);
    }

    // integrate: velocity first, position by the mean velocity, rotation by the new angular velocity
    const v0 = c.v.slice();
    V.addTo(c.v, F, dt / s.mass);
    c.p = V.add(c.p, V.mul(V.add(v0, c.v), 0.5 * dt));
    const Tb = Q.inv(c.q, T);
    const wb = Q.inv(c.q, c.w);
    const I = s.inertia;
    const Iw = [I[0] * wb[0], I[1] * wb[1], I[2] * wb[2]];
    const gyro = V.cross(wb, Iw);
    const dw = [(Tb[0] - gyro[0]) / I[0], (Tb[1] - gyro[1]) / I[1], (Tb[2] - gyro[2]) / I[2]];
    c.w = Q.rot(c.q, V.add(wb, V.mul(dw, dt)));
    c.q = Q.step(c.q, c.w, dt);

    if (touching) {
      if (c.air > 0.35) c.landed = Math.max(c.landed, -v0[1]);
      c.air = 0;
    } else if (!c.inWater) c.air += dt;
    else c.air = 0;
    c.flipped = up[1] < 0.2;
    return touching;
  }

  /** Put a flipped craft back on its wheels, a little above the land, facing the way it faced. */
  function right(c, land) {
    const f = Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(f[0], f[2]);
    c.q = Q.yaw(yaw);
    c.w = [0, 0, 0];
    c.v = V.mul(c.v, 0.2);
    c.p[1] = land.h(c.p[0], c.p[2]) + 1.6;
  }

  function energy(c, land) {
    const s = c.spec;
    const wb = Q.inv(c.q, c.w);
    const I = s.inertia;
    const ke = 0.5 * s.mass * V.dot(c.v, c.v) + 0.5 * (I[0] * wb[0] ** 2 + I[1] * wb[1] ** 2 + I[2] * wb[2] ** 2);
    const pe = s.mass * TO.G * c.p[1];
    const se = c.wheels.reduce((a, w) => a + 0.5 * s.k * w.comp * w.comp, 0);
    return ke + pe + se;
  }

  const yawOf = (c) => {
    const f = Q.rot(c.q, [0, 0, 1]);
    return Math.atan2(f[0], f[2]);
  };

  TO.Craft = { make, step, right, energy, yawOf, SPEC, rayLand };
})(typeof window !== 'undefined' ? window : globalThis);
