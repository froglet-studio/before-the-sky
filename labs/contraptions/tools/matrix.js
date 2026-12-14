/* The interaction matrix: what a part of each material shows for each element, measured on the running sim.
   A 0.5 × 0.5 × 0.5 m block holding 60 units, standing on the floor: at rest (strained only by its own weight), then
   stretched and squeezed by the hand. node labs/contraptions/tools/matrix.js [--md] */
"use strict";
const LAB = require("../checks/load.js");
const E = globalThis.ETHERION;
const mats = ["lead", "metal", "steel", "copper", "rock", "terracotta", "glass", "timber", "oak", "ash", "cedar", "reed", "felt", "hide"];
const run = (W, s) => { for (let i = 0; i < s * 120; i++) LAB.step(W); };
const out = [];
for (const mat of mats) {
  const row = { mat };
  for (const el of E.elements) {
    const W = LAB.makeWorld({ land: { height: () => 0 } });
    const b = LAB.addBody(W, { shape: "box", hw: 0.25, hh: 0.25, depth: 0.5, mat }, 0, 0.26, 0);
    b.e[el] = 60;
    run(W, 2);
    const read = () => (el === "M" ? b.fM : el === "S" ? b.s : el === "T" ? b.rate : Math.abs(LAB.voltage(b, 0) - LAB.voltage(b, 1)));
    const rest = read();
    b.strainSet = 1; b.gripped = true; b.wake = true;
    if (el === "C") b.bendSet = 1; // charge shows across a bend
    run(W, 2);
    const hi = read();
    b.strainSet = -1; b.bendSet = 0; b.wake = true;
    run(W, 2);
    const lo = read();
    row[el] = { rest, hi, lo };
  }
  row.half = Math.log(2) / (E.rates.leak.M * E.holdOf(mat));
  out.push(row);
}
const f = (v) => (v >= 100 ? v.toFixed(0) : v >= 10 ? v.toFixed(1) : v.toFixed(2));
const cell = (el, c) => (el === "C" ? `${f(c.hi)} V` : `×${f(c.lo)} to ×${f(c.hi)}${Math.abs(Math.log(c.rest)) > 0.05 ? ` (rest ×${f(c.rest)})` : ""}`);
console.log("| Material | Mass (weight) | Charge (bent, volts) | Space (size) | Time (clock) | Half-life |");
console.log("|---|---|---|---|---|---|");
for (const r of out) console.log(`| ${r.mat} | ${cell("M", r.M)} | ${cell("C", r.C)} | ${cell("S", r.S)} | ${cell("T", r.T)} | ${(r.half / 60).toFixed(1)} min |`);
module.exports = out;
