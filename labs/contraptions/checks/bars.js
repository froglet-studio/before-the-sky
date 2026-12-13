/* The contraptions lab's bars: node labs/contraptions/checks/bars.js
   Each bar is a pass/fail number. LABS.md's first bars are here (a ten-part contraption rests 60 s; a joint rated 1 t
   holds 0.99 t and breaks at 1.01 t; the etherion ledger balances; no free energy; three of the Atlas's worked
   contraptions built from parts and run by the same inputs a player has), plus the bars that pin this round's answers
   to ENGINE.md's questions (joints into the land and the vessel; Time as a scale; runtime size change). */
"use strict";
const LAB = require("./load.js");
const { DT } = LAB;
let fails = 0,
  count = 0;
const bar = (name, pass, detail) => {
  count++;
  if (!pass) fails++;
  console.log(`${pass ? "ok  " : "FAIL"}  ${name}${detail ? ": " + detail : ""}`);
};
const run = (W, secs, each) => {
  for (let i = 0, n = Math.round(secs / DT); i < n; i++) {
    if (each) each(i);
    LAB.step(W);
  }
};
const scene = (id, o) => LAB.SCENES.find((s) => s.id === id).build(o);
const pct = (v) => (v * 100).toFixed(3) + "%";

/* a ledger and energy watcher over a run: the ledger must hold exactly at every step, and the world's energy may rise
   only by the work of cranks, motors, wind and what the etherion paid for */
function watch(W) {
  const L0 = LAB.ledger(W);
  const E0 = LAB.energy(W);
  const w0 = { ...W.work, paid: W.paid || 0 };
  const st = { ledgerOk: true, worst: 0, scale: 0 };
  st.check = () => {
    const L = LAB.ledger(W);
    for (const el of LAB.ELEMENTS) if (L[el] !== L0[el]) st.ledgerOk = false;
    const E = LAB.energy(W);
    const explained =
      W.work.motor - w0.motor + (W.work.winch - w0.winch) + (W.work.wind - w0.wind) + ((W.paid || 0) - w0.paid);
    st.worst = Math.max(st.worst, E - E0 - explained);
    st.scale = Math.max(st.scale, Math.abs(E0), Math.abs(E));
  };
  return st;
}
const energyBar = (name, st, tolFrac = 0.002) =>
  bar(
    `${name}: no free energy`,
    st.worst <= tolFrac * st.scale + 50,
    `worst unpaid rise ${st.worst.toFixed(1)} J (allowed ${(tolFrac * st.scale + 50).toFixed(0)} J)`,
  );

/* ── 1. the physics against the textbook ── */
for (const gs of [0.3, 1, 4]) {
  const W = LAB.makeWorld({ g: gs, air: false, land: { height: () => -1e4 } });
  const b = LAB.addBody(W, LAB.PARTS.weight, 0, 100);
  run(W, 1);
  const want = 0.5 * gs * LAB.G0;
  const err = Math.abs(100 - b.y - want) / want;
  bar(`free fall at ${gs} g, error under 1%`, err < 0.01, pct(err));
}
{
  // Time is a scale: a body on a clock twice as fast falls as if two seconds had passed
  const W = LAB.makeWorld({ air: false, ether: false, land: { height: () => -1e4 } });
  const b = LAB.addBody(W, LAB.PARTS.weight, 0, 100);
  b.rate = 2;
  run(W, 1);
  const want = 0.5 * LAB.G0 * 4;
  const err = Math.abs(100 - b.y - want) / want;
  bar("Time: free fall at clock rate 2 covers g(2t)²/2, error under 1%", err < 0.01, pct(err));
}
{
  // pendulums: the period of a rope pendulum, and half of it at clock rate 2
  const period = (rate) => {
    const W = LAB.makeWorld({ air: false, ether: false, land: { height: () => -1e4 } });
    const bob = LAB.addBody(W, { shape: "circle", r: 0.05, depth: 0.1, mat: "metal" }, 0, -2);
    bob.rate = rate;
    LAB.addJoint(W, "rope", bob, null, 0, -2, { bx: 0, by: 0, land: false, compliance: 0 });
    bob.vx = 0.2;
    const cross = [];
    let last = bob.x;
    run(W, 12, () => {
      if (last < 0 && bob.x >= 0) cross.push(W.t);
      last = bob.x;
    });
    return (cross[cross.length - 1] - cross[0]) / (cross.length - 1);
  };
  const L = 2;
  const want = 2 * Math.PI * Math.sqrt((L * L + 0.5 * 0.05 * 0.05) / (LAB.G0 * L));
  const p1 = period(1),
    p2 = period(2);
  bar("pendulum period within 1% of 2π√(L/g)", Math.abs(p1 - want) / want < 0.01, `${p1.toFixed(4)} s vs ${want.toFixed(4)} s`);
  bar("Time: at clock rate 2 a pendulum swings twice as fast, within 1%", Math.abs(p1 / p2 - 2) / 2 < 0.01, `ratio ${(p1 / p2).toFixed(4)}`);
}
{
  // Charge: two charged bodies pull at k q1 q2 / d² (Lines: the electric field in the open)
  const W = LAB.makeWorld({ air: false, ether: false, land: { height: () => -1e4 } });
  const a = LAB.addBody(W, LAB.PARTS.cell, -1, 0),
    b = LAB.addBody(W, LAB.PARTS.cell, 1, 0);
  a.q = 2e-4;
  b.q = -2e-4;
  W.gScale = 0;
  LAB.step(W);
  const want = (LAB.ETHER.coulomb * 4e-8) / 4 / a.m;
  const got = a.vx / DT;
  bar("Charge: two charged bodies attract at kq₁q₂/d², error under 1%", Math.abs(got - want) / want < 0.01, `${got.toFixed(4)} vs ${want.toFixed(4)} m/s²`);
}

/* ── 2. joints: ratings, the land, the vessel ── */
const hang = (kind, tonnes, gs = 1) => {
  const W = LAB.makeWorld({ g: gs, air: false, ether: false, land: { height: () => -1e4 } });
  const m = tonnes * 1000;
  const alpha = LAB.JOINTS[kind].compliance;
  // start a rope already stretched to where it settles, as a load that was lowered on, not dropped
  const sag = kind === "rope" ? m * gs * LAB.G0 * alpha : 0;
  const blk = LAB.addBody(W, LAB.PARTS.weight, 0, 5 - sag, 0, { mass: m });
  LAB.addJoint(W, kind, blk, null, 0, 5.3 - sag, { bx: 0, by: kind === "rope" ? 8 : 5.3, land: false, length: kind === "rope" ? 2.7 : undefined });
  run(W, 10);
  return { held: W.joints.length === 1, t: W.events.length ? W.events[0].t : null };
};
for (const kind of ["rope", "weld", "hinge"]) {
  const rating = LAB.JOINTS[kind].rating;
  const lo = hang(kind, rating * 0.99),
    hi = hang(kind, rating * 1.01);
  bar(`${kind} rated ${rating} t holds ${(rating * 0.99).toFixed(2)} t for 10 s and breaks at ${(rating * 1.01).toFixed(2)} t`, lo.held && !hi.held && hi.t < 0.1, `holds ${lo.held}, breaks at ${hi.t === null ? "never" : hi.t.toFixed(3) + " s"}`);
}
{
  const lo = hang("rope", 0.99 / 0.3, 0.3),
    hi = hang("rope", 1.01 / 0.3, 0.3);
  bar("the gravity field is read by the joints: at 0.3 g a 1 t rope holds 3.3 t", lo.held && !hi.held);
}
{
  // a joint into the land holds what the land can: a float pulls up on a rope tied into soil (rated 1.5 t)
  const pull = (tonnes, dig) => {
    const W = LAB.makeWorld({ ether: false, land: { height: () => 0, mat: "soil" } });
    const V = 10 * 10 * 30;
    const fl = LAB.addBody(W, { shape: "box", hw: 5, hh: 5, depth: 30, mat: "reed" }, 0, 8, 0, { mass: LAB.AIR.rho * V - tonnes * 1000 });
    const j = LAB.addJoint(W, "rope", fl, null, 0, 3, { bx: 0, by: 0, rating: 50, length: 3 - tonnes * 1000 * LAB.G0 * 1e-6 });
    run(W, 2);
    if (dig) {
      LAB.dig(W, 0, 1.5, -0.6);
      run(W, 0.5);
    }
    return { held: W.joints.includes(j), why: W.events.length ? W.events[0].why : "" };
  };
  const lo = pull(1.48),
    hi = pull(1.52),
    dug = pull(0.5, true);
  bar("a joint into soil holds 1.48 t and the land gives at 1.52 t", lo.held && !hi.held && hi.why === "force");
  bar("dig the land from under a joint and it lets go", !dug.held && dug.why === "land", dug.why);
}
{
  // the vessel is a body like any other: weld a beam to it and drive; rope a block to it and tow
  const W = LAB.makeWorld({ land: { height: () => 0 } });
  const v = (W.vessel = LAB.makeVessel(W, 0, 1.2));
  run(W, 1);
  const beam = LAB.addBody(W, LAB.PARTS.plank, v.chassis.x, v.chassis.y + 0.4, 0, { group: 1 });
  LAB.addJoint(W, "weld", beam, v.chassis, v.chassis.x, v.chassis.y + 0.3);
  const blk = LAB.addBody(W, LAB.PARTS.block, v.chassis.x - 4, 0.42, 0, { mass: 200 });
  LAB.addJoint(W, "rope", blk, v.chassis, blk.x + 0.4, 0.42, { bx: v.chassis.x - 1.3, by: v.chassis.y });
  const rel0 = LAB.toLocal(v.chassis, beam.x, beam.y);
  const x0 = v.chassis.x,
    b0 = blk.x;
  run(W, 4, () => LAB.driveVessel(W, v, 1, false));
  const rel = LAB.toLocal(v.chassis, beam.x, beam.y);
  const drift = Math.hypot(rel[0] - rel0[0], rel[1] - rel0[1]);
  bar("a beam welded to the vessel rides with it (drove > 5 m, drift < 2 cm)", v.chassis.x - x0 > 5 && drift < 0.02, `drove ${(v.chassis.x - x0).toFixed(2)} m, drift ${(drift * 100).toFixed(2)} cm`);
  bar("the vessel tows a 200 kg block on a rope (> 3 m)", blk.x - b0 > 3, `${(blk.x - b0).toFixed(2)} m`);
}

/* ── 3. rest ── */
{
  const W = LAB.makeWorld({ land: { height: () => 0 } });
  const rc = LAB.restContraption(W, 0);
  run(W, 2);
  const p0 = rc.parts.map((b) => [b.x, b.y]);
  const n0 = W.joints.length;
  const st = watch(W);
  let maxd = 0;
  run(W, 60, (i) => {
    if (i % 60 === 0) {
      st.check();
      rc.parts.forEach((b, k) => (maxd = Math.max(maxd, Math.hypot(b.x - p0[k][0], b.y - p0[k][1]))));
    }
  });
  const maxv = Math.max(...rc.parts.map((b) => Math.hypot(b.vx, b.vy)));
  bar("a ten-part contraption (weld, hinge, rope, the land) rests 60 s: drift under 1 cm", maxd < 0.01 && W.joints.length === n0, `drift ${(maxd * 1000).toFixed(3)} mm, joints ${W.joints.length}/${n0}`);
  bar("…and is still at the end (every part under 1 mm/s)", maxv < 0.001, `${(maxv * 1000).toFixed(4)} mm/s`);
  energyBar("the resting contraption", st);
}

/* ── 4. the etherion layer: three worked contraptions from the Atlas, plus Space ── */
{
  // Strain battery: crank the weight up and the stretched crystal fills the cell; rest it and the cell holds; squeeze
  // the crystal in your hand and it draws the charge back
  const W = scene("battery");
  const { crystal, cell, winch } = W.parts;
  const st = watch(W);
  const each = (i) => i % 12 === 0 && st.check();
  run(W, 1, each);
  winch.crank = 1;
  run(W, 5, each);
  winch.crank = 0;
  run(W, 2, each);
  const charged = cell.e.M;
  winch.crank = -1;
  run(W, 6, each);
  winch.crank = 0;
  run(W, 14, each);
  const held = cell.e.M;
  crystal.strainSet = -1; // the hand's squeeze (LB)
  const before = crystal.crystal.store;
  run(W, 4, each);
  const back = crystal.crystal.store - before;
  bar("strain battery: cranking the weight up fills the cell (≥ 400 of 600)", charged >= 400, `${charged}`);
  bar("strain battery: at rest the cell holds ≥ 85% for 20 s (every infusion leaks)", held >= 0.85 * charged, `${held}/${charged}`);
  bar("strain battery: a squeeze draws ≥ 95% of the cell back into the crystal", back >= 0.95 * held, `${back}/${held}`);
  bar("strain battery: the ledger balances at every step", st.ledgerOk);
  energyBar("strain battery", st);
}
{
  // Tensegrity lift: crank the cables tight, stretch the crystal to infuse the struts, cut it free; squeezed, the
  // struts shed their mass and the frame floats with a payload
  const W = scene("lift");
  const { s1, crystal, winch, load } = W.parts;
  const st = watch(W);
  const each = (i) => i % 12 === 0 && st.check();
  run(W, 1, each);
  winch.crank = 1;
  run(W, 6, each);
  winch.crank = 0;
  crystal.strainSet = 1;
  run(W, 6, each);
  crystal.strainSet = 0;
  for (const j of W.joints.slice()) if (j.A === crystal || j.B === crystal) LAB.removeJoint(W, j);
  const y0 = s1.y,
    l0 = load.y;
  run(W, 12, each);
  bar("tensegrity lift: it floats with its payload (both up ≥ 5 m in 12 s)", s1.y - y0 >= 5 && load.y - l0 >= 5, `frame +${(s1.y - y0).toFixed(1)} m, payload +${(load.y - l0).toFixed(1)} m`);
  bar("tensegrity lift: no cable parts", W.events.length === 0, W.events.map((e) => e.kind + " " + e.why).join(", "));
  bar("tensegrity lift: the ledger balances at every step", st.ledgerOk);
  energyBar("tensegrity lift", st);
}
{
  // Strain hammer: light at the top of the swing, heavy at the bottom; paid for in Mass, and it hits harder
  const hit = (infuse) => {
    const W = scene("hammer", { infuse });
    const { head, stake } = W.parts;
    const st = watch(W);
    let v = 0,
      minM = Infinity,
      maxM = 0;
    run(W, 4, (i) => {
      v = Math.max(v, -stake.vx);
      if (head.y > 7) minM = Math.min(minM, head.m);
      maxM = Math.max(maxM, head.m);
      if (i % 12 === 0) st.check();
    });
    return { v, minM, maxM, st, W };
  };
  const plain = hit(false),
    inf = hit(320);
  bar("strain hammer: drives the stake ≥ 2× as fast as the same head uninfused", inf.v >= 2 * plain.v, `${inf.v.toFixed(2)} vs ${plain.v.toFixed(2)} m/s`);
  bar("strain hammer: lighter at the top than at rest, heavier at the bottom", inf.minM < 0.6 * inf.W.parts.head.m0 && inf.maxM > 2 * inf.W.parts.head.m0, `${inf.minM.toFixed(0)} … ${inf.maxM.toFixed(0)} kg (rest ${inf.W.parts.head.m0.toFixed(0)} kg)`);
  bar("strain hammer: the ledger balances at every step", inf.st.ledgerOk);
  energyBar("strain hammer", inf.st);
}
{
  // Space: runtime size change. A Space-infused block stretched in the hand grows and lifts what rests on it; the lift
  // is paid for, nothing is flung, and squeezed it shrinks below its rest size
  const W = LAB.makeWorld({ land: { height: () => 0 } });
  const blk = LAB.addBody(W, { shape: "box", hw: 0.4, hh: 0.4, depth: 0.6, mat: "timber" }, 0, 0.4);
  blk.e.S = 60;
  const plank = LAB.addBody(W, LAB.PARTS.plank, 0, 0.9);
  run(W, 1);
  const y0 = plank.y;
  const st = watch(W);
  let maxv = 0;
  blk.strainSet = 1;
  blk.wake = true;
  run(W, 4, (i) => {
    if (i % 12 === 0) st.check();
    for (const b of W.bodies) maxv = Math.max(maxv, Math.hypot(b.vx, b.vy));
  });
  const grown = blk.s,
    lifted = plank.y - y0;
  blk.strainSet = -1;
  blk.wake = true;
  run(W, 4, (i) => i % 12 === 0 && st.check());
  bar("Space: stretched, an infused block grows ≥ 1.5× and lifts the plank on it", grown >= 1.5 && lifted >= 0.8 * (grown - 1) * 0.8 - 0.05, `×${grown.toFixed(2)}, plank +${lifted.toFixed(2)} m`);
  bar("Space: growth never flings anything (every body under 1 m/s)", maxv < 1, `${maxv.toFixed(3)} m/s`);
  bar("Space: squeezed, it shrinks below its rest size", blk.s < 0.75, `×${blk.s.toFixed(2)}`);
  bar("Space: the ledger balances", st.ledgerOk);
  energyBar("Space growth", st);
}
{
  // Time: a Time-infused bob hung on a rope is stretched by its weight, so its clock runs fast and it swings faster
  const W = scene("bench");
  const plain = W.bodies.find((b) => b.x === 7 && b.mat === "felt");
  const fast = W.bodies.find((b) => b.tag === "timebob");
  const per = (b) => {
    const c = [];
    let last = b.vx;
    return {
      tick: () => {
        if (last > 0 && b.vx <= 0) c.push(W.t);
        last = b.vx;
      },
      get: () => (c[c.length - 1] - c[1]) / (c.length - 2),
    };
  };
  run(W, 3);
  const a = per(plain),
    b = per(fast);
  run(W, 20, () => {
    a.tick();
    b.tick();
  });
  bar("Time: a stretched Time-infused bob runs fast (rate ≥ 1.2) and swings ≥ 15% faster", fast.rate >= 1.2 && b.get() < 0.85 * a.get(), `rate ${fast.rate.toFixed(2)}, period ${b.get().toFixed(3)} vs ${a.get().toFixed(3)} s`);
}

{
  // the energy bar can see a cheat: make a raised block three times heavier without paying, and it must notice
  const W = LAB.makeWorld({ ether: false, land: { height: () => 0 } });
  const b = LAB.addBody(W, LAB.PARTS.block, 0, 3.4);
  LAB.addJoint(W, "rope", b, null, 0, 3.8, { bx: 0, by: 6, land: false });
  run(W, 1);
  const st = watch(W);
  b.fM = 3;
  LAB.massProps(b);
  run(W, 1, (i) => i % 12 === 0 && st.check());
  st.check();
  bar("the no-free-energy bar catches an unpaid effect (a free mass rise)", st.worst > 0.002 * st.scale + 50, `unpaid ${st.worst.toFixed(0)} J`);
}

/* ── 5. determinism and cost ── */
{
  const play = () => {
    const W = scene("toybox");
    const cr = W.bodies.find((b) => b.crystal && b.crystal.el === "M");
    const beams = W.bodies.filter((b) => b.kind === "part" && b.mat === "timber");
    LAB.addJoint(W, "hinge", cr, beams[0], cr.x, cr.y);
    cr.strainSet = 1;
    run(W, 60, (i) => LAB.driveVessel(W, W.vessel, Math.sin(i / 200), i % 700 > 600));
    return LAB.hash(W);
  };
  const a = play(),
    b = play();
  bar("determinism: the same inputs give the same world after 60 s", a === b, `${a} ${b}`);
}
{
  const W = scene("toybox");
  run(W, 2);
  const t = [];
  for (let i = 0; i < 600; i++) {
    const t0 = process.hrtime.bigint();
    LAB.step(W);
    t.push(Number(process.hrtime.bigint() - t0) / 1e6);
  }
  t.sort((a, b) => a - b);
  const med = t[t.length >> 1];
  bar("one step of the Toybox (18 bodies, 12 substeps) under 1 ms (median)", med < 1, `${med.toFixed(3)} ms`);
}

console.log(`\n${count - fails}/${count} contraptions-lab bars pass`);
process.exit(fails ? 1 : 0);
