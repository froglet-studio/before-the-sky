/* Vessel kits lab — the data. PROVISIONAL (VISION 9.3): every rate, cost and size here is a first guess, kept
   in this one file so that refining the etherion rules is a tuning pass, not a rewrite.

   A vessel is Terminal technology: a sealed, aphysical effect that pays in crystals and ignores the contraption
   rules (VISION 5.3). Its body still drives on the prototype's exact craft physics (src/sim/craft.js); only its
   four abilities are magic. The four slots, by element (VISION 6, Garrett 2026-12-13):

     Mass    adds material to the land
     Time    enhances the vessel's own manoeuvring
     Space   subtracts material from the land
     Charge  attacks other vehicles and lifeforms

   A kit belongs to the vessel alone (law:sovereign-kit): nothing in the lab rewrites one.
   Names here are plain working labels, not canon. */
(function (g) {
  "use strict";
  const TO = g.TO;

  const KITS = {
    provisional: true,

    // Cosmic Shore's HUD order (ENGINE F7)
    order: ["C", "M", "S", "T"],
    elements: {
      C: { name: "Charge", colour: "#f2c14e" },
      M: { name: "Mass", colour: "#e0533d" },
      S: { name: "Space", colour: "#5ec8d8" },
      T: { name: "Time", colour: "#b07cf0" },
    },

    /* The Ledger: nothing is free. Every cast spends crystals of its element; crystals grow on the land. */
    ledger: {
      cost: 1, // crystals a cast spends
      tank: 3, // the most of each element a vessel holds
      start: 3, // what each tank starts with
      spires: 3, // crystal spires of each element on the land
      reach: 5.5, // m: drive this close to a spire to take its crystal
      regrow: 12, // s before a taken spire grows a new crystal
      spread: [30, 140], // m from the start where spires grow
      gap: 0.35, // s between two casts of the same slot (a held button is one cast)
    },

    /* How far the lab's magic may move the land from how it began, in metres. Deeper than the prototype's
       2.2 m, so a Space cut can go through a hill. A heightfield still cannot tunnel: that is Lab 2's question. */
    land: { dig: 14, raise: 10 },

    /* The practice rigs that Charge is aimed at: dummies that circle the start. */
    rigs: { n: 8, hp: 10, respawn: 8, ring: [35, 110], speed: [4, 9] },

    vessels: {
      hauler: {
        name: "Hauler",
        text: "Heavy and slow. Builds roads, cuts roads, grips anything.",
        // the prototype's Bulwark body, unchanged: exact physics
        body: "hauler",
        look: { hull: "#4a5263", trim: "#e0533d", glow: "#5ec8d8" },
        kit: {
          M: {
            id: "causeway",
            name: "Causeway",
            text: "Lays a raised road ahead: a ramp up, then level. Fills dips and water.",
            start: 2, // m ahead the road begins
            len: 28, // m long
            ramp: 9, // m of the climb at its start
            rise: 2.4, // m its top stands above the ground under you
            half: 2.6, // m half-width of its top
            shoulder: 1.0, // the side slope, metres down per metre out
            dur: 0.5,
          },
          T: {
            id: "clamp",
            name: "Clamp",
            text: "For 3 s the wheels lock to the land: triple grip, more pull, pinned down. Climb walls.",
            dur: 3,
            grip: 3,
            pull: 1.5,
            pin: 1.2, // g pressed along the ground's normal
          },
          S: {
            id: "bore",
            name: "Bore",
            text: "Cuts everything ahead down to the level you stand on: a road through any hill.",
            start: 1.5,
            len: 30,
            half: 3.5,
            depth: 0.4, // m below the ground under you
            shoulder: 1.2,
            dur: 0.6,
          },
          C: {
            id: "lance",
            name: "Lance",
            text: "A cone of lightning ahead: 6 to every rig within 28 m, and a hard shove.",
            range: 28,
            cone: 35, // degrees either side of ahead
            dmg: 6,
            shove: 12, // m/s
          },
        },
      },

      racer: {
        name: "Racer",
        text: "Light, quick and hovering: skims water. Kicks up jumps, scoops the land away, runs on its own fast clock.",
        body: "skimmer",
        look: { hull: "#dfe5ef", trim: "#5ec8d8", glow: "#b07cf0" },
        kit: {
          M: {
            id: "kicker",
            name: "Kicker",
            text: "Throws up a short, steep jump just ahead (the prototype's Upheaval ramp).",
            ahead: 6,
            r: 3.6,
            h: 3.4,
            len: 10,
            dur: 0.3,
          },
          T: {
            id: "surge",
            name: "Surge",
            text: "For 1.6 s the Racer runs on its own clock, twice as fast as the world.",
            dur: 1.6,
            rate: 2, // the vessel's own steps per world step
          },
          S: {
            id: "scoop",
            name: "Scoop",
            text: "Takes a round bite out of the land ahead: anything above your level within 9 m is gone.",
            ahead: 14,
            r: 9,
            depth: 3,
            dur: 0.35,
          },
          C: {
            id: "bolt",
            name: "Bolt",
            text: "A bolt to the nearest rig ahead within 60 m (5), which leaps on to one more within 20 m (3).",
            range: 60,
            cone: 75,
            dmg: 5,
            chain: 20,
            chainDmg: 3,
          },
        },
      },
    },
  };

  TO.KITS = KITS;
})(typeof window !== "undefined" ? window : globalThis);
