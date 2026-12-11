/* Tumult: Overland — the sim's shared pieces: the namespace, vectors, quaternions and a seeded random stream.
   Every sim file attaches to one global, TO (window.TO in a page, global.TO in Node). The sim never touches the
   DOM and never calls Math.random: the same seed and inputs always give the same mission. */
(function (g) {
  "use strict";
  const TO = (g.TO = g.TO || {});

  /* ── vectors as plain [x, y, z] arrays (y is up) ── */
  const V = {
    add: (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]],
    sub: (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]],
    mul: (a, s) => [a[0] * s, a[1] * s, a[2] * s],
    dot: (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2],
    cross: (a, b) => [
      a[1] * b[2] - a[2] * b[1],
      a[2] * b[0] - a[0] * b[2],
      a[0] * b[1] - a[1] * b[0],
    ],
    len: (a) => Math.hypot(a[0], a[1], a[2]),
    norm: (a) => {
      const l = Math.hypot(a[0], a[1], a[2]) || 1;
      return [a[0] / l, a[1] / l, a[2] / l];
    },
    addTo(o, a, s) {
      o[0] += a[0] * s;
      o[1] += a[1] * s;
      o[2] += a[2] * s;
      return o;
    },
  };

  /* ── quaternions [x, y, z, w] ── */
  const Q = {
    /** rotate vector v by unit quaternion q */
    rot(q, v) {
      const [x, y, z, w] = q;
      const tx = 2 * (y * v[2] - z * v[1]);
      const ty = 2 * (z * v[0] - x * v[2]);
      const tz = 2 * (x * v[1] - y * v[0]);
      return [
        v[0] + w * tx + (y * tz - z * ty),
        v[1] + w * ty + (z * tx - x * tz),
        v[2] + w * tz + (x * ty - y * tx),
      ];
    },
    /** rotate by the inverse (world to body) */
    inv(q, v) {
      return Q.rot([-q[0], -q[1], -q[2], q[3]], v);
    },
    /** q advanced by angular velocity w (world frame) over dt */
    step(q, w, dt) {
      const [x, y, z, s] = q;
      const h = 0.5 * dt;
      const o = [
        x + h * (w[0] * s + w[1] * z - w[2] * y),
        y + h * (w[1] * s + w[2] * x - w[0] * z),
        z + h * (w[2] * s + w[0] * y - w[1] * x),
        s - h * (w[0] * x + w[1] * y + w[2] * z),
      ];
      const l = Math.hypot(o[0], o[1], o[2], o[3]) || 1;
      return [o[0] / l, o[1] / l, o[2] / l, o[3] / l];
    },
    /** a rotation of angle a about the y axis (a yaw: 0 faces +z) */
    yaw(a) {
      return [0, Math.sin(a / 2), 0, Math.cos(a / 2)];
    },
  };

  /* ── a small seeded generator (mulberry32); a stream is a number held in the state ── */
  function rng(seed) {
    let s = seed >>> 0 || 1;
    const next = () => {
      s = (s + 0x6d2b79f5) >>> 0;
      let t = s;
      t = Math.imul(t ^ (t >>> 15), t | 1);
      t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
    next.state = () => s;
    next.set = (v) => (s = v >>> 0);
    return next;
  }
  /** Draw from a named stream kept as a number in obj.rngs (so a mission saves and copies as plain data). */
  function draw(obj, name) {
    const r = rng(obj.rngs[name] || 1);
    const v = r();
    obj.rngs[name] = r.state();
    return v;
  }
  /** A stable hash of plain data (for the determinism bar). */
  function hash(x) {
    const s = JSON.stringify(x, (k, v) =>
      typeof v === "number" ? Math.round(v * 1e6) / 1e6 : v,
    );
    let h = 2166136261;
    for (let i = 0; i < s.length; i++) {
      h ^= s.charCodeAt(i);
      h = Math.imul(h, 16777619);
    }
    return (h >>> 0).toString(16);
  }

  const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
  const lerp = (a, b, t) => a + (b - a) * t;
  const wrapAngle = (a) => Math.atan2(Math.sin(a), Math.cos(a));

  Object.assign(TO, { V, Q, rng, draw, hash, clamp, lerp, wrapAngle, G: 9.81 });
})(typeof window !== "undefined" ? window : globalThis);
