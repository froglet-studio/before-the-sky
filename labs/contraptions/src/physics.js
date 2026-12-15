/* Contraptions lab — the rigid-body layer (ENGINE F4), in three dimensions (round 3).
   Extended position-based dynamics (Müller et al. 2020, "Detailed Rigid Body Simulation with Extended Position Based
   Dynamics"): many substeps, one solver pass each. Boxes and balls on a heightfield land. Joints are made and broken
   at runtime between any two bodies, a body and the land, or a body and the vessel; each reports the force it carries,
   so it breaks at its rating.
   Deterministic: a fixed step, a fixed order, a seeded stream, no Math.random. It never touches the DOM.

   Conventions: y is up. A body's pose is its centre (x, y, z) and a quaternion `o` = [x, y, z, w]; `a` reads (and sets)
   its turn about the world's z axis, so a scene laid out in the x-y plane reads as it did in the 2D slice. */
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

  /* ── vectors and quaternions ── */
  const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
  const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
  const vlen = (a) => Math.hypot(a[0], a[1], a[2]);
  const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
  const qmul = (a, b) => [
    a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
    a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
    a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
    a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
  ];
  const qconj = (q) => [-q[0], -q[1], -q[2], q[3]];
  // rotate (x, y, z) by q
  function qrot(q, x, y, z) {
    const qx = q[0], qy = q[1], qz = q[2], qw = q[3];
    const tx = 2 * (qy * z - qz * y), ty = 2 * (qz * x - qx * z), tz = 2 * (qx * y - qy * x);
    return [x + qw * tx + qy * tz - qz * ty, y + qw * ty + qz * tx - qx * tz, z + qw * tz + qx * ty - qy * tx];
  }
  // rotate by the inverse of q
  function qrotInv(q, x, y, z) {
    const qx = -q[0], qy = -q[1], qz = -q[2], qw = q[3];
    const tx = 2 * (qy * z - qz * y), ty = 2 * (qz * x - qx * z), tz = 2 * (qx * y - qy * x);
    return [x + qw * tx + qy * tz - qz * ty, y + qw * ty + qz * tx - qx * tz, z + qw * tz + qx * ty - qy * tx];
  }
  function qaxis(ax, ay, az, angle) {
    const l = Math.hypot(ax, ay, az) || 1;
    const s = Math.sin(angle / 2) / l;
    return [ax * s, ay * s, az * s, Math.cos(angle / 2)];
  }
  function qnormalize(q) {
    const l = Math.hypot(q[0], q[1], q[2], q[3]) || 1;
    q[0] /= l;
    q[1] /= l;
    q[2] /= l;
    q[3] /= l;
    return q;
  }
  // the rotation vector (axis × angle) that takes orientation `from` to `to`
  function qdiff(to, from) {
    const e = qmul(to, qconj(from));
    const s = e[3] < 0 ? -2 : 2;
    return [e[0] * s, e[1] * s, e[2] * s];
  }
  LAB.vec = { dot, cross, len: vlen, sub, qmul, qconj, qrot, qrotInv, qaxis, qnormalize, qdiff };
  LAB.TOUGH = 0.15; // s: how long a joint must carry more than its rating before it parts
  const DEPEN = 3; // m/s: the fastest two overlapping parts are pushed apart
  // How much of a contact's depth to take out this substep. What this substep's own motion closed is taken out whole
  // (a moving part stops at the surface); an overlap that was there before (a part made or let go inside another, a
  // deep hit) comes out at DEPEN at most. Taken out in one go it would throw the parts apart with energy from nowhere.
  const DEEP = 0.005; // only an overlap this deep at the start of a substep is treated as "sunk" and pushed out slowly
  const pushOut = (d, before) => (before > DEEP ? Math.min(d, Math.max(0, d - before) + Math.min(before, (DEPEN * LAB.DT) / LAB.SUB)) : d);
  const SPECULATIVE = 0.02; // m: a face manifold keeps corners this far clear of the other face
  const JOINT_PASSES = 4; // 2 leave a welded 3D frame shivering too hard to sleep; 3 settle it; 4 for margin

  /* ── the land: a heightfield over x and z that you can dig and raise (its own lab is Lab 2) ── */
  function makeLand(o) {
    const nx = o.n || 401,
      nz = o.nz || 121;
    const land = {
      x0: o.x0 ?? -100,
      z0: o.z0 ?? -30,
      dx: o.dx || 0.5,
      nx,
      nz,
      h: new Float64Array(nx * nz),
      mat: new Array(nx * nz).fill(o.mat || "soil"),
      paved: o.paved || null, // a paved floor the view draws: [x0, z0, x1, z1] (looks only)
      version: 0, // bumped by every edit (the view re-meshes when it changes)
    };
    for (let i = 0; i < nx; i++)
      for (let k = 0; k < nz; k++) land.h[i * nz + k] = o.height ? o.height(land.x0 + i * land.dx, land.z0 + k * land.dx) : 0;
    return land;
  }
  function landH(land, x, z = 0) {
    const fx = (x - land.x0) / land.dx,
      fz = (z - land.z0) / land.dx;
    const i = Math.max(0, Math.min(land.nx - 2, Math.floor(fx))),
      k = Math.max(0, Math.min(land.nz - 2, Math.floor(fz)));
    const tx = Math.max(0, Math.min(1, fx - i)),
      tz = Math.max(0, Math.min(1, fz - k));
    const h = land.h,
      n = land.nz;
    return (h[i * n + k] * (1 - tx) + h[(i + 1) * n + k] * tx) * (1 - tz) + (h[i * n + k + 1] * (1 - tx) + h[(i + 1) * n + k + 1] * tx) * tz;
  }
  function landNormal(land, x, z = 0) {
    const fx = (x - land.x0) / land.dx,
      fz = (z - land.z0) / land.dx;
    const i = Math.max(0, Math.min(land.nx - 2, Math.floor(fx))),
      k = Math.max(0, Math.min(land.nz - 2, Math.floor(fz)));
    const tx = Math.max(0, Math.min(1, fx - i)),
      tz = Math.max(0, Math.min(1, fz - k));
    const h = land.h,
      n = land.nz;
    const h00 = h[i * n + k], h10 = h[(i + 1) * n + k], h01 = h[i * n + k + 1], h11 = h[(i + 1) * n + k + 1];
    const sx = ((h10 - h00) * (1 - tz) + (h11 - h01) * tz) / land.dx,
      sz = ((h01 - h00) * (1 - tx) + (h11 - h10) * tx) / land.dx;
    const l = Math.hypot(sx, 1, sz);
    return [-sx / l, 1 / l, -sz / l];
  }
  function landMat(land, x, z = 0) {
    const i = Math.max(0, Math.min(land.nx - 1, Math.round((x - land.x0) / land.dx))),
      k = Math.max(0, Math.min(land.nz - 1, Math.round((z - land.z0) / land.dx)));
    return land.mat[i * land.nz + k];
  }
  /** raise (amount > 0) or dig (amount < 0) a smooth bump of the given radius */
  function editLand(land, x, radius, amount, z = 0) {
    const i0 = Math.max(0, Math.floor((x - radius - land.x0) / land.dx)),
      i1 = Math.min(land.nx - 1, Math.ceil((x + radius - land.x0) / land.dx));
    const k0 = Math.max(0, Math.floor((z - radius - land.z0) / land.dx)),
      k1 = Math.min(land.nz - 1, Math.ceil((z + radius - land.z0) / land.dx));
    for (let i = i0; i <= i1; i++)
      for (let k = k0; k <= k1; k++) {
        const d = Math.hypot(land.x0 + i * land.dx - x, land.z0 + k * land.dx - z);
        if (d < radius) land.h[i * land.nz + k] += amount * 0.5 * (1 + Math.cos((Math.PI * d) / radius));
      }
    land.version++;
  }
  LAB.landH = landH;
  LAB.landNormal = landNormal;
  LAB.landMat = landMat;
  LAB.editLand = editLand;
  /** dig (amount < 0) or raise the land, and wake what stands near it */
  LAB.dig = function (W, x, radius, amount, z = 0) {
    editLand(W.land, x, radius, amount, z);
    LAB.wakeNear(W, x, radius, z);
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
      work: { motor: 0, winch: 0, wind: 0, ether: 0, player: 0, lines: 0, sound: 0, forge: 0, land: 0 },
      loss: { heat: 0, light: 0, slide: 0, air: 0 }, // energy that left as heat or light (the bars count it)
      unexplained: 0,
      events: [],
      grab: null,
      ether: o.ether !== false,
      touching: new Map(), // body id → Set of body ids in contact last step (Lines: what touches can exchange)
      ghost: new Set(), // pairs of parts passing through each other until they are clear (see removeJoint)
      hits: [], // this step's hardest new contacts (the page's sound and sparks read it)
    };
  };
  LAB.gravityAt = (W, x, y) => (W.gravity ? W.gravity(x, y) : W.gScale * G0);

  /* ── bodies ── */
  const BodyProto = {
    get a() {
      const q = this.o;
      return Math.atan2(2 * (q[3] * q[2] + q[0] * q[1]), 1 - 2 * (q[1] * q[1] + q[2] * q[2]));
    },
    set a(v) {
      this.o = qaxis(0, 0, 1, v);
    },
    get w() {
      return this.wz;
    },
    set w(v) {
      this.wz = v;
    },
    get depth() {
      return 2 * this.hd;
    },
  };
  /** make a body. `a` turns it about z (as the 2D slice did); extra.z places it in depth; extra.o is a full orientation */
  LAB.addBody = function (W, spec, x, y, a = 0, extra = {}) {
    const mat = MATERIALS[spec.mat];
    const b = Object.create(BodyProto);
    Object.assign(b, {
      id: W.nextId++,
      kind: extra.kind || spec.kind || "part",
      shape: spec.shape,
      hw: spec.hw || 0,
      hh: spec.hh || 0,
      hd: spec.hd ?? (spec.shape === "circle" ? spec.r : (spec.depth || 0.5) / 2),
      r: spec.r || 0,
      mat: spec.mat,
      fixed: !!extra.fixed,
      group: extra.group || 0,
      x,
      y,
      z: extra.z || 0,
      o: extra.o ? extra.o.slice() : qaxis(0, 0, 1, a),
      vx: 0,
      vy: 0,
      vz: 0,
      wx: 0,
      wy: 0,
      wz: 0,
      px: x,
      py: y,
      pz: extra.z || 0,
      po: [0, 0, 0, 1],
      v0: [0, 0, 0],
      w0: [0, 0, 0],
      fx: 0,
      fy: 0,
      fz: 0,
      lfx: 0,
      lfy: 0,
      lfz: 0,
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
    });
    b.po = b.o.slice();
    b.area0 = b.shape === "circle" ? Math.PI * b.r * b.r : 4 * b.hw * b.hh; // the x-y outline (the slice's measure)
    b.vol0 = b.shape === "circle" ? (4 / 3) * Math.PI * b.r * b.r * b.r : 8 * b.hw * b.hh * b.hd;
    b.m0 = mat.density * b.vol0;
    if (extra.mass || spec.mass) b.m0 = extra.mass || spec.mass;
    massProps(b);
    W.bodies.push(b);
    return b;
  };
  function massProps(b) {
    b.m = b.m0 * b.fM + (b.contents ? b.contents.reduce((a, o) => a + o.m, 0) : 0); // contents keep their weight
    const s2 = b.s * b.s;
    if (b.shape === "circle") {
      const I = 0.4 * b.m * b.r * b.r * s2;
      b.Ib = [I, I, I];
    } else {
      const k = (b.m * s2) / 3;
      b.Ib = [k * (b.hh * b.hh + b.hd * b.hd), k * (b.hw * b.hw + b.hd * b.hd), k * (b.hw * b.hw + b.hh * b.hh)];
    }
    b.I = b.Ib[2]; // about its own z: the slice's inertia, and the scale the etherion layer's energy sums use
    b.invM = b.fixed ? 0 : 1 / b.m;
    b.invIb = b.fixed ? [0, 0, 0] : [1 / b.Ib[0], 1 / b.Ib[1], 1 / b.Ib[2]];
    b.V = b.vol0 * b.s * b.s * b.s; // volume: Space scales all three dimensions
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
    // what it touched or was joined to wakes: its support, or its load, is gone
    const near = W.touching.get(b.id);
    for (const o of W.bodies) if (near && near.has(o.id)) o.wake = true;
    for (const j of W.joints) if (j.A === b || j.B === b) (j.A === b ? j.B : j.A) && ((j.A === b ? j.B : j.A).wake = true);
    W.bodies = W.bodies.filter((o) => o !== b);
    W.joints = W.joints.filter((j) => j.A !== b && j.B !== b);
    if (W.grab && W.grab.b === b) W.grab = null;
  };
  const HW = (b) => b.hw * b.s;
  const HH = (b) => b.hh * b.s;
  const HD = (b) => b.hd * b.s;
  const R = (b) => b.r * b.s;
  LAB.extent = (b) => (b.shape === "circle" ? [R(b), R(b), R(b)] : [HW(b), HH(b), HD(b)]);

  function toWorld(b, lx, ly, lz = 0) {
    const v = qrot(b.o, lx, ly, lz);
    v[0] += b.x;
    v[1] += b.y;
    v[2] += b.z;
    return v;
  }
  function toLocal(b, wx, wy, wz = b.z) {
    return qrotInv(b.o, wx - b.x, wy - b.y, wz - b.z);
  }
  function toWorldPrev(b, lx, ly, lz) {
    const v = qrot(b.po, lx, ly, lz);
    v[0] += b.px;
    v[1] += b.py;
    v[2] += b.pz;
    return v;
  }
  LAB.toWorld = toWorld;
  LAB.toLocal = toLocal;
  /** a body's three axes in the world */
  function axes(b) {
    return [qrot(b.o, 1, 0, 0), qrot(b.o, 0, 1, 0), qrot(b.o, 0, 0, 1)];
  }
  LAB.axes = axes;
  function corners(b) {
    const e = LAB.extent(b);
    const out = [];
    for (let i = 0; i < 8; i++) out.push(toWorld(b, i & 1 ? e[0] : -e[0], i & 2 ? e[1] : -e[1], i & 4 ? e[2] : -e[2]));
    return out;
  }
  LAB.corners = corners;
  /** axis-aligned bounds: [x0, y0, z0, x1, y1, z1] */
  function aabb(b) {
    if (b.shape === "circle") {
      const r = R(b);
      return [b.x - r, b.y - r, b.z - r, b.x + r, b.y + r, b.z + r];
    }
    const [u, v, w] = axes(b);
    const hw = HW(b),
      hh = HH(b),
      hd = HD(b);
    const ex = Math.abs(u[0]) * hw + Math.abs(v[0]) * hh + Math.abs(w[0]) * hd,
      ey = Math.abs(u[1]) * hw + Math.abs(v[1]) * hh + Math.abs(w[1]) * hd,
      ez = Math.abs(u[2]) * hw + Math.abs(v[2]) * hh + Math.abs(w[2]) * hd;
    return [b.x - ex, b.y - ey, b.z - ez, b.x + ex, b.y + ey, b.z + ez];
  }
  LAB.aabb = aabb;
  /** is the world point inside body b */
  LAB.contains = function (b, x, y, z = b.z, pad = 0) {
    if (b.shape === "circle") return Math.hypot(x - b.x, y - b.y, z - b.z) <= R(b) + pad;
    const l = toLocal(b, x, y, z);
    return Math.abs(l[0]) <= HW(b) + pad && Math.abs(l[1]) <= HH(b) + pad && Math.abs(l[2]) <= HD(b) + pad;
  };
  /** the first thing a ray meets: { b, t, p, n } (b null for the land), or null. `skip` is a Set of bodies to pass through */
  LAB.raycast = function (W, o, d, maxT = 80, skip = null, pad = 0) {
    let best = null;
    for (const b of W.bodies) {
      if (skip && skip.has(b)) continue;
      let t = -1,
        n = null;
      if (b.shape === "circle") {
        const r = R(b) + pad;
        const ox = o[0] - b.x, oy = o[1] - b.y, oz = o[2] - b.z;
        const bq = ox * d[0] + oy * d[1] + oz * d[2];
        const c = ox * ox + oy * oy + oz * oz - r * r;
        const disc = bq * bq - c;
        if (disc < 0) continue;
        t = -bq - Math.sqrt(disc);
        if (t < 0) continue;
        n = [(ox + d[0] * t) / r, (oy + d[1] * t) / r, (oz + d[2] * t) / r];
      } else {
        const lo = toLocal(b, o[0], o[1], o[2]),
          ld = qrotInv(b.o, d[0], d[1], d[2]);
        const e = [HW(b) + pad, HH(b) + pad, HD(b) + pad];
        let t0 = 0,
          t1 = maxT,
          ax = -1,
          sg = 0;
        let miss = false;
        for (let i = 0; i < 3; i++) {
          if (Math.abs(ld[i]) < 1e-12) {
            if (Math.abs(lo[i]) > e[i]) miss = true;
            continue;
          }
          let ta = (-e[i] - lo[i]) / ld[i],
            tb = (e[i] - lo[i]) / ld[i];
          let s = -1;
          if (ta > tb) {
            const tmp = ta;
            ta = tb;
            tb = tmp;
            s = 1;
          }
          if (ta > t0) {
            t0 = ta;
            ax = i;
            sg = s;
          }
          if (tb < t1) t1 = tb;
        }
        if (miss || t0 > t1 || ax < 0) continue;
        t = t0;
        const ln = [0, 0, 0];
        ln[ax] = sg;
        n = qrot(b.o, ln[0], ln[1], ln[2]);
      }
      if (t >= 0 && t <= maxT && (!best || t < best.t)) best = { b, t, n };
    }
    // the land: march, then bisect
    let tp = 0,
      hp = o[1] - landH(W.land, o[0], o[2]);
    const lim = best ? best.t : maxT;
    for (let t = 0.25; t <= lim + 0.25 && hp >= 0; t += 0.25) {
      const tt = Math.min(t, lim);
      const hh = o[1] + d[1] * tt - landH(W.land, o[0] + d[0] * tt, o[2] + d[2] * tt);
      if (hh < 0) {
        let a = tp,
          c = tt;
        for (let i = 0; i < 12; i++) {
          const m = (a + c) / 2;
          if (o[1] + d[1] * m - landH(W.land, o[0] + d[0] * m, o[2] + d[2] * m) < 0) c = m;
          else a = m;
        }
        best = { b: null, t: c, n: landNormal(W.land, o[0] + d[0] * c, o[2] + d[2] * c) };
        break;
      }
      tp = tt;
      hp = hh;
    }
    if (best) best.p = [o[0] + d[0] * best.t, o[1] + d[1] * best.t, o[2] + d[2] * best.t];
    return best;
  };

  // I⁻¹ v, for a world vector v
  function invI(b, v) {
    const l = qrotInv(b.o, v[0], v[1], v[2]);
    const k = b.invIb;
    return qrot(b.o, l[0] * k[0], l[1] * k[1], l[2] * k[2]);
  }
  // turn a body by a small rotation vector
  function turn(b, rx, ry, rz) {
    const q = b.o;
    const qx = q[0], qy = q[1], qz = q[2], qw = q[3];
    q[0] += 0.5 * (rx * qw + ry * qz - rz * qy);
    q[1] += 0.5 * (ry * qw + rz * qx - rx * qz);
    q[2] += 0.5 * (rz * qw + rx * qy - ry * qx);
    q[3] += 0.5 * (-rx * qx - ry * qy - rz * qz);
    qnormalize(q);
  }
  /** rotational kinetic energy */
  LAB.rotKE = function (b) {
    const l = qrotInv(b.o, b.wx, b.wy, b.wz);
    return 0.5 * (b.Ib[0] * l[0] * l[0] + b.Ib[1] * l[1] * l[1] + b.Ib[2] * l[2] * l[2]);
  };
  // the velocity of a point of b at offset r from its centre
  const velAt = (b, r) => [b.vx + b.wy * r[2] - b.wz * r[1], b.vy + b.wz * r[0] - b.wx * r[2], b.vz + b.wx * r[1] - b.wy * r[0]];

  /* ── joints ── */
  /** join A and B at the world point (x, y, o.z). B null joins A to the land (or a fixed point in the world).
      A hinge turns about o.axis (a world direction; z unless given). */
  LAB.addJoint = function (W, kind, A, B, x, y, o = {}) {
    const d = JOINTS[kind];
    const z = o.z ?? A.z;
    const ident = [0, 0, 0, 1];
    const axis = o.axis || [0, 0, 1];
    const j = {
      id: W.nextId++,
      kind,
      mech: d.mech || kind,
      set: o.set || 0, // a tensioner's strain (+ stretch, − squeeze, or the bend)
      setMax: o.setMax ?? 1,
      A,
      B,
      la: toLocal(A, o.ax ?? x, o.ay ?? y, o.az ?? z),
      lb: B ? toLocal(B, o.bx ?? x, o.by ?? y, o.bz ?? z) : [o.bx ?? x, o.by ?? y, o.bz ?? z],
      qref: qmul(qconj(A.o), B ? B.o : ident), // a weld keeps this relative orientation
      axA: qrotInv(A.o, axis[0], axis[1], axis[2]), // a hinge keeps these two axes in line
      axB: B ? qrotInv(B.o, axis[0], axis[1], axis[2]) : axis.slice(),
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
      f: [0, 0, 0],
      unbreakable: !!o.unbreakable,
      land: null,
    };
    if (kind === "rope" || kind === "wire") {
      const pa = toWorld(A, j.la[0], j.la[1], j.la[2]);
      const pb = B ? toWorld(B, j.lb[0], j.lb[1], j.lb[2]) : j.lb;
      j.L = o.length ?? vlen(sub(pa, pb)) * (kind === "wire" ? 1.5 : 1) + (kind === "wire" ? 1 : 0);
    }
    if (!B) {
      const wx = j.lb[0],
        wy = j.lb[1],
        wz = j.lb[2];
      // a joint into the land grips the land's material; dig it away and it lets go
      if (o.land !== false && wy <= landH(W.land, wx, wz) + 0.05) {
        j.land = landMat(W.land, wx, wz);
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
  const pkey = (A, B) => (A.id < B.id ? A.id * 1e6 + B.id : B.id * 1e6 + A.id);
  LAB.removeJoint = function (W, j) {
    W.joints = W.joints.filter((o) => o !== j);
    j.A.wake = true;
    if (j.B) {
      j.B.wake = true;
      // two parts that were joined may overlap. Cut apart, they pass through each other until they are clear, and
      // only then collide (resolving a deep overlap in one step would throw them apart with energy from nowhere)
      // (parts that only touch, or overlap a little, collide at once: a weld that breaks in a fall leaves two solid parts)
      if (j.mech !== "none" && j.mech !== "rope" && !W.joints.some((o) => (o.A === j.A && o.B === j.B) || (o.A === j.B && o.B === j.A))) {
        const out = [];
        narrow(j.A, j.B, out);
        if (out.some((c) => c.d > 0.03)) W.ghost.add(pkey(j.A, j.B));
      }
    }
  };
  /** every pair of parts that overlap right now passes through each other until clear (after building with time
      stopped, or making a part inside another) */
  LAB.ghostOverlaps = function (W, only) {
    const bs = W.bodies;
    for (let i = 0; i < bs.length; i++)
      for (let k = i + 1; k < bs.length; k++) {
        const A = bs[i],
          B = bs[k];
        if ((A.fixed && B.fixed) || (A.group && A.group === B.group) || (only && A !== only && B !== only)) continue;
        const a = LAB.aabb(A),
          b = LAB.aabb(B);
        if (a[0] > b[3] || b[0] > a[3] || a[1] > b[4] || b[1] > a[4] || a[2] > b[5] || b[2] > a[5]) continue;
        const out = [];
        narrow(A, B, out);
        if (out.some((c) => c.d > 0.03)) W.ghost.add(pkey(A, B));
      }
  };
  /** wake everything near a point (the land changed under it) */
  LAB.wakeNear = function (W, x, r, z = 0) {
    for (const b of W.bodies) if (Math.abs(b.x - x) < r + 2 && Math.abs(b.z - z) < r + 2) b.wake = true;
  };
  LAB.jointPoints = function (j) {
    const pa = toWorld(j.A, j.la[0], j.la[1], j.la[2]);
    const pb = j.B ? toWorld(j.B, j.lb[0], j.lb[1], j.lb[2]) : j.lb;
    return [pa, pb];
  };

  /* ── the solver's primitives ── */
  // a positional correction: moves the point rA on A and rB on B (world offsets) to remove the vector d = pA − pB
  function correct(A, B, dx, dy, dz, rA, rB, alpha, c, lambda = 0) {
    const len = Math.hypot(dx, dy, dz);
    if (len < 1e-12) return 0;
    const n = [dx / len, dy / len, dz / len];
    let w = 0,
      ra = null,
      rb = null;
    if (A && A.invM) {
      ra = cross(rA, n);
      w += A.invM + dot(ra, invI(A, ra));
    }
    if (B && B.invM) {
      rb = cross(rB, n);
      w += B.invM + dot(rb, invI(B, rb));
    }
    if (w === 0) return 0;
    const dl = (-(c ?? len) - alpha * lambda) / (w + alpha);
    if (ra) {
      const k = dl * A.invM;
      A.x += n[0] * k;
      A.y += n[1] * k;
      A.z += n[2] * k;
      const t = invI(A, ra);
      turn(A, t[0] * dl, t[1] * dl, t[2] * dl);
    }
    if (rb) {
      const k = dl * B.invM;
      B.x -= n[0] * k;
      B.y -= n[1] * k;
      B.z -= n[2] * k;
      const t = invI(B, rb);
      turn(B, -t[0] * dl, -t[1] * dl, -t[2] * dl);
    }
    return dl;
  }
  // an angular correction: e is the rotation vector by which B is turned past where A wants it. Returns |e| / w
  function correctAngle(A, B, e) {
    const th = vlen(e);
    if (th < 1e-12) return null;
    const n = [e[0] / th, e[1] / th, e[2] / th];
    let w = 0,
      ia = null,
      ib = null;
    if (A && A.invM) {
      ia = invI(A, n);
      w += dot(n, ia);
    }
    if (B && B.invM) {
      ib = invI(B, n);
      w += dot(n, ib);
    }
    if (w === 0) return null;
    const k = th / w;
    if (ia) turn(A, ia[0] * k, ia[1] * k, ia[2] * k);
    if (ib) turn(B, -ib[0] * k, -ib[1] * k, -ib[2] * k);
    return [n[0] * k, n[1] * k, n[2] * k]; // the angular "impulse" on A (× 1/h² is the torque)
  }
  // a velocity change dv of the relative velocity of point rA on A against rB on B
  function impulse(A, B, dvx, dvy, dvz, rA, rB) {
    const len = Math.hypot(dvx, dvy, dvz);
    if (len < 1e-12) return;
    const n = [dvx / len, dvy / len, dvz / len];
    let w = 0,
      ra = null,
      rb = null;
    if (A && A.invM) {
      ra = cross(rA, n);
      w += A.invM + dot(ra, invI(A, ra));
    }
    if (B && B.invM) {
      rb = cross(rB, n);
      w += B.invM + dot(rb, invI(B, rb));
    }
    if (w === 0) return;
    const p = len / w;
    if (ra) {
      const k = p * A.invM;
      A.vx += n[0] * k;
      A.vy += n[1] * k;
      A.vz += n[2] * k;
      const t = invI(A, ra);
      A.wx += t[0] * p;
      A.wy += t[1] * p;
      A.wz += t[2] * p;
    }
    if (rb) {
      const k = p * B.invM;
      B.vx -= n[0] * k;
      B.vy -= n[1] * k;
      B.vz -= n[2] * k;
      const t = invI(B, rb);
      B.wx -= t[0] * p;
      B.wy -= t[1] * p;
      B.wz -= t[2] * p;
    }
  }
  // an angular velocity change of A against B by the vector dw
  // change the spin of A relative to B by exactly dw (every component at once: the pair's inverse inertia as a 3×3).
  // Taking it out along its own direction alone, as `spin` does, turns a thin rod about its long axis instead, and a
  // welded frame that tumbles gains energy from its own damping (FINDINGS)
  function spinExact(A, B, dw) {
    const K = [[0, 0, 0], [0, 0, 0], [0, 0, 0]];
    for (let i = 0; i < 3; i++) {
      const e = [i === 0 ? 1 : 0, i === 1 ? 1 : 0, i === 2 ? 1 : 0];
      const a = A && A.invM ? invI(A, e) : [0, 0, 0],
        b = B && B.invM ? invI(B, e) : [0, 0, 0];
      for (let r = 0; r < 3; r++) K[r][i] = a[r] + b[r];
    }
    const det = K[0][0] * (K[1][1] * K[2][2] - K[1][2] * K[2][1]) - K[0][1] * (K[1][0] * K[2][2] - K[1][2] * K[2][0]) + K[0][2] * (K[1][0] * K[2][1] - K[1][1] * K[2][0]);
    if (Math.abs(det) < 1e-30) return;
    const c = (r0, c0, r1, c1) => K[r0][c0] * K[r1][c1] - K[r0][c1] * K[r1][c0];
    // the angular impulse L with K L = dw (Cramer)
    const L = [
      (dw[0] * c(1, 1, 2, 2) - K[0][1] * (dw[1] * K[2][2] - K[1][2] * dw[2]) + K[0][2] * (dw[1] * K[2][1] - K[1][1] * dw[2])) / det,
      (K[0][0] * (dw[1] * K[2][2] - K[1][2] * dw[2]) - dw[0] * c(1, 0, 2, 2) + K[0][2] * (K[1][0] * dw[2] - dw[1] * K[2][0])) / det,
      (K[0][0] * (K[1][1] * dw[2] - dw[1] * K[2][1]) - K[0][1] * (K[1][0] * dw[2] - dw[1] * K[2][0]) + dw[0] * c(1, 0, 2, 1)) / det,
    ];
    if (A && A.invM) {
      const t = invI(A, L);
      A.wx += t[0];
      A.wy += t[1];
      A.wz += t[2];
    }
    if (B && B.invM) {
      const t = invI(B, L);
      B.wx -= t[0];
      B.wy -= t[1];
      B.wz -= t[2];
    }
  }
  function spin(A, B, dw) {
    const th = vlen(dw);
    if (th < 1e-12) return 0;
    const n = [dw[0] / th, dw[1] / th, dw[2] / th];
    let w = 0,
      ia = null,
      ib = null;
    if (A && A.invM) {
      ia = invI(A, n);
      w += dot(n, ia);
    }
    if (B && B.invM) {
      ib = invI(B, n);
      w += dot(n, ib);
    }
    if (w === 0) return 0;
    const k = th / w;
    if (ia) {
      A.wx += ia[0] * k;
      A.wy += ia[1] * k;
      A.wz += ia[2] * k;
    }
    if (ib) {
      B.wx -= ib[0] * k;
      B.wy -= ib[1] * k;
      B.wz -= ib[2] * k;
    }
    return k;
  }
  // the strain a force F on body b at world point p puts on it: + pulls the point away from the centre (tension).
  // A part bends about its own z axis: its long axis is x (or y, on a tall part), and its two faces are the other.
  function strainFrom(b, fx, fy, fz, p) {
    if (!b) return;
    const rx = p[0] - b.x,
      ry = p[1] - b.y,
      rz = p[2] - b.z;
    const l = Math.hypot(rx, ry, rz);
    if (l < 1e-6) return;
    b.axial += (fx * rx + fy * ry + fz * rz) / l;
    // bending: the moment of the forces on the long axis's + half is the moment the part carries at its middle
    if (b.shape !== "box") return;
    const lr = qrotInv(b.o, rx, ry, rz);
    const along = b.hw >= b.hh ? lr[0] : lr[1];
    if (along > 1e-6) {
      const lf = qrotInv(b.o, fx, fy, fz);
      b.moment += lr[0] * lf[1] - lr[1] * lf[0];
    }
  }
  function momentFrom(b, tau, p) {
    if (!b || b.shape !== "box") return;
    const lr = qrotInv(b.o, p[0] - b.x, p[1] - b.y, p[2] - b.z);
    const along = b.hw >= b.hh ? lr[0] : lr[1];
    if (along > 1e-6) b.moment += qrotInv(b.o, tau[0], tau[1], tau[2])[2];
  }
  LAB.strainFrom = strainFrom;

  /* ── contacts: each is { n (from A to B), d (depth), pa (on A), pb (on B) } ── */
  function collideBallBall(A, B, out) {
    const dx = B.x - A.x,
      dy = B.y - A.y,
      dz = B.z - A.z;
    const d = Math.hypot(dx, dy, dz),
      rr = R(A) + R(B);
    if (d >= rr || d < 1e-9) return;
    const n = [dx / d, dy / d, dz / d];
    out.push({ n, d: rr - d, pa: [A.x + n[0] * R(A), A.y + n[1] * R(A), A.z + n[2] * R(A)], pb: [B.x - n[0] * R(B), B.y - n[1] * R(B), B.z - n[2] * R(B)] });
  }
  function collideBoxBall(A, B, out, flip) {
    // A box, B ball; n from A to B
    const l = toLocal(A, B.x, B.y, B.z);
    const e = [HW(A), HH(A), HD(A)],
      r = R(B);
    const c = [Math.max(-e[0], Math.min(e[0], l[0])), Math.max(-e[1], Math.min(e[1], l[1])), Math.max(-e[2], Math.min(e[2], l[2]))];
    let nl, depth, pl;
    if (c[0] === l[0] && c[1] === l[1] && c[2] === l[2]) {
      // centre inside the box: push out through the nearest face
      let ax = 0,
        best = Infinity;
      for (let i = 0; i < 3; i++) {
        const f = e[i] - Math.abs(l[i]);
        if (f < best) {
          best = f;
          ax = i;
        }
      }
      nl = [0, 0, 0];
      nl[ax] = Math.sign(l[ax]) || 1;
      depth = best + r;
      pl = l.slice();
      pl[ax] = nl[ax] * e[ax];
    } else {
      const dx = l[0] - c[0],
        dy = l[1] - c[1],
        dz = l[2] - c[2];
      const d = Math.hypot(dx, dy, dz);
      if (d >= r) return;
      nl = [dx / d, dy / d, dz / d];
      depth = r - d;
      pl = c;
    }
    const n = qrot(A.o, nl[0], nl[1], nl[2]);
    const pa = toWorld(A, pl[0], pl[1], pl[2]);
    const pb = [B.x - n[0] * r, B.y - n[1] * r, B.z - n[2] * r];
    if (flip) out.push({ n: [-n[0], -n[1], -n[2]], d: depth, pa: pb, pb: pa });
    else out.push({ n, d: depth, pa, pb });
  }
  // clip a polygon to the half-space  p·s ≤ off
  function clipPoly(poly, s, off) {
    const res = [];
    for (let i = 0; i < poly.length; i++) {
      const p = poly[i],
        q = poly[(i + 1) % poly.length];
      const dp = dot(p, s) - off,
        dq = dot(q, s) - off;
      if (dp <= 0) res.push(p);
      if (dp * dq < 0) {
        const t = dp / (dp - dq);
        res.push([p[0] + t * (q[0] - p[0]), p[1] + t * (q[1] - p[1]), p[2] + t * (q[2] - p[2])]);
      }
    }
    return res;
  }
  function collideBoxBox(A, B, out) {
    const ua = axes(A),
      ub = axes(B);
    const ea = [HW(A), HH(A), HD(A)],
      eb = [HW(B), HH(B), HD(B)];
    const dv = [B.x - A.x, B.y - A.y, B.z - A.z];
    // separating axes: the six faces, then the nine edge pairs. Keep the least overlap; faces are preferred (a face
    // contact is a patch, an edge contact a point), A's faces a little over B's for a stable reference
    let best = null;
    const tryAxis = (n, kind, i, k, bias) => {
      const ra = Math.abs(dot(ua[0], n)) * ea[0] + Math.abs(dot(ua[1], n)) * ea[1] + Math.abs(dot(ua[2], n)) * ea[2];
      const rb = Math.abs(dot(ub[0], n)) * eb[0] + Math.abs(dot(ub[1], n)) * eb[1] + Math.abs(dot(ub[2], n)) * eb[2];
      const ov = ra + rb - Math.abs(dot(dv, n));
      if (ov <= 0) return false;
      if (!best || ov * bias + (kind === 2 ? 0.004 : 0) < best.ov * best.bias + (best.kind === 2 ? 0.004 : 0)) best = { ov, n, kind, i, k, bias };
      return true;
    };
    for (let i = 0; i < 3; i++) if (!tryAxis(ua[i], 0, i, 0, 0.98)) return;
    for (let i = 0; i < 3; i++) if (!tryAxis(ub[i], 1, i, 0, 1)) return;
    for (let i = 0; i < 3; i++)
      for (let k = 0; k < 3; k++) {
        const c = cross(ua[i], ub[k]);
        const l = vlen(c);
        if (l < 1e-6) continue; // parallel edges: the faces cover it
        if (!tryAxis([c[0] / l, c[1] / l, c[2] / l], 2, i, k, 1.05)) return;
      }
    let n = best.n.slice();
    if (dot(dv, n) < 0) n = [-n[0], -n[1], -n[2]]; // from A to B
    if (best.kind === 2) {
      // edge against edge: the closest points of the two edge lines
      const pa = [A.x, A.y, A.z],
        pb = [B.x, B.y, B.z];
      for (let i = 0; i < 3; i++) {
        if (i !== best.i) {
          const s = dot(ua[i], n) > 0 ? ea[i] : -ea[i];
          pa[0] += ua[i][0] * s;
          pa[1] += ua[i][1] * s;
          pa[2] += ua[i][2] * s;
        }
        if (i !== best.k) {
          const s = dot(ub[i], n) > 0 ? -eb[i] : eb[i];
          pb[0] += ub[i][0] * s;
          pb[1] += ub[i][1] * s;
          pb[2] += ub[i][2] * s;
        }
      }
      const d1 = ua[best.i],
        d2 = ub[best.k];
      const r = sub(pa, pb);
      const b12 = dot(d1, d2),
        c1 = dot(d1, r),
        c2 = dot(d2, r);
      const den = 1 - b12 * b12;
      if (den < 1e-9) return;
      const s = Math.max(-ea[best.i], Math.min(ea[best.i], (b12 * c2 - c1) / den)),
        t = Math.max(-eb[best.k], Math.min(eb[best.k], (c2 - b12 * c1) / den));
      const qa = [pa[0] + d1[0] * s, pa[1] + d1[1] * s, pa[2] + d1[2] * s],
        qb = [pb[0] + d2[0] * t, pb[1] + d2[1] * t, pb[2] + d2[2] * t];
      out.push({ n, d: best.ov, pa: qa, pb: qb });
      return;
    }
    // a face: the reference box Rf owns the face with normal nr (pointing at the other box, the incident one)
    const Rf = best.kind === 0 ? A : B,
      In = best.kind === 0 ? B : A;
    const ur = best.kind === 0 ? ua : ub,
      ui = best.kind === 0 ? ub : ua;
    const er = best.kind === 0 ? ea : eb,
      ei = best.kind === 0 ? eb : ea;
    const nr = best.kind === 0 ? n : [-n[0], -n[1], -n[2]];
    // the incident face: the face of In most against nr
    let fi = 0,
      fd = Infinity,
      fs = 1;
    for (let i = 0; i < 3; i++) {
      const d = dot(ui[i], nr);
      if (d < fd) {
        fd = d;
        fi = i;
        fs = 1;
      }
      if (-d < fd) {
        fd = -d;
        fi = i;
        fs = -1;
      }
    }
    const i1 = (fi + 1) % 3,
      i2 = (fi + 2) % 3;
    const c = [In.x + ui[fi][0] * ei[fi] * fs, In.y + ui[fi][1] * ei[fi] * fs, In.z + ui[fi][2] * ei[fi] * fs];
    let poly = [];
    for (const [s1, s2] of [[1, 1], [-1, 1], [-1, -1], [1, -1]])
      poly.push([
        c[0] + ui[i1][0] * ei[i1] * s1 + ui[i2][0] * ei[i2] * s2,
        c[1] + ui[i1][1] * ei[i1] * s1 + ui[i2][1] * ei[i2] * s2,
        c[2] + ui[i1][2] * ei[i1] * s1 + ui[i2][2] * ei[i2] * s2,
      ]);
    // clip it to the reference face's four sides
    const rc = [Rf.x, Rf.y, Rf.z];
    for (let i = 0; i < 3 && poly.length; i++) {
      if (i === best.i) continue;
      const off = dot(rc, ur[i]);
      poly = clipPoly(poly, ur[i], off + er[i]);
      if (!poly.length) break;
      poly = clipPoly(poly, [-ur[i][0], -ur[i][1], -ur[i][2]], -off + er[i]);
    }
    const faceOff = dot(rc, nr) + er[best.i];
    for (const p of poly) {
      const sep = dot(p, nr) - faceOff;
      // keep the corners that are a hair clear too (a speculative contact: it only acts if a substep closes the gap).
      // Without them a face resting on a face a milliradian askew is held along one edge, and a stack rocks and walks
      if (sep >= SPECULATIVE) continue;
      const onR = [p[0] - nr[0] * sep, p[1] - nr[1] * sep, p[2] - nr[2] * sep];
      if (Rf === A) out.push({ n, d: -sep, pa: onR, pb: p });
      else out.push({ n, d: -sep, pa: p, pb: onR });
    }
  }
  function collideLand(W, b, out) {
    const land = W.land;
    if (b.shape === "circle") {
      // the deepest of a few planes of the land near the ball (its foot, and a ring round it for steps and crests)
      const r = R(b);
      let best = null;
      for (let i = 0; i < 5; i++) {
        const sx = b.x + (i === 1 ? r : i === 2 ? -r : 0) * 0.7,
          sz = b.z + (i === 3 ? r : i === 4 ? -r : 0) * 0.7;
        const h = landH(land, sx, sz);
        const N = landNormal(land, sx, sz);
        const dist = (b.x - sx) * N[0] + (b.y - h) * N[1] + (b.z - sz) * N[2];
        const pen = r - dist;
        if (pen > 0 && (!best || pen > best.pen)) best = { pen, N, dist };
      }
      if (best) {
        const N = best.N;
        const pa = [b.x - N[0] * r, b.y - N[1] * r, b.z - N[2] * r];
        out.push({ n: [-N[0], -N[1], -N[2]], d: best.pen, pa, pb: [pa[0] + N[0] * best.pen, pa[1] + N[1] * best.pen, pa[2] + N[2] * best.pen] });
      }
      return;
    }
    for (const c of corners(b)) {
      const h = landH(land, c[0], c[2]);
      if (c[1] >= h) continue;
      const N = landNormal(land, c[0], c[2]);
      const d = (h - c[1]) * N[1];
      out.push({ n: [-N[0], -N[1], -N[2]], d, pa: c, pb: [c[0] + N[0] * d, c[1] + N[1] * d, c[2] + N[2] * d] });
    }
    // land points poking into the box from below (sharp crests and cliff edges)
    const bb = aabb(b);
    const i0 = Math.max(1, Math.ceil((bb[0] - land.x0) / land.dx)),
      i1 = Math.min(land.nx - 2, Math.floor((bb[3] - land.x0) / land.dx));
    const k0 = Math.max(1, Math.ceil((bb[2] - land.z0) / land.dx)),
      k1 = Math.min(land.nz - 2, Math.floor((bb[5] - land.z0) / land.dx));
    const e = [HW(b), HH(b), HD(b)];
    for (let i = i0; i <= i1; i++)
      for (let k = k0; k <= k1; k++) {
        const vy = land.h[i * land.nz + k];
        if (vy < bb[1]) continue;
        // only a true crest (higher than both neighbours along x or along z): elsewhere the corners already meet the land
        const cx = vy > land.h[(i - 1) * land.nz + k] + 1e-9 && vy > land.h[(i + 1) * land.nz + k] + 1e-9;
        const cz = vy > land.h[i * land.nz + k - 1] + 1e-9 && vy > land.h[i * land.nz + k + 1] + 1e-9;
        if (!cx && !cz) continue;
        const vx = land.x0 + i * land.dx,
          vz = land.z0 + k * land.dx;
        const l = toLocal(b, vx, vy, vz);
        let ax = -1,
          d = Infinity;
        for (let q = 0; q < 3; q++) {
          const f = e[q] - Math.abs(l[q]);
          if (f < d) {
            d = f;
            ax = q;
          }
        }
        if (d <= 0) continue;
        const nl = [0, 0, 0];
        nl[ax] = Math.sign(l[ax]) || 1;
        const n = qrot(b.o, nl[0], nl[1], nl[2]);
        if (n[1] > -0.3) continue; // only crests that push the box up and away (the corner test covers the rest)
        out.push({ n, d, pa: [vx + n[0] * d, vy + n[1] * d, vz + n[2] * d], pb: [vx, vy, vz] });
      }
  }
  LAB._narrow = (A, B, out) => narrow(A, B, out);
  function narrow(A, B, out) {
    if (A.shape === "circle" && B.shape === "circle") collideBallBall(A, B, out);
    else if (A.shape === "box" && B.shape === "circle") collideBoxBall(A, B, out, false);
    else if (A.shape === "circle" && B.shape === "box") collideBoxBall(B, A, out, true);
    else collideBoxBox(A, B, out);
  }

  /* ── fields: gravity, air, wind, charge ── */
  function windAt(W, x, y, z = 0) {
    if (!W.wind) return 0;
    let u = W.wind;
    // a lee behind anything standing tall: the windbreak is just a tall thing (VISION 8: high winds, windbreaks)
    for (const b of W.lees || []) {
      const bb = b.bb;
      const h = bb[4] - bb[1];
      const down = W.wind > 0 ? x - bb[3] : bb[0] - x;
      const L = 6 * h;
      if (!(down > 0 && down < L && y > bb[1] - 0.2 && y < bb[4] && z > bb[2] - 0.3 && z < bb[5] + 0.3)) continue;
      // a porous lattice lets most of the wind through, unless a space gradient turns it (fields.js sets windBlock)
      const block = b.b.spec && b.b.spec.porous ? (b.b.windBlock ?? 1 - b.b.spec.porous) : 0.85;
      u *= 1 - block * (1 - down / L);
    }
    return u;
  }
  LAB.windAt = windAt;
  // the area a body shows to a flow along the unit direction d
  function shownArea(b, d) {
    if (b.shape === "circle") return Math.PI * R(b) * R(b);
    const [u, v, w] = axes(b);
    const hw = HW(b),
      hh = HH(b),
      hd = HD(b);
    return 4 * (Math.abs(dot(u, d)) * hh * hd + Math.abs(dot(v, d)) * hw * hd + Math.abs(dot(w, d)) * hw * hh);
  }
  function fieldForces(W, b) {
    // gravity and buoyancy are fields: a body on a faster clock feels them rate² as hard (Time as a scale)
    const g = LAB.gravityAt(W, b.x, b.y);
    const r2 = b.rate * b.rate;
    const f = [0, -(b.m - (W.air ? AIR.rho * b.V : 0)) * g * r2, 0];
    if (W.air) {
      const u = windAt(W, b.x, b.y, b.z);
      const rx = u - b.vx,
        ry = -b.vy,
        rz = -b.vz;
      const sp = Math.hypot(rx, ry, rz);
      if (sp > 1e-6) {
        let A = shownArea(b, [rx / sp, ry / sp, rz / sp]);
        if (b.spec && b.spec.porous) A *= Math.max(0.1, Math.abs(b.windBlock ?? 1 - b.spec.porous)); // a lattice is mostly holes
        const k = 0.5 * AIR.rho * AIR.cd * A * sp * r2;
        f[0] += k * rx;
        f[1] += k * ry;
        f[2] += k * rz;
      }
    }
    return f;
  }

  /* ── energy, for the no-free-energy bar ── */
  LAB.energy = function (W) {
    let E = 0;
    for (const b of W.bodies) {
      if (b.fixed) continue;
      const g = LAB.gravityAt(W, b.x, b.y);
      E += 0.5 * b.m * (b.vx * b.vx + b.vy * b.vy + b.vz * b.vz) + LAB.rotKE(b);
      E += (b.m - (W.air ? AIR.rho * b.V : 0)) * g * b.rate * b.rate * b.y;
    }
    const k = LAB.ETHER.coulomb;
    const qs = W.bodies.filter((b) => b.q !== 0);
    for (let i = 0; i < qs.length; i++)
      for (let j = i + 1; j < qs.length; j++) {
        const d = Math.hypot(qs[i].x - qs[j].x, qs[i].y - qs[j].y, qs[i].z - qs[j].z);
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
    W.hits = [];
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
    for (const b of bodies) {
      b.fx = b.fy = b.fz = 0;
      b.lfx = b.lfy = b.lfz = 0;
    }
    // what stands tall enough to shelter (the wind reads it)
    W.lees = [];
    if (W.wind)
      for (const b of bodies) {
        const bb = aabb(b);
        if (bb[4] - bb[1] >= 1) W.lees.push({ b, bb });
      }
    // Lines, Downhill and the rest that act on bodies before they move (fields.js)
    if (LAB.fieldsPre) LAB.fieldsPre(W);
    // Coulomb pairs, once a step (Lines: within range, falling as 1/r²)
    const qs = bodies.filter((b) => b.q !== 0);
    for (let i = 0; i < qs.length; i++)
      for (let k = i + 1; k < qs.length; k++) {
        const A = qs[i],
          B = qs[k];
        const dx = B.x - A.x,
          dy = B.y - A.y,
          dz = B.z - A.z;
        const d = Math.hypot(dx, dy, dz);
        if (d > LAB.ETHER.coulombRange || d < 0.05) continue;
        const f = (LAB.ETHER.coulomb * A.q * B.q) / (d * d * d);
        A.fx -= f * dx;
        A.fy -= f * dy;
        A.fz -= f * dz;
        B.fx += f * dx;
        B.fy += f * dy;
        B.fz += f * dz;
      }
    // broad phase once a step, padded by how far things can move
    let pairs = [];
    const near = [];
    const boxes = bodies.map((b) => {
      const bb = aabb(b);
      const e = LAB.extent(b);
      const pad = 0.1 + (Math.hypot(b.vx, b.vy, b.vz) + Math.hypot(b.wx, b.wy, b.wz) * Math.max(e[0], e[1], e[2])) * DT;
      bb[0] -= pad;
      bb[1] -= pad;
      bb[2] -= pad;
      bb[3] += pad;
      bb[4] += pad;
      bb[5] += pad;
      b.bb = bb;
      return bb;
    });
    // pairs passing through each other (cut apart while overlapping): done once they are clear
    if (W.ghost.size) {
      const byId = new Map(bodies.map((b) => [b.id, b]));
      for (const key of [...W.ghost]) {
        const A = byId.get(Math.floor(key / 1e6)),
          B = byId.get(key % 1e6);
        let inside = false;
        if (A && B) {
          const out = [];
          narrow(A, B, out);
          inside = out.some((c) => c.d > 0.002);
        }
        if (!inside) W.ghost.delete(key);
      }
    }
    const jkey = new Set();
    // parts joined rigidly or on a pin do not collide with each other. Parts on a rope do while it is slack; a taut
    // rope wins over the contact (a straight rope cannot wrap round a part: pulled through one, the two would fight)
    for (const j of W.joints) {
      if (j.mech !== "rope" || !j.B) continue;
      const [pa, pb] = LAB.jointPoints(j);
      if (vlen(sub(pa, pb)) >= j.L - 0.02) jkey.add(pkey(j.A, j.B));
    }
    for (const j of W.joints) if (j.mech !== "none" && j.mech !== "rope" && j.B) jkey.add(j.A.id < j.B.id ? j.A.id * 1e6 + j.B.id : j.B.id * 1e6 + j.A.id);
    for (let i = 0; i < bodies.length; i++)
      for (let k = i + 1; k < bodies.length; k++) {
        const A = bodies[i],
          B = bodies[k];
        if (A.fixed && B.fixed) continue;
        if (A.group && A.group === B.group) continue;
        const a = boxes[i],
          b = boxes[k];
        if (a[0] > b[3] || b[0] > a[3] || a[1] > b[4] || b[1] > a[4] || a[2] > b[5] || b[2] > a[5]) continue;
        if (jkey.has(pkey(A, B))) continue;
        if (W.ghost.size && W.ghost.has(pkey(A, B))) continue;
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
        b.invIb = [0, 0, 0];
      }
    const dyn = bodies.filter((b) => !b.fixed && !b.asleep);
    for (const b of bodies) {
      b.axial = 0;
      b.moment = 0;
      b.changedPaid = false;
    }
    pairs = pairs.filter(([A, B]) => !((A.fixed || A.asleep) && (B.fixed || B.asleep)));
    const land = W.land;
    const landers = dyn.filter((b) => {
      if (planted.has(b)) return false;
      const bb = b.bb;
      const i0 = Math.max(0, Math.floor((bb[0] - land.x0) / land.dx)),
        i1 = Math.min(land.nx - 1, Math.ceil((bb[3] - land.x0) / land.dx));
      const k0 = Math.max(0, Math.floor((bb[2] - land.z0) / land.dx)),
        k1 = Math.min(land.nz - 1, Math.ceil((bb[5] - land.z0) / land.dx));
      for (let i = i0; i <= i1; i++) for (let k = k0; k <= k1; k++) if (land.h[i * land.nz + k] >= bb[1]) return true;
      return false;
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
    const G = W.grab && !W.grab.b.asleep && !W.grab.b.fixed ? W.grab : null;

    for (let sub = 0; sub < SUB; sub++) {
      // integrate
      for (let i = 0; i < dyn.length; i++) {
        const b = dyn[i];
        b.v0[0] = b.vx;
        b.v0[1] = b.vy;
        b.v0[2] = b.vz;
        b.w0[0] = b.wx;
        b.w0[1] = b.wy;
        b.w0[2] = b.wz;
        const f = fields[i];
        b.vx += ((f[0] + b.fx + b.lfx) / b.m) * h;
        b.vy += ((f[1] + b.fy + b.lfy) / b.m) * h;
        b.vz += ((f[2] + b.fz + b.lfz) / b.m) * h;
        b.px = b.x;
        b.py = b.y;
        b.pz = b.z;
        b.po[0] = b.o[0];
        b.po[1] = b.o[1];
        b.po[2] = b.o[2];
        b.po[3] = b.o[3];
        b.x += b.vx * h;
        b.y += b.vy * h;
        b.z += b.vz * h;
        if (b.wx || b.wy || b.wz) turn(b, b.wx * h, b.wy * h, b.wz * h);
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
        j.f[0] = j.f[1] = j.f[2] = 0;
      }
      for (let it = 0; it < JOINT_PASSES; it++)
        for (let k = 0; k < W.joints.length; k++) {
          const j = W.joints[(it + sub) & 1 ? W.joints.length - 1 - k : k];
          const A = j.A,
            B = j.B;
          if (j.mech === "none") continue;
          if (A.asleep && (!B || B.asleep || B.fixed)) continue;
          const pa = toWorld(A, j.la[0], j.la[1], j.la[2]);
          const pb = B ? toWorld(B, j.lb[0], j.lb[1], j.lb[2]) : j.lb;
          const rA = [pa[0] - A.x, pa[1] - A.y, pa[2] - A.z];
          const rB = B ? [pb[0] - B.x, pb[1] - B.y, pb[2] - B.z] : null;
          const dx = pa[0] - pb[0],
            dy = pa[1] - pb[1],
            dz = pa[2] - pb[2];
          const len = Math.hypot(dx, dy, dz);
          let dl = 0;
          const at = j.compliance / h2;
          if (j.mech === "rope") {
            if (len > j.L) dl = correct(A, B, dx, dy, dz, rA, rB, at, len - j.L, j.lam);
          } else dl = correct(A, B, dx, dy, dz, rA, rB, at, len, j.lam);
          if (dl) {
            const fx = (dl * dx) / len / h2,
              fy = (dl * dy) / len / h2,
              fz = (dl * dz) / len / h2;
            j.lam += dl;
            j.f[0] += fx;
            j.f[1] += fy;
            j.f[2] += fz;
            strainFrom(A, fx, fy, fz, pa);
            strainFrom(B, -fx, -fy, -fz, pb);
          }
          if (j.mech === "weld") {
            // keep the relative orientation
            const want = qmul(A.o, j.qref);
            const p = correctAngle(A, B, qdiff(B ? B.o : [0, 0, 0, 1], want));
            if (p) {
              j.lamA += vlen(p);
              // the weld's torque bends what it holds, if it holds it off-centre (a cantilever)
              momentFrom(A, [p[0] / h2, p[1] / h2, p[2] / h2], pa);
              if (B) momentFrom(B, [-p[0] / h2, -p[1] / h2, -p[2] / h2], pb);
            }
          } else if (j.mech === "hinge") {
            // keep the two hinge axes in line
            const aA = qrot(A.o, j.axA[0], j.axA[1], j.axA[2]);
            const aB = B ? qrot(B.o, j.axB[0], j.axB[1], j.axB[2]) : j.axB;
            correctAngle(A, B, cross(aA, aB));
            // a parking brake: the pin is held where it stood when the brake went on (a brake that only slows the
            // spin lets a parked vessel creep down a slope)
            if (j.park) {
              if (!j.parkQ) j.parkQ = qmul(qconj(A.o), B ? B.o : ident);
              correctAngle(A, B, qdiff(B ? B.o : ident, qmul(A.o, j.parkQ)));
            } else if (j.parkQ) j.parkQ = null;
          }
        }
      for (const j of W.joints) {
        const f = vlen(j.f);
        j.lamSum += f * h2;
        j.lamASum += j.lamA;
        if (j.mech === "rope") j.lastF = f;
      }
      // contacts, gathered into patches: every point two bodies (or a body and the land) touch at
      const patches = [];
      for (const [A, B] of pairs) {
        const pts = [];
        narrow(A, B, pts);
        if (pts.length) patches.push({ A, B, pts, lam: 0 });
      }
      for (const b of landers) {
        const pts = [];
        collideLand(W, b, pts);
        if (pts.length) patches.push({ A: b, B: null, pts, lam: 0 });
      }
      // The normal solve. A patch is solved as a patch first: its shallowest depth is taken out at its middle, which
      // moves a resting body straight (corner by corner, a one-pass sweep tips it, and in 3D the tipping walks);
      // then each point takes out what is left, measuring its depth as it is now (a stale depth over-corrects).
      // The order flips every substep, so the solver has no favourite side or corner.
      for (let k = 0; k < patches.length; k++) {
        const m = patches[sub & 1 ? patches.length - 1 - k : k];
        const A = m.A,
          B = m.B,
          pts = m.pts;
        // anchored when first solved, after the patches before it have moved the bodies
        const nb = [0, 0, 0],
          ca = [0, 0, 0],
          cb = [0, 0, 0];
        for (const c of pts) {
          c.lA = toLocal(A, c.pa[0], c.pa[1], c.pa[2]);
          c.lB = B ? toLocal(B, c.pb[0], c.pb[1], c.pb[2]) : c.pb;
          c.lam = 0;
          for (let i = 0; i < 3; i++) {
            nb[i] += c.n[i];
            ca[i] += c.lA[i] / pts.length;
            cb[i] += c.lB[i] / pts.length;
          }
        }
        const nl = vlen(nb) || 1;
        m.n = [nb[0] / nl, nb[1] / nl, nb[2] / nl];
        m.cA = ca;
        m.cB = cb;
        m.flat = nl > 0.995 * pts.length; // every point pushes the same way: a face on a face, or flat land
        let rad = 0;
        for (const c of pts) rad += Math.hypot(c.lA[0] - ca[0], c.lA[1] - ca[1], c.lA[2] - ca[2]) / pts.length;
        m.rad = Math.max(rad, 0.02); // the patch's reach (its grip against twisting)
        const depth = (c) => {
          const qa = toWorld(A, c.lA[0], c.lA[1], c.lA[2]);
          const qb = B ? toWorld(B, c.lB[0], c.lB[1], c.lB[2]) : c.lB;
          c.qa = qa;
          c.qb = qb;
          return (qa[0] - qb[0]) * c.n[0] + (qa[1] - qb[1]) * c.n[1] + (qa[2] - qb[2]) * c.n[2];
        };
        // how deep the point was before this substep moved the bodies (their poses at its start)
        const before = (c) => {
          const qa = toWorldPrev(A, c.lA[0], c.lA[1], c.lA[2]);
          const qb = B ? toWorldPrev(B, c.lB[0], c.lB[1], c.lB[2]) : c.lB;
          return (qa[0] - qb[0]) * c.n[0] + (qa[1] - qb[1]) * c.n[1] + (qa[2] - qb[2]) * c.n[2];
        };
        if (pts.length > 1 && m.flat) {
          let dmin = Infinity,
            d0 = Infinity;
          for (const c of pts) {
            dmin = Math.min(dmin, depth(c));
            d0 = Math.min(d0, before(c));
          }
          dmin = pushOut(dmin, d0);
          if (dmin > 0) {
            const qa = toWorld(A, ca[0], ca[1], ca[2]);
            const qb = B ? toWorld(B, cb[0], cb[1], cb[2]) : cb;
            const n = m.n;
            const dl = correct(A, B, n[0] * dmin, n[1] * dmin, n[2] * dmin, [qa[0] - A.x, qa[1] - A.y, qa[2] - A.z], B ? [qb[0] - B.x, qb[1] - B.y, qb[2] - B.z] : null, 0, dmin);
            if (dl) {
              m.lam += dl;
              const k2 = dl / h2;
              strainFrom(A, n[0] * k2, n[1] * k2, n[2] * k2, qa);
              if (B) strainFrom(B, -n[0] * k2, -n[1] * k2, -n[2] * k2, qb);
            }
          }
        }
        for (let q = 0; q < pts.length; q++) {
          const c = pts[sub & 2 ? pts.length - 1 - q : q];
          const dNow = depth(c);
          // an overlap that was already there when the substep began is pushed out slowly (see pushOut)
          if (dNow <= 0) continue;
          const d = pushOut(dNow, before(c));
          if (d <= 0) continue;
          const n = c.n,
            qa = c.qa,
            qb = c.qb;
          const dl = correct(A, B, n[0] * d, n[1] * d, n[2] * d, [qa[0] - A.x, qa[1] - A.y, qa[2] - A.z], B ? [qb[0] - B.x, qb[1] - B.y, qb[2] - B.z] : null, 0, d);
          if (!dl) continue;
          c.lam += dl;
          m.lam += dl;
          const k2 = dl / h2;
          // a face resting on a face is carried over the whole of it, not at its corners: the load it puts on the two
          // parts is counted at the middle of the patch (a beam lying flat on the floor is not bent by lying there)
          const sa = m.flat && pts.length > 1 ? toWorld(A, ca[0], ca[1], ca[2]) : qa;
          const sb = m.flat && pts.length > 1 && B ? toWorld(B, cb[0], cb[1], cb[2]) : qb;
          strainFrom(A, n[0] * k2, n[1] * k2, n[2] * k2, sa);
          if (B) strainFrom(B, -n[0] * k2, -n[1] * k2, -n[2] * k2, sb);
        }
        if (m.lam) touch(A, B);
      }
      // static friction, after every normal, a patch at a time: undo the sliding of the patch's middle this substep,
      // and its twisting about the normal, if friction holds them. (Point by point, the rocking of a resting body
      // reads as sliding at each corner, and undoing it there walks the body.)
      for (let k = 0; k < patches.length; k++) {
        const m = patches[sub & 1 ? patches.length - 1 - k : k];
        if (!m.lam) continue;
        const A = m.A,
          B = m.B,
          n = m.n,
          ca = m.cA,
          cb = m.cB;
        const lm = B ? B.mat : landMat(land, m.pts[0].pb[0], m.pts[0].pb[2]);
        const mu = (m.mu = Math.sqrt(MATERIALS[A.mat].friction * MATERIALS[lm].friction));
        const nowA = toWorld(A, ca[0], ca[1], ca[2]);
        const prevA = toWorldPrev(A, ca[0], ca[1], ca[2]);
        let dpx = nowA[0] - prevA[0],
          dpy = nowA[1] - prevA[1],
          dpz = nowA[2] - prevA[2];
        let nowB = cb;
        if (B) {
          nowB = toWorld(B, cb[0], cb[1], cb[2]);
          const prevB = toWorldPrev(B, cb[0], cb[1], cb[2]);
          dpx -= nowB[0] - prevB[0];
          dpy -= nowB[1] - prevB[1];
          dpz -= nowB[2] - prevB[2];
        }
        const dn = dpx * n[0] + dpy * n[1] + dpz * n[2];
        const tx = dpx - dn * n[0],
          ty = dpy - dn * n[1],
          tz = dpz - dn * n[2];
        const tl = Math.hypot(tx, ty, tz);
        const sA = [nowA[0] - A.x, nowA[1] - A.y, nowA[2] - A.z];
        const sB = B ? [nowB[0] - B.x, nowB[1] - B.y, nowB[2] - B.z] : null;
        m.sA = sA;
        m.sB = sB;
        if (tl > 1e-12) {
          const u = [tx / tl, ty / tl, tz / tl];
          let w = 0;
          if (A.invM) {
            const rn = cross(sA, u);
            w += A.invM + dot(rn, invI(A, rn));
          }
          if (B && B.invM) {
            const rn = cross(sB, u);
            w += B.invM + dot(rn, invI(B, rn));
          }
          if (w > 0 && tl / w < mu * Math.abs(m.lam)) correct(A, B, tx, ty, tz, sA, sB, 0, tl);
        }
        // twist: the turn of A against B about the normal this substep
        const ra = qdiff(A.o, A.po);
        const rb = B ? qdiff(B.o, B.po) : [0, 0, 0];
        const tw = (ra[0] - rb[0]) * n[0] + (ra[1] - rb[1]) * n[1] + (ra[2] - rb[2]) * n[2];
        if (Math.abs(tw) > 1e-12) {
          let w = 0;
          if (A.invM) w += dot(n, invI(A, n));
          if (B && B.invM) w += dot(n, invI(B, n));
          // correctAngle takes "how far B is turned past A": undo A's turn against B
          if (w > 0 && Math.abs(tw) / w < mu * Math.abs(m.lam) * m.rad) correctAngle(A, B, [-tw * n[0], -tw * n[1], -tw * n[2]]);
        }
      }
      // velocities from positions
      for (const b of dyn) {
        b.vx = (b.x - b.px) / h;
        b.vy = (b.y - b.py) / h;
        b.vz = (b.z - b.pz) / h;
        const e = qdiff(b.o, b.po);
        b.wx = e[0] / h;
        b.wy = e[1] / h;
        b.wz = e[2] / h;
      }
      // velocity pass: per patch, dynamic friction at its middle from what is left of its budget (h μ fn), and against
      // twisting; then the normal at each point (restitution, and no pop out of a penetration). Three sweeps,
      // forward, back, forward: one sweep leaves the spin a single corner's impulse makes
      for (const m of patches) m.fr = -1;
      for (let pass = 0; pass < 3; pass++)
        for (let k = 0; k < patches.length; k++) {
          const m = patches[(pass + sub) & 1 ? patches.length - 1 - k : k];
          if (!m.lam) continue;
          const A = m.A,
            B = m.B;
          {
            const n = m.n;
            const pA = toWorld(A, m.cA[0], m.cA[1], m.cA[2]);
            const pB = B ? toWorld(B, m.cB[0], m.cB[1], m.cB[2]) : m.cB;
            const rA = [pA[0] - A.x, pA[1] - A.y, pA[2] - A.z];
            const rB = B ? [pB[0] - B.x, pB[1] - B.y, pB[2] - B.z] : null;
            const vA = velAt(A, rA);
            const vB = B ? velAt(B, rB) : [0, 0, 0];
            const rvx = vA[0] - vB[0],
              rvy = vA[1] - vB[1],
              rvz = vA[2] - vB[2];
            const vn = rvx * n[0] + rvy * n[1] + rvz * n[2];
            const tx = rvx - vn * n[0],
              ty = rvy - vn * n[1],
              tz = rvz - vn * n[2];
            const vt = Math.hypot(tx, ty, tz);
            if (m.fr < 0) {
              const fn = Math.abs(m.lam) / h2;
              m.fr = h * 0.8 * m.mu * fn; // the friction impulse left this substep, N·s
              let w = 0;
              if (A.invM) w += dot(n, invI(A, n));
              if (B && B.invM) w += dot(n, invI(B, n));
              m.frw = h * 0.8 * m.mu * fn * m.rad * w;
            }
            if (vt > 1e-9 && m.fr > 0) {
              // how much the slip at the patch's middle changes per unit of impulse along it (the bodies turn too:
              // a budget counted as a change of speed of the whole body gave a block on a slope a third of its grip)
              const u = [tx / vt, ty / vt, tz / vt];
              let w = 0;
              if (A.invM) {
                const rn = cross(rA, u);
                w += A.invM + dot(rn, invI(A, rn));
              }
              if (B && B.invM) {
                const rn = cross(rB, u);
                w += B.invM + dot(rn, invI(B, rn));
              }
              if (w > 0) {
                const dv = Math.min(m.fr * w, vt);
                m.fr -= dv / w;
                impulse(A, B, -u[0] * dv, -u[1] * dv, -u[2] * dv, rA, rB);
              }
            }
            const wn = (A.wx - (B ? B.wx : 0)) * n[0] + (A.wy - (B ? B.wy : 0)) * n[1] + (A.wz - (B ? B.wz : 0)) * n[2];
            if (Math.abs(wn) > 1e-9 && m.frw > 0) {
              const dw = Math.min(m.frw, Math.abs(wn));
              m.frw -= dw;
              const sg = wn > 0 ? -dw : dw;
              spin(A, B, [n[0] * sg, n[1] * sg, n[2] * sg]);
            }
          }
          // the normal part last, so the pop out of a penetration never becomes speed (no free energy)
          const pts = m.pts;
          for (let q = 0; q < pts.length; q++) {
            const c = pts[(pass + sub) & 2 ? pts.length - 1 - q : q];
            const n = c.n;
            const pA = toWorld(A, c.lA[0], c.lA[1], c.lA[2]);
            const pB = B ? toWorld(B, c.lB[0], c.lB[1], c.lB[2]) : c.lB;
            const rA = [pA[0] - A.x, pA[1] - A.y, pA[2] - A.z];
            const rB = B ? [pB[0] - B.x, pB[1] - B.y, pB[2] - B.z] : null;
            if (c.vn0 === undefined) {
              // the closing speed before the solve (from the velocities at the start of the substep)
              const a0 = [A.v0[0] + A.w0[1] * rA[2] - A.w0[2] * rA[1], A.v0[1] + A.w0[2] * rA[0] - A.w0[0] * rA[2], A.v0[2] + A.w0[0] * rA[1] - A.w0[1] * rA[0]];
              const b0 = B ? [B.v0[0] + B.w0[1] * rB[2] - B.w0[2] * rB[1], B.v0[1] + B.w0[2] * rB[0] - B.w0[0] * rB[2], B.v0[2] + B.w0[0] * rB[1] - B.w0[1] * rB[0]] : [0, 0, 0];
              c.vn0 = (a0[0] - b0[0]) * n[0] + (a0[1] - b0[1]) * n[1] + (a0[2] - b0[2]) * n[2];
              if (c.vn0 > 1 && W.hits.length < 24) W.hits.push({ p: pA, v: c.vn0, a: A, b: B, m: Math.min(A.m, B ? B.m : A.m) });
            }
            const vn0 = c.vn0;
            const gh = 2 * LAB.gravityAt(W, A.x, A.y) * h;
            const e = vn0 > gh ? Math.min(MATERIALS[A.mat].restitution, B ? MATERIALS[B.mat].restitution : 0) : 0;
            const target = -e * Math.max(vn0, 0);
            const vA2 = velAt(A, rA);
            const vB2 = B ? velAt(B, rB) : [0, 0, 0];
            const vn2 = (vA2[0] - vB2[0]) * n[0] + (vA2[1] - vB2[1]) * n[1] + (vA2[2] - vB2[2]) * n[2];
            if (vn2 > target || vn2 < target - 1e-9) {
              const k2 = target - vn2;
              impulse(A, B, n[0] * k2, n[1] * k2, n[2] * k2, rA, rB);
            }
          }
        }
      // the hand: it drives the held point toward the hand at a walking pace, with an arm that can only pull so hard
      // (a velocity drive: a stiff positional hold would fling light parts)
      if (G) {
        const b = G.b;
        const p = toWorld(b, G.l[0], G.l[1], G.l[2]);
        let wx = (G.tx - p[0]) / 0.12,
          wy = (G.ty - p[1]) / 0.12,
          wz = ((G.tz ?? p[2]) - p[2]) / 0.12;
        const sp = Math.hypot(wx, wy, wz);
        const top = G.maxSpeed || 10;
        if (sp > top) {
          wx *= top / sp;
          wy *= top / sp;
          wz *= top / sp;
        }
        const r = [p[0] - b.x, p[1] - b.y, p[2] - b.z];
        const v = velAt(b, r);
        let dvx = wx - v[0],
          dvy = wy - v[1],
          dvz = wz - v[2];
        const cap = (G.maxForce * h) / b.m; // the arm's limit, as a speed change this substep
        const dv = Math.hypot(dvx, dvy, dvz);
        if (dv > cap) {
          dvx *= cap / dv;
          dvy *= cap / dv;
          dvz *= cap / dv;
        }
        // it lifts with all its strength but presses down with little of it: set down, a build is not crushed
        const press = ((G.press ?? G.maxForce) * h) / b.m;
        if (dvy < -press) dvy = -press;
        impulse(b, null, dvx, dvy, dvz, r, null);
        // and it holds the part's attitude (the wrist): turn toward the held orientation, with a wrist's torque
        const want = G.o || (G.angle !== undefined ? qaxis(0, 0, 1, G.angle) : null);
        if (want) {
          const e = qdiff(want, b.o);
          const k = Math.min(1, 30 * h);
          let ax = (e[0] / 0.1 - b.wx) * k,
            ay = (e[1] / 0.1 - b.wy) * k,
            az = (e[2] / 0.1 - b.wz) * k;
          if (G.maxTorque) {
            const lim = (G.maxTorque * h) / Math.max(b.Ib[0], b.Ib[1], b.Ib[2]);
            const a = Math.hypot(ax, ay, az);
            if (a > lim) {
              ax *= lim / a;
              ay *= lim / a;
              az *= lim / a;
            }
          }
          b.wx += ax;
          b.wy += ay;
          b.wz += az;
        }
      }
      // joint damping (velocity level): the shiver of a rigid loop and the bounce of a rope die away
      for (const j of W.joints) {
        const k = Math.min(1, (LAB.JOINTS[j.kind].damping || 0) * h);
        if (!k || j.mech === "none") continue;
        const A = j.A,
          B = j.B;
        if (A.asleep && (!B || B.asleep || B.fixed)) continue;
        const pa = toWorld(A, j.la[0], j.la[1], j.la[2]);
        const pb = B ? toWorld(B, j.lb[0], j.lb[1], j.lb[2]) : j.lb;
        const rA = [pa[0] - A.x, pa[1] - A.y, pa[2] - A.z];
        const rB = B ? [pb[0] - B.x, pb[1] - B.y, pb[2] - B.z] : null;
        const vA = velAt(A, rA),
          vB = B ? velAt(B, rB) : [0, 0, 0];
        let rvx = vA[0] - vB[0],
          rvy = vA[1] - vB[1],
          rvz = vA[2] - vB[2];
        if (j.mech === "rope") {
          const dx = pa[0] - pb[0],
            dy = pa[1] - pb[1],
            dz = pa[2] - pb[2];
          const len = Math.hypot(dx, dy, dz);
          if (len < j.L || len < 1e-9) continue; // a slack rope does nothing
          const vn = (rvx * dx + rvy * dy + rvz * dz) / len;
          rvx = (vn * dx) / len;
          rvy = (vn * dy) / len;
          rvz = (vn * dz) / len;
        }
        impulse(A, B, -rvx * k, -rvy * k, -rvz * k, rA, rB);
        if (j.mech === "weld") {
          const bw = B ? [B.wx, B.wy, B.wz] : [0, 0, 0];
          spinExact(A, B, [-(A.wx - bw[0]) * k, -(A.wy - bw[1]) * k, -(A.wz - bw[2]) * k]);
        } else if (j.mech === "hinge") {
          // only the spin across the hinge's axis is damped: about it, the hinge is free
          const a = qrot(A.o, j.axA[0], j.axA[1], j.axA[2]);
          const bw = B ? [B.wx, B.wy, B.wz] : [0, 0, 0];
          const wr = [A.wx - bw[0], A.wy - bw[1], A.wz - bw[2]];
          const al = dot(wr, a);
          spinExact(A, B, [-(wr[0] - al * a[0]) * k, -(wr[1] - al * a[1]) * k, -(wr[2] - al * a[2]) * k]);
          // a stiff pin (j.drag, per second) also bleeds the spin about the axis: a balance settles instead of swinging on
          // (it slows A and everything welded to A as one rigid thing about the pin, so it only ever takes energy)
          if (j.drag) {
            if (!j.dragSet || j.dragN !== W.joints.length) {
              j.dragN = W.joints.length;
              const set = new Set([A]);
              const q = [A];
              while (q.length) {
                const c = q.pop();
                for (const o of W.joints) {
                  if (o.mech !== "weld" || !o.B) continue;
                  const nb = o.A === c ? o.B : o.B === c ? o.A : null;
                  if (nb && !nb.fixed && nb !== B && !set.has(nb)) {
                    set.add(nb);
                    q.push(nb);
                  }
                }
              }
              j.dragSet = [...set];
            }
            const kd = -Math.min(1, j.drag * h) * al;
            const dw = [a[0] * kd, a[1] * kd, a[2] * kd];
            for (const m of j.dragSet) {
              const r = [m.x - pa[0], m.y - pa[1], m.z - pa[2]];
              m.wx += dw[0];
              m.wy += dw[1];
              m.wz += dw[2];
              m.vx += dw[1] * r[2] - dw[2] * r[1];
              m.vy += dw[2] * r[0] - dw[0] * r[2];
              m.vz += dw[0] * r[1] - dw[1] * r[0];
            }
          }
        }
      }
      // motors (velocity level, capped torque), about the hinge's axis
      for (const j of W.joints) {
        if (!j.motor || !j.motor.on) continue;
        const A = j.A,
          B = j.B;
        const a = qrot(A.o, j.axA[0], j.axA[1], j.axA[2]);
        const ia = A.invM ? invI(A, a) : [0, 0, 0],
          ib = B && B.invM ? invI(B, a) : [0, 0, 0];
        const w = dot(a, ia) + dot(a, ib);
        if (!w) continue;
        const wr = (B ? B.wx * a[0] + B.wy * a[1] + B.wz * a[2] : 0) - (A.wx * a[0] + A.wy * a[1] + A.wz * a[2]);
        let J = (j.motor.speed - wr) / w;
        const cap = j.motor.maxTorque * h;
        J = Math.max(-cap, Math.min(cap, J));
        A.wx -= ia[0] * J;
        A.wy -= ia[1] * J;
        A.wz -= ia[2] * J;
        if (B) {
          B.wx += ib[0] * J;
          B.wy += ib[1] * J;
          B.wz += ib[2] * J;
        }
        const wr2 = (B ? B.wx * a[0] + B.wy * a[1] + B.wz * a[2] : 0) - (A.wx * a[0] + A.wy * a[1] + A.wz * a[2]);
        W.work.motor += J * wr2;
      }
      for (let i = 0; i < dyn.length; i++) {
        const b = dyn[i];
        if (b.lfx || b.lfy || b.lfz) W.work.lines += (b.lfx * b.vx + b.lfy * b.vy + b.lfz * b.vz) * h; // a field line's work (paid in ether)
        if (W.air) {
          // the work of the air (wind in, drag out), counted for the energy bar; gravity and buoyancy are in E
          const g = LAB.gravityAt(W, b.x, b.y) * b.rate * b.rate;
          const fyNoG = fields[i][1] + (b.m - AIR.rho * b.V) * g;
          windWork += (fields[i][0] * b.vx + fyNoG * b.vy + fields[i][2] * b.vz) * h;
        }
      }
    }
    W.work.wind += windWork;
    // sleeping neighbours stay neighbours (their contacts were not computed this step)
    const byId = new Map();
    for (const b of bodies) byId.set(b.id, b);
    for (const [id, set] of W.touching) {
      const a = byId.get(id);
      if (!a || !a.asleep) continue;
      for (const o of set) {
        const b = byId.get(o);
        if (b && (b.asleep || b.fixed)) touch(a, b);
      }
    }
    W.touching = touching;

    // joint forces (the mean over the step) and breaking
    for (const j of W.joints.slice()) {
      // a joint parts under a load it carries for a moment (TOUGH seconds), not under the spike of one step: a build
      // set down firmly holds, the same build dropped from a height breaks. j.load and j.twist are what it is judged by.
      if (j.A.asleep && (!j.B || j.B.asleep || j.B.fixed)) {
        // asleep: it carries what it carried
        j.load = j.force || 0;
        j.twist = j.torque || 0;
      } else {
        j.force = j.lamSum / h2 / SUB;
        j.torque = j.lamASum / h2 / SUB;
        const kf = Math.min(1, LAB.DT / LAB.TOUGH);
        j.load = (j.load || 0) + (j.force - (j.load || 0)) * kf;
        j.twist = (j.twist || 0) + (j.torque - (j.twist || 0)) * kf;
      }
      let why = "";
      if (!j.unbreakable && j.load > j.rating) why = "force";
      else if (!j.unbreakable && j.mech === "weld" && j.twist > j.torqueRating) why = "torque";
      else if (j.land && landH(land, j.lb[0], j.lb[2]) < j.lb[1] - LAB.LAND_ANCHOR_DIG) why = "land";
      else if (j.mech === "none") {
        const [pa, pb] = LAB.jointPoints(j);
        if (vlen(sub(pa, pb)) > j.L) why = "stretched";
      }
      if (why) {
        LAB.removeJoint(W, j);
        const [pa] = LAB.jointPoints(j);
        W.events.push({ t: W.t, type: "break", joint: j.id, kind: j.kind, why, force: j.load, p: pa });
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
      const still = Math.hypot(b.vx, b.vy, b.vz) < S.v && Math.hypot(b.wx, b.wy, b.wz) < S.w;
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
      if (sleep && !b.asleep) b.vx = b.vy = b.vz = b.wx = b.wy = b.wz = 0;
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
      mix(b.z);
      mix(b.o[0]);
      mix(b.o[1]);
      mix(b.o[2]);
      mix(b.o[3]);
      for (const el of LAB.ELEMENTS) mix(b.e[el]);
      if (b.crystal) mix(b.crystal.store);
    }
    mix(W.joints.length);
    return h.toString(16);
  };
})(typeof window !== "undefined" ? window : globalThis);
