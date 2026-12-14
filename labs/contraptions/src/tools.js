/* Contraptions lab — the player's hand (round 3): everything a player can do to the world, as plain functions over the
   sim, so the page and the bars build with the very same moves. The hand is a ray (from the camera, through the
   reticle): it grabs what it points at, holds it out along the ray, turns it, joins it to what it touches, cuts,
   cranks, squeezes and stretches, sings, and makes new parts.  Nothing here touches the DOM. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const V = LAB.vec;
  const T = (LAB.tools = {});

  /* ── parts by shape, material and size (the palette) ── */
  LAB.SHAPES = {
    beam: { name: "Beam", dims: [[1, 0.1, 0.2], [2, 0.15, 0.3], [3.5, 0.18, 0.36]], mats: ["timber", "oak", "ash", "spruce", "cedar", "steel", "metal", "copper", "lead", "glass", "reed", "rock"] },
    plank: { name: "Plank", dims: [[0.6, 0.06, 0.8], [1, 0.1, 1.2], [1.8, 0.12, 2]], mats: ["timber", "oak", "cedar", "steel", "copper", "glass", "felt", "silk", "rock"] },
    block: { name: "Block", dims: [[0.25, 0.25, 0.5], [0.4, 0.4, 0.8], [0.7, 0.7, 1.4]], mats: ["rock", "timber", "metal", "steel", "lead", "copper", "felt", "hide", "glass", "terracotta", "lodestone"] },
    post: { name: "Post", dims: [[0.1, 0.8, 0.2], [0.15, 1.2, 0.3], [0.2, 2.2, 0.4]], mats: ["timber", "oak", "steel", "rock", "copper", "reed"] },
    rod: { name: "Rod", dims: [[0.5, 0.05, 0.1], [1, 0.06, 0.12], [2, 0.07, 0.14]], mats: ["copper", "steel", "metal", "ash", "glass", "reed"] },
    plate: { name: "Plate", dims: [[0.3, 0.05, 0.6], [0.5, 0.06, 1], [0.9, 0.08, 1.8]], mats: ["metal", "steel", "copper", "lead", "glass", "timber"] },
    ball: { name: "Ball", round: true, dims: [[0.25], [0.45], [0.8]], mats: ["hide", "rock", "metal", "lead", "glass", "felt", "timber"] },
  };
  /** the spec of a generic part: a shape in a material at a size (0 small, 1 medium, 2 large) */
  LAB.shapeSpec = function (shape, mat, size = 1) {
    const sh = LAB.SHAPES[shape];
    const d = sh.dims[Math.max(0, Math.min(sh.dims.length - 1, size))];
    const spec = sh.round ? { shape: "circle", r: d[0], mat } : { shape: "box", hw: d[0], hh: d[1], depth: d[2], mat };
    spec.label = `${mat} ${sh.name.toLowerCase()}`;
    if (mat === "lodestone") spec.lodestone = true;
    if (shape === "rod" && (mat === "copper" || mat === "steel" || mat === "metal")) spec.conductor = true;
    if (mat === "reed" && shape === "plank") spec.porous = 0.9;
    return spec;
  };

  /* ── the hand ── */
  T.makeHand = function () {
    return {
      o: [0, 3, 10], // the ray's origin (the eye)
      d: [0, 0, -1], // its direction
      reach: 16,
      hit: null, // what the ray meets: { b (null: the land), t, p, n }
      p: [0, 0, 0], // where the hand is: the hit, or a point out along the ray
      holdDist: 4,
      rot: [0, 0, 0, 1], // the attitude a held part is turned to
      joint: "weld",
      rope: null, // the first end of a rope or wire being strung: { b, p }
      crank: null, // the joint the crank would turn now
    };
  };
  const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);
  /** the point of body b's surface (or inside it) nearest the world point p */
  function closest(b, p) {
    if (b.shape === "circle") {
      const d = [p[0] - b.x, p[1] - b.y, p[2] - b.z];
      const l = Math.hypot(d[0], d[1], d[2]) || 1;
      const r = Math.min(l, b.r * b.s);
      return [b.x + (d[0] / l) * r, b.y + (d[1] / l) * r, b.z + (d[2] / l) * r];
    }
    const l = LAB.toLocal(b, p[0], p[1], p[2]);
    const e = LAB.extent(b);
    return LAB.toWorld(b, Math.max(-e[0], Math.min(e[0], l[0])), Math.max(-e[1], Math.min(e[1], l[1])), Math.max(-e[2], Math.min(e[2], l[2])));
  }
  T.closest = closest;
  const jointMid = (j) => {
    const [pa, pb] = LAB.jointPoints(j);
    return [(pa[0] + pb[0]) / 2, (pa[1] + pb[1]) / 2, (pa[2] + pb[2]) / 2];
  };
  const segDist = (p, a, b) => {
    const ab = [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
    const l2 = ab[0] * ab[0] + ab[1] * ab[1] + ab[2] * ab[2];
    const t = l2 < 1e-12 ? 0 : Math.max(0, Math.min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1] + (p[2] - a[2]) * ab[2]) / l2));
    return dist(p, [a[0] + ab[0] * t, a[1] + ab[1] * t, a[2] + ab[2] * t]);
  };

  /** point the hand: set its ray, find what it meets, and carry what it holds */
  T.aim = function (W, H, o, d) {
    if (o) H.o = o;
    if (d) H.d = d;
    const held = W.grab ? W.grab.b : null;
    H.hit = LAB.raycast(W, H.o, H.d, H.reach, held ? new Set([held]) : null);
    const t = H.hit ? H.hit.t : Math.min(H.reach, 6);
    H.p = [H.o[0] + H.d[0] * t, H.o[1] + H.d[1] * t, H.o[2] + H.d[2] * t];
    if (held) {
      const G = W.grab;
      // held out along the ray, never pushed into the land
      const dd = Math.max(1.2, Math.min(H.reach, H.holdDist));
      G.tx = H.o[0] + H.d[0] * dd;
      G.ty = H.o[1] + H.d[1] * dd;
      G.tz = H.o[2] + H.d[2] * dd;
      const floor = LAB.landH(W.land, G.tx, G.tz) + 0.05;
      if (G.ty < floor) G.ty = floor;
      G.o = H.rot;
    }
    H.crank = T.crankTarget(W, H);
    return H.hit;
  };
  /** the hand's hold on body b at the local point l: as strong as lifting everything rigidly joined to b takes (two and
      a half times its weight), a quarter of that pressing down, and a wrist that turns it with half a metre of arm */
  T.hold = function (W, b, l, p, o) {
    const seen = new Set([b]);
    const q = [b];
    let m = 0;
    while (q.length) {
      const c = q.pop();
      if (!c.fixed) m += c.m;
      for (const j of W.joints) {
        if (j.mech === "rope" || j.mech === "none" || !j.B) continue;
        const n = j.A === c ? j.B : j.B === c ? j.A : null;
        if (n && !seen.has(n)) {
          seen.add(n);
          if (!n.fixed) q.push(n);
        }
      }
    }
    const f = Math.max(4000, 2.5 * 9.81 * Math.max(0.3, W.gScale) * m);
    return { b, l, tx: p[0], ty: p[1], tz: p[2], maxForce: f, press: f / 4, maxTorque: f * 0.5, o };
  };
  T.grab = function (W, H) {
    if (W.grab) return T.drop(W, H);
    const b = H.hit && H.hit.b;
    if (!b || b.fixed) return null;
    W.grab = T.hold(W, b, LAB.toLocal(b, H.hit.p[0], H.hit.p[1], H.hit.p[2]), H.hit.p, b.o.slice());
    H.holdDist = H.hit.t;
    H.rot = b.o.slice();
    b.wake = true;
    return b;
  };
  /** let go; over a container, what was held goes inside if there is room */
  T.drop = function (W, H) {
    if (!W.grab) return null;
    const b = W.grab.b;
    W.grab = null;
    b.wake = true;
    const box = H.hit && H.hit.b && H.hit.b.spec.container ? H.hit.b : null;
    if (box && box !== b) return { b, stored: LAB.store(W, box, b), box };
    return { b };
  };
  /** make a part where the hand points, resting on what it points at, and take hold of it */
  T.make = function (W, H, spec, hold = true) {
    const e = spec.shape === "circle" ? [spec.r, spec.r, spec.r] : [spec.hw, spec.hh, (spec.depth || 0.5) / 2];
    const n = H.hit ? H.hit.n : [0, 1, 0];
    // turned to face the hand (about the upright axis)
    const yaw = Math.round(Math.atan2(-H.d[2], H.d[0]) / (Math.PI / 12)) * (Math.PI / 12) + Math.PI / 2;
    const o = V.qaxis(0, 1, 0, yaw);
    const up = Math.abs(n[1]) * e[1] + Math.hypot(n[0], n[2]) * Math.max(e[0], e[2]);
    const p = [H.p[0] + n[0] * (up + 0.03), H.p[1] + n[1] * (up + 0.03), H.p[2] + n[2] * (up + 0.03)];
    const floor = LAB.landH(W.land, p[0], p[2]) + e[1] + 0.02;
    if (p[1] < floor) p[1] = floor;
    const b = LAB.addBody(W, spec, p[0], p[1], 0, { z: p[2], o });
    b.wake = true;
    LAB.ghostOverlaps(W, b); // made inside something, it passes through until it is clear
    if (hold) {
      if (W.grab) T.drop(W, H);
      W.grab = T.hold(W, b, [0, 0, 0], p, o.slice());
      H.holdDist = Math.max(2.5, dist(H.o, p));
      H.rot = o.slice();
    }
    return b;
  };
  /** turn what is held by `steps` of 15° about the world axis nearest to: 0 upright, 1 the hand's right, 2 the hand's line */
  T.turn = function (H, which, steps) {
    let ax = [0, 1, 0];
    if (which) {
      const right = V.cross(H.d, [0, 1, 0]);
      const fwd = [H.d[0], 0, H.d[2]];
      const v = which === 1 ? right : fwd;
      ax = Math.abs(v[0]) >= Math.abs(v[2]) ? [Math.sign(v[0]) || 1, 0, 0] : [0, 0, Math.sign(v[2]) || 1];
    }
    H.rot = V.qnormalize(V.qmul(V.qaxis(ax[0], ax[1], ax[2], (steps * Math.PI) / 12), H.rot));
  };
  /** stand what is held square to the world (every axis to its nearest world axis) */
  T.square = function (H) {
    const q = H.rot;
    const ax = [V.qrot(q, 1, 0, 0), V.qrot(q, 0, 1, 0)];
    const snap = (v) => {
      const a = [Math.abs(v[0]), Math.abs(v[1]), Math.abs(v[2])];
      const i = a[0] >= a[1] && a[0] >= a[2] ? 0 : a[1] >= a[2] ? 1 : 2;
      const o = [0, 0, 0];
      o[i] = Math.sign(v[i]) || 1;
      return o;
    };
    const x = snap(ax[0]);
    let y = snap(ax[1]);
    if (Math.abs(V.dot(x, y)) > 0.5) y = snap(V.cross(V.cross(x, ax[1]), x));
    const z = V.cross(x, y);
    // rotation matrix columns x, y, z → quaternion
    const m00 = x[0], m10 = x[1], m20 = x[2], m01 = y[0], m11 = y[1], m21 = y[2], m02 = z[0], m12 = z[1], m22 = z[2];
    const tr = m00 + m11 + m22;
    let qq;
    if (tr > 0) {
      const s = Math.sqrt(tr + 1) * 2;
      qq = [(m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, s / 4];
    } else if (m00 > m11 && m00 > m22) {
      const s = Math.sqrt(1 + m00 - m11 - m22) * 2;
      qq = [s / 4, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s];
    } else if (m11 > m22) {
      const s = Math.sqrt(1 + m11 - m00 - m22) * 2;
      qq = [(m01 + m10) / s, s / 4, (m12 + m21) / s, (m02 - m20) / s];
    } else {
      const s = Math.sqrt(1 + m22 - m00 - m11) * 2;
      qq = [(m02 + m20) / s, (m12 + m21) / s, s / 4, (m10 - m01) / s];
    }
    H.rot = V.qnormalize(qq);
  };

  /* ── joining ── */
  // what body A would be joined to, and where: the nearest other thing within reach of it
  function partner(W, H, A, at) {
    let best = null;
    for (const b of W.bodies) {
      if (b === A || (A.group && A.group === b.group && A.kind === b.kind)) continue;
      const q = closest(b, at);
      const pa = closest(A, q);
      const d = dist(q, pa);
      if (d < 0.3 && (!best || d < best.d)) best = { b, d, p: [(q[0] + pa[0]) / 2, (q[1] + pa[1]) / 2, (q[2] + pa[2]) / 2] };
    }
    // the land under or beside it
    const bb = LAB.aabb(A);
    const foot = closest(A, [at[0], bb[1] - 1, at[2]]);
    const h = LAB.landH(W.land, foot[0], foot[2]);
    if (foot[1] - h < 0.3 && (!best || foot[1] - h < best.d)) best = { b: null, d: foot[1] - h, p: [foot[0], Math.min(foot[1], h), foot[2]] };
    return best;
  }
  /** what a join would do now, without doing it: { A, B, p, kind } or null (the page shows it as a ghost) */
  T.joinPlan = function (W, H, kind = H.joint) {
    const held = W.grab ? W.grab.b : null;
    if (kind === "rope" || kind === "wire") {
      if (!H.hit) return null;
      const b = H.hit.b;
      if (!H.rope) return { kind, first: true, A: b, p: H.hit.p };
      if (b === H.rope.b && dist(H.hit.p, H.rope.p) < 0.2) return null;
      if (!b && !H.rope.b) return null; // land to land holds nothing
      return { kind, A: H.rope.b, pa: H.rope.p, B: b, p: H.hit.p };
    }
    const A = held || (H.hit && H.hit.b);
    if (!A) return null;
    const at = held ? LAB.toWorld(A, W.grab.l[0], W.grab.l[1], W.grab.l[2]) : H.hit.p;
    let pr = null;
    // holding a part against something the ray also meets: join them there
    if (held && H.hit && dist(closest(A, H.hit.p), H.hit.p) < 0.45 && H.hit.b !== A) {
      const q = closest(A, H.hit.p);
      pr = { b: H.hit.b, p: [(q[0] + H.hit.p[0]) / 2, (q[1] + H.hit.p[1]) / 2, (q[2] + H.hit.p[2]) / 2] };
      if (!pr.b) pr.p = H.hit.p;
    }
    if (!pr) pr = partner(W, H, A, at);
    if (!pr) return null;
    if (pr.b && pr.b.fixed && A.fixed) return null;
    // a body's first joint is to the other; a fixed thing can only be the second
    const flip = A.fixed && pr.b;
    return { kind, A: flip ? pr.b : A, B: flip ? A : pr.b, p: pr.p };
  };
  T.join = function (W, H, kind = H.joint) {
    const pl = T.joinPlan(W, H, kind);
    if (!pl) return null;
    if (kind === "rope" || kind === "wire") {
      if (pl.first) {
        H.rope = { b: pl.A, p: pl.p.slice() };
        return { first: true };
      }
      H.rope = null;
      // a rope's first body must be a body: swap if it started on the land
      const A = pl.A || pl.B,
        B = pl.A ? pl.B : null;
      const pa = pl.A ? pl.pa : pl.p,
        pb = pl.A ? pl.p : pl.pa;
      if (!A) return null;
      const j = LAB.addJoint(W, kind, A, B, 0, 0, { ax: pa[0], ay: pa[1], az: pa[2], bx: pb[0], by: pb[1], bz: pb[2] });
      if (kind === "rope") j.winch = { rate: 0.6, min: 0.3, max: Math.max(j.L * 2, j.L + 6) }; // every rope the hand ties can be reeled
      return { j };
    }
    const o = { z: pl.p[2] };
    if (kind === "hinge") {
      // the pin points along the hand's line: the part's own axis nearest to it
      const ax = LAB.axes(pl.A);
      let bi = 0,
        bd = -1;
      for (let i = 0; i < 3; i++) {
        const d = Math.abs(V.dot(ax[i], H.d));
        if (d > bd) {
          bd = d;
          bi = i;
        }
      }
      o.axis = ax[bi];
    }
    const j = LAB.addJoint(W, kind, pl.A, pl.B, pl.p[0], pl.p[1], o);
    return { j };
  };
  /** the joint a cut would take now: the one nearest the hand */
  T.cutTarget = function (W, H) {
    let best = null;
    for (const j of W.joints) {
      if (j.unbreakable && j.A.kind === "vessel") continue; // the vessel's own axles
      const [pa, pb] = LAB.jointPoints(j);
      const d = j.mech === "rope" || j.mech === "none" ? segDist(H.p, pa, pb) : dist(H.p, jointMid(j));
      if (d < 0.9 && (!best || d < best.d)) best = { j, d };
    }
    return best ? best.j : null;
  };
  T.cut = function (W, H) {
    if (H.rope) {
      H.rope = null;
      return { cancelled: true };
    }
    const j = T.cutTarget(W, H);
    if (!j) return null;
    LAB.removeJoint(W, j);
    return { j };
  };
  /** unmake the part the hand points at (what it held goes to the ambient: the Ledger) */
  T.unmake = function (W, H) {
    const b = W.grab ? W.grab.b : H.hit && H.hit.b;
    if (!b || b.fixed || b.kind === "vessel" || b.kind === "wheel") return null;
    LAB.removeBody(W, b);
    return b;
  };

  /* ── cranks, strain, use, song, the land ── */
  const cranky = (j) => j.winch || j.kind === "tension" || j.kind === "bend";
  /** the crank nearest the hand (a winch or a clamp), within reach */
  T.crankTarget = function (W, H) {
    let best = null;
    const hb = H.hit && H.hit.b;
    for (const j of W.joints) {
      if (!cranky(j)) continue;
      const [pa, pb] = LAB.jointPoints(j);
      let d = j.winch ? segDist(H.p, pa, pb) : dist(H.p, pa);
      if (hb && (j.A === hb || j.B === hb)) d *= 0.35; // pointing at a part favours its own crank
      if (d < 3.5 && (!best || d < best.d)) best = { j, d };
    }
    return best ? best.j : null;
  };
  /** turn the crank: dir +1 winds (a winch reels in; a clamp stretches), −1 unwinds */
  T.crank = function (W, H, dir, dt) {
    const j = H.crank;
    for (const o of W.joints) if (o.winch && o !== j) o.crank = 0;
    if (!j) return null;
    if (j.winch) j.crank = dir;
    else if (dir) {
      // clamps on one shaft (a gang) turn together: one crank, a whole row of parts
      if (j.gang) {
        for (const o of W.joints) if (o.gang === j.gang) LAB.crankTensioner(o, dir * 0.6 * dt);
      } else LAB.crankTensioner(j, dir * 0.6 * dt);
    }
    return j;
  };
  /** the hand's own grip on what it holds or points at: s −1 squeeze … +1 stretch; bend the same, one face against the
      other. Both are the hand's wish; what the part gives is limited by the hand's force (b.gripShare, 0 … 1). */
  T.grip = function (W, H, s, bend = 0) {
    const b = W.grab ? W.grab.b : H.hit && H.hit.b;
    for (const o of W.bodies)
      if (o.gripped && o !== b) {
        o.strainSet = 0;
        o.bendSet = 0;
        o.gripped = false;
        o.wake = true;
      }
    if (!b) return null;
    // the grip is a force: how far it strains this part depends on what the part is and how thick (LAB.handShare)
    const ks = LAB.handShare(b, false),
      kb = LAB.handShare(b, true);
    s *= ks;
    bend *= kb;
    if (b.strainSet !== s || (b.bendSet || 0) !== bend) b.wake = true;
    b.strainSet = s;
    b.bendSet = bend;
    b.gripped = !!(s || bend);
    b.gripShare = b.gripped ? (bend ? kb : ks) : 0;
    return b;
  };
  /** use what the hand points at: light or douse a lamp, take a part out of a chest, wash from a pot */
  T.use = function (W, H) {
    const b = H.hit && H.hit.b;
    if (!b) return null;
    if (b.spec.glowW) {
      b.on = !b.on;
      b.wake = true;
      return { lamp: b, on: b.on };
    }
    if (b.spec.switch) {
      b.on = !b.on;
      b.wake = true;
      // what it is wired to wakes with it: the charge it held apart is free to move
      for (const j of W.joints) if (j.kind === "wire" && (j.A === b || j.B === b)) (j.A === b ? j.B : j.A).wake = true;
      W.events.push({ t: W.t, type: "switch", body: b.id, on: b.on });
      return { switch: b, on: b.on };
    }
    if (b.spec.container) {
      const o = LAB.unstore(W, b);
      return o ? { took: o, from: b } : { empty: b };
    }
    if (b.spec.wash && W.grab && W.grab.b !== b) {
      W.grab.b.open = b.spec.wash;
      return { washed: W.grab.b, with: b };
    }
    // the other way round: a pot in hand, poured on what the hand points at
    if (W.grab && W.grab.b.spec.wash && W.grab.b !== b) {
      b.open = W.grab.b.spec.wash;
      b.wake = true;
      return { washed: b, with: W.grab.b };
    }
    return null;
  };
  T.dig = function (W, H, amount, radius = 1.6) {
    if (!H.hit || H.hit.b) return false;
    LAB.dig(W, H.hit.p[0], radius, amount, H.hit.p[2]);
    return true;
  };
  /** while the world is frozen the hand still carries what it holds, as a ghost: straight to where it points */
  T.carryFrozen = function (W) {
    const G = W.grab;
    if (!G) return;
    const b = G.b;
    if (G.o) b.o = G.o.slice();
    const p = LAB.toWorld(b, G.l[0], G.l[1], G.l[2]);
    b.x += G.tx - p[0];
    b.y += G.ty - p[1];
    b.z += (G.tz ?? p[2]) - p[2];
    b.vx = b.vy = b.vz = b.wx = b.wy = b.wz = 0;
    b.wake = true;
  };
})(typeof window !== "undefined" ? window : globalThis);
