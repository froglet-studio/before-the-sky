/* Contraptions lab — the rigid-body layer (ENGINE F4), in a vertical 2D slice.
   Extended position-based dynamics (Müller et al. 2020, "Detailed Rigid Body Simulation with Extended Position Based
   Dynamics"): many substeps, one solver pass each. Joints are made and broken at runtime between any two bodies, a body
   and the land, or a body and the vessel; each reports the force it carries, so it breaks at its rating.
   Deterministic: a fixed step, a fixed order, a seeded stream, no Math.random. It never touches the DOM. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const { DT, SUB, G0, AIR, MATERIALS, JOINTS } = LAB;

  /* ── a seeded stream (mulberry32), as the prototype's ── */
  LAB.rng = function (seed) {
    let s = seed >>> 0 || 1;
    return () => {
      s = (s + 0x6d2b79f5) >>> 0;
      let t = s;
      t = Math.imul(t ^ (t >>> 15), t | 1);
      t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  };

  const cross = (ax, ay, bx, by) => ax * by - ay * bx;
  const JOINT_PASSES = 2;

  /* ── the land: a heightfield you can dig and raise (its own lab is Lab 2; here it is a body joints can grip) ── */
  function makeLand(o) {
    const n = o.n || 401;
    const land = {
      x0: o.x0 ?? -100,
      dx: o.dx || 0.5,
      h: new Float64Array(n),
      mat: new Array(n).fill(o.mat || "soil"),
    };
    for (let i = 0; i < n; i++) land.h[i] = o.height ? o.height(land.x0 + i * land.dx) : 0;
    return land;
  }
  function landH(land, x) {
    const f = (x - land.x0) / land.dx;
    const i = Math.max(0, Math.min(land.h.length - 2, Math.floor(f)));
    const t = Math.max(0, Math.min(1, f - i));
    return land.h[i] * (1 - t) + land.h[i + 1] * t;
  }
  function landNormal(land, x) {
    const f = (x - land.x0) / land.dx;
    const i = Math.max(0, Math.min(land.h.length - 2, Math.floor(f)));
    const sx = land.dx;
    const sy = land.h[i + 1] - land.h[i];
    const l = Math.hypot(sx, sy);
    return [-sy / l, sx / l];
  }
  function landMat(land, x) {
    const i = Math.round((x - land.x0) / land.dx);
    return land.mat[Math.max(0, Math.min(land.mat.length - 1, i))];
  }
  /** raise (amount > 0) or dig (amount < 0) a smooth bump of the given radius */
  function editLand(land, x, radius, amount) {
    for (let i = 0; i < land.h.length; i++) {
      const d = Math.abs(land.x0 + i * land.dx - x);
      if (d < radius) land.h[i] += amount * 0.5 * (1 + Math.cos((Math.PI * d) / radius));
    }
  }
  LAB.landH = landH;
  LAB.editLand = editLand;
  /** dig (amount < 0) or raise the land, and wake what stands near it */
  LAB.dig = function (W, x, radius, amount) {
    editLand(W.land, x, radius, amount);
    LAB.wakeNear(W, x, radius);
  };

  /* ── the world ── */
  LAB.makeWorld = function (o = {}) {
    return {
      t: 0,
      steps: 0,
      gScale: o.g ?? 1, // gravity in g; ENGINE F2: everything reads g through W.gravity(x, y)
      gravity: o.gravity || null,
      air: o.air !== false,
      wind: o.wind || 0, // m/s, +x
      tempC: o.tempC ?? 15,
      land: makeLand(o.land || {}),
      bodies: [],
      joints: [],
      nextId: 1,
      rng: LAB.rng(o.seed || 1),
      ambient: { M: 0, C: 0, S: 0, T: 0 }, // Ledger: where leaked and spent units go
      work: { motor: 0, winch: 0, wind: 0, ether: 0, player: 0, lines: 0, sound: 0, forge: 0 },
      loss: { heat: 0, light: 0, slide: 0, air: 0 }, // energy that left as heat or light (the bars count it)
      unexplained: 0,
      events: [],
      grab: null,
      ether: o.ether !== false,
      touching: new Map(), // body id → Set of body ids in contact last step (Lines: what touches can exchange)
    };
  };
  LAB.gravityAt = (W, x, y) => (W.gravity ? W.gravity(x, y) : W.gScale * G0);

  /* ── bodies ── */
  LAB.addBody = function (W, spec, x, y, a = 0, extra = {}) {
    const mat = MATERIALS[spec.mat];
    const b = {
      id: W.nextId++,
      kind: extra.kind || spec.kind || "part",
      shape: spec.shape,
      hw: spec.hw || 0,
      hh: spec.hh || 0,
      r: spec.r || 0,
      depth: spec.depth || 0.5,
      mat: spec.mat,
      fixed: !!extra.fixed,
      group: extra.group || 0,
      x,
      y,
      a,
      vx: 0,
      vy: 0,
      w: 0,
      px: x,
      py: y,
      pa: a,
      v0x: 0,
      v0y: 0,
      w0: 0,
      fx: 0,
      fy: 0,
      // etherion state
      s: 1, // size scale (Space)
      fM: 1, // mass factor (Mass)
      rate: 1, // clock rate (Time)
      q: 0, // charge, coulombs (Charge)
      e: { M: 0, C: 0, S: 0, T: 0 }, // infusion, integer units
      acc: { M: 0, C: 0, S: 0, T: 0, shed: 0 }, // fractional accumulators (the ledger moves only whole units)
      crystal: spec.crystal ? { el: spec.crystal, store: spec.store | 0 } : null,
      strainSet: 0, // a strain built into the part (bent into a frame, squeezed in a vice)
      strain: 0, // σ the etherion layer reads, −1 (squeezed) … +1 (stretched)
      axial: 0,
      moment: 0,
      bendRaw: 0,
      bend: 0, // the bend σ the etherion layer reads: the + face shows strain + bend, the − face strain − bend
      bank: 0, // J: elastic energy a tensioner stored in this part, which pays for what its infusion shows
      open: 0, // door: −1 base … +1 acid
      temp: W.tempC ?? 15, // °C
      age: 0, // s on its own clock
      qf: [0, 0], // free charge on the + and − faces, C
      qb: [0, 0], // bound charge the infusion shows on each face, C
      ext: { S: 1, T: 1 }, // what a field line projects onto this part
      room: 1, // a container's inside, × its outline (Space shown inside, not out)
      contents: [],
      changed: false,
      tag: extra.tag || "",
      spec,
    };
    b.area0 = b.shape === "circle" ? Math.PI * b.r * b.r : 4 * b.hw * b.hh;
    b.m0 = mat.density * b.area0 * b.depth;
    if (extra.mass || spec.mass) b.m0 = extra.mass || spec.mass;
    massProps(b);
    W.bodies.push(b);
    return b;
  };
  function massProps(b) {
    b.m = b.m0 * b.fM + (b.contents ? b.contents.reduce((a, o) => a + o.m, 0) : 0); // contents keep their weight
    const s2 = b.s * b.s;
    b.I = b.shape === "circle" ? 0.5 * b.m * b.r * b.r * s2 : (b.m * (b.hw * b.hw + b.hh * b.hh) * s2) / 3;
    b.invM = b.fixed ? 0 : 1 / b.m;
    b.invI = b.fixed ? 0 : 1 / b.I;
    b.V = b.area0 * b.depth * b.s * b.s * b.s; // volume: Space scales all three dimensions
  }
  LAB.massProps = massProps;
  LAB.removeBody = function (W, b) {
    // Ledger: what a removed body held goes to the ambient, never nowhere
    const drop = (o) => {
      for (const el of LAB.ELEMENTS) {
        W.ambient[el] += o.e[el];
        if (o.crystal && (o.crystal.el === el || o.crystal.el === "O")) W.ambient[el] += o.crystal.store;
      }
      for (const c of o.contents || []) drop(c);
    };
    drop(b);
    W.bodies = W.bodies.filter((o) => o !== b);
    W.joints = W.joints.filter((j) => j.A !== b && j.B !== b);
    if (W.grab && W.grab.b === b) W.grab = null;
  };
  const HW = (b) => b.hw * b.s;
  const HH = (b) => b.hh * b.s;
  const R = (b) => b.r * b.s;
  LAB.extent = (b) => (b.shape === "circle" ? [R(b), R(b)] : [HW(b), HH(b)]);

  function toWorld(b, lx, ly) {
    const c = Math.cos(b.a),
      s = Math.sin(b.a);
    return [b.x + c * lx - s * ly, b.y + s * lx + c * ly];
  }
  function toLocal(b, wx, wy) {
    const c = Math.cos(b.a),
      s = Math.sin(b.a);
    const dx = wx - b.x,
      dy = wy - b.y;
    return [c * dx + s * dy, -s * dx + c * dy];
  }
  LAB.toWorld = toWorld;
  LAB.toLocal = toLocal;
  function corners(b) {
    const hw = HW(b),
      hh = HH(b);
    return [toWorld(b, -hw, -hh), toWorld(b, hw, -hh), toWorld(b, hw, hh), toWorld(b, -hw, hh)];
  }
  LAB.corners = corners;
  function aabb(b) {
    if (b.shape === "circle") {
      const r = R(b);
      return [b.x - r, b.y - r, b.x + r, b.y + r];
    }
    const c = Math.abs(Math.cos(b.a)),
      s = Math.abs(Math.sin(b.a));
    const ex = c * HW(b) + s * HH(b),
      ey = s * HW(b) + c * HH(b);
    return [b.x - ex, b.y - ey, b.x + ex, b.y + ey];
  }
  LAB.aabb = aabb;
  /** is the world point inside body b (the hand's pick) */
  LAB.contains = function (b, x, y, pad = 0) {
    if (b.shape === "circle") return Math.hypot(x - b.x, y - b.y) <= R(b) + pad;
    const [lx, ly] = toLocal(b, x, y);
    return Math.abs(lx) <= HW(b) + pad && Math.abs(ly) <= HH(b) + pad;
  };

  /* ── joints ── */
  /** join A and B at the world point (x, y). B null joins A to the land (or a fixed point in the world). */
  LAB.addJoint = function (W, kind, A, B, x, y, o = {}) {
    const d = JOINTS[kind];
    const j = {
      id: W.nextId++,
      kind,
      mech: d.mech || kind,
      set: o.set || 0, // a tensioner's strain (+ stretch, − squeeze, or the bend)
      setMax: o.setMax ?? 1,
      A,
      B,
      la: toLocal(A, o.ax ?? x, o.ay ?? y),
      lb: B ? toLocal(B, o.bx ?? x, o.by ?? y) : [o.bx ?? x, o.by ?? y],
      ref: (B ? B.a : 0) - A.a,
      L: 0,
      rating: (o.rating ?? d.rating) * 1000 * G0,
      torqueRating: (o.rating ?? d.rating) * 1000 * G0 * (d.torqueArm || 0),
      compliance: o.compliance ?? d.compliance,
      motor: o.motor || null, // { speed: target rad/s, maxTorque N m, on }
      winch: o.winch || null, // { rate: m/s while cranked, min, max }
      crank: 0,
      force: 0,
      torque: 0,
      lam: 0,
      lamA: 0,
      unbreakable: !!o.unbreakable,
      land: null,
    };
    if (kind === "rope" || kind === "wire") {
      const pa = toWorld(A, j.la[0], j.la[1]);
      const pb = B ? toWorld(B, j.lb[0], j.lb[1]) : j.lb;
      j.L = o.length ?? Math.hypot(pa[0] - pb[0], pa[1] - pb[1]) * (kind === "wire" ? 1.5 : 1) + (kind === "wire" ? 1 : 0);
    }
    if (!B) {
      const wx = j.lb[0],
        wy = j.lb[1];
      // a joint into the land grips the land's material; dig it away and it lets go
      if (o.land !== false && wy <= landH(W.land, wx) + 0.05) {
        j.land = landMat(W.land, wx);
        const cap = (LAB.LAND_ANCHOR[j.land] ?? 2) * 1000 * G0;
        j.rating = Math.min(j.rating, cap);
        j.torqueRating = Math.min(j.torqueRating, cap * (d.torqueArm || 0));
      }
    }
    W.joints.push(j);
    A.wake = true;
    if (B) B.wake = true;
    return j;
  };
  LAB.removeJoint = function (W, j) {
    W.joints = W.joints.filter((o) => o !== j);
    j.A.wake = true;
    if (j.B) j.B.wake = true;
  };
  /** wake everything near a point (the land changed under it) */
  LAB.wakeNear = function (W, x, r) {
    for (const b of W.bodies) if (Math.abs(b.x - x) < r + 2) b.wake = true;
  };
  LAB.jointPoints = function (j) {
    const pa = toWorld(j.A, j.la[0], j.la[1]);
    const pb = j.B ? toWorld(j.B, j.lb[0], j.lb[1]) : j.lb;
    return [pa, pb];
  };
  const joined = (W, a, b) => W.joints.some((j) => j.mech !== "none" && ((j.A === a && j.B === b) || (j.A === b && j.B === a)));

  /* ── the solver's two primitives ── */
  // a positional correction: moves the point rA on A and rB on B (world offsets) to remove the vector (dx, dy) = pA − pB
  function correct(A, B, dx, dy, rAx, rAy, rBx, rBy, alpha, c, lambda = 0) {
    const len = Math.hypot(dx, dy);
    if (len < 1e-12) return 0;
    const nx = dx / len,
      ny = dy / len;
    let w = 0;
    if (A && A.invM) {
      const rn = cross(rAx, rAy, nx, ny);
      w += A.invM + rn * rn * A.invI;
    }
    if (B && B.invM) {
      const rn = cross(rBx, rBy, nx, ny);
      w += B.invM + rn * rn * B.invI;
    }
    if (w === 0) return 0;
    const dl = (-(c ?? len) - alpha * lambda) / (w + alpha);
    const px = dl * nx,
      py = dl * ny;
    if (A && A.invM) {
      A.x += px * A.invM;
      A.y += py * A.invM;
      A.a += cross(rAx, rAy, px, py) * A.invI;
    }
    if (B && B.invM) {
      B.x -= px * B.invM;
      B.y -= py * B.invM;
      B.a -= cross(rBx, rBy, px, py) * B.invI;
    }
    return dl;
  }
  // a velocity change (dvx, dvy) of the relative velocity of point rA on A against rB on B
  function impulse(A, B, dvx, dvy, rAx, rAy, rBx, rBy) {
    const len = Math.hypot(dvx, dvy);
    if (len < 1e-12) return;
    const nx = dvx / len,
      ny = dvy / len;
    let w = 0;
    if (A && A.invM) {
      const rn = cross(rAx, rAy, nx, ny);
      w += A.invM + rn * rn * A.invI;
    }
    if (B && B.invM) {
      const rn = cross(rBx, rBy, nx, ny);
      w += B.invM + rn * rn * B.invI;
    }
    if (w === 0) return;
    const px = dvx / w,
      py = dvy / w;
    if (A && A.invM) {
      A.vx += px * A.invM;
      A.vy += py * A.invM;
      A.w += cross(rAx, rAy, px, py) * A.invI;
    }
    if (B && B.invM) {
      B.vx -= px * B.invM;
      B.vy -= py * B.invM;
      B.w -= cross(rBx, rBy, px, py) * B.invI;
    }
  }
  // the strain a force on body b at world point (x, y) puts on it: + pulls the point away from the centre (tension)
  function strainFrom(b, fx, fy, x, y) {
    if (!b) return;
    const rx = x - b.x,
      ry = y - b.y;
    const l = Math.hypot(rx, ry);
    if (l < 1e-6) return;
    b.axial += (fx * rx + fy * ry) / l;
    // bending: the moment of the forces on the long axis's + half is the moment the part carries at its middle
    if (b.shape !== "box") return;
    const c = Math.cos(b.a),
      s = Math.sin(b.a);
    const lx = rx * c + ry * s,
      ly = -rx * s + ry * c;
    const along = b.hw >= b.hh ? lx : ly;
    if (along > 1e-6) b.moment += rx * fy - ry * fx;
  }
  function momentFrom(b, tau, x, y) {
    if (!b || b.shape !== "box") return;
    const rx = x - b.x,
      ry = y - b.y;
    const c = Math.cos(b.a),
      s = Math.sin(b.a);
    const lx = rx * c + ry * s,
      ly = -rx * s + ry * c;
    const along = b.hw >= b.hh ? lx : ly;
    if (along > 1e-6) b.moment += tau;
  }
  LAB.strainFrom = strainFrom;

  /* ── contacts ── */
  function collideCircleCircle(A, B, out) {
    const dx = B.x - A.x,
      dy = B.y - A.y;
    const d = Math.hypot(dx, dy),
      rr = R(A) + R(B);
    if (d >= rr || d < 1e-9) return;
    const nx = dx / d,
      ny = dy / d;
    out.push([nx, ny, rr - d, A.x + nx * R(A), A.y + ny * R(A), B.x - nx * R(B), B.y - ny * R(B)]);
  }
  function collideBoxCircle(A, B, out, flip) {
    // A box, B circle; n from A to B
    const [lx, ly] = toLocal(A, B.x, B.y);
    const hw = HW(A),
      hh = HH(A),
      r = R(B);
    const cx = Math.max(-hw, Math.min(hw, lx)),
      cy = Math.max(-hh, Math.min(hh, ly));
    let nlx, nly, depth, plx, ply;
    if (cx === lx && cy === ly) {
      // centre inside the box: push out through the nearest face
      const fx = hw - Math.abs(lx),
        fy = hh - Math.abs(ly);
      if (fx < fy) {
        nlx = Math.sign(lx) || 1;
        nly = 0;
        depth = fx + r;
        plx = nlx * hw;
        ply = ly;
      } else {
        nlx = 0;
        nly = Math.sign(ly) || 1;
        depth = fy + r;
        plx = lx;
        ply = nly * hh;
      }
    } else {
      const dx = lx - cx,
        dy = ly - cy;
      const d = Math.hypot(dx, dy);
      if (d >= r) return;
      nlx = dx / d;
      nly = dy / d;
      depth = r - d;
      plx = cx;
      ply = cy;
    }
    const c = Math.cos(A.a),
      s = Math.sin(A.a);
    const nx = c * nlx - s * nly,
      ny = s * nlx + c * nly;
    const [pax, pay] = toWorld(A, plx, ply);
    const pbx = B.x - nx * r,
      pby = B.y - ny * r;
    if (flip) out.push([-nx, -ny, depth, pbx, pby, pax, pay]);
    else out.push([nx, ny, depth, pax, pay, pbx, pby]);
  }
  function boxAxes(b) {
    const c = Math.cos(b.a),
      s = Math.sin(b.a);
    return [
      [c, s],
      [-s, c],
    ];
  }
  function project(b, ax, ay) {
    const [u, v] = boxAxes(b);
    return Math.abs(u[0] * ax + u[1] * ay) * HW(b) + Math.abs(v[0] * ax + v[1] * ay) * HH(b);
  }
  function collideBoxBox(A, B, out) {
    // separating axes; pick the least overlap, prefer A's faces a little for a stable reference
    const dX = B.x - A.x,
      dY = B.y - A.y;
    let best = null;
    const tryAxis = (ax, ay, ref, bias) => {
      const ov = project(A, ax, ay) + project(B, ax, ay) - Math.abs(dX * ax + dY * ay);
      if (ov <= 0) return false;
      if (!best || ov * bias < best.ov * (best.bias || 1)) best = { ov, ax, ay, ref, bias };
      return true;
    };
    const [au, av] = boxAxes(A),
      [bu, bv] = boxAxes(B);
    if (!tryAxis(au[0], au[1], A, 0.98)) return;
    if (!tryAxis(av[0], av[1], A, 0.98)) return;
    if (!tryAxis(bu[0], bu[1], B, 1)) return;
    if (!tryAxis(bv[0], bv[1], B, 1)) return;
    const Rf = best.ref,
      In = Rf === A ? B : A;
    let nx = best.ax,
      ny = best.ay;
    if ((In.x - Rf.x) * nx + (In.y - Rf.y) * ny < 0) {
      nx = -nx;
      ny = -ny;
    }
    // the reference face (normal n), its half-length along t
    const [ru, rv] = boxAxes(Rf);
    let en, et, tx, ty;
    if (Math.abs(ru[0] * nx + ru[1] * ny) > 0.5) {
      en = HW(Rf);
      et = HH(Rf);
      tx = rv[0];
      ty = rv[1];
    } else {
      en = HH(Rf);
      et = HW(Rf);
      tx = ru[0];
      ty = ru[1];
    }
    // the incident edge: the face of In most against n
    const [iu, iv] = boxAxes(In);
    const faces = [
      [iu[0], iu[1], HW(In), iv, HH(In)],
      [-iu[0], -iu[1], HW(In), iv, HH(In)],
      [iv[0], iv[1], HH(In), iu, HW(In)],
      [-iv[0], -iv[1], HH(In), iu, HW(In)],
    ];
    let fi = 0,
      fd = Infinity;
    for (let i = 0; i < 4; i++) {
      const d = faces[i][0] * nx + faces[i][1] * ny;
      if (d < fd) {
        fd = d;
        fi = i;
      }
    }
    const f = faces[fi];
    const cx = In.x + f[0] * f[2],
      cy = In.y + f[1] * f[2];
    let v1 = [cx + f[3][0] * f[4], cy + f[3][1] * f[4]];
    let v2 = [cx - f[3][0] * f[4], cy - f[3][1] * f[4]];
    // clip the edge to the reference face's sides
    const clip = (p, q, sx, sy, off) => {
      const dp = p[0] * sx + p[1] * sy - off,
        dq = q[0] * sx + q[1] * sy - off;
      const res = [];
      if (dp <= 0) res.push(p);
      if (dq <= 0) res.push(q);
      if (dp * dq < 0) {
        const t = dp / (dp - dq);
        res.push([p[0] + t * (q[0] - p[0]), p[1] + t * (q[1] - p[1])]);
      }
      return res;
    };
    const cR = Rf.x * tx + Rf.y * ty;
    let pts = clip(v1, v2, tx, ty, cR + et);
    if (pts.length < 2) return;
    pts = clip(pts[0], pts[1], -tx, -ty, -cR + et);
    if (pts.length < 2) return;
    const faceOff = Rf.x * nx + Rf.y * ny + en;
    for (const p of pts) {
      const sep = p[0] * nx + p[1] * ny - faceOff;
      if (sep >= 0) continue;
      const onRx = p[0] - nx * sep,
        onRy = p[1] - ny * sep;
      if (Rf === A) out.push([nx, ny, -sep, onRx, onRy, p[0], p[1]]);
      else out.push([-nx, -ny, -sep, p[0], p[1], onRx, onRy]);
    }
  }
  function collideLand(W, b, out) {
    const land = W.land;
    if (b.shape === "circle") {
      const r = R(b);
      let best = null;
      const i0 = Math.floor((b.x - r - land.x0) / land.dx) - 1,
        i1 = Math.ceil((b.x + r - land.x0) / land.dx) + 1;
      for (let i = Math.max(0, i0); i < Math.min(land.h.length - 1, i1); i++) {
        const ax = land.x0 + i * land.dx,
          ay = land.h[i];
        const bx = ax + land.dx,
          by = land.h[i + 1];
        const ex = bx - ax,
          ey = by - ay;
        let t = ((b.x - ax) * ex + (b.y - ay) * ey) / (ex * ex + ey * ey);
        t = Math.max(0, Math.min(1, t));
        const qx = ax + t * ex,
          qy = ay + t * ey;
        const dx = qx - b.x,
          dy = qy - b.y;
        const dist = Math.hypot(dx, dy);
        const nl = Math.hypot(ex, ey);
        const Nx = -ey / nl,
          Ny = ex / nl; // the segment's outward (up) normal
        const below = (b.x - qx) * Nx + (b.y - qy) * Ny < 0; // centre under the surface
        let pen, nx, ny;
        if (below) {
          pen = r + dist;
          nx = -Nx;
          ny = -Ny;
        } else {
          if (dist < 1e-9) continue;
          pen = r - dist;
          nx = dx / dist;
          ny = dy / dist;
        }
        if (pen > 0 && (!best || pen > best.pen)) best = { pen, nx, ny, qx, qy };
      }
      if (best) out.push([best.nx, best.ny, best.pen, b.x + best.nx * r, b.y + best.ny * r, best.qx, best.qy]);
      return;
    }
    for (const [cx, cy] of corners(b)) {
      const h = landH(land, cx);
      if (cy >= h) continue;
      const [Nx, Ny] = landNormal(land, cx);
      const d = (h - cy) * Ny;
      out.push([-Nx, -Ny, d, cx, cy, cx + Nx * d, cy + Ny * d]);
    }
    // land points poking into the box from below (sharp crests)
    const bb = aabb(b);
    const i0 = Math.ceil((bb[0] - land.x0) / land.dx),
      i1 = Math.floor((bb[2] - land.x0) / land.dx);
    for (let i = Math.max(0, i0); i <= Math.min(land.h.length - 1, i1); i++) {
      const vx = land.x0 + i * land.dx,
        vy = land.h[i];
      if (vy < bb[1]) continue;
      // only a true crest (higher than both neighbours): elsewhere the corners already meet the land
      if (i === 0 || i === land.h.length - 1 || vy <= land.h[i - 1] || vy <= land.h[i + 1]) continue;
      const [lx, ly] = toLocal(b, vx, vy);
      const fx = HW(b) - Math.abs(lx),
        fy = HH(b) - Math.abs(ly);
      if (fx <= 0 || fy <= 0) continue;
      let nlx = 0,
        nly = 0,
        d;
      if (fx < fy) {
        nlx = Math.sign(lx) || 1;
        d = fx;
      } else {
        nly = Math.sign(ly) || 1;
        d = fy;
      }
      const c = Math.cos(b.a),
        s = Math.sin(b.a);
      const nx = c * nlx - s * nly,
        ny = s * nlx + c * nly;
      // only crests that push the box up and away (the corner test covers the rest)
      if (ny > -0.3) continue;
      out.push([nx, ny, d, vx + nx * d, vy + ny * d, vx, vy]);
    }
  }
  function narrow(A, B, out) {
    if (A.shape === "circle" && B.shape === "circle") collideCircleCircle(A, B, out);
    else if (A.shape === "box" && B.shape === "circle") collideBoxCircle(A, B, out, false);
    else if (A.shape === "circle" && B.shape === "box") collideBoxCircle(B, A, out, true);
    else collideBoxBox(A, B, out);
  }

  /* ── fields: gravity, air, wind, charge ── */
  function windAt(W, x, y) {
    if (!W.wind) return 0;
    let u = W.wind;
    // a lee behind anything standing tall: the windbreak is just a tall thing (VISION 8: high winds, windbreaks)
    for (const b of W.bodies) {
      const bb = aabb(b);
      const h = bb[3] - bb[1];
      if (h < 1) continue;
      const down = (W.wind > 0 ? x - bb[2] : bb[0] - x);
      const L = 6 * h;
      if (!(down > 0 && down < L && y > bb[1] - 0.2 && y < bb[3])) continue;
      // a porous lattice lets most of the wind through, unless a space gradient turns it (ether.js sets windBlock)
      const block = b.spec && b.spec.porous ? (b.windBlock ?? 1 - b.spec.porous) : 0.85;
      u *= 1 - block * (1 - down / L);
    }
    return u;
  }
  LAB.windAt = windAt;
  function projectedHalf(b, dx, dy) {
    if (b.shape === "circle") return R(b);
    return project(b, -dy, dx);
  }
  function fieldForces(W, b) {
    // gravity and buoyancy are fields: a body on a faster clock feels them rate² as hard (Time as a scale)
    const g = LAB.gravityAt(W, b.x, b.y);
    const r2 = b.rate * b.rate;
    let fx = 0,
      fy = -(b.m - (W.air ? AIR.rho * b.V : 0)) * g * r2;
    if (W.air) {
      const u = windAt(W, b.x, b.y);
      const rx = u - b.vx,
        ry = -b.vy;
      const sp = Math.hypot(rx, ry);
      if (sp > 1e-6) {
        let A = 2 * projectedHalf(b, rx / sp, ry / sp) * b.depth * b.s;
        if (b.spec && b.spec.porous) A *= Math.max(0.1, Math.abs(b.windBlock ?? 1 - b.spec.porous)); // a lattice is mostly holes
        const k = 0.5 * AIR.rho * AIR.cd * A * sp * r2;
        fx += k * rx;
        fy += k * ry;
      }
    }
    return [fx, fy];
  }

  /* ── energy, for the no-free-energy bar ── */
  LAB.energy = function (W) {
    let E = 0;
    for (const b of W.bodies) {
      if (b.fixed) continue;
      const g = LAB.gravityAt(W, b.x, b.y);
      E += 0.5 * b.m * (b.vx * b.vx + b.vy * b.vy) + 0.5 * b.I * b.w * b.w;
      E += (b.m - (W.air ? AIR.rho * b.V : 0)) * g * b.rate * b.rate * b.y;
    }
    const k = LAB.ETHER.coulomb;
    const qs = W.bodies.filter((b) => b.q !== 0);
    for (let i = 0; i < qs.length; i++)
      for (let j = i + 1; j < qs.length; j++) {
        const d = Math.hypot(qs[i].x - qs[j].x, qs[i].y - qs[j].y);
        if (d < LAB.ETHER.coulombRange && d > 0.05) E += (k * qs[i].q * qs[j].q) / d;
      }
    return E + (LAB.energyExtra ? LAB.energyExtra(W) : 0);
  };

  /* ── the step ── */
  LAB.step = function (W, input = {}) {
    const h = DT / SUB;
    const h2 = h * h;
    const E0 = LAB.energy(W);
    const work0 = W.work.motor + W.work.winch + W.work.wind + W.work.lines;
    const bodies = W.bodies;
    // winches and motors take the crank (an input, or a scripted value in a bar)
    for (const j of W.joints) {
      if (j.winch) {
        // a crank spins up and down (2 m/s²): a winch that started at full speed would jerk its load in one substep
        const want = (j.crank || 0) * j.winch.rate;
        const v = j.winch.v || 0;
        j.winch.v = v + Math.max(-2 * DT, Math.min(2 * DT, want - v));
        if ((j.L <= j.winch.min && j.winch.v > 0) || (j.L >= j.winch.max && j.winch.v < 0)) j.winch.v = 0;
      }
      j.lamSum = 0;
      j.lamASum = 0;
    }
    // Coulomb pairs, once a step (Lines: within range, falling as 1/r²)
    for (const b of bodies) {
      b.fx = 0;
      b.fy = 0;
    }
    for (const b of bodies) {
      b.lfx = 0;
      b.lfy = 0;
    }
    // Lines, Downhill and the rest that act on bodies before they move (fields.js)
    if (LAB.fieldsPre) LAB.fieldsPre(W);
    const qs = bodies.filter((b) => b.q !== 0);
    for (let i = 0; i < qs.length; i++)
      for (let k = i + 1; k < qs.length; k++) {
        const A = qs[i],
          B = qs[k];
        const dx = B.x - A.x,
          dy = B.y - A.y;
        const d = Math.hypot(dx, dy);
        if (d > LAB.ETHER.coulombRange || d < 0.05) continue;
        const f = (LAB.ETHER.coulomb * A.q * B.q) / (d * d * d);
        A.fx -= f * dx;
        A.fy -= f * dy;
        B.fx += f * dx;
        B.fy += f * dy;
      }
    // broad phase once a step, padded by how far things can move
    let pairs = [];
    const near = [];
    const boxes = bodies.map((b) => {
      const bb = aabb(b);
      const pad = 0.1 + (Math.hypot(b.vx, b.vy) + Math.abs(b.w) * Math.max(HW(b), HH(b), R(b))) * DT;
      return [bb[0] - pad, bb[1] - pad, bb[2] + pad, bb[3] + pad];
    });
    for (let i = 0; i < bodies.length; i++)
      for (let k = i + 1; k < bodies.length; k++) {
        const A = bodies[i],
          B = bodies[k];
        if (A.fixed && B.fixed) continue;
        if (A.group && A.group === B.group) continue;
        const a = boxes[i],
          b = boxes[k];
        if (a[0] > b[2] || b[0] > a[2] || a[1] > b[3] || b[1] > a[3]) continue;
        if (joined(W, A, B)) continue; // joined parts do not collide with each other
        pairs.push([A, B]);
        if (!A.fixed && !B.fixed) near.push([A, B]);
      }
    // a body welded or hinged into the land is planted in it: it does not also collide with it (the two would fight)
    const planted = new Set(W.joints.filter((j) => !j.B && j.mech !== "rope" && j.mech !== "none").map((j) => j.A));
    // sleep: an island (bodies joined, or touching last step) that has all been still for a while stops simulating
    // until something wakes it: a touch from a moving body, the hand, a joint made or cut, a crank, an etherion change
    sleepIslands(W, near);
    for (const b of bodies)
      if (b.asleep) {
        b.invM = 0;
        b.invI = 0;
      }
    const dyn = bodies.filter((b) => !b.fixed && !b.asleep);
    for (const b of bodies) {
      b.axial = 0;
      b.moment = 0;
      b.changedPaid = false;
    }
    pairs = pairs.filter(([A, B]) => !((A.fixed || A.asleep) && (B.fixed || B.asleep)));
    const landers = dyn.filter((b, i) => {
      if (planted.has(b)) return false;
      const bb = boxes[bodies.indexOf(b)];
      const x0 = bb[0],
        x1 = bb[2];
      let top = -Infinity;
      for (let x = x0; x <= x1 + W.land.dx; x += W.land.dx) top = Math.max(top, landH(W.land, Math.min(x, x1)));
      return bb[1] <= top;
    });
    const touching = new Map();
    const touch = (a, b) => {
      if (!a || !b) return;
      if (!touching.has(a.id)) touching.set(a.id, new Set());
      if (!touching.has(b.id)) touching.set(b.id, new Set());
      touching.get(a.id).add(b.id);
      touching.get(b.id).add(a.id);
    };
    const fields = dyn.map((b) => fieldForces(W, b));
    let windWork = 0;

    for (let sub = 0; sub < SUB; sub++) {
      // integrate
      for (let i = 0; i < dyn.length; i++) {
        const b = dyn[i];
        b.v0x = b.vx;
        b.v0y = b.vy;
        b.w0 = b.w;
        const fx = fields[i][0] + b.fx + b.lfx,
          fy = fields[i][1] + b.fy + b.lfy;
        b.vx += (fx / b.m) * h;
        b.vy += (fy / b.m) * h;
        b.px = b.x;
        b.py = b.y;
        b.pa = b.a;
        b.x += b.vx * h;
        b.y += b.vy * h;
        b.a += b.w * h;
      }
      // joints: two passes a substep, alternating order (one pass leaves a welded loop shivering by microns, and a
      // body resting on it creeps)
      for (const j of W.joints) {
        if (j.winch && j.winch.v) {
          // the winch reels a substep at a time; shortening a rope under tension is the cranker's work
          const nl = Math.max(j.winch.min, Math.min(j.winch.max, j.L - j.winch.v * h));
          W.work.winch += (j.lastF || 0) * (j.L - nl);
          j.L = nl;
        }
        j.lam = 0;
        j.lamA = 0;
        j.fx = 0;
        j.fy = 0;
      }
      for (let it = 0; it < JOINT_PASSES; it++)
        for (let k = 0; k < W.joints.length; k++) {
          const j = W.joints[(it + sub) & 1 ? W.joints.length - 1 - k : k];
          const A = j.A,
            B = j.B;
          if (j.mech === "none") continue;
          if (A.asleep && (!B || B.asleep || B.fixed)) continue;
          const [pa, pb] = LAB.jointPoints(j);
          const rAx = pa[0] - A.x,
            rAy = pa[1] - A.y;
          const rBx = B ? pb[0] - B.x : 0,
            rBy = B ? pb[1] - B.y : 0;
          const dx = pa[0] - pb[0],
            dy = pa[1] - pb[1];
          const len = Math.hypot(dx, dy);
          let dl = 0;
          const at = j.compliance / h2;
          if (j.mech === "rope") {
            if (len > j.L) dl = correct(A, B, dx, dy, rAx, rAy, rBx, rBy, at, len - j.L, j.lam);
          } else dl = correct(A, B, dx, dy, rAx, rAy, rBx, rBy, at, len, j.lam);
          if (dl) {
            const nx = dx / len,
              ny = dy / len;
            j.lam += dl;
            j.fx += (dl * nx) / h2;
            j.fy += (dl * ny) / h2;
            strainFrom(A, (dl * nx) / h2, (dl * ny) / h2, pa[0], pa[1]);
            strainFrom(B, (-dl * nx) / h2, (-dl * ny) / h2, pb[0], pb[1]);
          }
          if (j.mech === "weld") {
            const c = (B ? B.a : 0) - A.a - j.ref;
            const w = (A.invI || 0) + (B ? B.invI || 0 : 0);
            if (w > 0 && Math.abs(c) > 1e-12) {
              const dla = -c / w;
              A.a -= dla * (A.invI || 0);
              if (B) B.a += dla * (B.invI || 0);
              j.lamA += dla;
              // the weld's torque bends what it holds, if it holds it off-centre (a cantilever)
              momentFrom(A, -dla / h2, pa[0], pa[1]);
              if (B) momentFrom(B, dla / h2, pb[0], pb[1]);
            }
          }
        }
      for (const j of W.joints) {
        const f = Math.hypot(j.fx, j.fy);
        j.lamSum += f * h2;
        j.lamASum += Math.abs(j.lamA);
        if (j.mech === "rope") j.lastF = f;
      }
      // contacts
      const contacts = [];
      const add = (A, B, list) => {
        for (const c of list) contacts.push([A, B, ...c]);
      };
      const tmp = [];
      for (const [A, B] of pairs) {
        tmp.length = 0;
        narrow(A, B, tmp);
        add(A, B, tmp);
      }
      for (const b of landers) {
        tmp.length = 0;
        collideLand(W, b, tmp);
        add(b, null, tmp);
      }
      // alternate the order each substep, so the Gauss-Seidel sweep has no favourite side (a one-way sweep creeps)
      // each contact measures its penetration as it is now (after the contacts solved before it), as XPBD does: a stale
      // depth over-corrects. The order flips every substep, so the solver has no favourite corner (a one-way sweep
      // sets stacks creeping); anchoring each contact when it is first solved keeps a stack still to 1e-8 m/s
      for (const c of contacts) c.push(0, null, null);
      for (let pass = 0; pass < 1; pass++) {
        for (let k = 0; k < contacts.length; k++) {
          const c = contacts[(pass + sub) & 1 ? contacts.length - 1 - k : k];
          const [A, B, nx, ny, , pax, pay, pbx, pby] = c;
          // anchored when first solved, after the contacts before it have moved the bodies
          if (!c[10]) {
            c[10] = toLocal(A, pax, pay);
            c[11] = B ? toLocal(B, pbx, pby) : [pbx, pby];
          }
          const lA = c[10],
            lB = c[11];
          const [qax, qay] = toWorld(A, lA[0], lA[1]);
          const [qbx, qby] = B ? toWorld(B, lB[0], lB[1]) : lB;
          const d = (qax - qbx) * nx + (qay - qby) * ny;
          if (d <= 0) continue;
          const rAx = qax - A.x,
            rAy = qay - A.y;
          const rBx = B ? qbx - B.x : 0,
            rBy = B ? qby - B.y : 0;
          const dl = correct(A, B, nx * d, ny * d, rAx, rAy, rBx, rBy, 0, d);
          if (!dl) continue;
          c[9] += dl;
          touch(A, B);
          strainFrom(A, (dl * nx) / h2, (dl * ny) / h2, qax, qay);
          if (B) strainFrom(B, (-dl * nx) / h2, (-dl * ny) / h2, qbx, qby);
        }
      }
      // static friction, after every normal: undo the sliding of each contact point this substep, if friction holds it
      // (in alternating order, as the normals)
      for (let k = 0; k < contacts.length; k++) {
        const c = contacts[sub & 1 ? contacts.length - 1 - k : k];
        const [A, B, nx, ny, , , , pbx, , dl, lA, lB] = c;
        if (!dl) continue;
        const mu = Math.sqrt(MATERIALS[A.mat].friction * MATERIALS[B ? B.mat : landMat(W.land, pbx)].friction);
        const nowA = toWorld(A, lA[0], lA[1]);
        const prevA = toWorldPrev(A, lA[0], lA[1]);
        let dpx = nowA[0] - prevA[0],
          dpy = nowA[1] - prevA[1];
        let nowB = lB;
        if (B) {
          nowB = toWorld(B, lB[0], lB[1]);
          const prevB = toWorldPrev(B, lB[0], lB[1]);
          dpx -= nowB[0] - prevB[0];
          dpy -= nowB[1] - prevB[1];
        }
        const dn = dpx * nx + dpy * ny;
        const tx = dpx - dn * nx,
          ty = dpy - dn * ny;
        const tl = Math.hypot(tx, ty);
        if (tl > 1e-12) {
          const ux = tx / tl,
            uy = ty / tl;
          const sAx = nowA[0] - A.x,
            sAy = nowA[1] - A.y;
          const sBx = B ? nowB[0] - B.x : 0,
            sBy = B ? nowB[1] - B.y : 0;
          let w = 0;
          if (A.invM) {
            const rn = cross(sAx, sAy, ux, uy);
            w += A.invM + rn * rn * A.invI;
          }
          if (B && B.invM) {
            const rn = cross(sBx, sBy, ux, uy);
            w += B.invM + rn * rn * B.invI;
          }
          if (w > 0 && tl / w < mu * Math.abs(dl)) correct(A, B, tx, ty, sAx, sAy, sBx, sBy, 0, tl);
        }
      }
      // velocities from positions
      for (const b of dyn) {
        b.vx = (b.x - b.px) / h;
        b.vy = (b.y - b.py) / h;
        b.w = (b.a - b.pa) / h;
      }
      // velocity pass: per contact, dynamic friction from what is left of its budget (h μ fn), then the normal
      // (restitution, and no pop out of a penetration). Three sweeps, forward, back, forward: one sweep leaves the spin a
      // single corner's impulse makes, and the next contact's friction turns it into sliding
      for (const c of contacts) c[12] = -1;
      for (let pass = 0; pass < 3; pass++)
      for (let k = 0; k < contacts.length; k++) {
        const c = contacts[(pass + sub) & 1 ? contacts.length - 1 - k : k];
        const [A, B, nx, ny, , , , pbx, , dl, lA, lB] = c;
        if (!dl) continue;
        const pA = toWorld(A, lA[0], lA[1]);
        const pB = B ? toWorld(B, lB[0], lB[1]) : lB;
        const rAx = pA[0] - A.x,
          rAy = pA[1] - A.y;
        const rBx = B ? pB[0] - B.x : 0,
          rBy = B ? pB[1] - B.y : 0;
        const vAx = A.vx - A.w * rAy,
          vAy = A.vy + A.w * rAx;
        const vBx = B ? B.vx - B.w * rBy : 0,
          vBy = B ? B.vy + B.w * rBx : 0;
        const rvx = vAx - vBx,
          rvy = vAy - vBy;
        const vn = rvx * nx + rvy * ny; // > 0: closing
        const v0Ax = A.v0x - A.w0 * rAy,
          v0Ay = A.v0y + A.w0 * rAx;
        const v0Bx = B ? B.v0x - B.w0 * rBy : 0,
          v0By = B ? B.v0y + B.w0 * rBx : 0;
        const vn0 = (v0Ax - v0Bx) * nx + (v0Ay - v0By) * ny;
        const gh = 2 * LAB.gravityAt(W, A.x, A.y) * h;
        const e = vn0 > gh ? Math.min(MATERIALS[A.mat].restitution, B ? MATERIALS[B.mat].restitution : 0) : 0;
        const target = -e * Math.max(vn0, 0);
        const tx = rvx - vn * nx,
          ty = rvy - vn * ny;
        const vt = Math.hypot(tx, ty);
        if (c[12] < 0) {
          const mu = 0.8 * Math.sqrt(MATERIALS[A.mat].friction * MATERIALS[B ? B.mat : landMat(W.land, pbx)].friction);
          c[12] = h * mu * (Math.abs(dl) / h2) * ((A.invM || 0) + (B ? B.invM || 0 : 0));
        }
        if (vt > 1e-9 && c[12] > 0) {
          const dv = Math.min(c[12], vt);
          c[12] -= dv;
          impulse(A, B, (-tx / vt) * dv, (-ty / vt) * dv, rAx, rAy, rBx, rBy);
        }
        // the normal part last, so the pop out of a penetration never becomes speed (no free energy)
        const vAx2 = A.vx - A.w * rAy,
          vAy2 = A.vy + A.w * rAx;
        const vBx2 = B ? B.vx - B.w * rBy : 0,
          vBy2 = B ? B.vy + B.w * rBx : 0;
        const vn2 = (vAx2 - vBx2) * nx + (vAy2 - vBy2) * ny;
        if (vn2 > target || vn2 < target - 1e-9) impulse(A, B, nx * (target - vn2), ny * (target - vn2), rAx, rAy, rBx, rBy);
      }
      // the hand: it drives the held point toward the hand at a walking pace, with an arm that can only pull so hard
      // (a velocity drive: a stiff positional hold would fling light parts)
      if (W.grab && !W.grab.b.asleep) {
        const G = W.grab;
        const b = G.b;
        const [px, py] = toWorld(b, G.l[0], G.l[1]);
        let wx = (G.tx - px) / 0.12,
          wy = (G.ty - py) / 0.12;
        const sp = Math.hypot(wx, wy);
        if (sp > 10) {
          wx *= 10 / sp;
          wy *= 10 / sp;
        }
        const rx = px - b.x,
          ry = py - b.y;
        const vx = b.vx - b.w * ry,
          vy = b.vy + b.w * rx;
        let dvx = wx - vx,
          dvy = wy - vy;
        const cap = (G.maxForce * h) / b.m; // the arm's limit, as a speed change this substep
        const dv = Math.hypot(dvx, dvy);
        if (dv > cap) {
          dvx *= cap / dv;
          dvy *= cap / dv;
        }
        // the arm also holds against gravity (its limit includes the part's weight)
        impulse(b, null, dvx, dvy, rx, ry, 0, 0);
        if (G.angle !== undefined) {
          const c = b.a - G.angle;
          b.w += (-c / 0.1 - b.w) * Math.min(1, 30 * h);
        }
        W.work.player += 0; // the hand's work is the player's (not counted: no bar runs with a hand)
      }
      // joint damping (velocity level): the shiver of a rigid loop and the bounce of a rope die away
      for (const j of W.joints) {
        const k = Math.min(1, (LAB.JOINTS[j.kind].damping || 0) * h);
        if (!k || j.mech === "none") continue;
        const A = j.A,
          B = j.B;
        const [pa, pb] = LAB.jointPoints(j);
        const rAx = pa[0] - A.x,
          rAy = pa[1] - A.y;
        const rBx = B ? pb[0] - B.x : 0,
          rBy = B ? pb[1] - B.y : 0;
        let rvx = A.vx - A.w * rAy - (B ? B.vx - B.w * rBy : 0);
        let rvy = A.vy + A.w * rAx - (B ? B.vy + B.w * rBx : 0);
        if (j.mech === "rope") {
          const dx = pa[0] - pb[0],
            dy = pa[1] - pb[1];
          const len = Math.hypot(dx, dy);
          if (len < j.L || len < 1e-9) continue; // a slack rope does nothing
          const vn = (rvx * dx + rvy * dy) / len;
          rvx = (vn * dx) / len;
          rvy = (vn * dy) / len;
        }
        impulse(A, B, -rvx * k, -rvy * k, rAx, rAy, rBx, rBy);
        if (j.mech === "weld") {
          const wr = A.w - (B ? B.w : 0);
          const w = (A.invI || 0) + (B ? B.invI || 0 : 0);
          if (w) {
            const J = (-wr * k) / w;
            A.w += J * (A.invI || 0);
            if (B) B.w -= J * (B.invI || 0);
          }
        }
      }
      // motors (velocity level, capped torque)
      for (const j of W.joints) {
        if (!j.motor || !j.motor.on) continue;
        const A = j.A,
          B = j.B;
        const wr = (B ? B.w : 0) - A.w;
        const w = (A.invI || 0) + (B ? B.invI || 0 : 0);
        if (!w) continue;
        let J = (j.motor.speed - wr) / w;
        const cap = j.motor.maxTorque * h;
        J = Math.max(-cap, Math.min(cap, J));
        A.w -= J * (A.invI || 0);
        if (B) B.w += J * (B.invI || 0);
        W.work.motor += J * ((B ? B.w : 0) - A.w);
      }
      for (let i = 0; i < dyn.length; i++) {
        const b = dyn[i];
        if (b.lfx || b.lfy) W.work.lines += (b.lfx * b.vx + b.lfy * b.vy) * h; // a field line's work (paid in ether)
        if (W.air) {
          // the work of the air (wind in, drag out), counted for the energy bar; gravity and buoyancy are in E
          const g = LAB.gravityAt(W, b.x, b.y) * b.rate * b.rate;
          const fyNoG = fields[i][1] + (b.m - AIR.rho * b.V) * g;
          windWork += (fields[i][0] * b.vx + fyNoG * b.vy) * h;
        }
      }
    }
    W.work.wind += windWork;
    // sleeping neighbours stay neighbours (their contacts were not computed this step)
    for (const [id, set] of W.touching) {
      const a = bodies.find((b) => b.id === id);
      if (!a || !a.asleep) continue;
      for (const o of set) {
        const b = bodies.find((x) => x.id === o);
        if (b && (b.asleep || b.fixed)) touch(a, b);
      }
    }
    W.touching = touching;

    // joint forces (the mean over the step) and breaking
    for (const j of W.joints.slice()) {
      if (j.A.asleep && (!j.B || j.B.asleep || j.B.fixed)) continue; // asleep: it carries what it carried
      j.force = j.lamSum / h2 / SUB;
      j.torque = j.lamASum / h2 / SUB;
      let why = "";
      if (!j.unbreakable && j.force > j.rating) why = "force";
      else if (!j.unbreakable && j.mech === "weld" && j.torque > j.torqueRating) why = "torque";
      else if (j.land && landH(W.land, j.lb[0]) < j.lb[1] - LAB.LAND_ANCHOR_DIG) why = "land";
      else if (j.mech === "none") {
        const [pa, pb] = LAB.jointPoints(j);
        if (Math.hypot(pa[0] - pb[0], pa[1] - pb[1]) > j.L) why = "stretched";
      }
      if (why) {
        LAB.removeJoint(W, j);
        W.events.push({ t: W.t, type: "break", joint: j.id, kind: j.kind, why, force: j.force });
      }
    }
    // strain: the mean axial load over the step, against what the part can bear (its section × strength)
    for (const b of bodies) {
      if (b.asleep) {
        massProps(b); // give back the mass the solver took while it slept
        continue;
      }
      const mat = MATERIALS[b.mat];
      const t = b.shape === "circle" ? 2 * R(b) : 2 * Math.min(HW(b), HH(b));
      const section = t * b.depth * b.s;
      b.strainRaw = Math.max(-1, Math.min(1, b.axial / SUB / (mat.strength * section)));
      // bending stress at the faces, 6M / (depth t²); + means the + face (local +y, or +x on a tall part) stretched
      const sign = b.hw >= b.hh ? -1 : 1;
      b.bendRaw = b.shape === "box" ? Math.max(-1, Math.min(1, (sign * 6 * b.moment) / SUB / (mat.strength * b.depth * b.s * t * t))) : 0;
    }
    const E1 = LAB.energy(W);
    W.lastDE = E1 - E0;
    W.lastWork = W.work.motor + W.work.winch + W.work.wind + W.work.lines - work0;
    if (LAB.etherStep) LAB.etherStep(W, DT, E1 - E0 - W.lastWork);
    if (LAB.fieldsPost) LAB.fieldsPost(W, DT);
    W.t += DT;
    W.steps++;
  };
  function toWorldPrev(b, lx, ly) {
    const c = Math.cos(b.pa),
      s = Math.sin(b.pa);
    return [b.px + c * lx - s * ly, b.py + s * lx + c * ly];
  }

  function sleepIslands(W, near) {
    const S = LAB.SLEEP;
    const dynb = W.bodies.filter((b) => !b.fixed);
    const parent = new Map();
    for (const b of dynb) parent.set(b.id, b.id);
    const find = (id) => {
      while (parent.get(id) !== id) {
        parent.set(id, parent.get(parent.get(id)));
        id = parent.get(id);
      }
      return id;
    };
    const unite = (a, b) => {
      a = find(a);
      b = find(b);
      if (a !== b) parent.set(a, b);
    };
    for (const j of W.joints) if (j.B && parent.has(j.A.id) && parent.has(j.B.id)) unite(j.A.id, j.B.id);
    for (const [id, set] of W.touching) if (parent.has(id)) for (const o of set) if (parent.has(o)) unite(id, o);
    // and anything about to touch: a body that will hit a sleeper this step wakes it before the hit, not after
    for (const [A, B] of near) unite(A.id, B.id);
    const awake = new Set();
    for (const b of dynb) {
      const still = Math.hypot(b.vx, b.vy) < S.v && Math.abs(b.w) < S.w;
      b.sleepT = still ? (b.sleepT || 0) + DT : 0;
      if (b.wake || b.sleepT < S.time) awake.add(find(b.id));
      b.wake = false;
    }
    for (const j of W.joints) {
      const busy = (j.winch && (j.crank || j.winch.v)) || (j.motor && j.motor.on && j.motor.maxTorque > 0);
      if (!busy) continue;
      if (parent.has(j.A.id)) awake.add(find(j.A.id));
      if (j.B && parent.has(j.B.id)) awake.add(find(j.B.id));
    }
    if (W.grab && parent.has(W.grab.b.id)) awake.add(find(W.grab.b.id));
    for (const b of dynb) {
      const sleep = !awake.has(find(b.id));
      if (sleep && !b.asleep) b.vx = b.vy = b.w = 0;
      if (!sleep && b.asleep) b.sleepT = 0;
      b.asleep = sleep;
    }
  }

  /** a hash of the world, for the determinism bar */
  LAB.hash = function (W) {
    let h = 2166136261 >>> 0;
    const mix = (v) => {
      const s = String(Math.round(v * 1e6));
      for (let i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619) >>> 0;
    };
    for (const b of W.bodies) {
      mix(b.x);
      mix(b.y);
      mix(b.a);
      for (const el of LAB.ELEMENTS) mix(b.e[el]);
      if (b.crystal) mix(b.crystal.store);
    }
    mix(W.joints.length);
    return h.toString(16);
  };
})(typeof window !== "undefined" ? window : globalThis);
