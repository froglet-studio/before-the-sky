/* Koto math golden: what Node's (V8's) Math gives for a spread of inputs, for Koto.Math's exactness bars.

     node tools/koto-math-golden.js      write engine/tests/Koto.Sim.Tests/golden/math.json

   Every number is written as the hex of its IEEE-754 bits, so nothing is lost to printing. */
"use strict";
const fs = require("fs");
const path = require("path");
const TO = require("../checks/load.js");

const f64 = new Float64Array(1);
const u32 = new Uint32Array(f64.buffer);
const bits = (x) => {
  f64[0] = x;
  return u32[1].toString(16).padStart(8, "0") + u32[0].toString(16).padStart(8, "0");
};
const r = TO.rng(20261213);
// inputs: small, game-sized, large (argument reduction), tiny, and the edges
const spread = (n) => {
  const xs = [0, -0, 1, -1, 0.5, -0.5, Math.PI, -Math.PI, Math.PI / 2, Math.PI / 4, 1e-300, -1e-300, 5e-324, 1e300, -1e300,
    Infinity, -Infinity, NaN, 2.5, -2.5, 0.49999999999999994, 709.78, -745.2, 1e22, 3.14159e9];
  for (let i = 0; i < n; i++) {
    const k = i % 5;
    const u = r() * 2 - 1;
    xs.push(k === 0 ? u : k === 1 ? u * 10 : k === 2 ? u * 1000 : k === 3 ? u * 1e9 : u * Math.pow(2, -30 * r()));
  }
  return xs;
};
const one = (f, xs) => xs.map((x) => [bits(x), bits(f(x))]);
const two = (f, xs, ys) => xs.map((x, i) => [bits(x), bits(ys[i]), bits(f(x, ys[i]))]);
const N = 600;
const a = spread(N);
const b = spread(N).reverse();
const c = spread(N).map((x) => x * 0.5);
const d = spread(N).map((x) => -x);
const golden = {
  node: process.version,
  sin: one(Math.sin, a),
  cos: one(Math.cos, a),
  tan: one(Math.tan, a),
  atan: one(Math.atan, a),
  acos: one(Math.acos, a.map((x) => (Math.abs(x) <= 1 ? x : x / 1e9))),
  exp: one(Math.exp, a.map((x) => x / 1000)),
  expm1: one(Math.expm1, a.map((x) => x / 1000)),
  tanh: one(Math.tanh, a),
  round: one(Math.round, a.map((x) => x * 7.5)),
  atan2: two(Math.atan2, a, b),
  hypot2: two(Math.hypot, a, b),
  hypot3: a.map((x, i) => [bits(x), bits(b[i]), bits(c[i]), bits(Math.hypot(x, b[i], c[i]))]),
  hypot4: a.map((x, i) => [bits(x), bits(b[i]), bits(c[i]), bits(d[i]), bits(Math.hypot(x, b[i], c[i], d[i]))]),
  // number to text, as JSON.stringify writes numbers (the prototype's state hash reads it)
  text: spread(200).concat([1e21, 1e-7, 123456789012345680000, 0.000001, 1.5e-7, -0]).map((x) => [bits(x), JSON.stringify(x)]),
  // mulberry32 from a few seeds, 64 draws each
  mulberry: [1, 7, 31 * 5 + 7, 0xdeadbeef, 0].map((seed) => {
    const g = TO.rng(seed);
    return { seed, draws: Array.from({ length: 64 }, () => bits(g())), state: g.state() };
  }),
  // the prototype's hash of a few plain values
  hash: [
    { p: [1, 2, 3] },
    { p: [256.1234567, -0.0000004, 1e-9], v: [0.1, 0.2, 0.30000000000000004], q: [0, 0.7071067811865476, 0, 0.7071067811865476] },
  ].map((x) => ({ json: JSON.stringify(x, (k, v) => (typeof v === "number" ? Math.round(v * 1e6) / 1e6 : v)), hash: TO.hash(x) })),
};
const file = path.join(__dirname, "..", "engine", "tests", "Koto.Sim.Tests", "golden", "math.json");
fs.mkdirSync(path.dirname(file), { recursive: true });
fs.writeFileSync(file, JSON.stringify(golden) + "\n");
console.log(`wrote ${path.relative(process.cwd(), file)}`);
