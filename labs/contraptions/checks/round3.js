/* Round 3's bars: the solver in three dimensions, and the player's hand (LAB.tools) building with the same moves the
   page makes. Called by bars.js. Each solver bar here pins a fault the 3D port had and FINDINGS.md describes. */
"use strict";
module.exports = function round3(LAB, { bar, run, scene, watch, energyBar }) {
  const T = LAB.tools;
  const P = LAB.PARTS;
  const S = LAB.shapeSpec;
  const V = LAB.vec;
  const flat = (o = {}) => LAB.makeWorld({ land: { height: () => 0 }, ...o });
  const speed = (b) => Math.hypot(b.vx, b.vy, b.vz);
  const f2 = (v) => v.toFixed(2);
  // point the hand from an eye at a world point
  const point = (W, H, eye, at) => {
    const d = [at[0] - eye[0], at[1] - eye[1], at[2] - eye[2]];
    const l = Math.hypot(d[0], d[1], d[2]);
    return T.aim(W, H, eye, [d[0] / l, d[1] / l, d[2] / l]);
  };

  /* ── the solver in 3D ── */
  {
    const W = flat();
    const bs = [];
    for (let i = 0; i < 6; i++) bs.push(LAB.addBody(W, S("plank", "timber", 1), 0, 0.11 + i * 0.21, 0, { z: 0 }));
    run(W, 10);
    const drift = Math.max(...bs.map((b) => Math.hypot(b.x, b.z)));
    bar("3D: six planks stacked flat rest (drift < 1 mm in 10 s, all asleep)", drift < 0.001 && bs.every((b) => b.asleep), `${(drift * 1000).toFixed(3)} mm`);
  }
  {
    // a light hull with four thin rods welded on, set tumbling in still air and no gravity: its energy may only fall
    const W = LAB.makeWorld({ g: 0.0001, air: false, land: { height: () => -1e4 } });
    const hull = LAB.addBody(W, { shape: "box", hw: 4, hh: 1.5, depth: 4, mat: "silk" }, 0, 50, 0, { group: 9 });
    const all = [hull];
    for (const [sx, sy, sz] of [[-2, 1.45, 1.1], [2, 1.45, -1.1], [-2, -1.45, -1.1], [2, -1.45, 1.1]]) {
      const s = LAB.addBody(W, { shape: "box", hw: 1.9, hh: 0.06, depth: 0.12, mat: "spruce" }, sx, 50 + sy, 0, { group: 9, z: sz });
      all.push(s);
      LAB.addJoint(W, sz > 0 ? "weld" : "hinge", s, hull, sx, 50 + sy, { unbreakable: true, z: sz });
    }
    const w = [0.2, 0.8, 1.2];
    for (const b of all) {
      const r = [b.x, b.y - 50, b.z];
      [b.wx, b.wy, b.wz] = w;
      [b.vx, b.vy, b.vz] = V.cross(w, r);
    }
    const ke = () => all.reduce((a, b) => a + 0.5 * b.m * (b.vx ** 2 + b.vy ** 2 + b.vz ** 2) + LAB.rotKE(b), 0);
    const k0 = ke();
    let worst = 0;
    run(W, 10, () => (worst = Math.max(worst, ke())));
    bar("3D: a tumbling frame of thin rods, welded and hinged, gains no energy from its joints (10 s)", worst <= k0 * 1.01 && ke() > k0 * 0.5, `${k0.toFixed(0)} J at the start, ${worst.toFixed(0)} J at most, ${ke().toFixed(0)} J at the end`);
  }
  {
    const hold = (grade) => {
      const slope = (x) => x * grade;
      const W = LAB.makeWorld({ land: { height: slope } });
      const a = Math.atan(grade);
      const b = LAB.addBody(W, S("block", "rock", 1), 5, slope(5) + 0.41 / Math.cos(a), a);
      run(W, 1);
      const x0 = b.x;
      run(W, 4);
      return x0 - b.x;
    };
    const lo = hold(0.27),
      hi = hold(0.9);
    bar("3D: a rock block holds on a 15° slope and slides on a 42° one (friction 0.7 holds to 35°)", Math.abs(lo) < 0.01 && hi > 2, `${(lo * 100).toFixed(2)} cm, ${f2(hi)} m`);
  }
  {
    const slope = (x) => (x < 0 ? 0 : x * 0.27);
    const W = LAB.makeWorld({ land: { height: slope } });
    const v = LAB.makeVessel(W, 10, slope(10) + 1.0);
    run(W, 2, () => LAB.driveVessel(W, v, 0, true));
    const x0 = v.chassis.x;
    run(W, 5, () => LAB.driveVessel(W, v, 0, true));
    const crept = Math.abs(v.chassis.x - x0);
    run(W, 4, () => LAB.driveVessel(W, v, 0.6, false));
    bar("3D: the vessel holds on a 15° slope with its brake on (< 1 cm in 5 s) and climbs it when driven", crept < 0.01 && v.chassis.x - x0 > 8, `crept ${(crept * 100).toFixed(2)} cm, then climbed ${f2(v.chassis.x - x0)} m along`);
  }
  {
    const W = flat();
    const v = LAB.makeVessel(W, 0, 1.0);
    run(W, 1);
    run(W, 3, () => LAB.driveVessel(W, v, 0.5, false, 1));
    const f = V.qrot(v.chassis.o, 1, 0, 0);
    const turned = (Math.atan2(f[2], f[0]) * 180) / Math.PI;
    bar("3D: steering turns the vessel (right stick held 3 s turns it more than 45° to the right)", turned > 45, `${turned.toFixed(0)}°`);
  }
  {
    // a gate on an upright pin: pushed, it swings round the pin and does not droop
    const W = flat();
    const post = LAB.addBody(W, { shape: "box", hw: 0.15, hh: 1, depth: 0.3, mat: "stone" }, 0, 1, 0, { fixed: true });
    const gate = LAB.addBody(W, S("beam", "timber", 0), 1.2, 1.5, 0);
    LAB.addJoint(W, "hinge", gate, post, 0.2, 1.5, { axis: [0, 1, 0], unbreakable: true });
    run(W, 1);
    gate.wy = 2;
    gate.vz = -2 * 1.0;
    let droop = 0,
      swept = 0,
      last = Math.atan2(gate.z, gate.x - 0.2);
    run(W, 3, () => {
      droop = Math.max(droop, Math.abs(gate.y - 1.5));
      const a = Math.atan2(gate.z, gate.x - 0.2);
      let d = a - last;
      if (d > Math.PI) d -= 2 * Math.PI;
      if (d < -Math.PI) d += 2 * Math.PI;
      swept += Math.abs(d);
      last = a;
    });
    bar("3D: a gate on an upright hinge swings round its pin and does not droop (< 1 cm)", droop < 0.01 && swept > 1, `drooped ${(droop * 1000).toFixed(2)} mm, swept ${((swept * 180) / Math.PI).toFixed(0)}°`);
  }
  {
    // two blocks welded half inside each other, cut apart: they must part gently, not fly
    const W = flat();
    const a = LAB.addBody(W, S("block", "rock", 1), 0, 0.41, 0);
    const b = LAB.addBody(W, S("block", "rock", 1), 0.4, 0.41, 0);
    const j = LAB.addJoint(W, "weld", a, b, 0.2, 0.41);
    run(W, 1);
    LAB.removeJoint(W, j);
    let top = 0;
    run(W, 3, () => (top = Math.max(top, speed(a), speed(b))));
    const out = [];
    LAB._narrow(a, b, out);
    bar("3D: two parts welded inside each other and cut apart do not fly (they stay under 1 m/s)", top < 1, `${f2(top)} m/s at most`);
    // let go inside another part with time stopped, then started: pushed apart at no more than the solver's limit
    const W2 = flat();
    const c = LAB.addBody(W2, S("block", "rock", 1), 0, 0.41, 0);
    const d = LAB.addBody(W2, S("block", "timber", 1), 0.3, 0.6, 0);
    let top2 = 0;
    run(W2, 3, () => (top2 = Math.max(top2, speed(c), speed(d))));
    const o2 = [];
    LAB._narrow(c, d, o2);
    bar("3D: two parts that start overlapping are pushed apart slowly (≤ 3.5 m/s) and end clear of each other", top2 <= 3.5 && !o2.some((q) => q.d > 0.01), `${f2(top2)} m/s at most`);
  }

  /* ── the hand ── */
  {
    const W = flat();
    const H = T.makeHand();
    const eye = [0, 3, 8];
    point(W, H, eye, [0, 0, 0]);
    const A = T.make(W, H, S("plank", "timber", 1), false);
    run(W, 1);
    point(W, H, eye, [0, 0.2, 0]);
    const B = T.make(W, H, S("block", "rock", 0), true);
    run(W, 0.5, () => point(W, H, eye, [0, 0.2, 0]));
    const plan = T.joinPlan(W, H, "weld");
    const r = T.join(W, H, "weld");
    T.drop(W, H);
    run(W, 0.5);
    // pick the block up again and lift it 2 m: the plank comes with it
    point(W, H, eye, [B.x, B.y, B.z]);
    const got = T.grab(W, H);
    const y0 = A.y;
    run(W, 3, (i) => point(W, H, eye, [B.x, Math.min(2.6, 0.5 + i / 120), B.z]));
    bar("hand: make a plank, make a block onto it, weld them, and lifting the block lifts the plank too", !!plan && !!(r && r.j) && got === B && A.y - y0 > 1.5 && W.joints.length === 1, `plank rose ${f2(A.y - y0)} m`);
    // set it down again (dropped from here the weld breaks, as it should: see the next bar) and let go
    run(W, 3, (i) => point(W, H, eye, [B.x, Math.max(0.5, 2.6 - i / 120), B.z]));
    T.drop(W, H);
    run(W, 2);
    // cut the weld where the hand points and the two come apart
    point(W, H, eye, [(A.x + B.x) / 2, (A.y + B.y) / 2, (A.z + B.z) / 2]);
    const cut = T.cut(W, H);
    bar("hand: cut takes the joint nearest the hand", !!(cut && cut.j) && W.joints.length === 0);
    // unmake a part
    point(W, H, eye, [B.x, B.y, B.z]);
    const n0 = W.bodies.length;
    const gone = T.unmake(W, H);
    bar("hand: unmake removes the part the hand points at", gone === B && W.bodies.length === n0 - 1);
  }
  {
    // a rope in two presses, then reeled in with the crank
    const W = flat();
    const H = T.makeHand();
    const eye = [0, 4, 9];
    const top = LAB.addBody(W, { shape: "box", hw: 1.5, hh: 0.2, depth: 0.5, mat: "stone" }, 0, 5, 0, { fixed: true });
    const wt = LAB.addBody(W, S("block", "timber", 0), 0, 0.26, 0); // 130 kg: a rope parts at about a tonne
    run(W, 0.5);
    H.joint = "rope";
    point(W, H, eye, [0, 4.8, 0.25]);
    const first = T.join(W, H);
    point(W, H, eye, [wt.x, wt.y + 0.2, wt.z + 0.2]);
    const second = T.join(W, H);
    const j = second && second.j;
    const y0 = wt.y;
    run(W, 6, () => {
      point(W, H, eye, [wt.x, wt.y, wt.z + 0.3]);
      T.crank(W, H, 1, LAB.DT);
    });
    bar("hand: a rope takes two presses (one for each end), and the crank reels its winch in", !!(first && first.first) && !!j && !!j.winch && wt.y - y0 > 1.5, `the weight rose ${f2(wt.y - y0)} m`);
  }
  {
    // the workshop's two rigs do what its note says, cranked by the hand
    const W = scene("toybox");
    const H = T.makeHand();
    const { cell, vice, beam, heavy, plain, yoke, hook, winch } = W.parts;
    run(W, 3);
    const st = watch(W);
    const eye = [7.5, 3, 2];
    const s0 = cell.s;
    run(W, 2.5, (i) => {
      point(W, H, eye, [cell.x, cell.y, cell.z]);
      T.crank(W, H, 1, LAB.DT);
      if (i % 12 === 0) st.check();
    });
    const big = cell.s;
    run(W, 5, (i) => {
      point(W, H, eye, [cell.x, cell.y, cell.z]);
      T.crank(W, H, -1, LAB.DT);
      if (i % 12 === 0) st.check();
    });
    bar("workshop: cranking the Space cell's clamp swells it and shrinks it (by exp(k·n·σ) each way)", H.crank === vice && big / s0 > 1.8 && cell.s / s0 < 0.6, `×${f2(big / s0)} stretched, ×${f2(cell.s / s0)} squeezed`);
    const tip = () => ((Math.asin(V.qrot(beam.o, 1, 0, 0)[1]) * 180) / Math.PI);
    const eye2 = [10.5, 3, 1.5]; // clear of the gantry's post
    run(W, 3, (i) => {
      point(W, H, eye2, [heavy.x, heavy.y, heavy.z]);
      T.crank(W, H, 1, LAB.DT);
      if (i % 12 === 0) st.check();
    });
    const down = tip();
    const mUp = heavy.m;
    run(W, 6, (i) => {
      point(W, H, eye2, [heavy.x, heavy.y, heavy.z]);
      T.crank(W, H, -1, LAB.DT);
      if (i % 12 === 0) st.check();
    });
    const up = tip();
    bar("workshop: cranking the Mass block's clamp tips the seesaw its way, and easing it past rest tips it back", H.crank === yoke && down < -8 && up > 8 && mUp > 3 * plain.m, `${down.toFixed(0)}° with the block at ${mUp.toFixed(0)} kg, then ${up.toFixed(0)}° at ${heavy.m.toFixed(0)} kg`);
    bar("workshop: the ledger balances through all of it", st.ledgerOk);
    energyBar("workshop rigs", st, 0.01);
  }
  {
    // infusing by hand: a Mass crystal pressed on a timber block and stretched sheds into it
    const W = flat();
    const H = T.makeHand();
    const eye = [0, 2.5, 6];
    const part = LAB.addBody(W, S("block", "timber", 1), 0, 0.41, 0);
    run(W, 1);
    point(W, H, eye, [0, 0.8, 0]);
    const cr = T.make(W, H, P.crystalM, true);
    const st = watch(W);
    run(W, 3, (i) => {
      point(W, H, eye, [0, 0.55, 0]); // pressed down onto the block
      T.grip(W, H, part.e.M < 60 ? 1 : 0, 0); // stretched until the part holds 60
      if (i % 12 === 0) st.check();
    });
    T.grip(W, H, 0, 0);
    const got = part.e.M;
    bar("hand: a crystal held against a part and stretched infuses it (the crystal's store falls by what the part gains)", got >= 60 && got < 90 && cr.crystal.store === 600 - got - (W.ambient.M || 0) && st.ledgerOk, `${got} units into the part, ${cr.crystal.store} left in the crystal`);
    // the hand's grip is a force (a rule since 14 Dec 2026): what it strains depends on the part's stuff and section
    T.drop(W, H);
    LAB.removeBody(W, cr);
    const felt = LAB.addBody(W, S("block", "felt", 0), 3, 0.26, 0);
    const timber = LAB.addBody(W, S("block", "timber", 0), 5, 0.26, 0);
    const bar1 = LAB.addBody(W, S("rod", "copper", 0), 7.5, 0.06, 0);
    felt.e.S = timber.e.S = 60;
    bar1.e.C = 200;
    run(W, 1);
    const gripOn = (q, g, bend, secs = 2) =>
      run(W, secs, () => {
        point(W, H, [q.x, 2.5, q.z + 5], [q.x, q.y, q.z]);
        T.grip(W, H, g, bend);
      });
    gripOn(felt, 1, 0);
    const fUp = felt.s;
    gripOn(felt, -1, 0);
    const fDn = felt.s;
    bar("hand: a felt block answers the grip in full: stretched it swells, squeezed it shrinks", fUp > 1.9 && fDn < 0.62, `×${fUp.toFixed(2)} stretched, ×${fDn.toFixed(2)} squeezed`);
    gripOn(timber, 1, 0);
    const want = LAB.ETHER.handGrip / (LAB.MATERIALS.timber.strength * 0.5 * 0.5);
    bar("hand: a timber block the same size barely answers: the grip reaches force / (strength × section), and it needs a clamp", Math.abs(timber.gripShare - want) < 1e-9 && want < 0.06 && timber.s < 1.06 && Math.abs(timber.strain - want) < 0.01, `the hand reaches ${(timber.gripShare * 100).toFixed(0)}% of full strain: ×${timber.s.toFixed(3)}`);
    gripOn(bar1, 0, 1);
    const volts = Math.abs(LAB.voltage(bar1, 0) - LAB.voltage(bar1, 1));
    const stretch = LAB.handShare(bar1, false);
    bar("hand: a thin copper rod bends fully in the hand (a lever over its length) though the hand can stretch it only a quarter of the way", LAB.handShare(bar1, true) === 1 && Math.abs(bar1.bend) > 0.95 && stretch < 0.3 && volts > 50, `bend ${bar1.bend.toFixed(2)}, ${volts.toFixed(0)} V across its faces; stretch reach ${(stretch * 100).toFixed(0)}%`);
    T.grip(W, H, 0, 0);
  }
  {
    // building with time stopped: a part carried into another, then time started
    const W = flat();
    const H = T.makeHand();
    const eye = [0, 2.5, 6];
    const a = LAB.addBody(W, S("block", "rock", 1), 0, 0.41, 0);
    run(W, 1);
    point(W, H, eye, [2, 0, 0]);
    const b = T.make(W, H, S("block", "timber", 1), true);
    for (let i = 0; i < 30; i++) {
      point(W, H, eye, [0.3, 0.5, 0]); // into the rock block
      T.carryFrozen(W);
    }
    T.drop(W, H);
    LAB.ghostOverlaps(W);
    let top = 0;
    run(W, 3, () => (top = Math.max(top, speed(a), speed(b))));
    bar("hand: a part placed inside another with time stopped does not fly when time starts (under 2 m/s)", top < 2, `${f2(top)} m/s at most`);
  }
};
