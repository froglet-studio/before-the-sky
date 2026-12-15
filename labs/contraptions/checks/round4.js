/* Round 4's bars: what each material takes of each element and how long it holds it (labs/shared/etherion.js), and the
   first lab, where every element meets every material on one crank a lane. Called by bars.js. */
"use strict";
module.exports = function round4(LAB, { bar, run, scene, watch, energyBar }) {
  const T = LAB.tools;
  const E = globalThis.ETHERION;
  const X = LAB.ETHER;
  const V = LAB.vec;
  const f2 = (v) => v.toFixed(2);
  const point = (W, H, eye, at) => {
    const d = [at[0] - eye[0], at[1] - eye[1], at[2] - eye[2]];
    const l = Math.hypot(d[0], d[1], d[2]);
    return T.aim(W, H, eye, [d[0] / l, d[1] / l, d[2] / l]);
  };
  const gang = (W, g, dir, s) => run(W, s, () => { for (const j of W.joints) if (j.gang === g) LAB.crankTensioner(j, (dir * 0.6) / 120); });
  const volts = (b) => Math.abs(LAB.voltage(b, 0) - LAB.voltage(b, 1));
  const worst = (rows) => rows.reduce((a, r) => (Math.abs(r.err) > Math.abs(a.err) ? r : a));

  /* ── the lanes, one at a time ── */
  {
    const W = scene("primer", { lanes: "M" });
    const L = W.parts.lanes.M;
    run(W, 2);
    const st = watch(W);
    const level = Math.max(...L.map((q) => Math.abs(W.tilt(q))));
    gang(W, "M", 1, 1.8);
    run(W, 6, (i) => i % 12 === 0 && st.check());
    // a balance hung 0.6 m under its pin with 0.6 m arms settles at atan((r − 1) / (r + 1)) for a weight ratio r
    const rows = L.map((q) => {
      const r = Math.exp(X.k.M * E.takeOf(q.mat, "M") * 60);
      const want = (Math.atan((r - 1) / (r + 1)) * 180) / Math.PI;
      return { mat: q.mat, got: W.tilt(q), want, err: W.tilt(q) - want, f: q.part.fM, r };
    });
    const w = worst(rows);
    bar("first lab, Mass: at rest every balance is level (under 1°)", level < 1, `${f2(level)}° at most`);
    bar("first lab, Mass: stretched, each part weighs exp(k × take × 60) times its twin (within 5%)", rows.every((r) => Math.abs(r.f / r.r - 1) < 0.05), rows.map((r) => `${r.mat} ×${f2(r.f)}`).join(", "));
    bar("first lab, Mass: each balance settles at the angle its weight ratio sets (within 4°)", Math.abs(w.err) < 4, `worst ${w.mat}: ${w.got.toFixed(1)}° for ${w.want.toFixed(1)}°`);
    const by = (m) => rows.find((r) => r.mat === m).got;
    bar("first lab, Mass: lead tilts furthest, then iron, rock and timber, then copper and clay, then glass, then felt", by("lead") > by("steel") + 2 && by("steel") > by("copper") + 5 && by("copper") > by("glass") + 4 && by("glass") > by("felt") + 3, `lead ${by("lead").toFixed(0)}°, steel ${by("steel").toFixed(0)}°, copper ${by("copper").toFixed(0)}°, glass ${by("glass").toFixed(0)}°, felt ${by("felt").toFixed(0)}°`);
    gang(W, "M", -1, 3.6);
    run(W, 6, (i) => i % 12 === 0 && st.check());
    bar("first lab, Mass: squeezed, every part is lighter than its twin and its end rises", L.every((q) => q.part.fM < 0.7 && W.tilt(q) < -8), L.map((q) => `${q.mat} ${W.tilt(q).toFixed(0)}°`).join(", "));
    bar("first lab, Mass: the ledger balances and nothing broke", st.ledgerOk && !W.events.some((e) => e.type === "break"));
    energyBar("first lab, Mass lane", st, 0.01);
  }
  {
    const W = scene("primer", { lanes: "STC" });
    const L = W.parts.lanes;
    run(W, 2);
    const st = watch(W);
    for (const g of "STC") gang(W, g, 1, 1.8);
    run(W, 3, (i) => i % 12 === 0 && st.check());
    const rs = L.S.map((q) => ({ mat: q.mat, got: q.part.s, want: Math.exp(X.k.S * E.takeOf(q.mat, "S") * 60) }));
    const rt = L.T.map((q) => ({ mat: q.mat, got: q.part.rate, want: Math.exp(X.k.T * E.takeOf(q.mat, "T") * 60) }));
    bar("first lab, Space: stretched, each block is exp(k × take × 60) times its size (within 5%); felt swells most, lead least", rs.every((r) => Math.abs(r.got / r.want - 1) < 0.05) && rs.every((r) => r.mat === "felt" || r.got < rs.find((q) => q.mat === "felt").got) && rs.every((r) => r.mat === "lead" || r.got > rs.find((q) => q.mat === "lead").got), rs.map((r) => `${r.mat} ×${f2(r.got)}`).join(", "));
    bar("first lab, Time: stretched, each bob's clock runs exp(k × take × 60) times as fast (within 5%); glass and clay fastest", rt.every((r) => Math.abs(r.got / r.want - 1) < 0.05) && rt.find((r) => r.mat === "glass").got > 1.9 && rt.find((r) => r.mat === "lead").got < 1.3, rt.map((r) => `${r.mat} ×${f2(r.got)}`).join(", "));
    const vc = L.C.map((q) => ({ mat: q.mat, v: volts(q.part), take: E.takeOf(q.mat, "C") }));
    const cu = vc.find((r) => r.mat === "copper");
    bar("first lab, Charge: bent, each bar's volts are in proportion to what it takes (within 3%); copper holds most", vc.every((r) => Math.abs(r.v / cu.v / r.take - 1) < 0.03) && vc.every((r) => r.v <= cu.v), vc.map((r) => `${r.mat} ${(r.v / 1000).toFixed(1)} kV`).join(", "));
    // the bar at the lane's end: a lamp across its faces through a switch that starts closed, so the crank above has
    // already run its charge through the lamp. The hand opens the switch, the lane is eased, and the bar keeps what the
    // release stored until the hand closes the switch again; then the same with the lane bent
    const H = T.makeHand();
    const b = L.lampBar,
      lamp = W.parts.lamp,
      sw = W.parts.sw;
    const eye = [sw.x, 2, sw.z + 4];
    const glowed = lamp.lampE || 0;
    point(W, H, eye, [sw.x, sw.y, sw.z]);
    const u0 = T.use(W, H);
    gang(W, "C", -1, 1.8);
    run(W, 0.5, (i) => i % 12 === 0 && st.check());
    const idle = (lamp.lampE || 0) - glowed,
      kept = volts(b);
    const u1 = T.use(W, H);
    run(W, 3, (i) => i % 12 === 0 && st.check());
    const flash1 = (lamp.lampE || 0) - glowed - idle;
    bar("first lab, Charge: the hand opens the switch and the eased bar keeps its charge; closed again, it goes through the lamp", !!(u0 && !u0.on && u1 && u1.on) && glowed > 0.3 && idle < 0.05 && kept > 5000 && flash1 > 0.3 && volts(b) < 50, `${f2(glowed)} J while cranked closed; opened and eased it keeps ${(kept / 1000).toFixed(1)} kV and passes ${idle.toFixed(3)} J; closed, ${f2(flash1)} J`);
    T.use(W, H);
    gang(W, "C", 1, 1.8);
    run(W, 0.5);
    const before = lamp.lampE;
    T.use(W, H);
    run(W, 3, (i) => i % 12 === 0 && st.check());
    bar("first lab, Charge: opened, bent and closed again, the bend flashes too", sw.on === true && lamp.lampE - before > 0.3, `${f2(lamp.lampE - before)} J on the bend`);
    for (const g of "STC") gang(W, g, -1, 3.6);
    run(W, 3, (i) => i % 12 === 0 && st.check());
    bar("first lab, Space, Time, Charge: the ledger balances through stretch and squeeze", st.ledgerOk);
    energyBar("first lab, Space, Time and Charge lanes", st, 0.01);
  }

  /* ── the lamp on the last Charge bar, as the lab opens: point at the bar and crank ── */
  {
    const W = scene("primer");
    const b = W.parts.lanes.lampBar,
      lamp = W.parts.lamp,
      sw = W.parts.sw;
    run(W, 2);
    const H = T.makeHand();
    const eye = [b.x, 2.2, b.z + 4];
    const stroke = (dir, secs) => {
      let peak = 0,
        lit = 0;
      run(W, secs, () => {
        point(W, H, eye, [b.x, b.y, b.z]);
        if (dir) T.crank(W, H, dir, LAB.DT);
        peak = Math.max(peak, lamp.lightP || 0);
        if ((lamp.lightP || 0) > 0.05) lit += LAB.DT;
      });
      return { peak, lit };
    };
    const up = stroke(1, 1.8);
    const held = stroke(0, 4);
    const dark = lamp.lightP || 0;
    const down = stroke(-1, 3.6);
    bar("first lab, Charge: the switch starts closed, and cranking the bar by hand lights its lamp while the bend changes, either way (over 0.1 W of light for over a second)", sw.on === true && H.crank && H.crank.gang === "C" && up.peak > 0.1 && up.lit > 1 && down.peak > 0.1 && down.lit > 2, `up: ${f2(up.peak)} W at most, lit ${up.lit.toFixed(1)} s; down: ${f2(down.peak)} W, lit ${down.lit.toFixed(1)} s`);
    bar("first lab, Charge: held still, the lamp fades within two seconds and stays dark", held.lit < 2 && dark < 0.001, `lit ${held.lit.toFixed(1)} s after the crank stopped, then ${dark.toExponential(1)} W`);
  }

  /* ── the whole lab, by hand ── */
  {
    const W = scene("primer");
    const L = W.parts.lanes;
    run(W, 2);
    const H = T.makeHand();
    // pointing at any one part of a lane, the crank turns the whole lane
    const lead = L.M[0].part;
    const eye = [lead.x, 3, lead.z + 5];
    const s0 = L.M.map((q) => q.j.set);
    run(W, 1.8, () => {
      point(W, H, eye, [lead.x, lead.y, lead.z]);
      T.crank(W, H, 1, LAB.DT);
    });
    bar("first lab: pointing at one part and cranking turns every clamp in its lane, and no other lane's", H.crank && H.crank.gang === "M" && L.M.every((q, i) => q.j.set > s0[i] + 0.9) && L.S.every((q) => q.j.set === 0), `Mass clamps at ${f2(L.M[7].j.set)}, Space clamps at ${f2(L.S[0].j.set)}`);
    // the page looks at the experiments ten times a second, and a tick once given stays
    const done = W.tasks.map(() => false);
    const look = (i) => i % 12 === 0 && W.tasks.forEach((t, k) => (done[k] = done[k] || t.done()));
    run(W, 5, look);
    for (const g of "STC") gang(W, g, 1, 1.8);
    gang(W, "M", -1, 3.6);
    run(W, 5, look);
    const felt = L.S.find((q) => q.mat === "felt").part;
    run(W, 0.3, (i) => {
      point(W, H, [felt.x, 1.2, felt.z + 2.5], [felt.x, felt.y, felt.z]);
      T.grip(W, H, 1, 0);
      look(i);
    });
    T.grip(W, H, 0, 0);
    // then an iron block in the grip: the hand cannot move it, and the experiment wants both seen
    const iron = L.S.find((q) => q.mat === "steel").part;
    run(W, 0.3, (i) => {
      point(W, H, [iron.x, 1.2, iron.z + 2.5], [iron.x, iron.y, iron.z]);
      T.grip(W, H, 1, 0);
      look(i);
    });
    T.grip(W, H, 0, 0);
    bar("first lab: its experiments are seen done as the lanes are cranked and felt and iron are gripped (6 of 9 here; the switch and infusing have their own bars)", done.slice(0, 5).every(Boolean) && done[7], done.map((d) => (d ? "✓" : "·")).join(""));
    const t0 = process.hrtime.bigint();
    run(W, 2);
    const ms = Number(process.hrtime.bigint() - t0) / 1e6 / 240;
    bar(`first lab: a step with every lane awake (${W.bodies.length} parts) under 8 ms`, ms < 8, `${f2(ms)} ms`);
  }

  /* ── take and hold, as rules ── */
  {
    // the same 60 units, the same grip, on blocks of different stuff: what shows follows the take table
    const W = LAB.makeWorld({ land: { height: () => 0 } });
    const mk = (mat, el, x) => {
      const b = LAB.addBody(W, { shape: "box", hw: 0.25, hh: 0.25, depth: 0.5, mat, K: 200000 }, x, 0.26, 0);
      b.e[el] = 60;
      LAB.addJoint(W, "tension", b, null, x, 0.01, {}).gang = "g";
      return b;
    };
    const glassT = mk("glass", "T", 0),
      leadT = mk("lead", "T", 2),
      feltS = mk("felt", "S", 4),
      rockS = mk("rock", "S", 6),
      lode = mk("lodestone", "M", 8);
    gang(W, "g", 1, 1.8);
    run(W, 2);
    bar("take: glass keeps Time and lead barely does; felt swells with Space and rock barely does; lodestone takes nothing", glassT.rate > 1.9 && leadT.rate < 1.3 && feltS.s > 1.9 && rockS.s < 1.3 && Math.abs(lode.fM - 1) < 1e-9, `glass ×${f2(glassT.rate)} clock, lead ×${f2(leadT.rate)}; felt ×${f2(feltS.s)} size, rock ×${f2(rockS.s)}; lodestone ×${f2(lode.fM)} weight`);
  }
  {
    // hold: the same infusion fades from felt eight times as fast as from fired clay
    const W = LAB.makeWorld({ land: { height: () => 0 } });
    const a = LAB.addBody(W, { shape: "box", hw: 0.25, hh: 0.25, depth: 0.5, mat: "felt" }, 0, 0.26, 0);
    const b = LAB.addBody(W, { shape: "box", hw: 0.25, hh: 0.25, depth: 0.5, mat: "terracotta" }, 3, 0.26, 0);
    a.e.T = b.e.T = 2000;
    const st = watch(W);
    run(W, 60, (i) => {
      a.wake = b.wake = true; // (a sleeping part keeps its infusion's clock; keep them awake for the count)
      if (i % 120 === 0) st.check();
    });
    const la = 2000 - a.e.T,
      lb = 2000 - b.e.T;
    bar("hold: in a minute felt loses about twenty times what fired clay loses (hold 2 against 0.1), and the ledger keeps every unit", la / lb > 14 && la / lb < 26 && st.ledgerOk, `felt lost ${la}, clay lost ${lb} of 2000`);
  }
};
