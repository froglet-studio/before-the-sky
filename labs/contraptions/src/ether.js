/* Contraptions lab — the etherion layer (ENGINE F5), on top of the rigid bodies. Round 2: the whole of the five laws.
   (The Atlas keeps the laws' text; every rate here is provisional data in data.js.)

   1. Ledger. Units are integers, only ever moved: between bodies, crystals, a container's contents and the ambient.
      Every strain has a mirror: a tensioner (clamp, hoop, yoke, windlass, bow-string) puts the same force into the part
      it holds, so the holder takes the opposite strain, scaled by how much each can bear (an infused holder shows it).
   2. Stretch and squeeze. A part has two faces. Tension shows more of its element, compression less; bending stretches
      one face and squeezes the other. Straining stores elastic energy (the crank's work); that store pays for every rise
      the infusion shows and takes back every fall. Holding is free; changing the world drains the strain.
   3. Downhill (fields.js and below): a space gradient carries things toward the squeezed face; current flows + to −;
      infusion diffuses across joints; heat drives infusion to the cold side.
   4. Lines (fields.js): a voltage across a part projects what it shows along the field; lodestones confine it.
   5. Doors: acid opens, base shuts; heat shakes infusions loose. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const ELS = LAB.ELEMENTS;
  const X = LAB.ETHER;
  const SHR = g.ETHERION; // the shared rules (labs/shared/etherion.js): take and hold per material
  const MAT = LAB.MATERIALS;

  const storeOf = (c, el) => (c.el === "O" || c.el === el ? c.store : 0);
  LAB.ledger = function (W) {
    const t = { M: W.ambient.M, C: W.ambient.C, S: W.ambient.S, T: W.ambient.T };
    const add = (b) => {
      for (const el of ELS) t[el] += b.e[el];
      if (b.crystal) for (const el of ELS) t[el] += storeOf(b.crystal, el);
      for (const o of b.contents || []) add(o);
    };
    for (const b of W.bodies) add(b);
    return t;
  };

  /* ── doors ── */
  // a part's door for an element: 2^(open × bits) if it carries that element, else neutral
  LAB.door = (b, el) => (b.e[el] > 0 ? Math.pow(2, b.open * X.doorBits) : 1);

  function neighbours(W, b) {
    const ids = new Set();
    const out = [];
    for (const j of W.joints) {
      if (!LAB.JOINTS[j.kind].diffuse) continue; // a rope or a wire insulates infusion: no line through it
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
    return out.filter((o) => !o.crystal && !o.spec.wash).sort((a, c) => a.id - c.id);
  }
  LAB.neighbours = neighbours;

  /* The hand's grip is a force, not a setting (a rule since 14 Dec 2026). How far it strains a part is that force over
     the stress at which the part reads fully strained, across the section the hand works: stretch and squeeze work the
     part's smallest cross-section; a bend is a lever over its length (1.5 F L / (w t²)), so a long thin bar bends in
     the hand and a block does not. A crystal is cut to answer the hand. Returns 0 … 1. */
  LAB.handShare = function (b, bend) {
    if (b.crystal) return 1;
    const d = (b.shape === "circle" ? [2 * b.r, 2 * b.r, 2 * b.r] : [2 * b.hw, 2 * b.hh, 2 * b.hd]).sort((p, q) => p - q);
    const st = MAT[b.mat].strength;
    const s = bend ? (1.5 * X.handGrip * d[2]) / (st * d[1] * d[0] * d[0]) : X.handGrip / (st * d[0] * d[1]);
    return Math.min(1, s);
  };

  /* Where the cost of weight is counted from (a rule since 14 Dec 2026): the part's lowest point above the ground
     under it, "how far could this fall". On the ground a change of weight is free; what the true height would have
     billed beyond that is the land's to carry (W.work.land, signed), so the energy audit still closes. */
  function fallHeight(W, b) {
    const e = LAB.extent(b);
    let low = e[0];
    if (b.shape !== "circle") {
      const a = LAB.axes(b);
      low = Math.abs(a[0][1]) * e[0] + Math.abs(a[1][1]) * e[1] + Math.abs(a[2][1]) * e[2];
    }
    const g = LAB.landH(W.land, b.x, b.z);
    return Math.max(0, b.y - low - (g > -1000 ? g : 0)); // a world with no land counts from zero
  }
  LAB.fallHeight = fallHeight;
  /** seconds for half of a part's infusion of el to fade, as it stands now (its stuff, its heat, its wash, its clock) */
  LAB.halfLife = function (W, b, el = "M") {
    const heat = Math.min(X.leakHeatMax, Math.pow(2, (b.temp - X.leakRefC) / X.leakDoubleC));
    return Math.log(2) / (X.leak[el] * heat * Math.pow(2, b.open * X.leakDoor) * SHR.holdOf(b.mat) * b.rate);
  };
  function landShare(W, b, m0, V0, r0, m1, V1, r1) {
    if (b.fixed) return; // a fixed part has no energy of its own to audit
    const gg = LAB.gravityAt(W, b.x, b.y);
    const air = W.air ? LAB.AIR.rho : 0;
    W.work.land += ((m1 - air * V1) * r1 * r1 - (m0 - air * V0) * r0 * r0) * gg * (b.y - fallHeight(W, b));
  }

  /* ── elastic store ── */
  // K: joules of elastic energy at σ = ±1 (strength × volume × elastic), or the part's own figure
  LAB.stiffness = (b) => b.spec.K ?? MAT[b.mat].strength * b.vol0 * X.elastic;
  const sectionOf = (b) => {
    const t = 2 * Math.min(b.hw || b.r, b.hh || b.r);
    return { axial: MAT[b.mat].strength * t * b.depth, bend: MAT[b.mat].strength * b.depth * t * t };
  };
  /** the strains every tensioner puts on every part: { body id → [axial, bend] } (strongest wins: hoops in parallel) */
  function applied(W) {
    const out = new Map();
    const put = (b, mode, v) => {
      if (!b) return;
      let a = out.get(b.id);
      if (!a) out.set(b.id, (a = [0, 0]));
      const k = mode === "bend" ? 1 : 0;
      if (Math.abs(v) > Math.abs(a[k])) a[k] = v;
    };
    for (const j of W.joints) {
      if (j.kind !== "tension" && j.kind !== "bend") continue;
      if (!j.set) continue;
      put(j.A, j.kind, j.set);
      if (j.B) {
        const sa = sectionOf(j.A)[j.kind === "bend" ? "bend" : "axial"],
          sb = sectionOf(j.B)[j.kind === "bend" ? "bend" : "axial"];
        put(j.B, j.kind, Math.max(-1, Math.min(1, (-j.set * sa) / sb)));
      }
    }
    return out;
  }
  LAB.applied = applied;
  /** turn a tensioner's crank: change its set by d (the bars and the page call this) */
  LAB.crankTensioner = function (j, d) {
    j.set = Math.max(-j.setMax, Math.min(j.setMax, j.set + d));
    j.turning = true; // a crank being turned keeps its part's store full (the cranker pays); a locked one is spent
    j.A.wake = true;
    if (j.B) j.B.wake = true;
  };

  /* ── paying (Law 2's budget) ── */
  // the energy a property change would add to the world, with everything else held
  function energyOf(W, b, m, I, V, rate, q) {
    if (b.fixed) return 0;
    const gg = LAB.gravityAt(W, b.x, b.y);
    let E = 0.5 * m * (b.vx * b.vx + b.vy * b.vy + b.vz * b.vz) + (I / b.I) * LAB.rotKE(b); // inertia scales as one
    E += (m - (W.air ? LAB.AIR.rho * V : 0)) * gg * rate * rate * fallHeight(W, b);
    if (q !== 0)
      for (const o of W.bodies) {
        if (o === b || o.q === 0) continue;
        const d = Math.hypot(o.x - b.x, o.y - b.y, o.z - b.z);
        if (d < X.coulombRange && d > 0.05) E += (X.coulomb * q * o.q) / d;
      }
    return E;
  }
  LAB.energyOf = energyOf;

  /** pay for a rise of dE joules: the part's elastic store first (its strain pays), then its own infusion of el at the
      exchange rate. A fall pays back into the store if the part is held strained, or is released. false if it cannot. */
  function pay(W, b, el, dE) {
    if (dE <= 0) {
      if (b.Uapplied > 0) b.bank -= dE;
      else W.work.ether += dE;
      return true;
    }
    const fromBank = Math.min(b.bank, dE);
    const rest = dE - fromBank;
    if (rest > 0 && b.turning) {
      W.work.player += rest; // a crank being turned pays as it goes
    } else if (rest > 0) {
      if (el === "O") return false;
      const need = b.acc["pay" + el] + rest / X.joulesPerUnit;
      const whole = Math.ceil(need - 1e-12);
      if (whole > b.e[el]) return false;
      b.e[el] -= whole;
      W.ambient[el] += whole;
      if (whole > 0) {
        b.billed = (b.billed || 0) + whole; // seen by the page: units this part has spent paying for its own rises
        b.billT = W.t;
        b.billEl = el;
      }
      b.acc["pay" + el] = need - whole; // ≤ 0: the part of a unit already paid ahead
      W.paid += rest; // the energy billed in units (withdrawn whole, ahead of it)
      W.work.ether += rest;
    }
    b.bank -= fromBank;
    return true;
  }
  LAB.pay = pay;

  function moveToward(cur, target, maxLog) {
    const lc = Math.log(cur),
      lt = Math.log(target);
    const d = Math.max(-maxLog, Math.min(maxLog, lt - lc));
    return Math.exp(lc + d);
  }
  function clampEl(el, v) {
    const c = X.clamp[el];
    return Math.max(c[0], Math.min(c[1], v));
  }
  /** what a part shows on each face: factors for M, S, T and the bound charge per face */
  function shown(b, sa, sb) {
    const sp = Math.max(-1.5, Math.min(1.5, sa + sb)),
      sm = Math.max(-1.5, Math.min(1.5, sa - sb));
    const tk = (el) => SHR.takeOf(b.mat, el); // what the material takes of each element (shared rules)
    const f = (el, s) => clampEl(el, Math.exp(X.k[el] * tk(el) * b.e[el] * s));
    return {
      sp,
      sm,
      M: [f("M", sp), f("M", sm)],
      S: [f("S", sp), f("S", sm)],
      T: [f("T", sp), f("T", sm)],
      C: [X.k.C * tk("C") * (b.e.C / 2) * sp, X.k.C * tk("C") * (b.e.C / 2) * sm],
    };
  }
  LAB.take = (b, el) => SHR.takeOf(b.mat, el);
  LAB.shown = shown;
  // every part holds charge alike, but a fitting (a lamp, a switch) is small: wiring one in hardly shares the charge out
  const capOf = (b) => X.cap * b.s * (b.spec.capX ?? 1);
  LAB.capOf = capOf;

  /* conversion (shared rules, ETHERION.convert): a unit of el brought into a part holding another element turns some of
     that into el, one for one. W.conv keeps the net change per element, so the Ledger checks every element exactly */
  function convertAt(W, o, el) {
    const SH = g.ETHERION;
    if (!SH.allowConversion) return;
    if (!W.conv) W.conv = { M: 0, C: 0, S: 0, T: 0 };
    for (const h of ELS) {
      if (h === el || !o.e[h]) continue;
      const r = SH.react(el, h).convert;
      if (!r) continue;
      o.acc["cv" + h] = (o.acc["cv" + h] || 0) + r.rate;
      const n = SH.convertUnits(o.e, h, el, o.acc["cv" + h]);
      o.acc["cv" + h] -= Math.floor(o.acc["cv" + h]);
      if (n) {
        W.conv[h] -= n;
        W.conv[el] += n;
        W.events.push({ t: W.t, type: "convert", body: o.id, from: h, to: el, n, name: r.name });
      }
    }
  }
  LAB.convertAt = convertAt;

  LAB.etherStep = function (W, dt, excess) {
    etherStep(W, dt, excess);
    for (const j of W.joints) j.turning = false;
    for (const b of W.bodies) b.turning = false;
  };
  function etherStep(W, dt, excess) {
    if (W.paid === undefined) W.paid = 0;
    for (const b of W.bodies) {
      for (const el of ELS) if (b.acc["pay" + el] === undefined) b.acc["pay" + el] = 0;
      if (b.Uapplied === undefined) b.Uapplied = 0;
    }
    // an energy rise the rigid bodies cannot account for, in a step after a size change, is the growth pushing its
    // neighbours: bill it to whoever changed (or whoever projected the change onto them)
    if (excess > 1e-6) {
      const ch = W.bodies.filter((b) => b.changed);
      let left = excess;
      for (const b of ch) {
        const share = excess / ch.length;
        if (pay(W, b.payer || b, b.changed, share)) left -= share;
      }
      if (left > 1e-6) W.unexplained += left;
    }
    for (const b of W.bodies) {
      b.changed = false;
      b.payer = null;
    }

    // Law 2's budget: tensioners. The crank's work goes into the strained parts' elastic stores; easing it gives back
    // what is still stored. A store spent below what its strain holds lets the strain ease (the world drained it).
    const ap = applied(W);
    for (const b of W.bodies) {
      const a = ap.get(b.id) || [0, 0];
      const K = LAB.stiffness(b);
      let U = 0.5 * K * (a[0] * a[0] + a[1] * a[1]);
      const dU = U - b.Uapplied;
      if (dU > 0) {
        W.work.player += dU;
        b.bank += dU;
      } else if (dU < 0) {
        const r = Math.min(b.bank, -dU);
        b.bank -= r;
        W.work.player -= r;
      }
      const turning = W.joints.some((j) => j.turning && j.A === b);
      b.turning = turning;
      if (turning && U > 1e-9 && b.bank < U) {
        W.work.player += U - b.bank;
        b.bank = U;
      }
      if (U > 1e-9 && b.bank < U - 1e-9) {
        const f = Math.sqrt(Math.max(0, b.bank) / U);
        a[0] *= f;
        a[1] *= f;
        for (const j of W.joints) if (j.A === b && (j.kind === "tension" || j.kind === "bend")) j.set *= f; // spent
        U = b.bank;
      }
      if (U <= 1e-9 && b.bank > 0 && !(ap.get(b.id) || [0, 0]).some((v) => v)) {
        W.loss.heat += b.bank; // a store with nothing holding it strained is let go as heat
        b.bank = 0;
      }
      b.Uapplied = U;
      b.ta = a[0];
      b.tb = a[1];
    }

    // a part held in a tensioner reads the tensioner's strain alone: the clamp carries the load around it, so a hung
    // or swinging part shows what its clamp is set to (a clock keeps its rate through the swing)
    const clamped = new Set(W.joints.filter((j) => j.kind === "tension" || j.kind === "bend").map((j) => j.A));
    // strain, low-passed: the load's, plus the tensioners', plus the hand's
    const lp = Math.min(1, dt / X.strainSmoothing);
    for (const b of W.bodies) {
      // a container's room is set by what holds it (its hoops), not by the load of what it carries
      // (and a part in the hand's grip reads the grip alone: pressed hard onto a block, a stretched crystal still sheds)
      const own = b.spec.container || clamped.has(b);
      const loadA = own ? 0 : b.gripped ? b.strainSet : Math.max(-1, Math.min(1, (b.strainRaw || 0) + b.strainSet));
      const loadB = own ? 0 : b.gripped ? b.bendSet || 0 : Math.max(-1, Math.min(1, (b.bendRaw || 0) + (b.bendSet || 0)));
      b.strain += (loadA + b.ta - b.strain) * lp;
      b.bend += (loadB + b.tb - b.bend) * lp;
      b.age += b.rate * dt;
    }
    if (!W.ether) return;

    // Law 2 at the crystals: stretched they shed into what they touch or are joined to, squeezed they draw back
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
      let k = (c.acc.next || 0) % nb.length;
      if (el === "O") {
        // omni: one of each element at a time, the balanced ground state
        n = Math.floor(n / 4);
        if (sg > 0)
          for (n = Math.min(n, c.crystal.store); n > 0; n--, k++) {
            for (const e of ELS) nb[k % nb.length].e[e]++;
            c.crystal.store--;
          }
        else
          for (let guard = n * nb.length + nb.length; n > 0 && guard > 0; k++, guard--) {
            const o = nb[k % nb.length];
            if (ELS.every((e) => o.e[e] > 0)) {
              for (const e of ELS) o.e[e]--;
              c.crystal.store++;
              n--;
            }
          }
        c.acc.next = k;
        continue;
      }
      if (sg > 0) {
        n = Math.min(n, c.crystal.store);
        for (; n > 0; n--, k++) {
          const o = nb[k % nb.length];
          o.e[el]++;
          c.crystal.store--;
          convertAt(W, o, el);
        }
      } else {
        for (let guard = n * nb.length + nb.length; n > 0 && guard > 0; k++, guard--) {
          const o = nb[k % nb.length];
          if (o.e[el] > 0) {
            o.e[el]--;
            c.crystal.store++;
            n--;
          }
        }
      }
      c.acc.next = k;
    }
    // Law 3 across joints: infusion flows from more to less, through the Mass door of each side (diffusivity)
    for (const j of W.joints) {
      const A = j.A,
        B = j.B;
      if (!B || A.crystal || B.crystal || A.spec.lodestone || B.spec.lodestone) continue; // lodestones take no infusion
      const D = X.diffusion * LAB.JOINTS[j.kind].diffuse;
      if (!D) continue;
      if (!j.acc) j.acc = { M: 0, C: 0, S: 0, T: 0 };
      const door = Math.sqrt(LAB.door(A, "M") * LAB.door(B, "M"));
      for (const el of ELS) {
        j.acc[el] += D * door * (A.e[el] - B.e[el]) * 0.5 * dt;
        const n = Math.trunc(j.acc[el]);
        if (!n) continue;
        const mv = n > 0 ? Math.min(n, A.e[el]) : -Math.min(-n, B.e[el]);
        A.e[el] -= mv;
        B.e[el] += mv;
        j.acc[el] -= n;
      }
    }
    // (LAB.halfLife gives the same rate as a time, for the page)
    // Law 5: every infusion leaks, faster when the part is warm (heat is noise) and when acid opens it; on its own clock
    for (const b of W.bodies) {
      if (b.crystal) continue;
      const heat = Math.min(X.leakHeatMax, Math.pow(2, (b.temp - X.leakRefC) / X.leakDoubleC));
      const door = Math.pow(2, b.open * X.leakDoor);
      for (const el of ELS) {
        if (!b.e[el]) {
          b.acc[el] = 0;
          continue;
        }
        b.acc[el] += b.e[el] * Math.min(50, X.leak[el] * heat * door * SHR.holdOf(b.mat)) * b.rate * dt;
        const n = Math.min(b.e[el], Math.floor(b.acc[el]));
        if (n > 0) {
          b.e[el] -= n;
          W.ambient[el] += n;
          b.acc[el] -= n;
          b.faded = (b.faded || 0) + n; // seen by the page: units that have faded out of this part
          b.fadeEl = el;
        }
      }
    }

    // the response: each face shows infusion × its strain; the part shows their mean, and their difference is its
    // gradient (Downhill's engine: "every etherion machine starts as a bow"). Each change is paid as it happens.
    for (const b of W.bodies) {
      if (b.crystal) continue;
      const sh = shown(b, b.strain, b.bend);
      b.faces = sh;
      b.gS = Math.log(sh.S[0] / sh.S[1]);
      // the gradient a tensioner bent in on purpose (a bow, a frame): the one that slides a part (load bending is noise)
      const sa = shown(b, b.strain, b.tb || 0);
      b.gSa = Math.log(sa.S[0] / sa.S[1]);
      b.gT = Math.log(sh.T[0] / sh.T[1]);
      b.gM = Math.log(sh.M[0] / sh.M[1]);
      const want = {
        M: (sh.M[0] + sh.M[1]) / 2,
        S: (sh.S[0] + sh.S[1]) / 2,
        T: clampEl("T", ((sh.T[0] + sh.T[1]) / 2) * b.ext.T),
      };
      // Mass
      if (Math.abs(Math.log(want.M / b.fM)) > 1e-6) {
        const f = moveToward(b.fM, want.M, X.maxRate.M * dt);
        const old = { fM: b.fM, m: b.m, I: b.I };
        b.fM = f;
        LAB.massProps(b);
        const dE = energyOf(W, b, b.m, b.I, b.V, b.rate, b.q) - energyOf(W, b, old.m, old.I, b.V, b.rate, b.q);
        if (pay(W, b, "M", dE)) {
          landShare(W, b, old.m, b.V, b.rate, b.m, b.V, b.rate);
          b.wake = true;
        } else {
          b.fM = old.fM;
          LAB.massProps(b);
        }
      }
      // Space. A container shows it inside (its room); anything else in its outline (size, inertia, volume, buoyancy)
      if (b.spec.container) {
        const room = Math.pow((sh.S[0] + sh.S[1]) / 2, 3);
        b.room = room; // the room is paid when it crushes (the work is the contents'): see fields.js
      } else {
        const sw = clampEl("S", want.S * b.ext.S);
        if (Math.abs(Math.log(sw / b.s)) > 1e-6) {
          const s = moveToward(b.s, sw, X.maxRate.S * dt);
          const k = s / b.s;
          const I = b.I * k * k,
            V = b.V * k * k * k;
          const dE = energyOf(W, b, b.m, I, V, b.rate, b.q) - energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
          if (pay(W, b.extPayer && b.ext.S !== 1 ? b.extPayer : b, "S", dE)) {
            landShare(W, b, b.m, b.V, b.rate, b.m, V, b.rate);
            b.s = s;
            LAB.massProps(b);
            b.wake = true;
            b.changed = "S";
            if (b.extPayer && b.ext.S !== 1) b.payer = b.extPayer;
          }
        }
      }
      // Time: the clock rate
      if (Math.abs(Math.log(want.T / b.rate)) > 1e-6) {
        const r = moveToward(b.rate, want.T, X.maxRate.T * dt);
        const dE = energyOf(W, b, b.m, b.I, b.V, r, b.q) - energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
        if (pay(W, b.extPayer && b.ext.T !== 1 ? b.extPayer : b, "T", dE)) {
          landShare(W, b, b.m, b.V, b.rate, b.m, b.V, r);
          b.rate = r;
          b.wake = true;
        }
      }
      // Charge: signed and linear, bound to each face (+ stretched, − squeezed); the circuit sees it (fields.js)
      for (let f = 0; f < 2; f++) {
        const want = sh.C[f] + (f === 0 ? b.extC || 0 : 0);
        const cur = b.qb[f];
        if (Math.abs(want - cur) < 1e-12) continue;
        const step = X.maxRate.C * dt;
        const nq = cur + Math.max(-step, Math.min(step, want - cur));
        const C = capOf(b);
        const qtot = b.q + (nq - cur);
        const dE =
          (Math.pow(b.qf[f] + nq, 2) - Math.pow(b.qf[f] + cur, 2)) / (2 * C) +
          energyOf(W, b, b.m, b.I, b.V, b.rate, qtot) -
          energyOf(W, b, b.m, b.I, b.V, b.rate, b.q);
        if (pay(W, b, "C", dE)) {
          b.qb[f] = nq;
          b.q = qtot;
          b.wake = true;
        }
      }
    }
  }
})(typeof window !== "undefined" ? window : globalThis);
