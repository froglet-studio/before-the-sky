/* Vessel kits lab — the data. PROVISIONAL (VISION 9.3): every rate, cost and size here is a first guess, kept
   in this one file so that refining the etherion rules is a tuning pass, not a rewrite.

   A vessel is Terminal technology: a sealed, aphysical effect that pays in crystals and ignores the contraption
   rules (VISION 5.3). Its body still drives on the prototype's exact craft physics (src/sim/craft.js); only its
   four abilities are magic. The four slots, by element (VISION 6, Garrett 2026-12-13):

     Mass    adds material to the land
     Time    enhances the vessel's own manoeuvring
     Space   subtracts material from the land
     Charge  attacks other vehicles and lifeforms

   A kit belongs to the vessel alone (law:sovereign-kit): nothing in the lab rewrites one. Every cast also leaves the
   matter it touches energized in its element (`ether` below), and elements meeting on the land react.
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

    /* Etherion in the land. A cast leaves the matter it touches energized in its own element, a field held in each
       cell of the land that fades with time. Fields act on what stands in them, and when a cast pours one element
       into ground already holding another, the two react. All of it is provisional (VISION 5.1, 9.3).
       Strength is 0..cap per cell; `life` is seconds to fade to 1/e (about a third), exactly. */
    ether: {
      cap: 1.5, // the most of one element a cell holds
      floor: 0.05, // below this a cell's field is gone
      react: 0.25, // a cell needs this much of an element for a cast of another to react with it
      tick: 0.1, // s between fades (fields fade in steps, not every sim step)
      life: { C: 10, M: 25, S: 14, T: 12 },
      // what a field does to what stands in it, at strength 1
      effect: {
        C: { dps: 3 }, // charged ground shocks rigs on it
        M: { slow: 0.6 }, // energized heavy matter drags at rigs
        S: { lift: 0.65 }, // thinned space: the vessel weighs this share less
        T: { slow: 0.7, hold: 0.9 }, // slowed time: rigs crawl, and other fields there fade this much slower
      },
      // a vessel crossing ground holding both Mass and Space is thrown up (folded matter springs back)
      spring: { need: 0.3, kick: 11, gap: 1.0 },
      // incoming element onto ground holding another: what happens. Read "C>M" as "Charge poured onto Mass".
      // Conversions are the shared rules' (ETHERION.react(incoming, held).convert): units move one for one, so the
      // Ledger balances, up to what a cell holds.
      reactions: {
        // Live rock (C>M) and Hollow (S>M) convert by the shared table, ETHERION.convert in labs/shared/etherion.js,
        // which both labs read; their names come from there too. Only game numbers live here.
        "C>M": {},
        "S>M": {},
        "M>C": { name: "Grounding", text: "Mass grounds charged ground in one blast", burst: { r: 14, dmg: 6, shove: 10 }, spend: "C" },
        "S>C": { name: "Spark rift", text: "Space rips charged ground open: a blast that drags rigs in", burst: { r: 20, dmg: 5, shove: -14 }, spend: "C" },
        "C>S": { name: "Arc lens", text: "Charge poured into thinned space leaps to every rig over it", lens: { dmg: 4, pad: 4 } },
        "T>C": { name: "Held storm", text: "Time holds charged ground: it shocks far longer", hold: true },
        "T>M": { name: "Held stone", text: "Time holds Mass-laid matter: it stays energized", hold: true },
        "T>S": { name: "Held hollow", text: "Time holds thinned space: the float lasts", hold: true },
      },
    },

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
      strider: {
        name: "Strider",
        text: "Tall springs and big wheels: soaks up anything, paddles water. Walls itself in, rewinds its mistakes.",
        body: "strider",
        look: { hull: "#3b2f4e", trim: "#f2c14e", glow: "#e0533d" },
        kit: {
          M: {
            id: "walls",
            name: "Walls",
            text: "For 2.5 s, berms rise on both sides of your track as you drive: a half-pipe of your own.",
            dur: 2.5,
            every: 0.1, // s between laying a stretch
            off: 4.2, // m out from your centre line
            half: 1.4,
            rise: 2.6,
            len: 4,
          },
          T: {
            id: "rewind",
            name: "Rewind",
            text: "Back to where you were 3 s ago, moving as you were then.",
            back: 3,
          },
          S: {
            id: "sinkhole",
            name: "Sinkhole",
            text: "Opens a pit under the nearest rig ahead within 50 m (or 20 m ahead): it is stuck in it.",
            range: 50,
            cone: 60,
            ahead: 20,
            r: 6,
            depth: 5,
            dur: 0.4,
          },
          C: {
            id: "overload",
            name: "Overload",
            text: "A pulse all round you: 5 to every rig within 16 m, thrown outward. Leaves the ground charged.",
            r: 16,
            dmg: 5,
            shove: 14,
          },
        },
      },

      runner: {
        name: "Runner",
        text: "A light buggy that never takes the long way: pillars up, pivots on a dime, blinks through hills.",
        body: "buggy",
        look: { hull: "#16303a", trim: "#5ec8d8", glow: "#f2c14e" },
        kit: {
          M: {
            id: "pillar",
            name: "Pillar",
            text: "A column of rock shoots up under you and pops you into the air. The tower stays.",
            r: 3,
            rise: 4.5,
            dur: 0.4,
          },
          T: {
            id: "pivot",
            name: "Pivot",
            text: "Turn 90° the way you steer (180° with the stick centred), keeping every bit of speed.",
            angle: 90,
          },
          S: {
            id: "blink",
            name: "Blink",
            text: "Fold 25 m ahead through anything. The space you leave is taken out of the land.",
            dist: 25,
            r: 4.5,
            depth: 2.5,
            dur: 0.2,
          },
          C: {
            id: "harpoon",
            name: "Harpoon",
            text: "Spears the nearest rig ahead within 40 m (3) and drags it to you for 3 s, shocking it (1.5 a second).",
            range: 40,
            cone: 45,
            dmg: 3,
            dps: 1.5,
            dur: 3,
            pull: 9, // m/s toward you
          },
        },
      },
    },
  };

  TO.KITS = KITS;
})(typeof window !== "undefined" ? window : globalThis);
