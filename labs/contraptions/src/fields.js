/* Contraptions lab — the fields (round 2): what the five laws do between parts, not inside one.
   Lines (a voltage across a part projects what it shows; lodestones confine it into a channel or carry it on a rail),
   Downhill (a space gradient carries a part toward its squeezed face; a bent lattice turns the wind; current flows + to −;
   heat flows hot to cold and drives infusion to the cold side), Doors (acid opens, base shuts: each element's door is
   its own flow — Mass diffusion, Charge conduction, Space heat conduction, Time fluidity), Rhythm (a tuned reed shakes
   what it is joined to; a space bladder in a pipe pumps), light kept in slowed glass, and the room inside a container.
   Every rate is in data.js. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const X = LAB.ETHER;
  const ELS = LAB.ELEMENTS;
  const MAT = LAB.MATERIALS;
  const METALS = new Set(["copper", "metal", "steel", "lead", "lodestone"]);

  /* ── geometry helpers ── */
  const tall = (b) => b.shape === "box" && b.hh > b.hw;
  // world normal of a part's + face (local +y, or local +x on a tall part)
  function faceNormal(b) {
    const c = Math.cos(b.a),
      s = Math.sin(b.a);
    return tall(b) ? [c, s] : [-s, c];
  }
  LAB.faceNormal = faceNormal;
  // which face a world point on b is nearer: 0 the + face, 1 the − face
  function faceAt(b, x, y) {
    const n = faceNormal(b);
    return (x - b.x) * n[0] + (y - b.y) * n[1] >= 0 ? 0 : 1;
  }
  LAB.faceAt = faceAt;
  const islandOf = (W, b) => {
    const seen = new Set([b]);
    const st = [b];
    let planted = false;
    while (st.length) {
      const a = st.pop();
      for (const j of W.joints) {
        if (j.mech === "none") continue;
        if (j.A !== a && j.B !== a) continue;
        const o = j.A === a ? j.B : j.A;
        if (!o) {
          planted = true;
          continue;
        }
        if (o.fixed) planted = true;
        if (!seen.has(o)) {
          seen.add(o);
          st.push(o);
        }
      }
    }
    return { bodies: [...seen], planted };
  };
  LAB.islandOf = islandOf;
  const joinedTo = (W, b, pred) =>
    W.joints.filter((j) => j.A === b || j.B === b).map((j) => (j.A === b ? j.B : j.A)).filter((o) => o && pred(o));

  /* ── circuits ── */
  const V = (b, f) => (b.qf[f] + b.qb[f]) / LAB.capOf(b);
  LAB.voltage = V;
  function circuitLinks(W) {
    const links = [];
    for (const j of W.joints) {
      const c = LAB.JOINTS[j.kind].conduct || 0;
      if (!c || !j.B) continue;
      if (j.kind !== "wire" && !(METALS.has(j.A.mat) && METALS.has(j.B.mat))) continue;
      const [pa, pb] = LAB.jointPoints(j);
      links.push({ a: j.A, fa: faceAt(j.A, pa[0], pa[1]), b: j.B, fb: faceAt(j.B, pb[0], pb[1]), G: X.gWire * c, kind: "joint" });
    }
    for (const b of W.bodies) {
      if (b.spec.lamp) links.push({ a: b, fa: 0, b, fb: 1, G: 1 / X.lampR, kind: "lamp" });
      else if (b.spec.conductor) {
        // a conductor carries current face to face; infused with Charge, its door decides (closed unless acid opens it)
        const door = b.e.C > 0 ? Math.pow(2, (b.open - 1) * X.chargeDoorBits) : 1;
        links.push({ a: b, fa: 0, b, fb: 1, G: X.gConductor * door, kind: "conductor" });
      }
    }
    return links;
  }
  // the network, solved implicitly (backward Euler) a few times a step: wires and filaments are far faster than a step,
  // and an implicit solve both stays stable and splits the energy lost between them in proportion to G·ΔV²
  function circuitStep(W, dt) {
    const links = circuitLinks(W);
    for (const b of W.bodies) b.lightP = 0;
    if (!links.length) return;
    const idx = new Map();
    const nodes = [];
    const node = (b, f) => {
      const k = b.id * 2 + f;
      if (!idx.has(k)) {
        idx.set(k, nodes.length);
        nodes.push({ b, f });
      }
      return idx.get(k);
    };
    for (const L of links) {
      L.i = node(L.a, L.fa);
      L.j = node(L.b, L.fb);
    }
    const n = nodes.length;
    const sub = 4,
      h = dt / sub;
    for (let k = 0; k < sub; k++) {
      const A = Array.from({ length: n }, () => new Float64Array(n));
      const rhs = new Float64Array(n);
      const C = nodes.map(({ b }) => LAB.capOf(b));
      const E0 = nodes.reduce((a, { b, f }) => a + faceE(b, f), 0);
      nodes.forEach(({ b, f }, i) => {
        A[i][i] = C[i] / h;
        rhs[i] = (C[i] / h) * V(b, f);
      });
      for (const L of links) {
        if (L.i === L.j) continue;
        A[L.i][L.i] += L.G;
        A[L.j][L.j] += L.G;
        A[L.i][L.j] -= L.G;
        A[L.j][L.i] -= L.G;
      }
      const Vn = solve(A, rhs);
      nodes.forEach(({ b, f }, i) => {
        const q = C[i] * Vn[i] - b.qb[f];
        b.q += q - b.qf[f];
        b.qf[f] = q;
      });
      const E1 = nodes.reduce((a, { b, f }) => a + faceE(b, f), 0);
      const lost = Math.max(0, E0 - E1);
      let tot = 0;
      for (const L of links) tot += (L.w = L.i === L.j ? 0 : L.G * Math.pow(Vn[L.i] - Vn[L.j], 2));
      for (const L of links) {
        const e = tot > 0 ? (lost * L.w) / tot : 0;
        L.I = L.G * (Vn[L.i] - Vn[L.j]);
        if (L.kind === "lamp") {
          L.a.lightP += (e * X.lampLight) / dt;
          W.loss.light += e * X.lampLight;
          W.loss.heat += e * (1 - X.lampLight);
          L.a.lampE = (L.a.lampE || 0) + e;
        } else W.loss.heat += e;
        if (Math.abs(L.I) > 1e-9) {
          L.a.wake = true;
          L.b.wake = true;
        }
      }
    }
  }
  function solve(A, b) {
    const n = b.length;
    for (let c = 0; c < n; c++) {
      let p = c;
      for (let r = c + 1; r < n; r++) if (Math.abs(A[r][c]) > Math.abs(A[p][c])) p = r;
      [A[c], A[p]] = [A[p], A[c]];
      [b[c], b[p]] = [b[p], b[c]];
      for (let r = c + 1; r < n; r++) {
        const f = A[r][c] / A[c][c];
        if (!f) continue;
        for (let k = c; k < n; k++) A[r][k] -= f * A[c][k];
        b[r] -= f * b[c];
      }
    }
    const x = new Float64Array(n);
    for (let r = n - 1; r >= 0; r--) {
      let s = b[r];
      for (let k = r + 1; k < n; k++) s -= A[r][k] * x[k];
      x[r] = s / A[r][r];
    }
    return x;
  }
  const faceE = (b, f) => Math.pow(b.qf[f] + b.qb[f], 2) / (2 * LAB.capOf(b));

  /* ── Lines: projection along a field ── */
  function project(W) {
    W.beams = [];
    W.projectors = [];
    for (const b of W.bodies) {
      b.ext.S = 1;
      b.ext.T = 1;
      b.extC = 0;
      b.extPayer = null;
    }
    if (!W.ether) return;
    for (const p of W.bodies) {
      if (p.crystal || !p.faces) continue;
      const dV = V(p, 0) - V(p, 1);
      if (Math.abs(dV) < 1) continue;
      const shows = {
        M: (p.fM - 1) * p.m0,
        S: p.s - 1,
        T: (p.faces.T[0] + p.faces.T[1]) / 2 - 1,
        C: p.qb[0] + p.qb[1],
      };
      if (!ELS.some((el) => Math.abs(shows[el]) > 1e-6)) continue;
      const a = Math.min(1, Math.abs(dV) / X.lineVref);
      const n = faceNormal(p);
      const d = dV > 0 ? [-n[0], -n[1]] : n; // the field runs from the + face out through the − face
      const collar = joinedTo(W, p, (o) => o.spec.lodestone).length > 0;
      const proj = { p, shows, a, F: 0 };
      W.projectors.push(proj);
      trace(W, proj, p.x, p.y, d, a, collar, new Set([p, ...joinedTo(W, p, () => true)]), 0);
    }
  }
  const openFall = (r) => (X.lineR0 * X.lineR0) / (X.lineR0 * X.lineR0 + r * r);
  const chanFall = (r) => Math.exp(-r / X.lineChannelLen);
  function trace(W, proj, x0, y0, d, a, channel, skip, depth) {
    const hits = [];
    let rail = null;
    for (const o of W.bodies) {
      if (skip.has(o)) continue;
      const rx = o.x - x0,
        ry = o.y - y0;
      const r = rx * d[0] + ry * d[1];
      if (r <= 0.05 || r > X.lineRange) continue;
      const lat = Math.abs(rx * d[1] - ry * d[0]);
      const ext = Math.max(...LAB.extent(o));
      const width = channel ? X.lineChannelHalf : Math.tan(X.lineCone) * r;
      if (lat > width + ext) continue;
      if (o.spec.lodestone && depth < 2 && joinedTo(W, o, (q) => q.spec.lodestone).length) {
        if (!rail || r < rail.r) rail = { o, r };
        continue;
      }
      hits.push({ o, r });
    }
    const fall = channel ? chanFall : openFall;
    const end = rail ? rail.r : X.lineRange;
    for (const { o, r } of hits) if (r < end) apply(W, proj, o, a * fall(r), d);
    W.beams.push({ x0, y0, x1: x0 + d[0] * Math.min(end, 30), y1: y0 + d[1] * Math.min(end, 30), a, channel, el: mainEl(proj) });
    if (rail) {
      // a rail: the field rides the chain of lodestones to its far end, losing only exp(−path / railLen)
      const chain = railChain(W, rail.o);
      let path = 0;
      for (let i = 1; i < chain.length; i++) path += Math.hypot(chain[i].x - chain[i - 1].x, chain[i].y - chain[i - 1].y);
      for (let i = 1; i < chain.length; i++) W.beams.push({ x0: chain[i - 1].x, y0: chain[i - 1].y, x1: chain[i].x, y1: chain[i].y, a, channel: true, el: mainEl(proj) });
      const last = chain[chain.length - 1],
        prev = chain[chain.length - 2] || rail.o;
      let ex = last.x - prev.x,
        ey = last.y - prev.y;
      const l = Math.hypot(ex, ey) || 1;
      const a2 = a * fall(rail.r) * Math.exp(-path / X.railLen);
      const sk = new Set([...skip, ...chain]);
      trace(W, proj, last.x, last.y, [ex / l, ey / l], a2, true, sk, depth + 1);
    }
  }
  const mainEl = (proj) => ELS.reduce((best, el) => (Math.abs(proj.shows[el]) * (el === "M" ? 0.01 : el === "C" ? 1e4 : 1) > Math.abs(proj.shows[best] || 0) * (best === "M" ? 0.01 : best === "C" ? 1e4 : 1) ? el : best), "M");
  function railChain(W, start) {
    // walk the joined lodestones from the entry to the end farthest away
    const chain = [start];
    const seen = new Set([start]);
    let cur = start;
    for (;;) {
      const next = joinedTo(W, cur, (q) => q.spec.lodestone && !seen.has(q));
      if (!next.length) break;
      cur = next[0];
      seen.add(cur);
      chain.push(cur);
    }
    return chain;
  }
  function apply(W, proj, o, f, d) {
    if (f < 1e-4) return;
    const p = proj.p;
    const s = proj.shows;
    o.wake = true;
    o.lineF = Math.max(o.lineF || 0, f);
    if (Math.abs(s.M) > 1e-6) {
      // its extra weight lands on the target (it grows heavy and is pinned, whichever way the field runs), and the lamp
      // is pulled back just as hard: equal and opposite, so momentum is kept
      const F = s.M * LAB.gravityAt(W, o.x, o.y) * f;
      o.lfy -= F;
      p.lfy += F;
      proj.F += Math.abs(F);
      p.wake = true;
    }
    if (Math.abs(s.S) > 1e-6) {
      o.ext.S *= 1 + s.S * f;
      o.extPayer = p;
    }
    if (Math.abs(s.T) > 1e-6) {
      o.ext.T *= 1 + s.T * f;
      o.extPayer = p;
    }
    if (Math.abs(s.C) > 1e-12) o.extC += s.C * f;
  }

  /* ── Downhill in Space: the slide, and the wind turned ── */
  function slide(W) {
    for (const b of W.bodies) {
      if (b.crystal || b.spec.porous || b.spec.container || !b.faces) continue;
      const gS = b.gSa || 0;
      if (Math.abs(gS) < X.slideMin) continue;
      const isl = islandOf(W, b);
      if (isl.planted) continue; // bolted down: the land takes it (nothing slides)
      const n = faceNormal(b);
      const dir = gS > 0 ? [-n[0], -n[1]] : n; // toward the squeezed face
      const v = X.slideK * Math.abs(gS);
      const dx = dir[0] * v * LAB.DT,
        dy = dir[1] * v * LAB.DT;
      let m = 0,
        dPE = 0;
      for (const o of isl.bodies) {
        if (o.fixed) continue;
        m += o.m;
        dPE += (o.m - (W.air ? LAB.AIR.rho * o.V : 0)) * LAB.gravityAt(W, o.x, o.y) * o.rate * o.rate * dy;
      }
      const cost = X.slideCost * m * Math.hypot(dx, dy);
      if (!LAB.pay(W, b, "S", cost + dPE)) continue;
      W.loss.slide += cost;
      for (const o of isl.bodies) {
        if (o.fixed) continue;
        o.x += dx;
        o.y += dy;
        o.wake = true;
      }
      b.sliding = v;
    }
  }
  function turnWind(W) {
    if (!W.wind) return;
    const wd = Math.sign(W.wind);
    for (const b of W.bodies) {
      if (!b.spec.porous) continue;
      const n = faceNormal(b);
      // which face meets the wind: the one whose normal points upwind
      const plusWindward = n[0] * -wd > 0;
      const G = plusWindward ? -(b.gS || 0) : b.gS || 0; // ln(s_lee / s_windward): > 0 when the windward face is squeezed
      b.windBlock = Math.max(-0.5, Math.min(0.95, 1 - b.spec.porous + X.windTurn * G));
    }
  }

  /* ── Doors: washes ── */
  function wash(W) {
    for (const p of W.bodies) {
      if (!p.spec.wash) continue;
      const t = W.touching.get(p.id);
      if (!t) continue;
      for (const o of W.bodies) if (t.has(o.id) && !o.spec.wash) o.open = p.spec.wash;
    }
  }

  /* ── Rhythm: reeds, resonance, the hum pump ── */
  const resonance = (f, f0) => {
    const x = f / f0,
      Q = X.resonanceQ;
    return 1 / (Q * Math.sqrt(Math.pow(1 - x * x, 2) + Math.pow(x / Q, 2)));
  };
  LAB.resonance = resonance;
  function rhythm(W, dt) {
    for (const b of W.bodies) b.osc = null;
    for (const r of W.bodies) {
      if (!r.spec.pitch) continue;
      let P = 0;
      if (W.sing && (W.sing === true || W.sing.has?.(r.id))) P += X.singPower;
      const u = W.wind ? Math.abs(LAB.windAt(W, r.x, r.y)) : 0;
      P += X.windReed * u * u * u;
      r.soundP = P;
      if (P <= 0) continue;
      W.work.sound += P * dt;
      const out = joinedTo(W, r, (o) => !o.spec.pitch);
      let used = 0;
      for (const o of out) {
        const R = resonance(r.spec.pitch, o.spec.f0 || X.f0);
        o.osc = { f: r.spec.pitch, A: Math.min(1, Math.sqrt(P / X.soundRef) * R), eta: Math.min(0.9, R * R), P: P / out.length };
        o.wake = true;
      }
      r.soundUsed = used;
    }
    // pumps: a space bladder swells and shrinks with the strain; check valves make each cycle push water one way
    let spent = 0;
    for (const pump of W.pumps || []) {
      const b = pump.bladder;
      pump.flow = 0;
      if (!b.osc || !b.e.S) continue;
      const sp = Math.exp(X.k.S * b.e.S * b.osc.A),
        sm = Math.exp(-X.k.S * b.e.S * b.osc.A);
      const swept = b.area0 * b.depth * (sp * sp * sp - sm * sm * sm);
      const head = Math.max(0.05, pump.to.floor + pump.to.level - (pump.from.floor + pump.from.level));
      const rho = 1000,
        gg = LAB.gravityAt(W, b.x, b.y);
      const byPower = (b.osc.eta * b.osc.P) / (rho * gg * head);
      let Q = Math.min(swept * b.osc.f, byPower);
      let dV = Math.min(Q * dt, pump.from.level * pump.from.area);
      pump.from.level -= dV / pump.from.area;
      pump.to.level += dV / pump.to.area;
      pump.flow = dV / dt;
      pump.moved = (pump.moved || 0) + dV;
      spent += b.osc.P * dt;
    }
    // what the sound did not lift is heat (the energy bar counts both)
  }
  function waterE(W) {
    let E = 0;
    for (const t of W.tanks || []) E += 1000 * LAB.G0 * W.gScale * t.area * (t.floor * t.level + 0.5 * t.level * t.level);
    return E;
  }

  /* ── light kept in slowed glass ── */
  function light(W, dt) {
    for (const b of W.bodies) if (b.spec.glowW && b.on) b.lightP = b.spec.glowW; // its fuel is outside the lab
    const lamps = W.bodies.filter((b) => b.lightP > 0);
    for (const p of W.bodies) {
      if (!p.spec.pane) continue;
      if (!p.store) p.store = [];
      let inP = 0;
      for (const l of lamps) {
        const r = Math.hypot(l.x - p.x, l.y - p.y);
        inP += l.lightP * Math.min(0.5, (2 * p.hw) / (Math.PI * Math.max(r, 0.1)));
      }
      p.lightIn = (p.lightIn || 0) + inP * dt;
      if (inP > 0) p.store.push({ E: inP * dt, p: 0, t: W.t });
      const heat = Math.pow(2, (p.temp - X.leakRefC) / X.leakDoubleC);
      const keep = Math.exp(-X.paneLeak * heat * dt);
      let out = 0;
      for (const q of p.store) {
        q.p += p.rate * dt;
        q.E *= keep;
      }
      while (p.store.length && p.store[0].p >= X.paneDelay) out += p.store.shift().E;
      p.glow = out / dt;
      p.lightOut = (p.lightOut || 0) + out;
    }
  }

  /* ── heat: conduction (Space's door), the air, forges, and the drift of infusion to the cold side ── */
  const thermal = (b) => LAB.THERMAL[b.mat] || LAB.THERMAL.default;
  function halfG(b) {
    const k = (b.spec.k ?? thermal(b).k) * (b.e.S > 0 ? Math.pow(2, b.open * X.heatDoorBits) : 1);
    const t = 2 * Math.min(b.hw || b.r, b.hh || b.r) * b.s;
    const half = Math.max(b.hw || b.r, b.hh || b.r) * b.s;
    return (k * t * b.depth * b.s) / Math.max(0.05, half);
  }
  function heatStep(W, dt) {
    const links = [];
    for (const j of W.joints) {
      const h = LAB.JOINTS[j.kind].heat || 0;
      if (!h || !j.B) continue;
      links.push([j.A, j.B, h, j]);
    }
    for (const [id, set] of W.touching) {
      const a = W.bodies.find((b) => b.id === id);
      if (!a) continue;
      for (const o of set) {
        if (o <= id) continue;
        const b = W.bodies.find((x) => x.id === o);
        if (b && !W.joints.some((j) => (j.A === a && j.B === b) || (j.A === b && j.B === a))) links.push([a, b, 0.5, null]);
      }
    }
    const C = (b) => thermal(b).cp * b.m;
    const flow = new Map();
    for (const L of links) {
      const [a, b, h] = L;
      const G = h / (1 / halfG(a) + 1 / halfG(b));
      const q = G * (a.temp - b.temp) * dt;
      flow.set(a, (flow.get(a) || 0) - q);
      flow.set(b, (flow.get(b) || 0) + q);
      L.q = q;
    }
    for (const b of W.bodies) {
      const area = 2 * ((b.hw || b.r) * 2 + (b.hh || b.r) * 2) * b.depth * b.s * b.s;
      let side = X.airH * area * (b.temp - W.tempC) * dt;
      if (joinedTo(W, b, (o) => o.spec.lodestone).length && !b.spec.lodestone) side *= X.lodestoneConfine;
      flow.set(b, (flow.get(b) || 0) - side);
      b.sideLoss = (b.sideLoss || 0) + side;
      W.loss.air += side;
    }
    for (const b of W.bodies) {
      const q = flow.get(b) || 0;
      if (b.spec.heat !== undefined) {
        W.work.forge -= q; // a forge is held at its heat: what it gives is the fuel's
        b.temp = b.spec.heat;
        continue;
      }
      b.temp += q / C(b);
      b.heatGained = (b.heatGained || 0) + q;
    }
    // infusion drifts across a warm link to the colder side and stays there (Law 5's thermal gradient)
    for (const L of links) {
      const [a, b] = L;
      const dT = a.temp - b.temp;
      if (Math.abs(dT) < 1 || a.crystal || b.crystal || a.spec.heat !== undefined || b.spec.heat !== undefined) continue;
      const hot = dT > 0 ? a : b,
        cold = dT > 0 ? b : a;
      if (!L[3]) continue;
      const j = L[3];
      if (!j.dacc) j.dacc = { M: 0, C: 0, S: 0, T: 0 };
      for (const el of ELS) {
        if (!hot.e[el]) continue;
        j.dacc[el] += X.thermalDrift * Math.abs(dT) * hot.e[el] * dt;
        const n = Math.min(hot.e[el], Math.floor(j.dacc[el]));
        if (n > 0) {
          hot.e[el] -= n;
          cold.e[el] += n;
          j.dacc[el] -= n;
        }
      }
    }
  }

  /* ── containers: the room inside ── */
  LAB.store = function (W, box, b) {
    if (!box.spec.container || b === box || b.fixed) return false;
    const room = box.area0 * box.spec.container * box.room;
    const used = box.contents.reduce((a, o) => a + o.area0 * o.s * o.s, 0);
    if (used + b.area0 * b.s * b.s > room) return false;
    for (const j of W.joints.slice()) if (j.A === b || j.B === b) LAB.removeJoint(W, j);
    W.bodies = W.bodies.filter((o) => o !== b);
    if (W.grab && W.grab.b === b) W.grab = null;
    box.contents.push(b);
    LAB.massProps(box);
    box.wake = true;
    return true;
  };
  LAB.unstore = function (W, box) {
    const b = box.contents.pop();
    if (!b) return null;
    LAB.massProps(box);
    const n = faceNormal(box);
    b.x = box.x + n[0] * (box.hh + 0.6);
    b.y = box.y + n[1] * (box.hh + 0.6);
    b.vx = box.vx;
    b.vy = box.vy;
    b.w = 0;
    W.bodies.push(b);
    box.wake = true;
    return b;
  };
  function rooms(W) {
    for (const box of W.bodies) {
      if (!box.spec.container || !box.contents.length) continue;
      const room = box.area0 * box.spec.container * box.room;
      let used = box.contents.reduce((a, o) => a + o.area0 * o.s * o.s, 0);
      while (used > room * 1.0001 && box.contents.length) {
        // the room shrinks round what it holds: crushed. What it held is not lost (the Ledger): to the ambient
        const o = box.contents.pop();
        used -= o.area0 * o.s * o.s;
        for (const el of ELS) W.ambient[el] += o.e[el];
        if (o.crystal) for (const el of ELS) W.ambient[el] += o.crystal.el === "O" || o.crystal.el === el ? o.crystal.store : 0;
        const E = LAB.energyOf(W, o, o.m, o.I, o.V, o.rate, 0);
        W.events.push({ t: W.t, type: "crushed", body: o.id, in: box.id });
        LAB.massProps(box);
        void E;
      }
    }
  }

  /* ── the hooks the step calls ── */
  LAB.fieldsPre = function (W) {
    for (const b of W.bodies) b.lineF = 0;
    project(W);
    if (W.ether) slide(W);
    turnWind(W);
  };
  LAB.fieldsPost = function (W, dt) {
    // a field line's work is paid by whoever projects it, shared by how hard each pushed
    const dW = W.work.lines - (W.linesPaid || 0);
    W.linesPaid = W.work.lines;
    if (Math.abs(dW) > 1e-9) {
      const ps = (W.projectors || []).filter((p) => p.F > 0);
      const tot = ps.reduce((a, p) => a + p.F, 0);
      if (tot > 0) for (const p of ps) if (!LAB.pay(W, p.p, "M", (dW * p.F) / tot)) W.unexplained += (dW * p.F) / tot;
    }
    wash(W);
    const wear = W.washWear ?? X.washWear;
    for (const b of W.bodies) if (b.open) b.open = Math.sign(b.open) * Math.max(0, Math.abs(b.open) - wear * dt);
    if (W.ether) {
      circuitStep(W, dt);
      rhythm(W, dt);
      light(W, dt);
      rooms(W);
    }
    heatStep(W, dt);
  };
  LAB.energyExtra = function (W) {
    let E = waterE(W);
    for (const b of W.bodies) {
      E += b.bank || 0;
      if (b.qf[0] || b.qb[0]) E += faceE(b, 0);
      if (b.qf[1] || b.qb[1]) E += faceE(b, 1);
    }
    return E;
  };
  LAB.heatContent = (W) => W.bodies.reduce((a, b) => a + (b.spec.heat === undefined ? thermal(b).cp * b.m * (b.temp - W.tempC) : 0), 0);
})(typeof window !== "undefined" ? window : globalThis);
