/* Contraptions lab — the scenes: a Toybox to build in, and the Atlas's worked contraptions built from parts and joints.
   Each scene is data plus a small builder over the same sim (ENGINE F9: a mode is a shell, never a fork). The bars
   build the same scenes and drive them with the same inputs a player has. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const P = LAB.PARTS;

  /* the vessel: a chassis on four motored ball wheels, one group so its parts never collide with each other. It
     faces +x; the front pair steer (their axles turn about the chassis's up axis) */
  LAB.makeVessel = function (W, x, y, z = 0) {
    const chassis = LAB.addBody(W, { shape: "box", hw: 1.3, hh: 0.28, depth: 1.4, mat: "metal" }, x, y, 0, {
      mass: 700,
      group: 1,
      kind: "vessel",
      z,
    });
    const wheels = [];
    for (const dx of [-0.9, 0.9])
      for (const dz of [-0.82, 0.82]) {
        const w = LAB.addBody(W, { shape: "circle", r: 0.45, mat: "hide" }, x + dx, y - 0.38, 0, {
          mass: 20,
          group: 1,
          kind: "wheel",
          z: z + dz,
        });
        const j = LAB.addJoint(W, "hinge", chassis, w, x + dx, y - 0.38, {
          z: z + dz,
          unbreakable: true,
          motor: { speed: 0, maxTorque: 700, on: false },
        });
        j.steers = dx > 0;
        wheels.push(w);
      }
    return { chassis, wheels, steer: 0 };
  };
  /** drive the vessel: throttle −1 … 1 (RT/LT), brake when 0 and asked, steer −1 (left) … 1 (right) */
  LAB.driveVessel = function (W, v, throttle, brake, steer = 0) {
    // the wheel turns toward the stick at a steady rate, less far at speed
    const c = v.chassis;
    const sp = Math.hypot(c.vx, c.vy, c.vz);
    const want = steer * 0.55 / (1 + sp / 12);
    v.steer += Math.max(-2.5 * LAB.DT, Math.min(2.5 * LAB.DT, want - v.steer));
    for (const j of W.joints) {
      if (j.A !== c || !j.motor) continue;
      if (j.steers) j.axA = [-Math.sin(v.steer), 0, Math.cos(v.steer)];
      if (Math.abs(throttle) > 0.05) {
        j.motor.on = true;
        j.motor.speed = -throttle * 22; // wheel spin to roll forward is clockwise about its axle (negative)
      } else if (brake) {
        j.motor.on = true;
        j.motor.speed = 0;
      } else j.motor.on = false;
      // parked: braked, nearly still, and the steering at rest (a turning axle would fight the held pin)
      const w = j.B;
      const slow = Math.hypot(w.wx - c.wx, w.wy - c.wy, w.wz - c.wz) < 1.5;
      j.park = !!brake && Math.abs(throttle) <= 0.05 && (j.park || slow) && (!j.steers || Math.abs(want - v.steer) < 1e-6);
    }
    if (steer || Math.abs(v.steer) > 1e-4) c.wake = true;
  };

  const hills = (seed) => {
    const r = LAB.rng(seed);
    const a = [r() * 6, r() * 6, r() * 6];
    return (x, z = 0) => {
      const d = Math.max(Math.abs(x) - 14, Math.abs(z) - 10);
      if (d < 0) return 0;
      const f = Math.min(1, d / 10);
      return f * (1.6 * Math.sin(x / 9 + a[0]) * Math.cos(z / 11) + 0.7 * Math.sin(x / 4.1 + a[1] + z / 6) + 0.3 * Math.sin(x / 2.3 + a[2]) + 1.2);
    };
  };

  /* a fixed gantry (the frame a contraption hangs from) */
  function gantry(W, x, h, span) {
    const stone = { shape: "box", hw: 0.25, hh: h / 2, depth: 0.5, mat: "stone" };
    LAB.addBody(W, stone, x - span / 2, h / 2, 0, { fixed: true, kind: "frame" });
    LAB.addBody(W, stone, x + span / 2, h / 2, 0, { fixed: true, kind: "frame" });
    return LAB.addBody(W, { shape: "box", hw: span / 2 + 0.25, hh: 0.25, depth: 0.5, mat: "stone" }, x, h + 0.25, 0, {
      fixed: true,
      kind: "frame",
    });
  }

  /* the Workshop: a paved yard to build anything in. Parts lie in rows by kind; five crystals stand on a plinth; two
     small rigs show a clamp at work (a Space vice and a Mass seesaw); a gantry with a winch lifts what you hook on. */
  function workshop(o = {}) {
    const W = LAB.makeWorld({ g: o.g ?? 1, seed: o.seed || 7, wind: o.wind || 0, land: { height: hills(o.seed || 7), paved: [-15, -11, 15, 11] } });
    W.vessel = LAB.makeVessel(W, -10, 1.2, 7.5);
    W.view = { eye: [-1, 4.2, 12.5], look: [0, 0.8, -1.5], fixed: true };
    const S = LAB.shapeSpec;
    const yaw = (a) => LAB.vec.qaxis(0, 1, 0, a);
    // rest a part on the floor (or `up` above it), turned about the upright axis
    const rest = (spec, x, z, turn = 0, up = 0, extra = {}) => {
      const hy = spec.shape === "circle" ? spec.r : spec.hh;
      return LAB.addBody(W, spec, x, LAB.landH(W.land, x, z) + hy + 0.01 + up, 0, { z, o: yaw(turn), ...extra });
    };
    const fixedAt = (spec, x, y, z, extra = {}) => LAB.addBody(W, spec, x, y, 0, { z, fixed: true, kind: "frame", ...extra });
    // the timber yard
    for (let i = 0; i < 3; i++) rest(S("beam", "timber", 1), -6, -8.6 + i * 0.7);
    for (let i = 0; i < 2; i++) rest(S("beam", "oak", 2), -4.5, -6.3 + i * 0.8);
    for (let i = 0; i < 3; i++) rest(S("plank", "timber", 1), 1.2, -8, 0, i * 0.21);
    for (let i = 0; i < 2; i++) rest(S("plank", "cedar", 0), 3.4 + i * 1.5, -8);
    for (let i = 0; i < 3; i++) rest(S("beam", "ash", 0), 1 + i * 0.1, -6 + i * 0.5);
    for (let i = 0; i < 2; i++) rest(S("post", "oak", 1), -8.6 - i * 0.6, -4, 0, 0);
    // blocks and balls
    const mats = ["rock", "rock", "timber", "timber", "lead", "steel", "felt", "felt", "glass", "copper"];
    mats.forEach((m, i) => rest(S("block", m, m === "lead" || m === "steel" ? 0 : 1), -9 + i * 1.25, -2.2));
    ["hide", "hide", "rock", "glass", "metal"].forEach((m, i) => rest(S("ball", m, i < 2 ? 1 : 0), -9 + i * 1.4, -0.4));
    for (let i = 0; i < 4; i++) rest(P.wheel, -1.2 + i * 1.3, -0.4);
    for (let i = 0; i < 3; i++) rest(S("rod", "copper", 1), -7.5, 1 + i * 0.35);
    for (let i = 0; i < 2; i++) rest(S("plate", "steel", 1), -4.6 + i * 1.4, 1.3);
    // the crystal plinth
    fixedAt({ shape: "box", hw: 2.4, hh: 0.4, depth: 1, mat: "stone" }, 7, 0.4, -7);
    ["crystalM", "crystalC", "crystalS", "crystalT", "crystalO"].forEach((k, i) => LAB.addBody(W, P[k], 5.2 + i * 0.9, 0.8 + P[k].hh + 0.01, 0, { z: -7, tag: k }));
    // a Space vice: a felt cell holding Space, in a clamp into the floor. Crank it and it swells or shrinks
    const cell = rest({ ...P.cell, label: "space cell" }, 5.5, -3.2, 0, 0, { tag: "vice" });
    cell.e.S = 70;
    const vice = LAB.addJoint(W, "tension", cell, null, 5.5, 0.01, { z: -3.2 });
    // a Mass seesaw: two iron blocks on a beam, one holding Mass in a clamp. Crank it and the beam tips
    const pivot = fixedAt({ shape: "box", hw: 0.18, hh: 0.55, depth: 0.5, mat: "stone" }, 9.5, 0.55, -3.2);
    const beam = LAB.addBody(W, S("beam", "oak", 1), 9.5, 1.26, 0, { z: -3.2, tag: "seesaw" });
    LAB.addJoint(W, "hinge", beam, pivot, 9.5, 1.11, { z: -3.2, unbreakable: true });
    const iron = { shape: "box", hw: 0.2, hh: 0.2, depth: 0.4, mat: "metal", K: 200000 };
    const plain = LAB.addBody(W, { ...iron, label: "iron block" }, 7.8, 1.62, 0, { z: -3.2 });
    const heavy = LAB.addBody(W, { ...iron, label: "mass block" }, 11.2, 1.62, 0, { z: -3.2, tag: "massblock" });
    heavy.e.M = 60;
    // (both held hard: the heavy end comes down with a slam)
    LAB.addJoint(W, "weld", plain, beam, 7.8, 1.42, { z: -3.2, rating: 20 });
    const yoke = LAB.addJoint(W, "tension", heavy, beam, 11.2, 1.42, { z: -3.2, rating: 40 });
    // a gantry with a winch and a hook
    fixedAt({ shape: "box", hw: 0.25, hh: 2.6, depth: 0.5, mat: "stone" }, 8, 2.6, 2);
    fixedAt({ shape: "box", hw: 0.25, hh: 2.6, depth: 0.5, mat: "stone" }, 8, 2.6, 7);
    const top = fixedAt({ shape: "box", hw: 0.25, hh: 0.25, depth: 5.5, mat: "stone" }, 8, 5.45, 4.5);
    const hook = LAB.addBody(W, { shape: "box", hw: 0.18, hh: 0.12, depth: 0.36, mat: "steel", label: "hook block" }, 8, 2.2, 0, { z: 4.5, tag: "hook" });
    const winch = LAB.addJoint(W, "rope", hook, top, 8, 2.32, { az: 4.5, bx: 8, by: 5.2, bz: 4.5, winch: { rate: 0.6, min: 0.4, max: 4.9 } });
    // lamps, glass, lodestone, reeds, a chest, the washes, a forge
    rest(P.lamp, 11.5, -9);
    rest(P.lamp, 12.3, -9);
    rest(P.oilLamp, 13.1, -9);
    rest(P.pane, 11.6, -7.8);
    rest(P.pane, 12.8, -7.8);
    for (let i = 0; i < 3; i++) rest(P.lodestone, 11.5 + i * 0.7, -6.6);
    rest(P.reed, 11.6, -5.6);
    rest(P.reedHigh, 12.4, -5.6);
    rest(P.bladder, 13.3, -5.6);
    rest(P.bar, 12.2, -4.7);
    rest(P.bow, 12.2, -4.2);
    rest(P.chest, 12, 0.5);
    rest(P.hoop, 12, 2);
    rest(P.acidPot, 11.6, 3.4);
    rest(P.basePot, 12.4, 3.4);
    fixedAt(P.forge, 12.6, 0.5, 8.5, { tag: "forge" });
    W.parts = { cell, vice, beam, heavy, plain, yoke, hook, winch };
    return W;
  }

  LAB.SCENES = [
    {
      id: "toybox",
      name: "Workshop",
      tags: "free building",
      note: "Build anything. Parts lie in rows; make more with Y. Hold a part against another and join them. Stretch a crystal (RB) against a part to infuse it, then stretch, squeeze or bend what it infused. Two rigs are ready to crank: the Space cell in its clamp, and the Mass seesaw.",
      build: workshop,
    },
    {
      id: "battery",
      name: "Crystal cell",
      note: "Crank up (d-pad up) to lift the weight: the crystal is stretched and fills the cell welded to it. Crank down to rest: the cell holds. Squeeze the crystal (LB) to draw it back.",
      build(o = {}) {
        const W = LAB.makeWorld({ g: o.g ?? 1, seed: 3, land: { height: () => 0 } });
        W.vessel = LAB.makeVessel(W, -9, 1.2);
        const top = gantry(W, 0, 6, 3);
        const cr = LAB.addBody(W, P.crystalM, 0, 3.2);
        // the cell rides on top of the crystal: its own weight squeezes it, so it holds still (an infused part hung
        // below its joint is stretched by its own weight and grows heavier: Mass in tension runs away, see FINDINGS)
        const cell = LAB.addBody(W, P.cell, 0, 3.8, 0, { tag: "cell" });
        LAB.addJoint(W, "weld", cr, cell, 0, 3.5);
        LAB.addJoint(W, "rope", cr, top, 0, 3.5, { bx: 0, by: 6, winch: { rate: 0.25, min: 0.3, max: 3.2 } });
        const wt = LAB.addBody(W, P.weight, 0, 0.3, 0, { mass: 300, tag: "weight" });
        LAB.addJoint(W, "rope", wt, cr, 0, 0.6, { bx: 0, by: 2.9, length: 2.5 });
        W.parts = { crystal: cr, cell, weight: wt, winch: W.joints[W.joints.length - 2] };
        return W;
      },
    },
    {
      id: "bench",
      name: "Bench",
      note: "The rest test (ten parts, every joint kind, the land), a Time pendulum beside a plain one, and a Space block under a load. Stretch or squeeze anything with RB/LB.",
      build(o = {}) {
        const W = LAB.makeWorld({ g: o.g ?? 1, seed: 11, land: { height: () => 0 } });
        W.vessel = LAB.makeVessel(W, -14, 1.2);
        W.parts = LAB.restContraption(W, -4);
        // two pendulums from a fixed beam: one Time-infused felt bob, one plain
        const top = LAB.addBody(W, { shape: "box", hw: 2, hh: 0.2, depth: 0.5, mat: "stone" }, 8, 6.2, 0, { fixed: true, kind: "frame" });
        const bob = { shape: "box", hw: 0.2, hh: 0.2, depth: 0.3, mat: "felt" };
        const plain = LAB.addBody(W, bob, 7, 3, 0);
        const fast = LAB.addBody(W, bob, 9, 3, 0, { tag: "timebob" });
        fast.e.T = 300;
        LAB.addJoint(W, "rope", plain, top, 7, 3.2, { bx: 7, by: 6 });
        LAB.addJoint(W, "rope", fast, top, 9, 3.2, { bx: 9, by: 6 });
        plain.vx = fast.vx = 1.5;
        // a Space-infused felt block under two blocks
        const sp = LAB.addBody(W, { shape: "box", hw: 0.4, hh: 0.4, depth: 0.6, mat: "felt" }, 13, 0.4, 0, { tag: "spaceblock" });
        sp.e.S = 300;
        LAB.addBody(W, P.block, 13, 1.2);
        LAB.addBody(W, P.block, 13, 2.0);
        W.parts.top = top;
        return W;
      },
    },
  ];
  LAB.SCENES.push(
    { ...LAB.SCENES[0], id: "toybox-rim", name: "Workshop at the rim (0.3 g)", tags: "light gravity", build: (o = {}) => LAB.SCENES[0].build({ ...o, g: 0.3 }) },
    { ...LAB.SCENES[0], id: "toybox-pole", name: "Workshop near the pole (4 g)", tags: "heavy gravity", build: (o = {}) => LAB.SCENES[0].build({ ...o, g: 4 }) },
    { ...LAB.SCENES[0], id: "toybox-gale", name: "Workshop in a gale (25 m/s)", tags: "wind", build: (o = {}) => LAB.SCENES[0].build({ ...o, wind: 25 }) },
  );

  /* the rest bar's contraption: ten parts, welds, a hinge, a rope, joints into the land, things resting on things */
  LAB.restContraption = function (W, x) {
    const post = { shape: "box", hw: 0.15, hh: 1.2, depth: 0.3, mat: "timber" };
    const p1 = LAB.addBody(W, post, x - 1.6, 1.2);
    const p2 = LAB.addBody(W, post, x + 1.6, 1.2);
    LAB.addJoint(W, "weld", p1, null, x - 1.6, 0);
    LAB.addJoint(W, "weld", p2, null, x + 1.6, 0);
    const beam = LAB.addBody(W, LAB.PARTS.beam, x, 2.55);
    LAB.addJoint(W, "weld", beam, p1, x - 1.6, 2.4);
    LAB.addJoint(W, "weld", beam, p2, x + 1.6, 2.4);
    const b1 = LAB.addBody(W, LAB.PARTS.block, x - 0.5, 3.1);
    const b2 = LAB.addBody(W, LAB.PARTS.cell, x + 0.6, 3.0);
    // an arm hanging from a hinge at the beam's end, a weight on a rope below it
    const arm = LAB.addBody(W, { shape: "box", hw: 0.6, hh: 0.06, depth: 0.2, mat: "timber" }, x + 1.95, 2.55 - 0.6, Math.PI / 2);
    LAB.addJoint(W, "hinge", arm, beam, x + 1.95, 2.55);
    const wt = LAB.addBody(W, { shape: "box", hw: 0.12, hh: 0.12, depth: 0.3, mat: "metal" }, x + 1.95, 0.9, 0, { mass: 60 });
    LAB.addJoint(W, "rope", wt, arm, x + 1.95, 1.02, { bx: x + 1.95, by: 1.35 });
    const wheel = LAB.addBody(W, LAB.PARTS.wheel, x - 2.3, 0.5);
    const plank = LAB.addBody(W, LAB.PARTS.plank, x + 0.2, 0.1);
    const cr = LAB.addBody(W, LAB.PARTS.crystalS, x - 1.1, 0.3);
    return { parts: [p1, p2, beam, b1, b2, arm, wt, wheel, plank, cr], beam, arm, wt };
  };
})(typeof window !== "undefined" ? window : globalThis);
