/* Living land lab — the rules, as data. PROVISIONAL (VISION 9.3): every number here is a first guess to be tuned
   in play, and nothing else in the lab hard-codes one.

   Bimodal (Garrett's rule), stated per rule:
   - EXACT: material is conserved to the millimetre-square-metre (an integer ledger); water volume is conserved to
     rounding; gravity is read from one field by everything; free fall, hop height and wave speed follow it exactly.
   - STRIKINGLY APHYSICAL: Space cuts a level, clean-edged void in half a second; Mass raises a ramp under a moving
     wheel; Mass lays liquid out of nothing; and the field runs pole to rim (10 g to 0.1 g) across 96 m instead of
     a planet. */
(function (g) {
  "use strict";
  const TO = g.TO;
  TO.LL = TO.LL || {};
  TO.LL.RULES = {
    provisional: true,
    arena: { n: 128, height: 64 }, // columns a side (1 m apart), voxel layers (1 m)
    // What the land is made of. density kg/m3; repose is the angle loose material rests at (unused in round 1).
    materials: [
      null, // 0: air
      { id: "rock", density: 2600, repose: 90, color: "#8b8478" },
      { id: "soil", density: 1500, repose: 38, color: "#7b5b3c" },
      { id: "sand", density: 1600, repose: 34, color: "#dcbc7d" },
      { id: "ice", density: 917, repose: 90, color: "#bfe1ee" },
    ],
    // The layered heightfield keeps at most this many solid spans in a column (rock and soil are two already).
    strata: { spans: 8 },
    // conserve: Mass lays only what Space has cut (the hold), or what it borrows from troughs beside a ramp.
    // false: Mass conjures earth from nothing (the aphysical choice; the ledger then logs what was conjured).
    ledger: { conserve: true, borrowWidth: 4, borrowSpare: 1.15 },
    // The gravity field: g falls log-linearly from `pole` (at x = from) to `rim` (at x = to), in Earth g.
    gravity: { pole: 10, rim: 0.1, from: 16, to: 112 },
    // The kit. Mass adds (ramp, fill, pour), Space subtracts (trench, bore). Sizes in metres, dur in seconds.
    kit: {
      ramp: {
        el: "mass",
        len: 9,
        w: 2.8,
        h: 3.2,
        dur: 0.6,
        ahead: 4,
        lead: 0.35,
        cd: 0.4,
      },
      fill: { el: "mass", len: 11, w: 2.2, dur: 0.6, ahead: 2, cd: 0.4 },
      pour: { el: "mass", vol: 60, r: 3, dur: 1, ahead: 7, cd: 0.6 }, // m3 of liquid
      trench: {
        el: "space",
        len: 10,
        w: 1.6,
        h: 2,
        dur: 0.5,
        ahead: 2,
        cd: 0.4,
      },
      bore: {
        el: "space",
        len: 40,
        w: 3.6,
        h: 4.6,
        dur: 1.5,
        ahead: 1,
        cd: 0.6,
      },
    },
    // Liquids: a shallow-water layer on the land's top surface (virtual pipes).
    water: { damp: 0.35, wet: 0.01 }, // damp: share of flux lost a second; wet: depth that counts as water, m
    hop: 7.2, // m/s up, the same at every g (so the height is v^2 / 2g)
    foes: { r: 0.9, push: 7, speed: 9, hop: 6, hopEvery: 2.5 },
  };
})(typeof window !== "undefined" ? window : globalThis);
