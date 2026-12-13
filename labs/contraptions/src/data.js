/* Contraptions lab — every rate and rule as data. PROVISIONAL (VISION 9.3): Garrett, 2026-12-13, "we will refine the
   etherion physics as we use it". Change a number here and run `node labs/contraptions/checks/bars.js`; a change to a
   law is a tuning pass, never a rewrite.

   The etherion layer follows the Atlas's five laws (Ledger, Stretch and squeeze, Downhill, Lines, Doors; the Atlas
   keeps the text, see README.md). Mechanics are free ideas; nothing in this file is canon. */
(function (g) {
  "use strict";
  const LAB = (g.LAB = g.LAB || {});

  LAB.G0 = 9.81; // one g, m/s²: a joint "rated 1 t" holds 1000 kg × G0 newtons
  LAB.DT = 1 / 120; // the step, as the prototype's sim
  LAB.SUB = 12; // XPBD substeps per step (one solver pass each)

  // a still island sleeps (every engine does): under these speeds for this long. Welded loops shiver by microns under
  // a one-pass solver; sleep is what holds a built contraption truly still (FINDINGS.md)
  LAB.SLEEP = { v: 0.02, w: 0.04, time: 0.5 };
  LAB.AIR = { rho: 1.2, cd: 1.0 }; // air density kg/m³ and a flat-plate drag coefficient

  /* Materials. Density and friction are real; `strength` is the stress (Pa) at which a part reads fully strained
     (σ = ±1) to the etherion layer, a game scale well under where real timber or rock would fail. */
  LAB.MATERIALS = {
    timber: { density: 500, friction: 0.6, restitution: 0.1, strength: 2e5, color: "#b98a52" },
    rock: { density: 2600, friction: 0.7, restitution: 0.05, strength: 8e5, color: "#8d8a86" },
    metal: { density: 7800, friction: 0.45, restitution: 0.15, strength: 2e6, color: "#9fb2c4" },
    reed: { density: 150, friction: 0.6, restitution: 0.1, strength: 2e4, color: "#d8c27a" }, // light lattice
    felt: { density: 300, friction: 0.8, restitution: 0.05, strength: 5e3, color: "#c98fa8" }, // soft, strains easily
    hide: { density: 900, friction: 0.9, restitution: 0.3, strength: 1e5, color: "#c7a18a" }, // tyres, pads
    crystal: { density: 2650, friction: 0.5, restitution: 0.1, strength: 1.5e5, color: "#e8f4ff" },
    soil: { density: 1600, friction: 0.8, restitution: 0.0, strength: 4e5, color: "#5b6b3a" }, // land
    stone: { density: 2600, friction: 0.9, restitution: 0.0, strength: 1.5e6, color: "#6e6a64" }, // land
  };

  /* Joints made and broken in play. `rating` in tonnes at one g; `torqueArm` m turns it into a torque rating for welds.
     `damping` (per second) bleeds relative motion at the joint (a rope's stretch, a weld's shiver): it only ever takes
     energy out, so the no-free-energy bar still holds.
     `diffuse` is how freely etherion flows across the joint (Downhill through a door: rope insulates). */
  LAB.JOINTS = {
    weld: { rating: 2, torqueArm: 0.5, diffuse: 0.5, compliance: 0, damping: 300 },
    hinge: { rating: 2, diffuse: 0.1, compliance: 0, damping: 300 },
    // a rope stretches 1 mm per kN: a rigid rope snapping taut would part at any speed
    rope: { rating: 1, diffuse: 0, compliance: 1e-6, damping: 30 },
  };
  LAB.JOINT_KINDS = ["weld", "hinge", "rope"];
  LAB.LAND_ANCHOR = { soil: 1.5, stone: 6 }; // tonnes a joint into the land can hold before the land gives
  LAB.LAND_ANCHOR_DIG = 0.25; // m: dig the land this far below an anchor and the anchor lets go

  /* The parts you can make in the lab (a lab convenience; in the game the world is the inventory, VISION 7). */
  LAB.PARTS = {
    beam: { shape: "box", hw: 2, hh: 0.15, depth: 0.3, mat: "timber" },
    plank: { shape: "box", hw: 1, hh: 0.1, depth: 0.6, mat: "timber" },
    block: { shape: "box", hw: 0.4, hh: 0.4, depth: 0.8, mat: "rock" },
    wheel: { shape: "circle", r: 0.5, depth: 0.3, mat: "hide" },
    cell: { shape: "box", hw: 0.3, hh: 0.3, depth: 0.4, mat: "felt" },
    weight: { shape: "box", hw: 0.3, hh: 0.3, depth: 0.6, mat: "metal" },
    crystalM: { shape: "box", hw: 0.12, hh: 0.3, depth: 0.25, mat: "crystal", crystal: "M", store: 600 },
    crystalC: { shape: "box", hw: 0.12, hh: 0.3, depth: 0.25, mat: "crystal", crystal: "C", store: 600 },
    crystalS: { shape: "box", hw: 0.12, hh: 0.3, depth: 0.25, mat: "crystal", crystal: "S", store: 600 },
    crystalT: { shape: "box", hw: 0.12, hh: 0.3, depth: 0.25, mat: "crystal", crystal: "T", store: 600 },
  };
  LAB.PART_KINDS = Object.keys(LAB.PARTS);

  /* ── the etherion layer ── */
  LAB.ELEMENTS = ["M", "C", "S", "T"]; // Mass, Charge, Space, Time: Cosmic Shore's elements, doing land things
  LAB.ETHER = {
    // Ledger: every unit is an integer, held by a body, a crystal or the ambient (what leaked or was spent).
    joulesPerUnit: 200, // a rise in the world's energy from an etherion effect costs this many joules per unit
    // Stretch and squeeze: a crystal under tension sheds units into what it touches or is joined to; squeezed, it
    // draws them back. Units per second at full strain (σ = ±1).
    shedRate: 240,
    shedThreshold: 0.15, // a crystal sheds or draws only past this strain: below it, it holds (a battery at rest)
    // Infused matter shows its element by its own strain: factor = exp(k × units × σ). Unstrained, an infusion is held
    // and shows nothing ("holding a state is free"); tension shows more, compression less.
    k: { M: 0.03, S: 0.012, T: 0.012, C: 2e-6 /* coulombs per unit at σ = 1 (charge is linear, signed) */ },
    clamp: { M: [0.001, 50], S: [0.25, 4], T: [0.25, 4] },
    // the most a property may change per second (as a log-factor), so growth and slowing read as motion, not pops
    maxRate: { M: 3, S: 0.6, T: 1.5, C: 1e-3 },
    strainSmoothing: 0.15, // s, the strain the etherion layer reads is low-passed this much
    // Downhill: infusion flows from the more infused body to the less across joints (× the joint's `diffuse`), /s
    diffusion: 0.4,
    // Doors (heat is noise): every infusion leaks to the ambient, faster when warm. Fraction per second at 15 °C,
    // doubling every 10 °C. Crystals are stores and do not leak.
    leak: { M: 0.003, C: 0.01, S: 0.003, T: 0.005 },
    leakRefC: 15,
    leakDoubleC: 10,
    coulomb: 8.99e9, // N m²/C²: Lines, the electric field in the open falls as 1/r²
    coulombRange: 40, // m, beyond this a pair is not computed (no field line drawn)
  };

  /* Time is a scale (ENGINE F5's choice, pinned by the bars): a body with clock rate r feels every *field* (gravity,
     buoyancy, wind) r² as hard, so it falls, swings and ages r times as fast; forces between bodies (contacts, joints,
     charge) stay equal and opposite, so momentum is kept. See FINDINGS.md. */

  LAB.COLORS = { M: "#f2b13c", C: "#4fb6ff", S: "#b07cff", T: "#4fe3a0" };
  LAB.NAMES = { M: "Mass", C: "Charge", S: "Space", T: "Time" };
})(typeof window !== "undefined" ? window : globalThis);
