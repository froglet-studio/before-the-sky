/* Contraptions lab — the scenes: a Toybox to build in, and the Atlas's worked contraptions built from parts and joints.
   Each scene is data plus a small builder over the same sim (ENGINE F9: a mode is a shell, never a fork). The bars
   build the same scenes and drive them with the same inputs a player has. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const P = LAB.PARTS;

  /* the vessel: a chassis on two motored wheels, one group so its parts never collide with each other */
  LAB.makeVessel = function (W, x, y) {
    const chassis = LAB.addBody(W, { shape: "box", hw: 1.3, hh: 0.28, depth: 1.4, mat: "metal" }, x, y, 0, {
      mass: 700,
      group: 1,
      kind: "vessel",
    });
    const wheels = [];
    for (const dx of [-0.9, 0.9]) {
      const w = LAB.addBody(W, { shape: "circle", r: 0.45, depth: 0.35, mat: "hide" }, x + dx, y - 0.38, 0, {
        mass: 40,
        group: 1,
        kind: "wheel",
      });
      LAB.addJoint(W, "hinge", chassis, w, x + dx, y - 0.38, {
        unbreakable: true,
        motor: { speed: 0, maxTorque: 1400, on: false },
      });
      wheels.push(w);
    }
    return { chassis, wheels };
  };
  /** drive the vessel: throttle −1 … 1 (RT/LT), brake when 0 and asked */
  LAB.driveVessel = function (W, v, throttle, brake) {
    for (const j of W.joints) {
      if (j.A !== v.chassis || !j.motor) continue;
      if (Math.abs(throttle) > 0.05) {
        j.motor.on = true;
        j.motor.speed = -throttle * 22; // wheel spin to roll right is clockwise (negative)
      } else if (brake) {
        j.motor.on = true;
        j.motor.speed = 0;
      } else j.motor.on = false;
    }
  };

  const hills = (seed) => {
    const r = LAB.rng(seed);
    const a = [r() * 6, r() * 6, r() * 6];
    return (x) => {
      if (Math.abs(x) < 14) return 0;
      const f = Math.min(1, (Math.abs(x) - 14) / 10);
      return f * (1.6 * Math.sin(x / 9 + a[0]) + 0.7 * Math.sin(x / 4.1 + a[1]) + 0.3 * Math.sin(x / 2.3 + a[2]) + 1.2);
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

  LAB.SCENES = [
    {
      id: "toybox",
      name: "Toybox",
      note: "Build anything. Grab parts, join them to each other, the land or your vessel. Stretch a crystal to infuse what it touches, then stretch or squeeze what it infused.",
      build(o = {}) {
        const W = LAB.makeWorld({ g: o.g ?? 1, seed: o.seed || 7, wind: o.wind || 0, land: { height: hills(o.seed || 7) } });
        W.vessel = LAB.makeVessel(W, -6, 1.2);
        const r = W.rng;
        const put = (kind, x, a = 0) => {
          const p = P[kind];
          const e = LAB.extent({ ...p, s: 1 });
          return LAB.addBody(W, p, x, LAB.landH(W.land, x) + (a ? e[0] : e[1]) + 0.02, a);
        };
        let x = 2;
        for (const k of ["beam", "beam", "plank", "plank", "block", "block", "wheel", "wheel", "weight", "cell", "cell"]) {
          put(k, x);
          x += 1.4 + r() * 1.2 + (k === "beam" ? 3 : 0);
        }
        x += 2;
        for (const k of ["crystalM", "crystalS", "crystalT", "crystalC"]) {
          put(k, x);
          x += 1.6;
        }
        return W;
      },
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
    { ...LAB.SCENES[0], id: "toybox-rim", name: "Toybox at the rim (0.3 g)", build: (o = {}) => LAB.SCENES[0].build({ ...o, g: 0.3 }) },
    { ...LAB.SCENES[0], id: "toybox-pole", name: "Toybox near the pole (4 g)", build: (o = {}) => LAB.SCENES[0].build({ ...o, g: 4 }) },
    { ...LAB.SCENES[0], id: "toybox-gale", name: "Toybox in a gale (25 m/s)", build: (o = {}) => LAB.SCENES[0].build({ ...o, wind: 25 }) },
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
