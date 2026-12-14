/* Round 2's bars: every worked device the Atlas names, built in play and held to its own budget. Called by bars.js. */
"use strict";
module.exports = function devices(LAB, { bar, run, scene, watch, energyBar }) {
  const { DT } = LAB;
  const X = LAB.ETHER;
  // turn a set of tensioners to `to` over `secs`, as a player holding the d-pad does
  const crank = (W, js, to, secs, each) => {
    const n = Math.max(1, Math.round(secs / DT));
    for (let i = 0; i < n; i++) {
      for (const j of js) LAB.crankTensioner(j, (to - j.set) / (n - i));
      if (each) each(i);
      LAB.step(W);
    }
  };
  const near = (a, b, tol) => Math.abs(a - b) <= tol * Math.abs(b);
  const f2 = (v) => v.toFixed(2);
  const every = (st) => (i) => i % 12 === 0 && st.check();

  /* ── Mass ── */
  {
    const W = scene("strain-hammer");
    const { head, yoke, trip, arm } = W.parts;
    run(W, 1);
    const st = watch(W);
    const p0 = W.work.player;
    crank(W, [yoke], 1, 2, every(st));
    crank(W, [yoke], 1, 1.5, every(st)); // keep treading at the top while the head grows heavy
    const ratio = head.m / head.m0;
    const law = Math.exp(X.k.M * head.e.M * 1);
    const work = W.work.player - p0;
    const lift = (head.m - head.m0) * LAB.G0 * head.y;
    bar("strain hammer: the yoke at full stretch makes the head 8× heavier (within 5%), exactly exp(k·n·σ)", near(ratio, 8, 0.05) && near(ratio, law, 0.01), `×${f2(ratio)} (law ×${f2(law)})`);
    const stores = head.bank + arm.bank; // the arm holds the yoke, so it takes the mirror strain and stores it too
    bar("strain hammer: the treadle's work is the strain it stores (head and arm) plus the heavier head's lift, within 1%", near(work, stores + lift, 0.01), `${work.toFixed(0)} J vs ${(stores + lift).toFixed(0)} J`);
    const blow = (W2, h) => {
      const t = W2.parts.trip;
      LAB.removeJoint(W2, t);
      let ke = 0;
      run(W2, 1.5, (i) => {
        const a = W2.parts.arm;
        ke = Math.max(ke, 0.5 * h.m * (h.vx * h.vx + h.vy * h.vy) + 0.5 * a.m * (a.vx * a.vx + a.vy * a.vy) + 0.5 * a.I * a.w * a.w);
        if (W2 === W) every(st)(i);
      });
      return ke;
    };
    const heavy = blow(W, head);
    const W2 = scene("strain-hammer", { infuse: 0 });
    run(W2, 1);
    const plain = blow(W2, W2.parts.head);
    bar("strain hammer: the blow lands ≥ 5× harder than the plain head's", heavy >= 5 * plain, `${heavy.toFixed(0)} J vs ${plain.toFixed(0)} J`);
    bar("strain hammer: the plain yoke takes the mirror and shows nothing (the arm's mass unchanged)", arm.m === arm.m0);
    bar("strain hammer: the ledger balances", st.ledgerOk);
    energyBar("strain hammer", st);
  }
  {
    const W = scene("airship");
    const { hull, struts, winds, gondola } = W.parts;
    run(W, 1);
    const st = watch(W);
    const y0 = hull.y;
    run(W, 2, every(st));
    const sank = hull.y - y0;
    crank(W, winds, -1, 2, every(st));
    crank(W, winds, -1, 1, every(st));
    const mass = hull.m + struts.reduce((a, s) => a + s.m, 0) + gondola.m;
    const sr = struts.map((s) => [s.m / s.m0, Math.exp(X.k.M * s.e.M * s.strain)]);
    const air = LAB.AIR.rho * (hull.V + struts.reduce((a, s) => a + s.V, 0) + gondola.V);
    const y1 = hull.y;
    run(W, 8, every(st));
    const rose = hull.y - y1;
    crank(W, [winds[1]], -0.5, 1, every(st));
    run(W, 3, every(st));
    const tilt = (hull.a * 180) / Math.PI;
    crank(W, winds, 0, 1, every(st));
    const y2 = hull.y;
    run(W, 4, every(st));
    bar("tensegrity airship: unsqueezed it stays on the ground", Math.abs(sank) < 0.05, `${f2(sank)} m`);
    bar("tensegrity airship: squeezed, the struts weigh about 1/20 (exactly exp(k·n·σ)) and the ship weighs less than the air it displaces", sr.every(([r, l]) => near(r, l, 0.02) && r < 0.07) && mass < air, `struts ×${sr[0][0].toFixed(3)} (law ×${sr[0][1].toFixed(3)}), ${mass.toFixed(0)} kg vs ${air.toFixed(0)} kg of air`);
    bar("tensegrity airship: it climbs with its gondola (≥ 10 m in 8 s)", rose >= 10 && gondola.y > 10, `+${f2(rose)} m`);
    bar("tensegrity airship: easing one cable tilts it (≥ 5°)", Math.abs(tilt) >= 5, `${f2(tilt)}°`);
    bar("tensegrity airship: eased, it sinks", hull.y < y2 - 2, `${f2(hull.y - y2)} m`);
    bar("tensegrity airship: the ledger balances", st.ledgerOk);
    energyBar("tensegrity airship", st, 0.01);
  }
  {
    const W = scene("weight-lamp");
    const { open, collar } = W.parts;
    run(W, 3);
    const st = watch(W);
    run(W, 2, every(st));
    const want = (L, f) => (L.bob.fM - 1) * L.bob.m0 * LAB.G0 * f;
    const r = open.bob.y - open.target.y;
    const fOpen = X.lineR0 ** 2 / (X.lineR0 ** 2 + r * r);
    const fCol = Math.exp(-r / X.lineChannelLen);
    bar("weight lamp: the block under the beam is pressed by the bob's extra weight × the field fraction, within 1%", near(-open.target.lfy, want(open, fOpen), 0.01), `${(-open.target.lfy).toFixed(0)} N vs ${want(open, fOpen).toFixed(0)} N`);
    bar("weight lamp: the lamp is pulled back just as hard (equal and opposite)", Math.abs(open.target.lfy + open.bob.lfy) < 1e-6 && Math.abs(collar.target.lfy + collar.bob.lfy) < 1e-6);
    bar("weight lamp: a lodestone collar narrows the beam and carries it: ≥ 10× the open lamp's press at 5.6 m", -collar.target.lfy >= 10 * -open.target.lfy && near(-collar.target.lfy, want(collar, fCol), 0.01), `${(-collar.target.lfy).toFixed(0)} N vs ${(-open.target.lfy).toFixed(0)} N`);
    const was = want(open, fOpen);
    bar("weight lamp: it projects what the bob shows now: ease the cage and the press is gone", (() => {
      crank(W, [open.strain], 0, 1);
      run(W, 1);
      return Math.abs(open.target.lfy) < 0.01 * was;
    })(), `${(-open.target.lfy).toFixed(1)} N`);
    energyBar("weight lamp", st);
  }
  {
    const W = scene("rail");
    const { bob, far, open, stones } = W.parts;
    run(W, 3);
    const entry = bob.y - stones[0].y;
    const full = (bob.fM - 1) * bob.m0 * LAB.G0;
    const atEntry = full * (X.lineR0 ** 2 / (X.lineR0 ** 2 + entry * entry));
    bar("lodestone rail: carried round the corner and 16 m along, the far block feels ≥ 85% of what entered the rail", -far.lfy >= 0.85 * atEntry, `${(-far.lfy).toFixed(0)} N of ${atEntry.toFixed(0)} N`);
    bar("lodestone rail: a block the same distance away in the open feels nothing (no line, no effect)", Math.abs(open.lfy) < 0.01 * atEntry, `${open.lfy.toFixed(1)} N`);
  }
  {
    const climb = (wound) => {
      const W = scene("heavy-coat");
      const { plates, straps } = W.parts;
      const v = W.vessel;
      run(W, 1);
      const st = watch(W);
      if (wound) crank(W, straps, -1, 1.5, every(st));
      const y0 = v.chassis.y,
        m0 = W.work.motor;
      run(W, 25, (i) => {
        LAB.driveVessel(W, v, v.chassis.x < 31 ? 0.6 : 0, v.chassis.x >= 31);
        every(st)(i);
      });
      const out = { W, st, up: v.chassis.y - y0, motor: W.work.motor - m0, plates, straps };
      return out;
    };
    const bare = climb(false),
      coat = climb(true);
    bar("heavy-coat: with the plates unwound the vessel cannot take the hill (it stalls under half way up, < 4 m of 8)", bare.up < 4, `${f2(bare.up)} m`);
    bar("heavy-coat: wound at the foot, the plates lose 94% of their weight and the vessel climbs the 8 m hill", coat.up >= 7.5 && coat.plates.every((p) => p.m / p.m0 < 0.07), `${f2(coat.up)} m`);
    const W = coat.W;
    const bank = coat.plates.reduce((a, p) => a + p.bank, 0);
    // the weight is billed from the ground under each plate (how far it could fall), not from the foot of the hill
    const lift = coat.plates.reduce((a, p) => a + p.m0 * (1 - p.fM) * LAB.G0 * LAB.fallHeight(W, p), 0);
    const hill = coat.plates.reduce((a, p) => a + p.m0 * (1 - p.fM) * LAB.G0 * (p.y - LAB.fallHeight(W, p)), 0);
    const l0 = W.work.land;
    const p0 = W.work.player;
    crank(W, coat.straps, 0, 1.5, every(coat.st));
    crank(W, coat.straps, 0, 1, every(coat.st)); // the porter keeps hold of the crank while the weight comes back
    const back = -(W.work.player - p0);
    // (the crank pays any shortfall as it turns, so the net it gets back is the store less the lift)
    bar("heavy-coat: eased at the top, the weight comes back for the price of its height above the hill under it, paid out of the winding (the crank gets back the rest, within 3%)", coat.plates.every((p) => near(p.m / p.m0, 1, 0.01)) && near(back, bank - lift, 0.03), `back ${back.toFixed(0)} J of ${bank.toFixed(0)} J stored, ${lift.toFixed(0)} J for the height above the ground`);
    // the hill itself is not billed: the land carries that share, and the audit counts it (a hill is a battery)
    bar("heavy-coat: the climb the plates did not pay for is the land's share, counted to the joule (within 2%)", near(W.work.land - l0, hill, 0.02) && hill > 50000, `the land carried ${((W.work.land - l0) / 1000).toFixed(1)} kJ (the hill is ${(hill / 1000).toFixed(1)} kJ of weight)`);
    bar("heavy-coat: the ledger balances", coat.st.ledgerOk);
    energyBar("heavy-coat", coat.st, 0.01);
  }

  /* ── Charge ── */
  {
    const W = scene("tension-pile");
    const { strings, frame, windlass, lamp } = W.parts;
    run(W, 1);
    const st = watch(W);
    crank(W, [windlass], 1, 1, every(st));
    run(W, 1, every(st));
    const qs = strings.qb[0] + strings.qb[1],
      qf = frame.qb[0] + frame.qb[1];
    bar("tension pile: one crank, two terminals: the strings go positive and the squeezed frame as negative (the mirror, within 1%)", qs > 0 && qf < 0 && near(-qf, qs, 0.01), `${qs.toExponential(2)} C, ${qf.toExponential(2)} C`);
    const moved = Math.abs(strings.qf[0] + strings.qf[1]);
    // (the pile is an island: it settles at one voltage, and what its wired faces can hold keeps the rest back)
    bar("tension pile: the charge crosses the lamp (≥ 65% of the strings' charge moved through it to the frame)", moved >= 0.65 * qs, `${moved.toExponential(2)} of ${qs.toExponential(2)} C`);
    crank(W, [windlass], 0, 0.5, every(st));
    run(W, 1, every(st));
    const left = Math.abs(strings.qf[0] + strings.qf[1]);
    bar("tension pile: released, the charge comes back through the lamp (the free charge returns to ≤ 5%)", left <= 0.05 * moved, `${left.toExponential(2)} C left`);
    bar("tension pile: the ledger balances", st.ledgerOk);
    energyBar("tension pile", st);
  }
  {
    const W = scene("strain-battery");
    const { bar: rod, clamp, lamp } = W.parts;
    run(W, 1);
    const st = watch(W);
    crank(W, [clamp], 1, 1, every(st));
    run(W, 1, every(st));
    const v0 = LAB.voltage(rod, 0) - LAB.voltage(rod, 1);
    bar("strain battery: bent, the stretched face goes positive and the squeezed face negative", rod.qb[0] > 0 && rod.qb[1] < 0 && v0 > 1000, `${v0.toFixed(0)} V`);
    run(W, 60, every(st));
    const v1 = LAB.voltage(rod, 0) - LAB.voltage(rod, 1);
    bar("strain battery: clamped and glazed with base, it holds ≥ 90% of its voltage for 60 s (every infusion leaks)", v1 >= 0.9 * v0, `${((100 * v1) / v0).toFixed(1)}%`);
    const stored = rod.qb.reduce((a, q, f) => a + Math.pow(rod.qf[f] + q, 2) / (2 * LAB.capOf(rod)), 0);
    const e0 = lamp.lampE || 0,
      h0 = W.loss.heat;
    LAB.wireFaces(W, lamp, 1, rod, 1);
    run(W, 1, every(st));
    const lit = (lamp.lampE || 0) - e0 + (W.loss.heat - h0) * 0; // the lamp's own share
    bar("strain battery: wired to the lamp, it lights it with what the bend stored (≥ 85% of it through the filament; the wires take the rest)", lit >= 0.85 * stored && LAB.voltage(rod, 0) - LAB.voltage(rod, 1) < 0.01 * v0, `${lit.toFixed(3)} J of ${stored.toFixed(3)} J`);
    bar("strain battery: the ledger balances", st.ledgerOk);
    energyBar("strain battery", st);
  }

  /* ── Space ── */
  {
    const W = scene("roomy-chest");
    const { chest, hoops } = W.parts;
    run(W, 1);
    const st = watch(W);
    const stones = chest.contents.reduce((a, o) => a + o.m, 0);
    const plainFits = Math.floor((chest.vol0 * chest.spec.container) / chest.contents[0].vol0); // by volume, in 3D
    bar("roomy chest: three hoops in tension make the inside 3× the outside (within 3%)", near(chest.room, 3, 0.03), `×${f2(chest.room)}`);
    bar(`roomy chest: it holds 10 stones where ${plainFits} would fill it plain, and they keep their weight`, chest.contents.length === 10 && plainFits < 10 && near(chest.m, chest.m0 + stones, 1e-9), `${chest.m.toFixed(1)} kg`);
    LAB.removeJoint(W, hoops[0]);
    LAB.removeJoint(W, hoops[1]);
    run(W, 2, every(st));
    bar("roomy chest: one hoop is enough (two cut, the room and everything in it holds)", near(chest.room, 3, 0.03) && chest.contents.length === 10);
    LAB.removeJoint(W, hoops[2]);
    run(W, 2, every(st));
    const crushed = W.events.filter((e) => e.type === "crushed").length;
    bar(`roomy chest: cut the last and the room shrinks to its outline, crushing what does not fit (${10 - plainFits} stones)`, near(chest.room, 1, 0.01) && chest.contents.length === plainFits && crushed === 10 - plainFits, `${chest.contents.length} left, ${crushed} crushed`);
    bar("roomy chest: the crushed stones' infusion goes to the ambient (the ledger balances)", st.ledgerOk);
    // hoops go on before infusing: heat shakes an infusion loose
    const keep = (tempC) => {
      const W2 = LAB.makeWorld({ tempC, land: { height: () => 0 } });
      const b = LAB.addBody(W2, LAB.PARTS.chest, 0, 0.46);
      b.e.S = 300;
      b.temp = tempC;
      run(W2, 20);
      return b.e.S / 300;
    };
    const hot = keep(300),
      cold = keep(0);
    bar("roomy chest: hot (hot-shrinking a hoop) shakes the infusion loose: at 300 °C it keeps ≤ 85% after 20 s, cold ≥ 95%", hot <= 0.85 && cold >= 0.95, `hot ${(hot * 100).toFixed(0)}%, cold ${(cold * 100).toFixed(0)}%`);
  }
  {
    const W = scene("skip-bow");
    const { courier, bow, draw } = W.parts;
    run(W, 1);
    const st = watch(W);
    const x0 = courier.x,
      l0 = W.loss.slide,
      p0 = W.work.player;
    crank(W, [draw], 1, 0.3, every(st));
    run(W, 6, every(st));
    bar("skip bow: drawn, the courier slides across the 6 m ravine without pushing the ground", courier.x - x0 > 8.5 && courier.y > -2.5, `+${f2(courier.x - x0)} m, lands at ${f2(courier.y)} m`);
    bar("skip bow: the slide drains the draw and stops when it is spent (under 5% of the draw left, the courier at rest)", draw.set < 0.05 && Math.hypot(courier.vx, courier.vy, courier.vz) < 0.05, `set ${draw.set.toFixed(3)}`);
    bar("skip bow: the distance came out of the draw (slide losses ≤ the drawing work)", W.loss.slide - l0 <= W.work.player - p0, `${(W.loss.slide - l0).toFixed(0)} J of ${(W.work.player - p0).toFixed(0)} J`);
    bar("skip bow: the ledger balances", st.ledgerOk);
    energyBar("skip bow", st, 0.01);
  }
  {
    const W = scene("windbreak");
    const { plain, bent } = W.parts;
    run(W, 2);
    const at = (p) => LAB.windAt(W, p.flag.x, p.flag.y) / W.wind;
    const a = at(plain),
      b = at(bent);
    crank(W, [bent.j], -1, 1.5);
    run(W, 1);
    const c = at(bent);
    bar("bent-frame windbreak: a plain lattice lets ≥ 85% of the gale through", a >= 0.85, `${(a * 100).toFixed(0)}%`);
    bar("bent-frame windbreak: bent with its windward face squeezed, the air slides over: ≤ 20% reaches the flag", b <= 0.2, `${(b * 100).toFixed(0)}%`);
    bar("bent-frame windbreak: bent the wrong way, it funnels the wind (≥ 120%)", c >= 1.2, `${(c * 100).toFixed(0)}%`);
  }
  {
    const W = scene("hum-pump");
    const { tuned, off } = W.parts;
    run(W, 1);
    const st = watch(W);
    W.sing = true;
    const E = (t) => 1000 * LAB.G0 * t.area * (t.floor * t.level + 0.5 * t.level * t.level);
    const e0 = E(tuned.to) + E(tuned.from),
      s0 = W.work.sound;
    run(W, 20, every(st));
    W.sing = false;
    const gained = E(tuned.to) + E(tuned.from) - e0;
    bar("hum pump: sung at its note, the bladder pumps ≥ 30× what the off-note reed moves", tuned.moved >= 30 * (off.moved || 1e-12) && tuned.moved > 0.01, `${(tuned.moved * 1000).toFixed(1)} L vs ${((off.moved || 0) * 1000).toFixed(2)} L`);
    bar("hum pump: the water's lift is paid by the song (gained ≤ half the sound put in, one reed of two)", gained > 0 && gained <= 0.5 * (W.work.sound - s0) + 1, `${gained.toFixed(0)} J of ${(W.work.sound - s0).toFixed(0)} J`);
    energyBar("hum pump", st, 0.01);
  }
  {
    const W = scene("heat-rod");
    const { rods } = W.parts;
    const h0 = LAB.heatContent(W),
      f0 = W.work.forge,
      a0 = W.loss.air;
    run(W, 30);
    const [thr, bare, base] = rods.map((r) => r.plate.heatGained || 0);
    bar("heat rod: acid-washed, the Space-infused rod pipes ≥ 1000× the heat the base-sealed one lets through", thr >= 1000 * Math.max(base, 1e-3), `${(thr / 1000).toFixed(0)} kJ vs ${(base / 1000).toFixed(3)} kJ`);
    const side = rods.map((r) => r.rod.sideLoss || 0);
    bar("heat rod: threaded through lodestones it loses ≤ 5% of what the bare rod loses to the air", side[0] <= 0.05 * side[1], `${side[0].toFixed(0)} J vs ${side[1].toFixed(0)} J`);
    const out = W.work.forge - f0,
      kept = LAB.heatContent(W) - h0 + (W.loss.air - a0);
    bar("heat rod: it moves heat and makes none (the forge's heat = what the parts gained + what the air took, within 0.1%)", near(kept, out, 0.001), `${(out / 1e6).toFixed(3)} MJ vs ${(kept / 1e6).toFixed(3)} MJ`);
  }

  /* ── Time ── */
  {
    const W = scene("press-cellar");
    const { jar, frame, screw } = W.parts;
    run(W, 1);
    const st = watch(W);
    crank(W, [screw], -1, 1.5, every(st));
    run(W, 0.5, every(st));
    const a0 = jar.age,
      f0 = frame.age,
      t0 = W.t;
    run(W, 2, every(st));
    const rj = (jar.age - a0) / (W.t - t0),
      rf = (frame.age - f0) / (W.t - t0);
    bar("press-cellar: one crank, two products: the squeezed jar ages at a tenth of the pace", near(rj, 0.1, 0.03), `×${rj.toFixed(4)}`);
    bar("quick-cask: the frame, stretched by the same squeeze (the mirror), ages ten times faster", near(rf, 10, 0.05), `×${rf.toFixed(3)}`);
    bar("press-cellar: both rates are exactly exp(k·n·σ) of their own infusion and strain (within 1%)", near(jar.rate, Math.exp(X.k.T * jar.e.T * jar.strain), 0.01) && near(frame.rate, Math.exp(X.k.T * frame.e.T * frame.strain), 0.01));
    bar("press-cellar: the ledger balances", st.ledgerOk);
    energyBar("press-cellar", st);
  }
  {
    const W = scene("memory-lantern");
    const { pane, vice, lamp } = W.parts;
    run(W, 2);
    const pattern = [1, 0, 1, 1, 0, 0, 1, 0, 1, 1, 1, 0];
    const rec = [];
    for (const v of pattern) {
      lamp.on = !!v;
      run(W, 0.5, () => rec.push(v));
    }
    lamp.on = false;
    run(W, 2);
    const stored = pane.store.reduce((a, q) => a + q.E, 0);
    bar("memory lantern: clamped (clock ×0.05), it keeps ≥ 95% of what it saw and shows none of it yet", stored >= 0.95 * pane.lightIn && (pane.lightOut || 0) === 0 && pane.rate < 0.06, `${f2(stored)} of ${f2(pane.lightIn)} J, rate ${pane.rate.toFixed(3)}`);
    crank(W, [vice], 0, 0.2);
    const out = [];
    run(W, 3, () => out.push(pane.glow > 0 ? 1 : 0));
    // the replay is the recording played at the new clock: compressed by the ratio of the rates
    const on = out.indexOf(1),
      off = out.lastIndexOf(1);
    const span = (off - on + 1) * DT;
    const recSpan = (rec.lastIndexOf(1) - rec.indexOf(1) + 1) * DT;
    const k = (off - on + 1) / (rec.lastIndexOf(1) - rec.indexOf(1) + 1);
    let match = 0,
      n = 0;
    for (let i = rec.indexOf(1); i <= rec.lastIndexOf(1); i++) {
      const j = on + Math.round((i - rec.indexOf(1)) * k);
      if (j >= out.length) break;
      n++;
      if (out[j] === rec[i]) match++;
    }
    bar("memory lantern: loosened, it replays what it saw in order (≥ 85% of the blink pattern matches, played fast)", match / n >= 0.85, `${((100 * match) / n).toFixed(0)}% over ${n} samples, ${recSpan.toFixed(1)} s played in ${span.toFixed(2)} s`);
    bar("memory lantern: playback is the light stored, minus leakage (out ≥ 95% of in, never more)", pane.lightOut >= 0.95 * pane.lightIn && pane.lightOut <= pane.lightIn + 1e-9, `${f2(pane.lightOut)} of ${f2(pane.lightIn)} J`);
  }
  {
    const W = scene("slow-clock");
    const { plain, slow } = W.parts;
    run(W, 0.5);
    crank(W, [slow.j], -0.5, 1);
    run(W, 2);
    const per = (b) => {
      const c = [];
      let l = b.vx;
      return {
        tick() {
          if (l > 0 && b.vx <= 0) c.push(W.t);
          l = b.vx;
        },
        get: () => (c[c.length - 1] - c[1]) / (c.length - 2),
      };
    };
    const a = per(plain.bob),
      b = per(slow.bob);
    let rsum = 0,
      rn = 0,
      lo = Infinity,
      hi = 0;
    run(W, 40, (i) => {
      a.tick();
      b.tick();
      rsum += slow.bob.rate;
      rn++;
      if (i > 40 / DT - 3 / DT) {
        lo = Math.min(lo, slow.bob.rate);
        hi = Math.max(hi, slow.bob.rate);
      }
    });
    const want = 1 / (rsum / rn);
    const ratio = b.get() / a.get();
    bar("slow-glass clock: squeezed, it swings slow by exactly its clock rate (period ratio = 1/rate, within 3%)", near(ratio, want, 0.03) && ratio > 1.8, `${ratio.toFixed(3)} vs ${want.toFixed(3)}`);
    bar("slow-glass clock: the rate is steady through a swing (the clamp carries the load): varies < 0.1% over the last swing", hi - lo < 0.001 * hi, `${lo.toFixed(5)} … ${hi.toFixed(5)}`);
  }

  /* ── Doors ── */
  {
    const res = [1, -1].map((open) => {
      const W = scene("acid-sluice", { open });
      const { plate, bat } = W.parts;
      run(W, 30);
      return { heat: plate.heatGained || 0, dV: LAB.voltage(bat, 0) - LAB.voltage(bat, 1), q: Math.abs(bat.qb[0]) };
    });
    bar("acid sluice: dosed with acid the valve passes ≥ 1000× the heat it passes dosed with base", res[0].heat >= 1000 * Math.max(res[1].heat, 1e-3), `${(res[0].heat / 1000).toFixed(1)} kJ vs ${(res[1].heat / 1000).toFixed(4)} kJ`);
    bar("acid sluice: acid lets the battery run down through the lamp; base holds it (≥ 90% of its voltage)", Math.abs(res[0].dV) < 0.05 * Math.abs(res[1].dV) && Math.abs(res[1].dV) > 1000, `open ${res[0].dV.toFixed(0)} V, shut ${res[1].dV.toFixed(0)} V`);
  }

  /* ── conversion (shared rules) ── */
  {
    const W = LAB.makeWorld({ land: { height: () => 0 } });
    const cr = LAB.addBody(W, LAB.PARTS.crystalC, 0, 0.3);
    const part = LAB.addBody(W, LAB.PARTS.block, 0.52, 0.4);
    LAB.addJoint(W, "weld", cr, part, 0.12, 0.3);
    part.e.M = 50;
    const st = watch(W);
    cr.strainSet = 1;
    run(W, 1, every(st));
    const total = part.e.M + part.e.C;
    bar("conversion (shared rules): Charge shed into Mass-laid matter turns its Mass into Charge, one for one", part.e.M < 50 && part.e.C > 50 - part.e.M && W.events.some((e) => e.type === "convert" && e.name === "Live rock"), `M ${part.e.M}, C ${part.e.C}`);
    bar("conversion: no unit made or lost (the ledger balances once conversion is counted)", st.ledgerOk, `${total} units in the part`);
  }
};
