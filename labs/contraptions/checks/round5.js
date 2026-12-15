/* Round 5's bars: the rules adopted on 14 Dec 2026 (the cost of weight counted from the ground under the part; hold
   widened, with base wash keeping an infusion), the jar, and the first lab's Hold row. The force-limited hand is in
   round3.js with the other hand bars; the switch is in round4.js with the first lab. Called by bars.js. */
"use strict";
module.exports = function round5(LAB, { bar, run, scene, watch, energyBar }) {
  const P = LAB.PARTS;
  const E = globalThis.ETHERION;
  const X = LAB.ETHER;
  const f2 = (v) => v.toFixed(2);
  const flat = () => LAB.makeWorld({ land: { height: () => 0 } });

  /* ── the cost of weight is how far the part could fall ── */
  {
    // two lead blocks with the same Mass and the same built-in stretch, and no strain store to pay: one stands on the
    // ground, one on a 3 m pillar. The first rises for nothing; the second pays in units for its height.
    const W = flat();
    LAB.addBody(W, { shape: "box", hw: 0.5, hh: 1.5, depth: 1, mat: "rock" }, 4, 1.5, 0, { fixed: true });
    const mk = (x, y) => {
      const b = LAB.addBody(W, { shape: "box", hw: 0.15, hh: 0.15, depth: 0.3, mat: "lead" }, x, y, 0);
      b.e.M = 60;
      return b;
    };
    const low = mk(0, 0.16),
      high = mk(4, 3.16);
    run(W, 1);
    const st = watch(W);
    const m0 = high.m;
    low.strainSet = high.strainSet = 1;
    low.wake = high.wake = true;
    run(W, 3, (i) => i % 12 === 0 && st.check());
    const h = LAB.fallHeight(W, high);
    const want = ((high.m - m0) * LAB.G0 * h) / X.joulesPerUnit;
    bar("weight: on the ground a part gets heavier for nothing; 3 m up it pays in units for how far it could fall (at least what its final weight costs at that height), and ends lighter", low.e.M === 60 && !low.billed && high.billed >= want * 0.9 && high.billed < 60 && low.fM > 2 * high.fM && Math.abs(h - 3) < 0.05, `on the ground ${low.e.M} of 60 units left, ×${f2(low.fM)}; ${h.toFixed(1)} m up ${high.e.M} left (${high.billed} spent, ${want.toFixed(1)} for the weight it ended with), ×${f2(high.fM)}`);
    bar("weight: what the true height would have billed beyond that is the land's share, and the audit closes", st.ledgerOk && Math.abs(W.work.land) > 1, `the land carried ${W.work.land.toFixed(0)} J`);
    energyBar("weight from the ground", st, 0.01);
  }

  /* ── hold, widened, and the washes ── */
  {
    const W = flat();
    const mk = (mat, x, open = 0) => {
      const b = LAB.addBody(W, { shape: "box", hw: 0.25, hh: 0.25, depth: 0.5, mat }, x, 0.26, 0);
      b.e.S = 1000;
      b.open = open;
      return b;
    };
    const reed = mk("reed", 0),
      timber = mk("timber", 2),
      clay = mk("terracotta", 4),
      based = mk("timber", 6, -1);
    const st = watch(W);
    const hl = (b) => LAB.halfLife(W, b, "S");
    const pred = [reed, timber, clay].map(hl);
    run(W, 23, (i) => i % 12 === 0 && st.check());
    bar("hold: reed loses half its infusion in 23 s, timber in 3.9 min, fired clay in 39 min (each within 6% of its half-life)", Math.abs(reed.e.S / 500 - 1) < 0.06 && Math.abs(timber.e.S / (1000 * Math.pow(0.5, 23 / pred[1])) - 1) < 0.06 && Math.abs(clay.e.S / (1000 * Math.pow(0.5, 23 / pred[2])) - 1) < 0.06, `after 23 s: reed ${reed.e.S}, timber ${timber.e.S}, clay ${clay.e.S} of 1000 (half-lives ${pred.map((v) => (v < 90 ? `${v.toFixed(0)} s` : `${(v / 60).toFixed(1)} min`)).join(", ")})`);
    bar("hold: a base wash keeps an infusion (the same timber, washed, lost under a tenth as much), and every unit that faded is in the ledger", 1000 - based.e.S < (1000 - timber.e.S) / 10 && st.ledgerOk, `washed timber lost ${1000 - based.e.S}, plain timber ${1000 - timber.e.S}`);
  }

  /* ── the jar ── */
  {
    const W = flat();
    const bent = LAB.addBody(W, { ...P.bar, K: 200000 }, 0, 1, 0, { fixed: true });
    bent.e.C = 200;
    bent.open = -1;
    const cl = LAB.addJoint(W, "bend", bent, null, 0, 1, { land: false, unbreakable: true });
    const jar = LAB.addBody(W, P.jar, 2, 0.25, 0);
    const lamp = LAB.addBody(W, P.lamp, 5, 0.21, 0);
    run(W, 1);
    const st = watch(W);
    run(W, 1.8, (i) => {
      LAB.crankTensioner(cl, 0.6 / 120);
      if (i % 12 === 0) st.check();
    });
    const eOf = (b) => [0, 1].reduce((a, f) => a + 0.5 * LAB.capOf(b) * LAB.voltage(b, f) ** 2, 0);
    const eBar = eOf(bent);
    const w1 = LAB.wireFaces(W, bent, 0, jar, 0),
      w2 = LAB.wireFaces(W, bent, 1, jar, 1);
    run(W, 1, (i) => i % 12 === 0 && st.check());
    const took = eOf(jar);
    LAB.removeJoint(W, w1);
    LAB.removeJoint(W, w2);
    run(W, 30, (i) => i % 12 === 0 && st.check());
    const kept = eOf(jar);
    LAB.wireFaces(W, jar, 0, lamp, 0);
    LAB.wireFaces(W, jar, 1, lamp, 1);
    run(W, 1, (i) => i % 12 === 0 && st.check());
    bar("jar: wired to a bent bar it takes a share of the charge, keeps it with the wires cut, and gives it to a lamp it is carried to", took > 0.2 * eBar && Math.abs(kept / took - 1) < 0.01 && lamp.lampE > 0.85 * kept && lamp.lampE > 0.3, `the bar held ${f2(eBar)} J, the jar took ${f2(took)} J, kept ${f2(kept)} J for 30 s, and ${f2(lamp.lampE)} J went through the lamp`);
    energyBar("jar", st, 0.01);
  }

  /* ── the first lab's Hold row, and its lanes keeping while you read ── */
  {
    const W = scene("primer");
    const { hold, lanes } = W.parts;
    run(W, 3);
    const start = hold.map((b) => b.s);
    const lane0 = ["M", "S", "T"].map((el) => lanes[el].reduce((a, q) => a + q.part.e[el], 0));
    run(W, 87);
    const lane1 = ["M", "S", "T"].map((el) => lanes[el].reduce((a, q) => a + q.part.e[el], 0));
    bar("first lab, Hold: four blocks start at about twice their size; after a minute and a half the reed has shrunk back, felt is part way, fired clay has not moved", start.every((s) => s > 1.8) && hold[0].s < 1.15 && hold[1].s > 1.2 && hold[1].s < 1.7 && hold[2].s > hold[1].s && hold[3].s > 1.9, hold.map((b, i) => `${b.mat} ×${f2(start[i])} → ×${f2(b.s)}`).join(", "));
    bar("first lab: its glazed lane parts keep their infusion while you read (under 2% lost in a minute and a half)", lane1.every((v, i) => v >= lane0[i] * 0.98), `Mass ${lane0[0]} → ${lane1[0]}, Space ${lane0[1]} → ${lane1[1]}, Time ${lane0[2]} → ${lane1[2]} units`);
  }
  void E;
};
