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
    // round 2: the Atlas's worked devices name their materials, so the lab has them
    copper: { density: 8960, friction: 0.4, restitution: 0.15, strength: 1e6, color: "#d08a5a" },
    lead: { density: 11340, friction: 0.5, restitution: 0.02, strength: 3e5, color: "#7a7f8c" },
    ash: { density: 670, friction: 0.6, restitution: 0.2, strength: 2e5, color: "#d9c39a" }, // bows
    oak: { density: 750, friction: 0.6, restitution: 0.1, strength: 2.5e5, color: "#9a6b3c" }, // staves, frames
    cedar: { density: 380, friction: 0.6, restitution: 0.1, strength: 1.2e5, color: "#c0704a" },
    spruce: { density: 450, friction: 0.6, restitution: 0.1, strength: 1.5e5, color: "#e0c38a" }, // airship struts
    terracotta: { density: 1900, friction: 0.7, restitution: 0.05, strength: 1e5, color: "#c8643c" },
    glass: { density: 2500, friction: 0.4, restitution: 0.1, strength: 2e5, color: "#bfe6f0" },
    silk: { density: 0.6, friction: 0.5, restitution: 0.1, strength: 5e3, color: "#efe6d6" }, // a gas envelope, mostly air
    lodestone: { density: 5000, friction: 0.7, restitution: 0.05, strength: 1e6, color: "#3a3f52" },
    steel: { density: 7850, friction: 0.45, restitution: 0.2, strength: 3e6, color: "#b8c4cc" },
    acid: { density: 1200, friction: 0.5, restitution: 0.05, strength: 1e5, color: "#c6e85a" }, // a pot of it
    base: { density: 1200, friction: 0.5, restitution: 0.05, strength: 1e5, color: "#5ad6e8" },
  };

  /* Thermal and electrical data per material (Doors, Law 5). k: W/(m·K); cp: J/(kg·K); cond: whether a part of it carries
     current face to face (a conductor); everything else holds its two faces apart (a capacitor) */
  LAB.THERMAL = {
    default: { k: 0.2, cp: 1500 },
    metal: { k: 50, cp: 450 },
    steel: { k: 45, cp: 490 },
    copper: { k: 400, cp: 385 },
    lead: { k: 35, cp: 130 },
    rock: { k: 2.5, cp: 800 },
    stone: { k: 2.5, cp: 800 },
    crystal: { k: 8, cp: 750 },
    glass: { k: 1, cp: 840 },
    terracotta: { k: 0.8, cp: 900 },
    lodestone: { k: 3, cp: 650 },
  };

  /* Joints made and broken in play. `rating` in tonnes at one g; `torqueArm` m turns it into a torque rating for welds.
     `damping` (per second) bleeds relative motion at the joint (a rope's stretch, a weld's shiver): it only ever takes
     energy out, so the no-free-energy bar still holds.
     `diffuse` is how freely etherion flows across the joint (Downhill through a door: rope insulates). */
  LAB.JOINTS = {
    weld: { rating: 2, torqueArm: 0.5, diffuse: 0.5, compliance: 0, damping: 300, conduct: 1, heat: 1 },
    hinge: { rating: 2, diffuse: 0.1, compliance: 0, damping: 300, conduct: 0.5, heat: 0.3 },
    // a rope stretches 1 mm per kN: a rigid rope snapping taut would part at any speed
    rope: { rating: 1, diffuse: 0, compliance: 1e-6, damping: 30 },
    // round 2. A wire carries current and field lines and nothing else (no load); it parts if pulled past its length.
    wire: { mech: "none", rating: 1e9, diffuse: 0, conduct: 1, heat: 0.05 },
    // Tensioners, the Ledger made a tool: a clamp, hoop, yoke, windlass or bow-string. It holds like a weld, and its
    // crank sets a strain on the first part (+ stretch, − squeeze); the second part, the holder, takes the mirror (the
    // same force, so the opposite strain scaled by how much each can bear). "tension" strains along the part; "bend"
    // bends it (one face stretched, the other squeezed). A tensioner into the land puts its mirror into the planet.
    tension: { mech: "weld", rating: 6, torqueArm: 0.5, diffuse: 0, compliance: 0, damping: 300, conduct: 1, heat: 1 },
    bend: { mech: "weld", rating: 6, torqueArm: 0.5, diffuse: 0, compliance: 0, damping: 300, conduct: 1, heat: 1 },
  };
  LAB.JOINT_KINDS = ["weld", "hinge", "rope", "wire", "tension", "bend"];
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
    // round 2
    crystalO: { shape: "box", hw: 0.14, hh: 0.3, depth: 0.25, mat: "crystal", crystal: "O", store: 600 }, // omni: all four
    rod: { shape: "box", hw: 1, hh: 0.06, depth: 0.12, mat: "copper", conductor: true },
    bar: { shape: "box", hw: 0.8, hh: 0.08, depth: 0.2, mat: "copper" }, // a bar to infuse and bend: a battery
    bob: { shape: "box", hw: 0.15, hh: 0.15, depth: 0.3, mat: "lead" },
    lodestone: { shape: "box", hw: 0.2, hh: 0.2, depth: 0.3, mat: "lodestone", lodestone: true },
    lamp: { shape: "box", hw: 0.15, hh: 0.2, depth: 0.15, mat: "glass", lamp: true, capX: 0.1 },
    // a jar: fired clay that takes on the charge wired into its two faces and keeps it when the wires are cut
    jar: { shape: "box", hw: 0.16, hh: 0.24, depth: 0.32, mat: "terracotta", jar: true, capX: 2, label: "jar" },
    // a knife switch: open it holds two halves of a circuit apart, closed it joins its two faces (use it: A / E)
    switch: { shape: "box", hw: 0.08, hh: 0.14, depth: 0.14, mat: "oak", switch: true, capX: 0.1, label: "switch" },
    pane: { shape: "box", hw: 0.5, hh: 0.05, depth: 0.5, mat: "glass", pane: true },
    jar: { shape: "box", hw: 0.25, hh: 0.3, depth: 0.5, mat: "terracotta" },
    stave: { shape: "box", hw: 0.1, hh: 1.2, depth: 0.4, mat: "oak" },
    bow: { shape: "box", hw: 0.8, hh: 0.05, depth: 0.1, mat: "ash" },
    lattice: { shape: "box", hw: 0.12, hh: 2, depth: 6, mat: "reed", porous: 0.9, mass: 120 }, // lets 90% of the wind through
    reed: { shape: "box", hw: 0.25, hh: 0.03, depth: 0.05, mat: "reed", pitch: 5 }, // a tuned reed, 5 Hz
    reedHigh: { shape: "box", hw: 0.15, hh: 0.03, depth: 0.05, mat: "reed", pitch: 11 },
    chest: { shape: "box", hw: 0.6, hh: 0.45, depth: 0.8, mat: "cedar", container: 0.8 }, // 80% of its outline is room
    hoop: { shape: "box", hw: 0.65, hh: 0.04, depth: 0.85, mat: "steel" },
    plate: { shape: "box", hw: 0.3, hh: 0.05, depth: 0.4, mat: "metal" },
    porter: { shape: "box", hw: 0.25, hh: 0.85, depth: 0.4, mat: "hide", mass: 70 },
    acidPot: { shape: "box", hw: 0.15, hh: 0.18, depth: 0.2, mat: "acid", wash: 1 },
    basePot: { shape: "box", hw: 0.15, hh: 0.18, depth: 0.2, mat: "base", wash: -1 },
    forge: { shape: "box", hw: 0.6, hh: 0.5, depth: 1, mat: "stone", heat: 900, k: 2000 }, // held at 900 °C (fuel is outside the lab)
    oilLamp: { shape: "box", hw: 0.12, hh: 0.15, depth: 0.15, mat: "glass", glowW: 60 }, // a signal lamp: lit or not (A)
    bladder: { shape: "box", hw: 0.3, hh: 0.3, depth: 0.5, mat: "felt", f0: 5 }, // rings at 5 Hz
  };
  LAB.PART_KINDS = Object.keys(LAB.PARTS);

  /* ── the etherion layer ── */
  /* the etherion rules every lab shares (labs/shared/etherion.js); this lab adds its own below */
  const SH = g.ETHERION;
  LAB.ELEMENTS = SH.elements; // Mass, Charge, Space, Time: Cosmic Shore's elements, doing land things
  LAB.ETHER = {
    ...SH.rates,
    handGrip: 2500, // N: the hand's own grip (rule, 14 Dec 2026): what it can strain depends on the part, see LAB.handShare
    strainSmoothing: 0.15, // s, the strain the etherion layer reads is low-passed this much
    coulomb: 8.99e9, // N m²/C²: Lines, the electric field in the open falls as 1/r²
    coulombRange: 40, // m, beyond this a pair is not computed (no field line drawn)

    /* ── round 2: the rest of the five laws ── */
    // Law 2's budget. Straining a part stores elastic energy: ½ K σ², K = strength × volume × elastic (J at σ = ±1).
    // A tensioner's crank pays it; that store (the part's "bank") then pays every rise its infusion shows, and every
    // fall pays back into it. Changing the world drains the strain: when the bank runs below what the set strain
    // holds, the strain eases to what is left (a spent bow straightens).
    elastic: 1,
    // Law 3, Downhill. Space: a part with one face stretched and the other squeezed carries itself and what is joined
    // to it toward the squeezed face, without pushing the ground: speed = slideK × ln(s+ / s−) m/s, at slideCost
    // joules per kg per metre out of the bent part's bank (and any height gained too).
    slideK: 20,
    slideCost: 1,
    slideMin: 0.02, // below this log-gradient nothing slides
    // a porous lattice with a space gradient turns the wind: the windward face squeezed sends it over the top
    windTurn: 3, // shelter = porous block + windTurn × ln(s+/s−), at most 0.95; bent the wrong way it funnels (≤ 1.5×)
    // Time: light bends toward the slower face (rad per unit of ln(r+/r−))
    lightBend: 0.6,
    // Law 4, Lines. A body with a voltage across its two faces projects what it shows along that field.
    lineVref: 100, // V across the body for the whole effect
    lineR0: 1, // m: open field falls as r0² / (r0² + r²)
    lineCone: 0.5, // rad: an open beam's half-angle
    lineChannelHalf: 0.35, // m: a lodestone collar narrows the beam to a channel this wide each side
    lineChannelLen: 40, // m: in a channel the effect falls as exp(−r / len)
    railLen: 400, // m: along a lodestone rail, exp(−path / railLen)
    lineRange: 60, // m: nothing past this
    // Circuits (Charge's Downhill). Each part has two faces, each a node with a capacitance.
    cap: 2e-8, // F per face (× size)
    gWire: 0.05, // S, a wire or a weld between conductors (20 Ω)
    gConductor: 2e-3, // S, face to face through a conductor (a rod, a valve) at an open door
    lampR: 3e7, // Ω, a lamp, face to face: a glow lamp matched to these sources (kilovolts across nanofarads), so a bent bar
    // lights it for about a third of a second and a bar being bent lights it for as long as the bend is changing
    lampLight: 0.6, // of a lamp's electrical power, this much leaves as light (the rest is heat)
    circuitSub: 24,
    // Law 5, Doors. Openness −1 (base) … +1 (acid). For a part infused with an element, that element's door is
    // 2^(open × doorBits): Mass's door is diffusion, Charge's conduction, Space's heat conduction, Time's fluidity.
    washWear: 0.004, // /s: an acid or base wash wears off toward neutral
    // heat
    chargeDoorBits: 16, // a Charge-infused conductor (a valve): shut, it holds a battery for hours; acid opens it wide
    heatDoorBits: 12, // Space's door is heat conduction: acid opens a Space-infused part 2^12 times, base shuts it as much
    airH: 10, // W/(m²·K) lost to the air from a part's surface
    lodestoneConfine: 0.02, // a part threaded through lodestones loses only this much of that to the sides
    thermalDrift: 2e-5, // units /s per unit per kelvin across a link: infusion drifts to the cold side
    // Rhythm (sound is strain that oscillates). A tuned reed, sung or in the wind, shakes what it is joined to.
    singPower: 40, // W a singer puts into a reed
    windReed: 0.02, // W per (m/s)³ of wind across a reed
    resonanceQ: 6, // how sharp a part's resonance is
    soundRef: 40, // W for the whole strain amplitude (√ of power)
    f0: 20, // Hz, a part's own frequency unless its spec says (a bladder rings lower)
    // light kept in slowed glass: a pane holds light for `paneDelay` seconds of its own clock
    paneDelay: 1,
    paneLeak: 0.002, // /s at 15 °C, doubling every leakDoubleC (heat blurs the recording)
  };

  /* Time is a scale (ENGINE F5's choice, pinned by the bars): a body with clock rate r feels every *field* (gravity,
     buoyancy, wind) r² as hard, so it falls, swings and ages r times as fast; forces between bodies (contacts, joints,
     charge) stay equal and opposite, so momentum is kept. See FINDINGS.md. */

  LAB.COLORS = SH.colors;
  LAB.NAMES = SH.names;
})(typeof window !== "undefined" ? window : globalThis);
