/* Contraptions lab — the etherion layer (ENGINE F5), on top of the rigid bodies.
   Five laws, as the Atlas proposes them (provisional; every rate is in data.js):
   1. Ledger: units are integers, only ever moved between bodies, crystals and the ambient. Every rise in the world's
      energy that an etherion effect causes is paid for in units, at LAB.ETHER.joulesPerUnit.
   2. Stretch and squeeze: a crystal in tension sheds units into what it touches or is joined to; squeezed, it draws
      them back. Infused matter shows its element by its own strain: tension more, compression less, none at rest.
   3. Downhill: infusion flows from more to less across joints (rope insulates).
   4. Lines: no action at a distance without a field line. Crystals reach only what they touch or are joined to;
      charge acts in the open as 1/r² (physics.js).
   5. Doors: heat shakes infusions loose (leak doubles every 10 °C); acid and base are not in this round. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const ELS = LAB.ELEMENTS;
  const X = LAB.ETHER;

  LAB.ledger = function (W) {
    const t = { M: W.ambient.M, C: W.ambient.C, S: W.ambient.S, T: W.ambient.T };
    for (const b of W.bodies) {
      for (const el of ELS) t[el] += b.e[el];
      if (b.crystal) t[b.crystal.el] += b.crystal.store;
    }
    return t;
  };

  function neighbours(W, b) {
    const ids = new Set();
    const out = [];
    for (const j of W.joints) {
      if (!LAB.JOINTS[j.kind].diffuse) continue; // a rope insulates: no line through it
      const o = j.A === b ? j.B : j.B === b ? j.A : null;
      if (o && !ids.has(o.id)) {
        ids.add(o.id);
        out.push(o);
      }
    }
    const t = W.touching.get(b.id);
    if (t)
      for (const o of W.bodies)
        if (t.has(o.id) && !ids.has(o.id)) {
          ids.add(o.id);
          out.push(o);
        }
    return out.filter((o) => !o.crystal && !o.fixed).sort((a, c) => a.id - c.id);
  }
  LAB.neighbours = neighbours;

  /* the energy a property change would add to the world, with everything else held */
  function energyOf(W, b, m, I, V, rate, q) {
    const gg = LAB.gravityAt(W, b.x, b.y);
    let E = 0.5 * m * (b.vx * b.vx + b.vy * b.vy) + 0.5 * I * b.w * b.w;
    E += (m - (W.air ? LAB.AIR.rho * V : 0)) * gg * rate * rate * b.y;
    if (q !== 0)
      for (const o of W.bodies) {
        if (o === b || o.q === 0) continue;
        const d = Math.hypot(o.x - b.x, o.y - b.y);
        if (d < X.coulombRange && d > 0.05) E += (X.coulomb * q * o.q) / d;
      }
    return E;
  }

  // pay for a rise of dE joules out of b's own infusion of el; false if it cannot
  function pay(W, b, el, dE) {
    if (dE <= 0) {
      W.work.ether += dE;
      return true;
    }
    const need = b.acc["pay" + el] + dE / X.joulesPerUnit;
    const whole = Math.ceil(need - 1e-12);
    if (whole > b.e[el]) return false;
    b.e[el] -= whole;
    W.ambient[el] += whole;
    b.acc["pay" + el] = need - whole; // ≤ 0: the part of a unit already paid ahead
    W.work.ether += dE;
    W.paid += dE; // the energy billed (units are withdrawn whole, ahead of it)
    return true;
  }

  function moveToward(cur, target, maxLog) {
    const lc = Math.log(cur),
      lt = Math.log(target);
    const d = Math.max(-maxLog, Math.min(maxLog, lt - lc));
    return Math.exp(lc + d);
  }

  LAB.etherStep = function (W, dt, excess) {
    if (W.paid === undefined) W.paid = 0;
    for (const b of W.bodies) for (const el of ELS) if (b.acc["pay" + el] === undefined) b.acc["pay" + el] = 0;
    // an energy rise the rigid bodies cannot account for, in a step after a size change, is the growth pushing its
    // neighbours: bill it to whoever changed
    if (excess > 1e-6) {
      const ch = W.bodies.filter((b) => b.changed);
      let left = excess;
      for (const b of ch) {
        const share = excess / ch.length;
        if (pay(W, b, b.changed, share)) left -= share;
      }
      if (left > 1e-6) W.unexplained += left;
    }
    for (const b of W.bodies) b.changed = false;
    // strain, low-passed
    const a = Math.min(1, dt / X.strainSmoothing);
    for (const b of W.bodies) {
      const target = Math.max(-1, Math.min(1, (b.strainRaw || 0) + b.strainSet));
      b.strain += (target - b.strain) * a;
    }
    if (!W.ether) return;
    // Law 2 at the crystals
    for (const c of W.bodies) {
      if (!c.crystal) continue;
      const el = c.crystal.el;
      const sg = c.strain;
      if (Math.abs(sg) < X.shedThreshold) {
        c.acc.shed = 0;
        continue;
      }
      const nb = neighbours(W, c);
      if (!nb.length) continue;
      c.acc.shed += X.shedRate * Math.abs(sg) * dt * c.rate;
      let n = Math.floor(c.acc.shed);
      c.acc.shed -= n;
      // round robin from where this crystal left off, so every neighbour gets its share
      let k = (c.acc.next || 0) % nb.length;
      if (sg > 0) {
        n = Math.min(n, c.crystal.store);
        for (; n > 0; n--, k++) {
          nb[k % nb.length].e[el]++;
          c.crystal.store--;
        }
        c.acc.next = k;
      } else {
        let guard = n * nb.length + nb.length;
        for (; n > 0 && guard > 0; k++, guard--) {
          const o = nb[k % nb.length];
          if (o.e[el] > 0) {
            o.e[el]--;
            c.crystal.store++;
            n--;
          }
        }
        c.acc.next = k;
      }
    }
    // Law 3 across joints
    for (const j of W.joints) {
      const A = j.A,
        B = j.B;
      if (!B || A.crystal || B.crystal || A.fixed || B.fixed) continue;
      const D = X.diffusion * LAB.JOINTS[j.kind].diffuse;
      if (!D) continue;
      if (!j.acc) j.acc = { M: 0, C: 0, S: 0, T: 0 };
      for (const el of ELS) {
        j.acc[el] += D * (A.e[el] - B.e[el]) * 0.5 * dt;
        const n = Math.trunc(j.acc[el]);
        if (!n) continue;
        const mv = n > 0 ? Math.min(n, A.e[el]) : -Math.min(-n, B.e[el]);
        A.e[el] -= mv;
        B.e[el] += mv;
        j.acc[el] -= n;
      }
    }
    // Law 5: leaks, faster when warm, on the body's own clock
    const heat = Math.pow(2, (W.tempC - X.leakRefC) / X.leakDoubleC);
    for (const b of W.bodies) {
      if (b.crystal) continue;
      for (const el of ELS) {
        if (!b.e[el]) {
          b.acc[el] = 0;
          continue;
        }
        b.acc[el] += b.e[el] * X.leak[el] * heat * b.rate * dt;
        const n = Math.min(b.e[el], Math.floor(b.acc[el]));
        if (n > 0) {
          b.e[el] -= n;
          W.ambient[el] += n;
          b.acc[el] -= n;
        }
      }
    }
    // the response: properties follow infusion × strain, paid for as they rise
    for (const b of W.bodies) {
      if (b.crystal || b.fixed) continue;
      const sg = b.strain;
      const want = {
        M: clampEl("M", Math.exp(X.k.M * b.e.M * sg)),
        S: clampEl("S", Math.exp(X.k.S * b.e.S * sg)),
        T: clampEl("T", Math.exp(X.k.T * b.e.T * sg)),
      };
      // Mass
      if (Math.abs(Math.log(want.M / b.fM)) > 1e-6) {
        const f = moveToward(b.fM, want.M, X.maxRate.M * dt);
        const m = b.m0 * f;
        const I = b.I * (m / b.m);
        const dE = energyOf(W, b, m, I, b.V, b.rate, b.q) - energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
        if (pay(W, b, "M", dE)) {
          b.fM = f;
          LAB.massProps(b);
          b.wake = true;
        }
      }
      // Space: size, inertia and volume (and so buoyancy); neighbours pushed aside are billed next step
      if (Math.abs(Math.log(want.S / b.s)) > 1e-6) {
        const s = moveToward(b.s, want.S, X.maxRate.S * dt);
        const k = s / b.s;
        const I = b.I * k * k,
          V = b.V * k * k * k;
        const dE = energyOf(W, b, b.m, I, V, b.rate, b.q) - energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
        if (pay(W, b, "S", dE)) {
          b.s = s;
          LAB.massProps(b);
          b.wake = true;
          b.changed = "S";
        }
      }
      // Time: the clock rate
      if (Math.abs(Math.log(want.T / b.rate)) > 1e-6) {
        const r = moveToward(b.rate, want.T, X.maxRate.T * dt);
        const dE = energyOf(W, b, b.m, b.I, b.V, r, b.q) - energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
        if (pay(W, b, "T", dE)) {
          b.rate = r;
          b.wake = true;
        }
      }
      // Charge: linear and signed (tension positive)
      const qWant = X.k.C * b.e.C * sg;
      if (Math.abs(qWant - b.q) > 1e-12) {
        const step = X.maxRate.C * dt;
        const q = b.q + Math.max(-step, Math.min(step, qWant - b.q));
        const dE = energyOf(W, b, b.m, b.I, b.V, b.rate, q) - energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
        if (pay(W, b, "C", dE)) {
          b.q = q;
          b.wake = true;
        }
      }
    }
  };
  function clampEl(el, v) {
    const c = X.clamp[el];
    return Math.max(c[0], Math.min(c[1], v));
  }
})(typeof window !== "undefined" ? window : globalThis);
