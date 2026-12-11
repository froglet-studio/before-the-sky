/* Tumult: Overland — a mission: the beat, the dice, the foes, the posts, and the craft among them.

     const m = TO.Mission.make({ seed, tier, pilot })
     TO.Mission.step(m, input, dt)        input: craft input plus { act: 'boost'|'M'|'C'|'S'|'T'|'right' }
     m.events                             what happened this step, for the view and the sound (cleared each step)
     m.over, m.won, m.why

   The tabletop's rhythm, on wheels:
   - A beat is BEAT seconds. At its start four dice are rolled from the pool: three plain d20s and one element
     die of the pilot's element (a d8: four of its own, one each of the others and Omni). A hollow face is an
     AP; a symbol is an etherion. Unspent dice stay held; spent dice go back to the pool (pool + held = 15).
   - Foes choose what they will do and show it on the ground. At PLANT (65% of the beat) their marks stop
     moving. At the downbeat every planted mark lands at once. A craft in the air above a mark is not hit.
   - A signal post is lit by being beside it at a downbeat. Light them all before the clock runs out. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const { V, clamp, draw } = TO;

  const BEAT = 6;
  const PLANT = 0.65;
  const HZ = 120;
  const POST_R = 13;
  const PLAIN = [
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "A",
    "M",
    "C",
    "S",
    "T",
    "O",
  ];
  const ELS = ["M", "C", "S", "T"];
  const elDie = (el) =>
    [el, el, el, el].concat(
      ELS.filter((e) => e !== el),
      ["O"],
    );
  const OMNI_DIE = ["M", "M", "C", "C", "S", "S", "T", "T", "O", "O", "A", "A"]; // the ethereal d12: two of every symbol
  const BUILD = {
    ranks: { M: 1, C: 1, S: 1, T: 1 },
    dice: { el: 1, omni: 0 },
    gun: { dmg: 1, heat: 1 },
    hull: 0,
    hops: 1,
    ram: 1,
    boost: 1,
    scrap: 0,
    reach: 0,
    turboRam: 0,
    staticTyres: 0,
    odRate: 1,
    hangTime: 0,
    afterimage: 0,
    deepStill: 0,
    variant: {}, // elements whose second spell is swapped in: { M: 1, … }
  };

  const TIERS = {
    1: {
      posts: 4,
      clock: 26,
      guards: 1,
      nests: 2,
      cap: 6,
      every: 3,
      kinds: ["biter", "biter", "stinger", "leaper"],
    },
    2: {
      posts: 5,
      clock: 24,
      guards: 2,
      nests: 3,
      rigs: 1,
      cap: 11,
      every: 2,
      kinds: ["biter", "stinger", "leaper", "brute", "shellback", "lancer"],
    },
    3: {
      posts: 6,
      clock: 21,
      guards: 3,
      nests: 4,
      rigs: 2,
      cap: 16,
      every: 2,
      kinds: [
        "biter",
        "leaper",
        "stinger",
        "burrower",
        "brute",
        "shellback",
        "lancer",
      ],
    },
  };

  const FOES = {
    biter: {
      hp: 6,
      speed: 15,
      r: 1.4,
      reach: 26,
      zone: 5,
      dmg: 3,
      name: "Biter",
    },
    stinger: {
      hp: 6,
      speed: 11,
      r: 1.3,
      reach: 70,
      zone: 7,
      dmg: 4,
      name: "Stinger",
      keep: 42,
    },
    brute: {
      hp: 16,
      speed: 8,
      r: 2.4,
      reach: 30,
      zone: 12,
      dmg: 5,
      name: "Brute",
    },
    nest: { hp: 18, speed: 0, r: 3.2, reach: 0, zone: 0, dmg: 0, name: "Nest" },
    // a lane of marks from where it stands through the craft; at the drum it charges down the lane
    lancer: {
      hp: 6,
      speed: 9,
      r: 1.3,
      reach: 60,
      zone: 3.5,
      dmg: 4,
      name: "Lancer",
    },
    // an enemy rig: a fast armoured car that circles at range and turns wide. On the drum it tears down a long
    // lane of marks through where the craft is going, guns blazing; it is a car, so it can be outturned and rammed
    marauder: {
      hp: 16,
      speed: 25,
      r: 2.0,
      reach: 80,
      zone: 4,
      dmg: 4,
      name: "Marauder",
      car: true,
      keep: 30,
    },
    // a Juggernaut: a slow, heavy rig with a plough-armoured front. It brawls close and turns slowly; on the drum
    // it charges a short, wide lane. Hit from the front, guns and rams do a third; from the side or behind, full
    juggernaut: {
      hp: 34,
      speed: 17,
      r: 2.8,
      reach: 55,
      zone: 6,
      dmg: 6,
      name: "Juggernaut",
      car: true,
      keep: 16,
      turn: 0.55,
      front: 0.35,
    },
    // travels under the ground with its mark on the craft until the plant, then surfaces in it at the drum
    burrower: {
      hp: 8,
      speed: 13,
      r: 1.4,
      reach: 40,
      zone: 5,
      dmg: 4,
      name: "Burrower",
    },
    // marks far down the road ahead of the craft: driving straight on is what it punishes
    leaper: {
      hp: 4,
      speed: 18,
      r: 1.1,
      reach: 45,
      zone: 4.5,
      dmg: 3,
      name: "Leaper",
      lead: 2.0,
    },
    // armoured: guns barely scratch it, so it wants a ram, a slam or a cast
    shellback: {
      hp: 14,
      speed: 7,
      r: 2.0,
      reach: 28,
      zone: 7,
      dmg: 4,
      name: "Shellback",
      armour: 0.35,
    },
    // the boss: shielded by every unlit anchor post; stomps and furrows, and calls its brood
    maw: {
      hp: 95,
      speed: 6.5,
      r: 6,
      reach: 95,
      zone: 13,
      dmg: 5,
      name: "The Maw",
      heavy: true,
      leash: 45,
      boss: true,
    },
    // the other boss: it flies, out of reach of a ram, and cages the craft in rings of marks with one gap;
    // every third beat it dives where it marked and stays grounded for a beat, open to everything
    crown: {
      hp: 100,
      speed: 11,
      r: 4,
      reach: 110,
      zone: 4.5,
      dmg: 4,
      name: "The Stormcrown",
      leash: 55,
      boss: true,
      keep: 26,
      fly: 6,
    },
    // the third boss: a serpent of the deep land that strikes the road you have just driven, and rises under you
    coil: {
      hp: 100,
      speed: 14,
      r: 3,
      reach: 120,
      zone: 4,
      dmg: 4,
      name: "The Coil",
      leash: 70,
      boss: true,
      keep: 20,
    },
    // the fourth boss: a war rig the size of a house. It drives, circling at range; it lays a broadside, a wall
    // of marks across the craft's road with one gap, and every third beat it charges down a long lane
    warlord: {
      hp: 95,
      speed: 19,
      r: 4.5,
      reach: 110,
      zone: 4.5,
      dmg: 5,
      name: "The Warlord",
      boss: true,
      car: true,
      keep: 26,
      turn: 0.6,
      heavy: true,
    },
  };

  /* What a mission asks. Every kind uses m.posts as its list of goals, each { kind, x, z, lit }:
     'post' lights when the craft is inside its ring at a downbeat; 'cache' is taken by driving through it;
     'nest' and 'boss' are foes, done when they fall. */
  const KINDS = {
    posts: {
      go: "light the posts",
      goal: "Light every signal post before nightfall.",
      label: "Signal posts",
      won: "Every signal post is lit. The way across is open.",
    },
    hunt: {
      go: "break the nests",
      goal: "Break every nest before nightfall.",
      label: "Nests",
      won: "Every nest is broken. The hills are quiet.",
    },
    salvage: {
      go: "grab the salvage",
      goal: "Gather every cache of salvage before nightfall.",
      label: "Salvage",
      won: "Every cache is aboard.",
    },
    convoy: {
      go: "guard the convoy",
      goal: "Bring the convoy past every waystone before nightfall.",
      label: "Waystones",
      won: "The convoy is through. The way is open.",
    },
    survive: {
      go: "hold out",
      goal: "Hold out against wave after wave. Mend caches come back every eight beats.",
      label: "Mends",
      won: "",
    },
    rally: {
      go: "race!",
      goal: "Race the Marauders through every gate, in order. Cross the last gate first.",
      label: "Gates",
      won: "First across the line.",
    },
    boss: {
      go: "light the anchors",
      goal: "Light the anchors to break its shield, then bring it down.",
      label: "Anchors",
      won: "It is down. The Tumult is crossed.",
    },
  };

  /* The four casts. Each costs one etherion of its element; Omni pays for any. A cast's rank (1–3) grows on
     an expedition; `text(r)` says what it does at that rank. */
  const CASTS = {
    M: {
      name: "Upheaval",
      text: (r) =>
        `Raise a ramp ahead. Fly off it and your landing is a Slam: ${3 + 2 * r} damage and a shove to foes within ${8 + 2 * r} m.`,
    },
    C: {
      name: "Arc",
      text: (r) =>
        `Lightning leaps to ${2 + r} foes within 50 m for 5 each, and leaves you charged for ${2 + r} s: rams hit +3 and spark onward.`,
    },
    S: {
      name: "Fold",
      text: (r) =>
        `Jump 30 m ahead, keeping your speed. A rift stays where you were: it drags foes in and bursts at the downbeat for ${2 + 2 * r}.`,
    },
    T: {
      name: "Still",
      text: (r) =>
        `Foes within ${35 + 5 * r} m are held until the downbeat and their marks fade. Held foes shatter: rams and fire on them hit ×2.`,
    },
  };

  /* Overdrive: each element's great working, when the meter is full. */
  /* The second spell of each element: a haven card swaps it in for the first. Rank still applies. */
  const VARIANTS = {
    M: {
      name: "Quake",
      text: (r) =>
        `Strike the ground where you are: ${2 + 2 * r} to every foe within ${10 + 2 * r} m, and they are thrown.`,
    },
    C: {
      name: "Overload",
      text: (r) =>
        `For ${3 + r} s your gun fires twice as fast, hits a quarter harder, and gathers no heat.`,
    },
    S: {
      name: "Blink Strike",
      text: (r) =>
        `Blink to the nearest foe within 40 m and ram it for ${6 + 2 * r}. A rift stays where you were.`,
    },
    T: {
      name: "Rewind",
      text: (r) =>
        `Return to where you were ${1 + r} s ago, with the hull you had then if it was more.`,
    },
  };
  /** The cast an element gives this mission: its first spell, or the second if a card swapped it in. */
  const castOf = (m, a) =>
    m.build.variant && m.build.variant[a] ? VARIANTS[a] : CASTS[a];

  const OVERDRIVES = {
    M: {
      name: "Cataclysm",
      text: "The ground breaks in a 28 m ring: 8 to every foe in it, and they are thrown.",
    },
    C: {
      name: "Tempest",
      text: "For 5 s lightning falls on a foe within 60 m every third of a second, 3 a strike.",
    },
    S: {
      name: "Sunder",
      text: "Three rifts tear open along your road ahead; each drags foes in and bursts at the downbeat for 10.",
    },
    T: {
      name: "Stasis",
      text: "Every foe within 90 m is held until the next downbeat, their marks gone; held foes shatter.",
    },
  };

  /* Each vehicle's own gun. It fires by itself at the nearest foe inside its cone and range, and heats as it
     fires; at full heat it locks for OVERHEAT seconds. A clean trick landing vents the heat. */
  const OVERHEAT = 2;
  const FOCUS_MAX = 6;
  const GUNS = {
    buggy: {
      name: "Twin Bolters",
      every: 0.16,
      dmg: 1,
      range: 48,
      cone: 0.42,
      heat: 0.075,
      kind: "bolt",
      text: "Fast twin bolts at whatever is ahead.",
    },
    hauler: {
      name: "Scattercannon",
      every: 0.95,
      dmg: 3,
      splash: 1.2,
      splashR: 6,
      range: 40,
      cone: 0.6,
      heat: 0.2,
      kind: "scatter",
      text: "A short, heavy blast: 3 to the foe it hits, 1.2 to those beside it.",
    },
    skimmer: {
      name: "Needle Lance",
      every: 0.28,
      dmg: 1.5,
      range: 80,
      cone: 0.2,
      heat: 0.08,
      kind: "lance",
      pierce: true,
      text: "A long, narrow beam that runs through every foe in line, and burns hotter with each hit in a row on the same foe.",
    },
    strider: {
      name: "Tide Mortar",
      every: 0.95,
      dmg: 4.5,
      splashR: 6,
      range: 70,
      cone: 0.75,
      heat: 0.22,
      kind: "mortar",
      flight: 0.7,
      text: "Lobs a shell that bursts where the foe stands: 4.5 to all within 6 m.",
    },
    glider: {
      name: "Seeker Darts",
      every: 0.42,
      dmg: 0.8,
      range: 55,
      cone: 1.1,
      heat: 0.09,
      kind: "seeker",
      text: "Darts that curve to a foe almost anywhere ahead.",
    },
  };

  /* Weapon crates: drive through one and the gun is swapped for a heavy weapon for RELIC_T seconds. It
     gathers no heat. The crate comes back RELIC_BACK seconds later, holding the next weapon in the ring. */
  const RELIC_T = 10;
  const RELIC_BACK = 45;
  const RELICS = {
    rail: {
      name: "Storm Rail",
      every: 0.45,
      dmg: 2.5,
      range: 95,
      cone: 0.3,
      heat: 0,
      kind: "lance",
      pierce: true,
      text: "A thunderclap beam through every foe in line.",
    },
    swarm: {
      name: "Swarm Pod",
      every: 0.12,
      dmg: 0.7,
      range: 60,
      cone: 1.3,
      heat: 0,
      kind: "seeker",
      text: "A stream of darts that find a foe almost anywhere ahead.",
    },
    quake: {
      name: "Quake Mortar",
      every: 0.7,
      dmg: 4.5,
      splashR: 8,
      range: 80,
      cone: 0.9,
      heat: 0,
      kind: "mortar",
      flight: 0.7,
      text: "Shells that burst 8 m wide for 4.5 and toss what they hit.",
      toss: 0.7,
    },
  };
  const RELIC_RING = ["rail", "swarm", "quake"];

  const PILOTS = {
    rosh: {
      name: "Rosh",
      title: "the Brawler-in-the-Cloud",
      el: "C",
      hull: 22,
      art: "BANDIT",
      vehicle: "buggy",
      line: "Rams first and asks the lightning later.",
    },
    nedira: {
      name: "Nedira",
      title: "the Bulwark",
      el: "M",
      hull: 30,
      art: "CITADEL",
      vehicle: "hauler",
      line: "Heaviest hull, and the land rises when she asks.",
    },
    echo: {
      name: "Echo",
      title: "the Nightwing",
      el: "S",
      hull: 23,
      art: "ECHO",
      vehicle: "skimmer",
      line: "Folds through space; lighter and quicker than anyone.",
    },
    ekora: {
      name: "Ekora",
      title: "the Tidewarden",
      el: "T",
      hull: 28,
      art: "FLUME",
      vehicle: "strider",
      line: "Holds the swarm still, and flies off every hill.",
    },
  };

  /* each vehicle's move, on the hop button */
  const MOVES = {
    buggy: { name: "Hop", text: "a hop, any time you are on the ground" },
    hauler: {
      name: "Stomp",
      air: true,
      hop: 0.8,
      text: "a low hop; in the air, slam straight down for a full Slam",
    },
    skimmer: {
      name: "Dash",
      dash: 15,
      text: "a dash to the side you steer, or ahead",
    },
    strider: { name: "Bound", hop: 1.45, text: "a hop half again as high" },
    glider: {
      name: "Glide",
      glide: 2.6,
      text: "a hop; in the air, open the wings and glide",
    },
  };

  /* ── setup ── */
  function make(o) {
    o = o || {};
    const seed = o.seed || 1;
    const tier = TIERS[o.tier] ? o.tier : 1;
    const pilot = PILOTS[o.pilot] ? o.pilot : "rosh";
    const P = PILOTS[pilot];
    const build = JSON.parse(
      JSON.stringify(Object.assign({}, BUILD, o.build || {})),
    );
    if (o.ranks) Object.assign(build.ranks, o.ranks);
    const maxHull = P.hull + build.hull;
    const land = TO.Land.make(seed);
    const m = {
      seed,
      tier,
      pilot,
      t: 0,
      tick: 0,
      rngs: {
        place: seed * 31 + 7,
        dice: seed * 17 + 3,
        foes: seed * 13 + 11,
        stunt: seed * 41 + 13,
        weather: seed * 53 + 17,
        spire: seed * 59 + 19,
        relic: seed * 61 + 23,
        rig: seed * 67 + 29,
        pod: seed * 71 + 31,
      },
      relics: [], // weapon crates: { id, x, z, kind, back } (back: m.t when it returns)
      pods: [], // ember pods: { id, x, z, up } — burst when rammed, shot, or struck by a mark
      relic: null, // the borrowed weapon: { kind, t } seconds left
      pads: [], // boost pads: { id, x, z, yaw, cd }
      rings: [], // sky rings past the ramps: { id, x, y, z, yaw, cd }
      draft: 0, // seconds spent in a rig's slipstream; at DRAFT_T it pays a boost
      spires: [], // crystal spires to smash through: { id, x, z, up }
      land,
      beat: { n: 0, t: 0, planted: false },
      clock:
        TIERS[tier].clock -
        (o.kind === "salvage" ? 1 : 0) +
        (o.kind === "boss" ? 6 : 0) +
        (o.kind === "convoy" ? 6 : 0) +
        (o.clockBonus || 0) -
        Math.floor((o.heat || 0) / 2),
      hull: o.hull ? Math.min(maxHull, o.hull) : maxHull,
      maxHull,
      build,
      hopsPerBeat: build.hops,
      kind: KINDS[o.kind] ? o.kind : "posts",
      vehicle: TO.Craft.VEHICLES[o.vehicle] ? o.vehicle : P.vehicle,
      leg: o.leg == null ? null : o.leg,
      legName: o.legName || null,
      boss: !!o.boss,
      pool: 15,
      held: [],
      foes: [],
      posts: [],
      zones: [],
      uid: 0,
      events: [],
      over: false,
      won: false,
      why: "",
      stats: {
        rams: 0,
        kills: 0,
        taken: 0,
        casts: 0,
        dodged: 0,
        air: 0,
        tricks: 0,
        hops: 0,
        slams: 0,
        shots: 0,
        juggles: 0,
        drafts: 0,
        skykills: 0,
        smashed: 0,
        glide: 0,
        pads: 0,
        relics: 0,
        pods: 0,
        rings: 0,
        aircasts: 0,
      },
      ranks: build.ranks,
      gun: { heat: 0, cd: 0, over: 0, fid: 0, fn: 0 }, // fid/fn: the Needle Lance's focus on one foe
      shells: [], // mortar shells in flight: { id, x, z, t, at }
      rifts: [], // Fold rifts: { id, x, z, r, dmg }
      charged: 0, // seconds of Arc charge left
      score: 0,
      shards: 0, // the haven's currency: felled foes, caches and lit posts drop them
      od: 0, // Overdrive, 0..1: feats fill it; full, it unleashes the pilot's element
      tempest: 0, // seconds of the Charge overdrive left
      tempestT: 0,
      drift: 0, // seconds of the drift held, for the mini-turbo on release
      combo: { n: 0, t: 0, best: 0 }, // a chain of feats, each within COMBO_T of the last
      slam: 0, // > 0: an Upheaval's ramp arms the next landing's Slam until this runs out
      mint: [], // minted dice: { d, until } — temporary, never part of the 15, gone after beat `until`
      hops: 1, // hops left this beat
      trick: null, // rotation gathered in the air
      flipT: 0,
      focus: false,
      // the land's own hazards: as asked, or for a single tier 3 run, a storm or a quake by the country's number
      weather:
        o.weather === "storm" || o.weather === "quake"
          ? o.weather
          : o.weather === undefined && tier === 3 && o.leg == null
            ? [null, "storm", "quake"][seed % 3]
            : null,
      ally: null, // a squadmate: { pilot, el, x, y, z, cd }
      steer: 0, // the last steer input, for the skimmer's dash
      overload: 0, // seconds of Overload left
      past: [], // where the craft was, every 0.25 s for the last 4 s: { p, v, q, hull }, for Rewind
      stomp: 0, // 1: the hauler is stomping down; its landing is a full Slam
    };
    const T = TIERS[tier];
    if (m.kind === "posts") placePosts(m, T.posts, "post", 110);
    else if (m.kind === "salvage") placePosts(m, T.posts + 3, "cache", 75);
    else if (m.kind === "convoy") placePosts(m, T.posts, "way", 100);
    else if (m.kind === "survive") placePosts(m, 4, "cache", 90);
    else if (m.kind === "rally") placePosts(m, 7 + tier, "gate", 70);
    else placePosts(m, m.kind === "boss" ? 3 : T.nests + 1, "mark", 100); // where the nests or the anchors stand
    const start = startPoint(m);
    if (m.kind === "convoy" || m.kind === "rally") {
      // the waystones (or gates) in the order they are met: each the nearest of those left
      let at = start;
      const left = m.posts.slice();
      m.posts = [];
      while (left.length) {
        left.sort(
          (a, b) =>
            Math.hypot(a.x - at[0], a.z - at[1]) -
            Math.hypot(b.x - at[0], b.z - at[1]),
        );
        const p = left.shift();
        p.id = m.posts.length;
        m.posts.push(p);
        at = [p.x, p.z];
      }
    }
    const yaw = Math.atan2(m.posts[0].x - start[0], m.posts[0].z - start[1]);
    m.craft = TO.Craft.make(
      TO.Craft.VEHICLES[m.vehicle] || {},
      [start[0], land.h(start[0], start[1]) + 1.6, start[1]],
      yaw,
    );
    if (m.kind === "convoy") {
      // the convoy: a slow barge that skims land and water alike, and moves only while the craft is near
      const fx = Math.sin(yaw);
      const fz = Math.cos(yaw);
      const hp = { 1: 24, 2: 28, 3: 44 }[tier];
      m.convoy = {
        x: start[0] + fx * 12,
        z: start[1] + fz * 12,
        y: 0,
        yaw,
        v: 0,
        hp,
        maxHp: hp,
        next: 0,
        hit: 0,
      };
      m.convoy.y = Math.max(land.h(m.convoy.x, m.convoy.z), land.water + 0.3);
    }
    if (m.kind === "hunt") {
      // each goal is a nest; there are no other nests
      m.posts.forEach((p) => {
        const n = addFoe(m, "nest", p.x, p.z);
        n.spawn = p.id % T.every;
        Object.assign(p, { kind: "nest", foe: n.id });
      });
      placeFoes(m, { guards: 1, nests: 0 });
    } else if (m.kind === "boss") {
      m.posts.forEach((p) => (p.kind = "post"));
      const cx = m.posts.reduce((a, p) => a + p.x, 0) / m.posts.length;
      const cz = m.posts.reduce((a, p) => a + p.z, 0) / m.posts.length;
      const bt = o.bossType || ["crown", "maw", "coil", "warlord"][o.seed % 4];
      const maw = addFoe(m, FOES[bt] && FOES[bt].boss ? bt : "maw", cx, cz);
      if (maw.type === "coil") m.wake = [];
      maw.home = [cx, cz];
      m.posts.push({
        id: m.posts.length,
        kind: "boss",
        foe: maw.id,
        x: cx,
        z: cz,
        lit: false,
      });
      placeFoes(m, { guards: 1, nests: 2 });
    } else if (m.kind === "survive") {
      m.wave = 0;
      m.clock = 9999;
    } else if (m.kind === "rally") {
      // three rival rigs on the grid beside the craft; they race the gates, and strafe whoever is near
      m.clock = 9999;
      m.rally = { next: 0 };
      const fx = Math.sin(yaw);
      const fz = Math.cos(yaw);
      const pace = { 1: 0.48, 2: 0.64, 3: 0.78 }[tier] || 0.64;
      [-7, 7, -14].forEach((side, k) => {
        const x = start[0] + fz * side - fx * (k === 2 ? 8 : 2);
        const z = start[1] - fx * side - fz * (k === 2 ? 8 : 2);
        const f = addFoe(m, "marauder", x, z);
        f.race = 0;
        f.pace = pace + k * 0.03;
        f.hp = f.maxHp = 40; // a racing rig is built tougher: wrecking one costs time
        f.yaw = yaw;
        f.side = side > 0 ? 1 : -1;
        f.home = [x, z];
      });
      placeFoes(m, { guards: 1, nests: 1, rigs: 0 });
    } else placeFoes(m);
    // heat: a harder expedition. Every foe is tougher, and more of them are elites
    const heat = Math.max(0, Math.min(5, o.heat || 0));
    m.heat = heat;
    if (heat)
      m.foes.forEach(
        (f) => (f.hp = f.maxHp = Math.round(f.maxHp * (1 + 0.1 * heat))),
      );
    const guards = m.foes.filter((f) => !isBoss(f) && f.type !== "nest");
    let elites = Math.min(
      guards.length,
      ({ 1: 0, 2: 1, 3: 2 }[tier] || 0) +
        (m.kind === "boss" ? Math.floor(heat / 2) : heat),
    );
    while (elites-- > 0) {
      const i = Math.floor(rand(m, "foes") * guards.length) % guards.length;
      makeElite(m, guards.splice(i, 1)[0]);
    }
    placeStunts(m);
    placeSpires(m);
    placeRelics(m);
    placePods(m);
    if (o.ally && PILOTS[o.ally] && o.ally !== pilot) {
      const c = m.craft;
      m.ally = {
        pilot: o.ally,
        el: PILOTS[o.ally].el,
        x: c.p[0],
        y: c.p[1] + 3,
        z: c.p[2],
        cd: 1,
      };
    }
    if (o.odStart) m.od = Math.min(1, o.odStart);
    beatBegin(m);
    return m;
  }

  const rand = (m, k) => draw(m, k || "place");
  const dry = (m, x, z) => m.land.h(x, z) > m.land.water + 1.2;

  function placePosts(m, count, kind, spacing) {
    let tries = 0;
    while (m.posts.length < count && tries++ < 4000) {
      const x = 70 + rand(m) * 372;
      const z = 70 + rand(m) * 372;
      if (!dry(m, x, z)) continue;
      if (
        m.posts.some(
          (p) => Math.hypot(p.x - x, p.z - z) < spacing - tries * 0.01,
        )
      )
        continue;
      // a post stands on fairly level ground
      const n = m.land.normal(x, z);
      if (n[1] < 0.9) continue;
      m.posts.push({ id: m.posts.length, kind, x, z, lit: false });
    }
  }
  /** Launch lanes and loose pads: a boost pad and, on some, a ramp a little further on. They are on their own
      random stream, so the posts and foes of a country do not change with them. */
  function placeStunts(m) {
    const c = m.craft;
    let lanes = 0;
    let pads = 0;
    let tries = 0;
    while ((lanes < 6 || pads < 6) && tries++ < 800) {
      const x = 40 + draw(m, "stunt") * 432;
      const z = 40 + draw(m, "stunt") * 432;
      const yaw = draw(m, "stunt") * Math.PI * 2;
      const lane = lanes < 6;
      const fx = Math.sin(yaw);
      const fz = Math.cos(yaw);
      // the whole run of the lane is dry and fairly level
      let ok = true;
      for (let k = 0; k <= (lane ? 30 : 6) && ok; k += 3) {
        const px = x + fx * k;
        const pz = z + fz * k;
        if (
          !dry(m, px, pz) ||
          m.land.normal(px, pz)[1] < 0.9 ||
          px < 20 ||
          pz < 20 ||
          px > 492 ||
          pz > 492
        )
          ok = false;
      }
      if (!ok) continue;
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 30)) continue;
      if (Math.hypot(c.p[0] - x, c.p[2] - z) < 14) continue;
      if (m.pads.some((p) => Math.hypot(p.x - x, p.z - z) < 40)) continue;
      m.pads.push({ id: m.pads.length, x, z, yaw, cd: 0 });
      if (lane) {
        TO.Land.cast(m.land, {
          kind: "ramp",
          x: x + fx * 16,
          z: z + fz * 16,
          yaw,
          r: 4.2,
          h: 3.4,
          len: 12,
          dur: 0.001,
        });
        lanes++;
        // a ring of light hangs in the arc past the ramp: fly through it
        const rx = x + fx * 33;
        const rz = z + fz * 33;
        const ry = Math.max(m.land.h(rx, rz) + 4, m.land.h(x, z) + 5);
        m.rings.push({ id: m.rings.length, x: rx, y: ry, z: rz, yaw, cd: 0 });
      } else pads++;
    }
    TO.Land.step(m.land, 0.01);
  }
  /* Crystal spires stand in groves of four to six on dry ground. Driving through one at speed
     smashes it: a shard, a feat, and a little speed lost; in the air or on a boost you lose none. */
  function placeSpires(m) {
    const c = m.craft;
    let groves = 0;
    let tries = 0;
    while (groves < 7 && tries++ < 400) {
      const x = 50 + draw(m, "spire") * 412;
      const z = 50 + draw(m, "spire") * 412;
      if (!dry(m, x, z) || m.land.normal(x, z)[1] < 0.88) continue;
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 25)) continue;
      if (m.pads.some((p) => Math.hypot(p.x - x, p.z - z) < 25)) continue;
      if (Math.hypot(c.p[0] - x, c.p[2] - z) < 30) continue;
      if (m.spires.some((p) => Math.hypot(p.x - x, p.z - z) < 60)) continue;
      const n = 4 + Math.floor(draw(m, "spire") * 3);
      const yaw = draw(m, "spire") * Math.PI * 2;
      // a loose line, so one good pass can take the whole grove
      for (let k = 0; k < n; k++) {
        const along = (k - (n - 1) / 2) * 5.5;
        const side = (draw(m, "spire") - 0.5) * 4;
        const px = x + Math.sin(yaw) * along + Math.cos(yaw) * side;
        const pz = z + Math.cos(yaw) * along - Math.sin(yaw) * side;
        if (!dry(m, px, pz)) continue;
        m.spires.push({ id: m.spires.length, x: px, z: pz, up: true });
      }
      groves++;
    }
  }
  /* Ember pods: volatile crystal near the goals. Ram one, shoot it, or let a foe's mark land on it, and it
     bursts for POD_DMG to every foe within POD_R, tossing them, and sets off any pod beside it. It never
     hurts the craft: it is a tool for luring foes, not a trap. */
  const POD_R = 8;
  const POD_DMG = 7;
  function placePods(m) {
    const c = m.craft;
    let tries = 0;
    // a harder expedition has drier, emptier land: fewer pods
    const want = 12 - 2 * (m.heat || 0);
    while (m.pods.length < want && tries++ < 600) {
      const posts = m.posts.length ? m.posts : [{ x: 256, z: 256 }];
      const p = posts[Math.floor(draw(m, "pod") * posts.length) % posts.length];
      const a = draw(m, "pod") * Math.PI * 2;
      const r = 14 + draw(m, "pod") * 22;
      const x = p.x + Math.cos(a) * r;
      const z = p.z + Math.sin(a) * r;
      if (x < 40 || x > 472 || z < 40 || z > 472 || !dry(m, x, z)) continue;
      if (Math.hypot(c.p[0] - x, c.p[2] - z) < 30) continue;
      if (m.pods.some((q) => Math.hypot(q.x - x, q.z - z) < 7)) continue;
      m.pods.push({ id: m.pods.length, x, z, up: true });
      // now and then a second pod close beside, so one burst can set off another
      if (draw(m, "pod") < 0.4) {
        const b = draw(m, "pod") * Math.PI * 2;
        const x2 = x + Math.cos(b) * 7.5;
        const z2 = z + Math.sin(b) * 7.5;
        if (dry(m, x2, z2)) m.pods.push({ id: m.pods.length, x: x2, z: z2, up: true });
      }
    }
  }
  function burst(m, p) {
    if (!p.up) return;
    p.up = false;
    m.stats.pods++;
    emit(m, { t: "pod", id: p.id, x: p.x, z: p.z, r: POD_R });
    let n = 0;
    for (const f of m.foes) {
      if (!f.alive || f.under) continue;
      if (Math.hypot(f.x - p.x, f.z - p.z) > POD_R + FOES[f.type].r) continue;
      n++;
      hurtFoe(m, f, POD_DMG * (isBoss(f) ? 0.5 : 1), "pod");
      if (f.alive && !isBoss(f)) {
        const dx = f.x - p.x;
        const dz = f.z - p.z;
        const d = Math.hypot(dx, dz) || 1;
        f.vx += (dx / d) * 14;
        f.vz += (dz / d) * 14;
        toss(f, 0.9);
      }
    }
    if (n) feat(m, 80 + 40 * n, 1, "pod");
    for (const q of m.pods) if (q.up && Math.hypot(q.x - p.x, q.z - p.z) < POD_R + 1.5) burst(m, q);
  }
  function stepPods(m) {
    const c = m.craft;
    const sp = Math.hypot(c.v[0], c.v[2]);
    if (sp < 5) return;
    for (const p of m.pods) {
      if (!p.up) continue;
      if (Math.abs(c.p[0] - p.x) > 3 || Math.abs(c.p[2] - p.z) > 3) continue;
      if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) > 2.6) continue;
      if (c.p[1] - m.land.h(p.x, p.z) > 4) continue;
      burst(m, p);
    }
  }
  function placeRelics(m) {
    const c = m.craft;
    let tries = 0;
    while (m.relics.length < 5 && tries++ < 300) {
      const x = 60 + draw(m, "relic") * 392;
      const z = 60 + draw(m, "relic") * 392;
      if (!dry(m, x, z) || m.land.normal(x, z)[1] < 0.9) continue;
      if (Math.hypot(c.p[0] - x, c.p[2] - z) < 45) continue;
      if (m.relics.some((p) => Math.hypot(p.x - x, p.z - z) < 90)) continue;
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 20)) continue;
      m.relics.push({
        id: m.relics.length,
        x,
        z,
        kind: RELIC_RING[m.relics.length % 3],
        back: 0,
      });
    }
  }
  function stepRelics(m, dt) {
    if (m.relic) {
      m.relic.t -= dt;
      if (m.relic.t <= 0) {
        m.relic = null;
        emit(m, { t: "relicEnd" });
      }
    }
    const c = m.craft;
    for (const p of m.relics) {
      if (p.back > m.t) continue;
      if (Math.abs(c.p[0] - p.x) > 4 || Math.abs(c.p[2] - p.z) > 4) continue;
      if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) > 3.4) continue;
      if (c.p[1] - m.land.h(p.x, p.z) > 5) continue;
      p.back = m.t + RELIC_BACK;
      m.relic = { kind: p.kind, t: RELIC_T };
      m.gun.heat = 0;
      m.gun.over = 0;
      m.gun.cd = 0;
      m.stats.relics++;
      emit(m, { t: "relic", kind: p.kind, x: p.x, z: p.z });
      // the crate was guarded: its keepers wake around it, a ring the new weapon can answer
      const n = 1 + m.tier;
      const a0 = draw(m, "relic") * Math.PI * 2;
      for (let k = 0; k < n; k++) {
        const a = a0 + (k / n) * Math.PI * 2;
        const x = p.x + Math.cos(a) * 16;
        const z = p.z + Math.sin(a) * 16;
        if (!dry(m, x, z)) continue;
        const f = addFoe(m, ["biter", "leaper", "lancer"][k % 3], x, z);
        f.bare = true; // keepers carry no shards
      }
      emit(m, { t: "ambush", x: p.x, z: p.z });
      p.kind = RELIC_RING[(RELIC_RING.indexOf(p.kind) + 1) % 3];
    }
  }
  function stepSpires(m) {
    const c = m.craft;
    const sp = Math.hypot(c.v[0], c.v[2]);
    if (sp < 7) return;
    for (const p of m.spires) {
      if (!p.up) continue;
      if (Math.abs(c.p[0] - p.x) > 3 || Math.abs(c.p[2] - p.z) > 3) continue;
      if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) > 2.6) continue;
      if (c.p[1] - m.land.h(p.x, p.z) > 4.5) continue;
      p.up = false;
      if (!(c.air > 0.1 || c.boost > 0)) {
        c.v[0] *= 0.93;
        c.v[2] *= 0.93;
      }
      m.stats.smashed++;
      feat(m, 60, 1, "smash");
      shard(m, m.stats.smashed % 4 === 0 ? 1 : 0, p.x, p.z);
      emit(m, { t: "smash", id: p.id, x: p.x, y: m.land.h(p.x, p.z), z: p.z, sp });
    }
  }
  /** The start: the dry, level spot farthest from the middle of the posts, so the run crosses the country. */
  function startPoint(m) {
    const cx = m.posts.reduce((a, p) => a + p.x, 0) / m.posts.length;
    const cz = m.posts.reduce((a, p) => a + p.z, 0) / m.posts.length;
    let best = [256, 256];
    let bestD = -1;
    for (let k = 0; k < 400; k++) {
      const x = 60 + rand(m) * 392;
      const z = 60 + rand(m) * 392;
      if (!dry(m, x, z) || m.land.normal(x, z)[1] < 0.93) continue;
      const d = Math.hypot(x - cx, z - cz);
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 70)) continue;
      if (d > bestD) {
        bestD = d;
        best = [x, z];
      }
    }
    return best;
  }
  function addFoe(m, type, x, z) {
    const d = FOES[type];
    const f = {
      id: ++m.uid,
      type,
      x,
      z,
      y: m.land.h(x, z),
      vx: 0,
      vz: 0,
      yaw: 0,
      hp: d.hp,
      maxHp: d.hp,
      alive: true,
      still: 0,
      hit: 0,
      plan: null,
      spawn: 0,
    };
    m.foes.push(f);
    return f;
  }
  function placeFoes(m, o) {
    const T = Object.assign({}, TIERS[m.tier], o || {});
    // guards at each goal, and nests between them
    m.posts.forEach((p, i) => {
      if (p.kind === "boss") return;
      for (let k = 0; k < T.guards; k++) {
        const a = rand(m, "foes") * Math.PI * 2;
        addFoe(
          m,
          T.kinds[(i + k) % T.kinds.length],
          p.x + Math.cos(a) * 22,
          p.z + Math.sin(a) * 22,
        );
      }
    });
    let tries = 0;
    let nests = 0;
    while (nests < T.nests && tries++ < 500) {
      const x = 60 + rand(m, "foes") * 392;
      const z = 60 + rand(m, "foes") * 392;
      if (!dry(m, x, z)) continue;
      if (Math.hypot(x - m.craft.p[0], z - m.craft.p[2]) < 120) continue;
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 40)) continue;
      addFoe(m, "nest", x, z).spawn = nests % T.every;
      nests++;
    }
    // Marauders roam the open land from tier 2: one, then two
    let rigs = T.rigs || 0;
    tries = 0;
    while (rigs > 0 && tries++ < 300) {
      const x = 60 + draw(m, "rig") * 392;
      const z = 60 + draw(m, "rig") * 392;
      if (!dry(m, x, z)) continue;
      if (Math.hypot(x - m.craft.p[0], z - m.craft.p[2]) < 160) continue;
      // at tier 3 the last rig placed is a Juggernaut
      const f = addFoe(m, rigs === 1 && m.tier >= 3 ? "juggernaut" : "marauder", x, z);
      f.home = [x, z];
      f.yaw = draw(m, "rig") * Math.PI * 2;
      rigs--;
    }
  }

  /* ── events ── */
  const emit = (m, e) => m.events.push(e);

  /* ── score and the combo: feats in quick succession build a chain; every eighth link mints an Omni ── */
  const COMBO_T = 3.5;
  const POINTS = {
    biter: 100,
    leaper: 120,
    stinger: 150,
    brute: 300,
    shellback: 350,
    lancer: 160,
    burrower: 200,
    marauder: 450,
    juggernaut: 800,
    nest: 500,
    maw: 3000,
    crown: 3000,
    coil: 3000,
    warlord: 3000,
  };
  const isBoss = (f) => !!FOES[f.type].boss;
  /* elites: a foe with an affix, tougher and richer. Each affix is a general verb, not a counter to one tool. */
  const AFFIXES = {
    swift: { name: "Swift", text: "moves half again as fast" },
    mending: { name: "Mending", text: "heals when left alone for 2 s" },
    splitting: {
      name: "Splitting",
      text: "bursts into two biters when it falls",
    },
    warded: { name: "Warded", text: "takes 40% less from spells" },
  };
  function makeElite(m, f) {
    const ks = Object.keys(AFFIXES);
    f.elite = ks[Math.floor(rand(m, "foes") * ks.length) % ks.length];
    f.hp = f.maxHp = Math.round(f.maxHp * 2.5);
    emit(m, { t: "elite", id: f.id, affix: f.elite });
  }
  /* shards: what a felled foe or a goal leaves behind, spent at the haven */
  const SHARDS = {
    marauder: 0,
    juggernaut: 0,
    biter: 1,
    leaper: 1,
    lancer: 1,
    burrower: 2,
    stinger: 1,
    brute: 3,
    shellback: 3,
    nest: 3,
  };
  function shard(m, n, x, z) {
    if (!n) return;
    m.shards += n;
    emit(m, { t: "shard", n, x, z });
  }
  function feat(m, pts, links, what) {
    const k = m.combo;
    const before = k.n;
    k.n += links || 1;
    k.t = COMBO_T;
    k.best = Math.max(k.best, k.n);
    const mult = 1 + Math.floor(k.n / 5) * 0.5;
    const got = Math.round(pts * mult);
    m.score += got;
    m.od = Math.min(1, m.od + (pts / 4000) * m.build.odRate);
    emit(m, { t: "feat", pts: got, what, n: k.n, mult });
    if (Math.floor(k.n / 8) > Math.floor(before / 8)) {
      mint(m, "O", `combo ×${k.n}`);
      emit(m, { t: "combo", n: k.n });
    }
  }

  /* ── the dice ── */
  function roll(m) {
    const take = Math.min(4, m.pool);
    const got = [];
    for (let i = 0; i < take; i++) {
      // the last dice of the four are the special ones: element d8s, then Omni d12s
      const dz = m.build.dice;
      const k = 3 - i;
      const faces =
        k < dz.el
          ? elDie(PILOTS[m.pilot].el)
          : k < dz.el + dz.omni
            ? OMNI_DIE
            : PLAIN;
      got.push(faces[Math.floor(draw(m, "dice") * faces.length)]);
    }
    m.pool -= take;
    m.held = m.held.concat(got);
    emit(m, { t: "roll", dice: got });
  }
  /** Spend one die: an AP ('A'), or an etherion of el (Omni pays when there is none of el). */
  function spend(m, el) {
    // a minted die is spent first: it was never in the pool, so it does not go back
    let k = m.mint.findIndex((x) => x.d === el);
    if (k < 0 && el !== "A") k = m.mint.findIndex((x) => x.d === "O");
    if (k >= 0) {
      m.mint.splice(k, 1);
      return true;
    }
    let i = m.held.indexOf(el);
    if (i < 0 && el !== "A") i = m.held.indexOf("O");
    if (i < 0) return false;
    m.held.splice(i, 1);
    m.pool++;
    return true;
  }
  const has = (m, el) => m.held.includes(el) || m.mint.some((x) => x.d === el);
  const can = (m, el) => has(m, el) || (el !== "A" && has(m, "O"));
  /** Mint a temporary die (a reward): it lasts until it is spent or the next beat but one ends. */
  function mint(m, d, why) {
    m.mint.push({ d, until: m.beat.n + 1 });
    emit(m, { t: "mint", d, why });
  }

  /* ── the beat ── */
  function beatBegin(m) {
    m.beat.n++;
    m.beat.t = 0;
    m.beat.planted = false;
    emit(m, { t: "beat", n: m.beat.n });
    m.hops = m.hopsPerBeat || 1;
    m.mint = m.mint.filter((x) => x.until >= m.beat.n);
    roll(m);
    if (m.kind === "survive") survive(m);
    // nests breed
    const T = TIERS[m.tier];
    const alive = m.foes.filter((f) => f.alive && f.type !== "nest").length;
    m.foes.forEach((n) => {
      if (n.alive && isBoss(n) && m.beat.n % 3 === 0 && alive < T.cap) {
        for (let k = 0; k < 2; k++) {
          const a = draw(m, "foes") * Math.PI * 2;
          addFoe(
            m,
            k ? "leaper" : "biter",
            n.x + Math.cos(a) * 9,
            n.z + Math.sin(a) * 9,
          );
        }
        emit(m, { t: "spawn", x: n.x, z: n.z, boss: true });
      }
      if (!n.alive || n.type !== "nest") return;
      n.spawn = (n.spawn + 1) % T.every;
      if (n.spawn || alive >= T.cap) return;
      const kind = T.kinds[Math.floor(draw(m, "foes") * T.kinds.length)];
      const a = draw(m, "foes") * Math.PI * 2;
      addFoe(m, kind, n.x + Math.cos(a) * 6, n.z + Math.sin(a) * 6);
      emit(m, { t: "spawn", x: n.x, z: n.z });
    });
  }

  /* Survival: a wave every fourth beat, each larger and wider in kind than the last, from a ring about the
     craft; every fourth wave brings an elite. Mend caches come back eight beats after they are taken. */
  const WAVE_KINDS = [
    [1, "biter"],
    [1, "leaper"],
    [3, "stinger"],
    [4, "lancer"],
    [5, "brute"],
    [6, "shellback"],
    [7, "burrower"],
    [8, "marauder"],
    [11, "juggernaut"],
  ];
  function survive(m) {
    for (const p of m.posts)
      if (p.lit && p.back && m.beat.n >= p.back) {
        p.lit = false;
        p.back = 0;
        emit(m, { t: "mendBack", id: p.id, x: p.x, z: p.z });
      }
    if (m.beat.n % 4 !== 1) return;
    m.wave++;
    const c = m.craft;
    const pool = WAVE_KINDS.filter((k) => k[0] <= m.wave).map((k) => k[1]);
    const alive = m.foes.filter((f) => f.alive).length;
    const n = Math.min(2 + m.wave, Math.max(0, 16 - alive));
    const made = [];
    for (let i = 0; i < n; i++) {
      const a = draw(m, "foes") * Math.PI * 2;
      const r = 55 + draw(m, "foes") * 25;
      const x = clamp(c.p[0] + Math.cos(a) * r, 40, 472);
      const z = clamp(c.p[2] + Math.sin(a) * r, 40, 472);
      const f = addFoe(m, pool[Math.floor(draw(m, "foes") * pool.length)], x, z);
      f.hp = f.maxHp = Math.round(f.maxHp * (1 + 0.12 * m.wave) * 10) / 10;
      made.push(f);
    }
    if (m.wave % 4 === 0 && made.length) makeElite(m, made[0]);
    if (m.wave >= 10 && made.length > 1) makeElite(m, made[1]);
    emit(m, { t: "wave", n: m.wave, foes: made.length });
  }

  function plan(m, f) {
    // a foe that can reach the craft shows where it will strike
    const d = FOES[f.type];
    const c = m.craft;
    const dist = Math.hypot(c.p[0] - f.x, c.p[2] - f.z);
    const v = m.convoy;
    const dv = v ? Math.hypot(v.x - f.x, v.z - f.z) : Infinity;
    if (f.still || !d.zone || Math.min(dist, dv) > d.reach) return;
    if (f.type === "brute") return addZone(m, f, f.x, f.z, true);
    if (f.type === "burrower") {
      f.under = 1;
      return addZone(m, f, c.p[0], c.p[2], true);
    }
    if (f.type === "lancer" || f.type === "marauder" || f.type === "juggernaut") {
      const rig = f.type === "marauder";
      const jug = f.type === "juggernaut";
      const tx = c.p[0] + c.v[0] * 0.5 - f.x;
      const tz = c.p[2] + c.v[2] * 0.5 - f.z;
      const l = Math.hypot(tx, tz) || 1;
      const len = Math.min(rig ? 85 : jug ? 42 : 70, l + (rig ? 22 : jug ? 10 : 14));
      if (rig) f.yaw = Math.atan2(tx, tz);
      for (let k = 1; k * 7 <= len; k++)
        addZone(
          m,
          f,
          f.x + (tx / l) * k * 7,
          f.z + (tz / l) * k * 7,
          false,
          rig ? 4 : jug ? 6 : 3.5,
          jug ? 6 : 4,
          "lance",
        );
      return;
    }
    if (f.type === "warlord") {
      if (m.beat.n % (f.rage ? 2 : 3) === 0) {
        // the charge: a long lane through where the craft is going; at the drum it tears down it
        const tx = c.p[0] + c.v[0] * 0.5 - f.x;
        const tz = c.p[2] + c.v[2] * 0.5 - f.z;
        const l = Math.hypot(tx, tz) || 1;
        const len = Math.min(110, l + 25);
        f.yaw = Math.atan2(tx, tz);
        for (let k = 1; k * 8 <= len; k++)
          addZone(m, f, f.x + (tx / l) * k * 8, f.z + (tz / l) * k * 8, false, 4.5, 5, "lance");
        return;
      }
      // the broadside: seven marks in a wall across the craft's road ahead, one of them missing
      const px = c.p[0] + c.v[0] * 0.8;
      const pz = c.p[2] + c.v[2] * 0.8;
      const sp = Math.hypot(c.v[0], c.v[2]);
      const ux = sp > 2 ? c.v[0] / sp : px - f.x;
      const uz = sp > 2 ? c.v[2] / sp : pz - f.z;
      const ul = Math.hypot(ux, uz) || 1;
      const gap = Math.floor(draw(m, "foes") * 7);
      for (let k = 0; k < 7; k++) {
        if (k === gap) continue;
        const o = (k - 3) * 6.5;
        addZone(m, f, px - (uz / ul) * o, pz + (ux / ul) * o, false, 4.5, 4, "broadside");
      }
      return;
    }
    if (f.type === "crown") {
      const px = c.p[0] + c.v[0] * 0.7;
      const pz = c.p[2] + c.v[2] * 0.7;
      if (m.beat.n % (f.rage ? 2 : 3) === 0) {
        // the dive: one great mark, and it comes down into it
        f.dive = [px, pz];
        return addZone(m, f, px, pz, false, 10, 6, "dive");
      }
      // the cage: eight marks in a ring about where the craft is going, one of them missing
      const gap = Math.floor(draw(m, "foes") * 8);
      for (let k = 0; k < 8; k++) {
        if (k === gap) continue;
        const a = (k / 8) * Math.PI * 2;
        addZone(
          m,
          f,
          px + Math.cos(a) * 10,
          pz + Math.sin(a) * 10,
          false,
          4.5,
          4,
          "cage",
        );
      }
      // and the middle, so standing still is not the answer
      return addZone(m, f, px, pz, false, 5, 4, "cage");
    }
    if (f.type === "coil") {
      if (m.beat.n % 4 === 0) {
        // the rise: it dives and bursts up where the craft will be, then lies open for a beat
        f.under = 1;
        return addZone(m, f, c.p[0] + c.v[0], c.p[2] + c.v[2], false, 8, 6, "rise");
      }
      // the wake: marks on the road the craft drove one to three seconds ago, and one ahead of it
      const w = m.wake || [];
      // furious, it strikes closer behind: from three quarters of a second back
      for (let k = f.rage ? 2 : 3; k <= 11 && k < w.length; k += 2) {
        const p = w[w.length - 1 - k];
        addZone(m, f, p[0], p[1], false, 4, 4, "wake");
      }
      return addZone(m, f, c.p[0] + c.v[0] * 1.2, c.p[2] + c.v[2] * 1.2, false, 4, 4, "wake");
    }
    if (f.type === "maw") {
      if (m.beat.n % (f.rage ? 2 : 3) === 0) {
        // a furrow: a line of marks from the Maw through where the craft is going
        const tx = c.p[0] + c.v[0] * 0.8 - f.x;
        const tz = c.p[2] + c.v[2] * 0.8 - f.z;
        const l = Math.hypot(tx, tz) || 1;
        for (let k = 0; k < 8; k++) {
          const d = 10 + k * 9.5;
          addZone(
            m,
            f,
            f.x + (tx / l) * d,
            f.z + (tz / l) * d,
            false,
            5,
            5,
            "furrow",
          );
        }
        return;
      }
      return addZone(m, f, c.p[0] + c.v[0] * 0.8, c.p[2] + c.v[2] * 0.8, false);
    }
    const lead = d.lead || (f.type === "stinger" ? 1.2 : 0.6);
    // with a convoy: a foe nearer the convoy than the craft, or one in three of the rest, goes for the convoy
    if (
      v &&
      dv < d.reach &&
      (dv < dist || dist > d.reach || draw(m, "foes") < 0.33)
    ) {
      // the convoy keeps its road, so a foe can read where it will be at the downbeat; kill or hold it first
      const t = BEAT - m.beat.t;
      const way = m.posts[v.next] || v;
      const go = Math.min(v.v * t, Math.hypot(way.x - v.x, way.z - v.z));
      const a = Math.atan2(way.x - v.x, way.z - v.z);
      return addZone(
        m,
        f,
        v.x + Math.sin(a) * go,
        v.z + Math.cos(a) * go,
        false,
      );
    }
    addZone(m, f, c.p[0] + c.v[0] * lead, c.p[2] + c.v[2] * lead, false);
  }
  /* the land itself: a storm drops two bolts a beat, one where the craft is going; a quake every fourth beat
     runs a fault line of marks across its path that heaves the ground at the drum */
  function hazard(m, x, z, r, dmg, kind) {
    m.zones.push({
      id: ++m.uid,
      by: 0,
      kind,
      x: clamp(x, 20, 492),
      z: clamp(z, 20, 492),
      r,
      dmg,
      follows: false,
      planted: false,
    });
    emit(m, { t: "mark", kind });
  }
  function weather(m) {
    const c = m.craft;
    if (m.weather === "storm" && m.beat.n >= 2) {
      hazard(m, c.p[0] + c.v[0] * 1.0, c.p[2] + c.v[2] * 1.0, 4.5, 3, "bolt");
      const a = draw(m, "weather") * Math.PI * 2;
      const d = 8 + draw(m, "weather") * 22;
      hazard(
        m,
        c.p[0] + Math.cos(a) * d,
        c.p[2] + Math.sin(a) * d,
        4.5,
        3,
        "bolt",
      );
    }
    if (m.weather === "quake" && m.beat.n >= 2 && m.beat.n % 4 === 0) {
      // a fault across the craft's path, a little ahead of it
      const h = Math.atan2(c.v[0], c.v[2]) || draw(m, "weather") * 6.28;
      const cx = c.p[0] + Math.sin(h) * 14;
      const cz = c.p[2] + Math.cos(h) * 14;
      const px = Math.cos(h);
      const pz = -Math.sin(h);
      const off = (draw(m, "weather") - 0.5) * 10;
      for (let k = -4; k <= 4; k++)
        hazard(
          m,
          cx + px * (k * 8 + off),
          cz + pz * (k * 8 + off),
          4.5,
          2,
          "fault",
        );
    }
  }
  function addZone(m, f, x, z, follows, r, dmg, kind) {
    const d = FOES[f.type];
    const zn = {
      id: ++m.uid,
      by: f.id,
      kind: kind || f.type,
      x,
      z,
      r: r || d.zone,
      dmg: dmg || d.dmg,
      follows: !!follows,
      planted: false,
    };
    m.zones.push(zn);
    f.plan = zn.id;
    emit(m, { t: "mark", id: zn.id, kind: f.type });
  }

  function downbeat(m) {
    allyCast(m);
    const c = m.craft;
    const above = c.p[1] - m.land.h(c.p[0], c.p[2]);
    const airborne = c.air > 0.15 && above > 2.0;
    emit(m, { t: "downbeat", n: m.beat.n });
    for (const zn of m.zones) {
      const f = zn.by ? m.foes.find((x) => x.id === zn.by) : null;
      if (zn.by && (!f || !f.alive || f.still)) continue;
      if (!zn.by) {
        // the land's own marks strike foes too: lure them in
        for (const g of m.foes)
          if (
            g.alive &&
            !isBoss(g) &&
            g.type !== "nest" &&
            Math.hypot(g.x - zn.x, g.z - zn.z) < zn.r
          )
            hurtFoe(m, g, 4, "storm");
        if (zn.kind === "fault")
          TO.Land.cast(m.land, {
            kind: "bump",
            x: zn.x,
            z: zn.z,
            r: 5,
            h: 1.6,
            dur: 0.3,
          });
      }
      const dz0 = Math.hypot(c.p[0] - zn.x, c.p[2] - zn.z);
      const inside = dz0 < zn.r + 1.2;
      if (!inside && dz0 < zn.r + 4.5 && !m._close) {
        m._close = true;
        feat(m, 150, 1, "close");
        emit(m, { t: "close", x: c.p[0], z: c.p[2] });
      }
      // a foe's blow landing on an ember pod sets it off
      if (zn.by)
        for (const p of m.pods)
          if (p.up && Math.hypot(p.x - zn.x, p.z - zn.z) < zn.r) burst(m, p);
      if (zn.kind === "biter") {
        // it lunges into its mark
        f.x = zn.x - (zn.x - f.x) * 0.15;
        f.z = zn.z - (zn.z - f.z) * 0.15;
      }
      if (zn.kind === "stinger") {
        TO.Land.cast(m.land, {
          kind: "crater",
          x: zn.x,
          z: zn.z,
          r: 4.5,
          h: 1.6,
          dur: 0.25,
        });
      }
      if (zn.kind === "lance" && !f._lanced) {
        // charge to the end of its lane
        // (a pod burst earlier in this loop can have cleared its zones from m.zones: then it charges to this one)
        const last = m.zones.filter((z) => z.by === f.id).pop() || zn;
        emit(m, { t: "charge", id: f.id, kind: f.type, from: [f.x, f.z], to: [last.x, last.z] });
        f.x = last.x;
        f.z = last.z;
        f._lanced = 1;
      }
      if (zn.kind === "burrower" || zn.kind === "rise") {
        f.x = zn.x;
        f.z = zn.z;
        f.under = 0;
        f.surf = 2; // stays up through this beat and the next: the window to hit it
      }
      if (zn.kind === "dive") {
        f.x = zn.x;
        f.z = zn.z;
        f.grounded = 2; // through this downbeat and the next beat
        TO.Land.cast(m.land, {
          kind: "crater",
          x: zn.x,
          z: zn.z,
          r: 5,
          h: 1.8,
          dur: 0.25,
        });
      }
      if (zn.kind === "maw" || zn.kind === "furrow")
        TO.Land.cast(m.land, {
          kind: "crater",
          x: zn.x,
          z: zn.z,
          r: zn.r * 0.45,
          h: zn.kind === "maw" ? 2.2 : 1.2,
          dur: 0.25,
        });
      if (zn.kind === "brute" || zn.kind === "maw") {
        TO.Land.cast(m.land, {
          kind: "bump",
          x: zn.x,
          z: zn.z,
          r: 5,
          h: 1.8,
          dur: 0.3,
        });
        if (inside && !airborne) {
          const dx = c.p[0] - zn.x;
          const dz = c.p[2] - zn.z;
          const l = Math.hypot(dx, dz) || 1;
          c.v[0] += (dx / l) * 9;
          c.v[2] += (dz / l) * 9;
          c.v[1] += 7;
        }
      }
      emit(m, { t: "land", kind: zn.kind, x: zn.x, z: zn.z, r: zn.r });
      const v = m.convoy;
      if (v && Math.hypot(v.x - zn.x, v.z - zn.z) < zn.r + 2) {
        v.hp -= zn.dmg;
        v.hit = m.t;
        emit(m, { t: "convoyHit", n: zn.dmg, x: v.x, y: v.y + 2, z: v.z });
        if (v.hp <= 0) {
          v.hp = 0;
          end(m, false, "The convoy was lost.");
        }
      }
      if (!inside) continue;
      if (airborne) {
        m.stats.dodged++;
        feat(m, 200, 1, "dodge");
        emit(m, { t: "dodge", x: c.p[0], z: c.p[2] });
        continue;
      }
      hurtCraft(m, zn.dmg, zn.kind);
    }
    m.zones = [];
    m.foes.forEach((f) => (f._lanced = 0));
    m._close = false;
    for (const r of m.rifts) {
      emit(m, { t: "burst", x: r.x, z: r.z, r: 8 });
      for (const f of m.foes)
        if (f.alive && Math.hypot(f.x - r.x, f.z - r.z) < 8)
          hurtFoe(m, f, r.dmg, "rift");
    }
    m.rifts = [];
    m.foes.forEach((f) => {
      f.plan = null;
      if (f.still) f.still--;
      if (f.grounded) f.grounded--;
      if (f.surf) f.surf--;
    });
    // posts: lit by a craft beside them now
    for (const p of m.posts) {
      if (p.lit || p.kind !== "post") continue;
      if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) < POST_R + m.build.reach) {
        p.lit = true;
        m.hull = Math.min(m.maxHull, m.hull + 4);
        feat(m, 500, 1, "post");
        shard(m, 2, p.x, p.z);
        emit(m, { t: "post", id: p.id, x: p.x, z: p.z });
      }
    }
    if (m.kind !== "survive" && m.posts.every((p) => p.lit))
      return end(m, true, KINDS[m.kind].won);
    if (m.kind !== "survive") m.clock--;
    if (m.clock <= 0)
      end(
        m,
        false,
        m.kind === "boss"
          ? `Night fell with ${FOES[(m.foes.find((f) => isBoss(f)) || { type: "maw" }).type].name} still standing.`
          : m.kind === "hunt"
            ? "Night fell before the nests were broken."
            : m.kind === "salvage"
              ? "Night fell before the salvage was gathered."
              : m.kind === "convoy"
                ? "Night fell with the convoy still on the road."
                : "Night fell before the posts were lit.",
      );
  }

  function hurtCraft(m, n, by) {
    if (m.over) return;
    m.hull = Math.max(0, m.hull - n);
    m.stats.taken += n;
    emit(m, {
      t: "hurt",
      n,
      by,
      x: m.craft.p[0],
      y: m.craft.p[1],
      z: m.craft.p[2],
    });
    if (m.hull <= 0)
      end(
        m,
        false,
        m.kind === "survive"
          ? `Wrecked on wave ${m.wave}.`
          : "The craft is wrecked.",
      );
  }
  /* A thrown foe flies for a moment: it cannot steer, and every hit on it lands half again as hard.
     The first hit in the air is a Juggle feat. */
  const TOSS_H = 5;
  const JUGGLE = 1.25;
  function toss(f, t) {
    if (FOES[f.type].fly || f.under) return;
    f.lob = Math.max(f.lob || 0, t);
    f.lobT = f.lob;
    f.juggled = false;
  }
  function hurtFoe(m, f, n, how) {
    if (!f.alive) return;
    const d = FOES[f.type];
    if (f.lob > 0 && how !== "od" && how !== "quake" && how !== "slam") {
      n *= JUGGLE;
      if (!f.juggled) {
        f.juggled = true;
        m.stats.juggles++;
        feat(m, 80, 1, "juggle");
        emit(m, { t: "juggle", id: f.id, x: f.x, y: f.y, z: f.z });
      }
    }
    if (d.armour && how === "gun") n *= d.armour;
    if (d.front && (how === "gun" || how === "ram")) {
      // the plough: from within 60 degrees of its nose, guns and rams glance off
      const c = m.craft;
      const dx = c.p[0] - f.x;
      const dz = c.p[2] - f.z;
      const dl = Math.hypot(dx, dz) || 1;
      if ((dx * Math.sin(f.yaw) + dz * Math.cos(f.yaw)) / dl > 0.5) {
        n *= d.front;
        f.glanced = (f.glanced || 0) + 1;
        if (f.glanced % 6 === 1) emit(m, { t: "glance", id: f.id, x: f.x, y: f.y, z: f.z });
      }
    }
    if (f.elite === "warded" && how !== "gun" && how !== "ram") n *= 0.6;
    if (f.under) n *= 0.5; // under the ground it is half shielded
    if (isBoss(f))
      n /= 1 + m.posts.filter((p) => p.kind === "post" && !p.lit).length; // each unlit anchor shields it
    f.hp -= n;
    f.hit = m.t;
    if (isBoss(f) && !f.rage && f.hp > 0 && f.hp <= f.maxHp / 2) {
      // the second phase: faster, its great strike comes a beat sooner, and its brood answers at once
      f.rage = true;
      if (f.type === "warlord")
        for (const s of [-1, 1]) {
          const r = addFoe(m, "marauder", f.x + s * 14, f.z);
          r.yaw = f.yaw;
          r.side = s;
        }
      else
        for (let k = 0; k < 3; k++) {
          const a = (k / 3) * Math.PI * 2;
          addFoe(m, k ? "leaper" : "biter", f.x + Math.cos(a) * 10, f.z + Math.sin(a) * 10);
        }
      emit(m, { t: "rage", id: f.id, kind: f.type, x: f.x, y: f.y, z: f.z });
    }
    emit(m, { t: "hit", id: f.id, n, how, x: f.x, y: f.y, z: f.z });
    if (f.hp <= 0) {
      f.alive = false;
      m.stats.kills++;
      feat(m, (POINTS[f.type] || 100) * (f.elite ? 2 : 1), 1, how);
      // a pod's blast burns what a foe carried: a cheap kill, but no loot
      if (!f.bare && how !== "pod") shard(m, (SHARDS[f.type] || 0) + (f.elite ? 5 : 0), f.x, f.z);
      if (f.elite === "splitting")
        for (const s of [-1, 1]) addFoe(m, "biter", f.x + s * 3, f.z - s * 2);
      if (m.build.scrap && f.type !== "nest")
        m.hull = Math.min(m.maxHull, m.hull + m.build.scrap);
      m.zones = m.zones.filter((z) => z.by !== f.id);
      emit(m, { t: "die", id: f.id, kind: f.type, x: f.x, y: f.y, z: f.z });
      // a kill made from high in the air (a ram from above counts) is a sky kill: style points only
      const c = m.craft;
      if (c.air > 0.3 && !c.flipped && c.p[1] - m.land.h(c.p[0], c.p[2]) > 2.5 && f.type !== "nest") {
        m.stats.skykills++;
        feat(m, 150, 1, "skykill");
        emit(m, { t: "skykill", x: f.x, y: f.y, z: f.z });
      }
    }
  }
  function end(m, won, why) {
    if (m.over) return;
    m.over = true;
    m.won = won;
    m.why = why;
    emit(m, { t: won ? "win" : "lose", why });
  }

  /* ── the casts and the boost ── */
  function act(m, a) {
    const c = m.craft;
    const fwd = TO.Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(fwd[0], fwd[2]);
    const no = (why) => (emit(m, { t: "no", why }), false);
    if (a === "right") {
      if (!c.flipped) return no("Not flipped.");
      TO.Craft.right(c, m.land);
      return true;
    }
    if (a === "hop") {
      // the hop button is each vehicle's own move: the buggy hops, the hauler stomps down from the air,
      // the skimmer dashes to the side, the strider bounds high
      const touch = c.wheels.filter((w) => w.contact).length;
      const grounded = touch >= 2 || c.inWater;
      const move = MOVES[m.vehicle] || MOVES.buggy;
      const above = c.p[1] - m.land.h(c.p[0], c.p[2]);
      if (move.air && !grounded && above > 2) {
        if (m.hops <= 0) return no("One move a beat.");
        m.hops--;
        m.stats.hops++;
        c.v[0] *= 0.5;
        c.v[2] *= 0.5;
        c.v[1] = Math.min(c.v[1], -24);
        m.stomp = 1;
        emit(m, { t: "stomp", x: c.p[0], y: c.p[1], z: c.p[2] });
        return true;
      }
      if (move.glide && !grounded && above > 1.5) {
        // the wings open: one glide a jump, and it costs no move
        if (c.glided) return no("One glide a jump.");
        c.glided = true;
        c.glide = move.glide;
        c.v[1] = Math.max(c.v[1], -1);
        emit(m, { t: "glide", x: c.p[0], y: c.p[1], z: c.p[2] });
        return true;
      }
      if (!grounded) return no("");
      if (m.hops <= 0) return no("One move a beat.");
      m.hops--;
      m.stats.hops++;
      if (move.dash) {
        const f = TO.Q.rot(c.q, [0, 0, 1]);
        const r = [f[2], 0, -f[0]]; // the craft's right, flat
        const side = Math.abs(m.steer || 0) > 0.3 ? -Math.sign(m.steer) : 0;
        const dx = side ? r[0] * side : f[0];
        const dz = side ? r[2] * side : f[2];
        c.v[0] += dx * move.dash;
        c.v[2] += dz * move.dash;
        c.v[1] += 2.5;
        emit(m, { t: "dash", x: c.p[0], y: c.p[1], z: c.p[2], side });
        return true;
      }
      const up = TO.Q.rot(c.q, [0, 1, 0]);
      const k = (c.spec.hop || 8.6) * (c.inWater ? 0.75 : 1) * (move.hop || 1);
      c.v[0] += up[0] * k;
      c.v[1] += up[1] * k;
      c.v[2] += up[2] * k;
      emit(m, { t: "hop", x: c.p[0], y: c.p[1], z: c.p[2] });
      return true;
    }
    if (a === "od") {
      if (m.od < 1) return no("Overdrive is not full yet.");
      m.od = 0;
      const el = PILOTS[m.pilot].el;
      if (el === "M") {
        for (const f of m.foes) {
          if (!f.alive) continue;
          const dx = f.x - c.p[0];
          const dz = f.z - c.p[2];
          const d = Math.hypot(dx, dz);
          if (d > 28) continue;
          hurtFoe(m, f, 8 * (f.still ? 2 : 1), "od");
          if (f.alive && f.type !== "nest" && !isBoss(f)) {
            f.vx += (dx / (d || 1)) * 22;
            f.vz += (dz / (d || 1)) * 22;
            toss(f, 1.1);
          }
        }
        for (let k = 0; k < 8; k++) {
          const ang = (k / 8) * Math.PI * 2;
          TO.Land.cast(m.land, {
            kind: "bump",
            x: c.p[0] + Math.cos(ang) * 16,
            z: c.p[2] + Math.sin(ang) * 16,
            r: 4,
            h: 2.2,
            dur: 0.3,
          });
        }
      } else if (el === "C") {
        m.tempest = 5;
        m.tempestT = 0;
      } else if (el === "S") {
        for (let k = 1; k <= 3; k++)
          m.rifts.push({
            id: ++m.uid,
            x: clamp(c.p[0] + Math.sin(yaw) * 22 * k, 35, 477),
            z: clamp(c.p[2] + Math.cos(yaw) * 22 * k, 35, 477),
            dmg: 10,
          });
      } else {
        for (const f of m.foes) {
          if (
            !f.alive ||
            f.type === "nest" ||
            Math.hypot(f.x - c.p[0], f.z - c.p[2]) > 90
          )
            continue;
          f.still = 1;
          m.zones = m.zones.filter((z) => z.by !== f.id);
        }
      }
      emit(m, {
        t: "od",
        el,
        name: OVERDRIVES[el].name,
        x: c.p[0],
        y: c.p[1],
        z: c.p[2],
      });
      return true;
    }
    if (a === "boost") {
      if (c.boost > 0) return no("Already boosting.");
      if (!spend(m, "A")) return no("Boost needs 1 AP.");
      c.boost = 2.5 * m.build.boost;
      emit(m, { t: "boost" });
      return true;
    }
    if (!CASTS[a]) return false;
    // cast in the air, high off the ground, and it works one rank higher
    const lofted = c.air > 0.3 && c.p[1] - m.land.h(c.p[0], c.p[2]) > 3 && !c.flipped;
    if (!lofted) return castNow(m, a);
    const ranks = m.ranks;
    m.ranks = Object.assign({}, ranks, { [a]: (ranks[a] || 0) + 1 });
    let ok = false;
    try {
      ok = castNow(m, a);
    } finally {
      m.ranks = ranks;
    }
    if (ok) {
      m.stats.aircasts++;
      feat(m, 120, 1, "aircast");
      emit(m, { t: "aircast", el: a, x: c.p[0], y: c.p[1], z: c.p[2] });
    }
    return ok;
  }
  function castNow(m, a) {
    const c = m.craft;
    const fwd = TO.Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(fwd[0], fwd[2]);
    const no = (why) => (emit(m, { t: "no", why }), false);
    void yaw;
    if (!can(m, a))
      return no(
        `${castOf(m, a).name} needs 1 ${{ M: "Mass", C: "Charge", S: "Space", T: "Time" }[a]} or Omni.`,
      );
    const vr = m.build.variant && m.build.variant[a];
    if (vr && a === "M") {
      const r = 10 + 2 * m.ranks.M;
      let n = 0;
      for (const f of m.foes) {
        if (!f.alive) continue;
        const dx = f.x - c.p[0];
        const dz = f.z - c.p[2];
        const d = Math.hypot(dx, dz);
        if (d > r) continue;
        n++;
        hurtFoe(m, f, (2 + 2 * m.ranks.M) * (f.still ? 2 : 1), "quake");
        if (f.alive && f.type !== "nest" && !isBoss(f)) {
          f.vx += (dx / (d || 1)) * 16;
          f.vz += (dz / (d || 1)) * 16;
          toss(f, 0.9);
        }
      }
      for (let k = 0; k < 6; k++) {
        const ang = (k / 6) * Math.PI * 2;
        TO.Land.cast(m.land, {
          kind: "bump",
          x: c.p[0] + Math.cos(ang) * r * 0.7,
          z: c.p[2] + Math.sin(ang) * r * 0.7,
          r: 3,
          h: 1.4,
          dur: 0.25,
        });
      }
      emit(m, { t: "slam", x: c.p[0], z: c.p[2], r, n, armed: true });
    }
    if (vr && a === "C") {
      m.overload = 3 + m.ranks.C;
      m.gun.heat = 0;
      m.gun.over = 0;
    }
    if (vr && a === "S") {
      const target = m.foes
        .filter((f) => f.alive && Math.hypot(f.x - c.p[0], f.z - c.p[2]) < 40)
        .map((f) => {
          const dx = f.x - c.p[0];
          const dz = f.z - c.p[2];
          const d = Math.hypot(dx, dz);
          return { f, s: d - ((dx * fwd[0] + dz * fwd[2]) / (d || 1)) * 15 };
        })
        .sort((x, y) => x.s - y.s)[0];
      if (!target) return no("No foe within 40 m to blink to.");
      const f = target.f;
      const from = c.p.slice();
      m.rifts.push({
        id: ++m.uid,
        x: from[0],
        z: from[2],
        dmg: 2 + 2 * m.ranks.S,
      });
      const dx = f.x - c.p[0];
      const dz = f.z - c.p[2];
      const d = Math.hypot(dx, dz) || 1;
      c.p[0] = f.x - (dx / d) * 4;
      c.p[2] = f.z - (dz / d) * 4;
      c.p[1] = Math.max(c.p[1], m.land.h(c.p[0], c.p[2]) + 1.2);
      const sp = Math.max(14, V.len(c.v));
      c.v = [(dx / d) * sp, 0, (dz / d) * sp];
      const ya = Math.atan2(dx, dz);
      c.q = [0, Math.sin(ya / 2), 0, Math.cos(ya / 2)];
      c.w = [0, 0, 0];
      hurtFoe(m, f, (6 + 2 * m.ranks.S) * (f.still ? 2 : 1), "blink");
      if (f.alive && f.type !== "nest" && !isBoss(f)) {
        f.vx += (dx / d) * 14;
        f.vz += (dz / d) * 14;
        toss(f, 0.8);
      }
      emit(m, { t: "fold", from, to: c.p.slice() });
    }
    if (vr && a === "T") {
      const back = Math.round((1 + m.ranks.T) / 0.25);
      const snap = m.past[Math.max(0, m.past.length - back)];
      if (!snap) return no("Nothing to rewind to yet.");
      const from = c.p.slice();
      c.p = snap.p.slice();
      c.v = snap.v.slice();
      c.q = snap.q.slice();
      c.w = [0, 0, 0];
      m.hull = Math.max(m.hull, Math.min(m.maxHull, snap.hull));
      m.past = m.past.slice(0, Math.max(0, m.past.length - back));
      emit(m, { t: "rewind", from, to: c.p.slice() });
    }
    if (!vr && a === "M") {
      const sp = Math.max(8, V.len(c.v));
      const ahead = clamp(sp * 0.45, 7, 18);
      TO.Land.cast(m.land, {
        kind: "ramp",
        x: c.p[0] + Math.sin(yaw) * ahead,
        z: c.p[2] + Math.cos(yaw) * ahead,
        yaw,
        r: 3.8,
        h: 3.6,
        len: 11,
        dur: 0.35,
      });
      m.slam = 5;
    }
    if (!vr && a === "C") {
      const targets = m.foes
        .filter((f) => f.alive && Math.hypot(f.x - c.p[0], f.z - c.p[2]) < 50)
        .map((f) => {
          const dx = f.x - c.p[0];
          const dz = f.z - c.p[2];
          const d = Math.hypot(dx, dz);
          const ahead = (dx * fwd[0] + dz * fwd[2]) / (d || 1);
          return { f, s: d - ahead * 25 };
        })
        .sort((x, y) => x.s - y.s)
        .slice(0, 2 + m.ranks.C);
      if (!targets.length) return no("No foe within 50 m for the Arc.");
      targets.forEach(({ f }, i) => {
        emit(m, {
          t: "arc",
          from: i ? targets[i - 1].f.id : 0,
          id: f.id,
          x: f.x,
          y: f.y,
          z: f.z,
        });
        hurtFoe(m, f, 5, "arc");
      });
      m.charged = 2 + m.ranks.C;
    }
    if (!vr && a === "S") {
      let d = 30;
      // fold short of the rim
      while (d > 5) {
        const x = c.p[0] + Math.sin(yaw) * d;
        const z = c.p[2] + Math.cos(yaw) * d;
        if (x > 30 && x < 482 && z > 30 && z < 482) break;
        d -= 5;
      }
      const from = c.p.slice();
      m.rifts.push({
        id: ++m.uid,
        x: from[0],
        z: from[2],
        dmg: 2 + 2 * m.ranks.S,
      });
      c.p[0] += Math.sin(yaw) * d;
      c.p[2] += Math.cos(yaw) * d;
      c.p[1] = Math.max(c.p[1], m.land.h(c.p[0], c.p[2]) + 1.2);
      m.foes.forEach((f) => {
        if (!f.alive || f.type === "nest" || isBoss(f)) return;
        const dx = f.x - c.p[0];
        const dz = f.z - c.p[2];
        const dd = Math.hypot(dx, dz);
        if (dd < 8) {
          f.x += (dx / (dd || 1)) * 10;
          f.z += (dz / (dd || 1)) * 10;
          hurtFoe(m, f, 2, "fold");
        }
      });
      if (m.build.afterimage)
        m.rifts.push({
          id: ++m.uid,
          x: c.p[0],
          z: c.p[2],
          dmg: 2 + 2 * m.ranks.S,
        });
      emit(m, { t: "fold", from, to: c.p.slice() });
    }
    if (!vr && a === "T") {
      let n = 0;
      m.foes.forEach((f) => {
        if (
          !f.alive ||
          f.type === "nest" ||
          Math.hypot(f.x - c.p[0], f.z - c.p[2]) > 35 + 5 * m.ranks.T
        )
          return;
        f.still = 1 + m.build.deepStill;
        n++;
        m.zones = m.zones.filter((z) => z.by !== f.id);
      });
      if (!n) return no("No foe within 40 m to hold.");
      emit(m, { t: "still", n, x: c.p[0], z: c.p[2], r: 35 + 5 * m.ranks.T });
    }
    spend(m, a);
    m.stats.casts++;
    emit(m, {
      t: "cast",
      el: a,
      name: castOf(m, a).name,
      x: c.p[0],
      y: c.p[1],
      z: c.p[2],
    });
    return true;
  }

  /* ── foes ── */
  /* the convoy rolls on toward its next waystone while the craft is within CONVOY_NEAR of it */
  const CONVOY_NEAR = 60;
  const CONVOY_SPEED = 9;
  function stepConvoy(m, dt) {
    const v = m.convoy;
    if (!v || m.over) return;
    const c = m.craft;
    const way = m.posts[v.next];
    if (!way) return;
    const near = Math.hypot(c.p[0] - v.x, c.p[2] - v.z) < CONVOY_NEAR;
    const want = near ? CONVOY_SPEED : 0;
    v.v += clamp(want - v.v, -6 * dt, 3 * dt);
    const dx = way.x - v.x;
    const dz = way.z - v.z;
    const d = Math.hypot(dx, dz) || 1;
    const turn = TO.wrapAngle(Math.atan2(dx, dz) - v.yaw);
    v.yaw += clamp(turn, -1.2 * dt, 1.2 * dt);
    v.x += Math.sin(v.yaw) * v.v * dt;
    v.z += Math.cos(v.yaw) * v.v * dt;
    v.y = Math.max(m.land.h(v.x, v.z), m.land.water + 0.3);
    if (d < 9) {
      way.lit = true;
      v.next++;
      m.hull = Math.min(m.maxHull, m.hull + 3);
      feat(m, 500, 1, "post");
      shard(m, 2, way.x, way.z);
      emit(m, { t: "post", id: way.id, x: way.x, z: way.z, kind: "way" });
      if (v.next >= m.posts.length) end(m, true, KINDS.convoy.won);
    }
  }
  /* a squadmate: another pilot flying beside the craft. It shoots the nearest foe twice a second and, every
     third drum, casts its element: Mass quakes about the craft, Charge arcs through three foes, Space opens a
     rift on the nearest foe, Time holds the two nearest. */
  function stepAlly(m, dt) {
    const A = m.ally;
    if (!A) return;
    const c = m.craft;
    const f = TO.Q.rot(c.q, [0, 0, 1]);
    const fl = Math.hypot(f[0], f[2]) || 1;
    // hover behind and to the right of the craft
    const tx = c.p[0] - (f[0] / fl) * 8 - (f[2] / fl) * 6;
    const tz = c.p[2] - (f[2] / fl) * 8 + (f[0] / fl) * 6;
    const k = Math.min(1, dt * 4);
    A.x += (tx - A.x) * k;
    A.z += (tz - A.z) * k;
    A.y = Math.max(m.land.h(A.x, A.z), m.land.water) + 5;
    A.cd = Math.max(0, A.cd - dt);
    if (A.cd > 0) return;
    let best = null;
    let bd = 40;
    for (const g of m.foes) {
      if (!g.alive || g.under) continue;
      const d = Math.hypot(g.x - A.x, g.z - A.z);
      if (d < bd) ((bd = d), (best = g));
    }
    if (!best) return;
    A.cd = 0.5;
    emit(m, {
      t: "allyShot",
      el: A.el,
      from: [A.x, A.y, A.z],
      to: [best.x, best.y + 1, best.z],
    });
    hurtFoe(m, best, best.still ? 2 : 1, "ally");
  }
  function allyCast(m) {
    const A = m.ally;
    if (!A || m.beat.n % 3 !== 0) return;
    const c = m.craft;
    const near = m.foes
      .filter(
        (g) =>
          g.alive &&
          g.type !== "nest" &&
          Math.hypot(g.x - c.p[0], g.z - c.p[2]) < 40,
      )
      .sort(
        (a, b) =>
          Math.hypot(a.x - c.p[0], a.z - c.p[2]) -
          Math.hypot(b.x - c.p[0], b.z - c.p[2]),
      );
    if (!near.length) return;
    if (A.el === "M") {
      for (const g of near)
        if (Math.hypot(g.x - c.p[0], g.z - c.p[2]) < 12) {
          hurtFoe(m, g, 4, "ally");
          if (g.alive && !isBoss(g)) {
            g.vx += (g.x - c.p[0]) * 1.2;
            g.vz += (g.z - c.p[2]) * 1.2;
          }
        }
      emit(m, { t: "slam", x: c.p[0], z: c.p[2], r: 12, n: 1, armed: true });
    } else if (A.el === "C") {
      near.slice(0, 3).forEach((g, i, arr) => {
        emit(m, {
          t: "arc",
          from: i ? arr[i - 1].id : 0,
          id: g.id,
          x: g.x,
          y: g.y,
          z: g.z,
        });
        hurtFoe(m, g, 4, "ally");
      });
    } else if (A.el === "S") {
      m.rifts.push({ id: ++m.uid, x: near[0].x, z: near[0].z, dmg: 6 });
    } else {
      near.slice(0, 2).forEach((g) => {
        g.still = 1;
        m.zones = m.zones.filter((z) => z.by !== g.id);
      });
      emit(m, {
        t: "still",
        n: Math.min(2, near.length),
        x: c.p[0],
        z: c.p[2],
        r: 40,
      });
    }
    emit(m, { t: "allyCast", el: A.el, name: PILOTS[A.pilot].name });
  }
  /* the Kitewing's glide: most of gravity is held off and the fall is capped, until the wings close or it lands */
  function glide(c, dt) {
    if (c.air === 0) c.glided = false;
    if (!(c.glide > 0)) return;
    c.glide = Math.max(0, c.glide - dt);
    if (c.air === 0 || c.flipped) {
      c.glide = 0;
      return;
    }
    c.v[1] = Math.max(c.v[1] + TO.G * 0.72 * dt, -3.2);
    // the wings steady it: tumbling dies away, though the stick still turns and tips it
    const k = Math.exp(-dt * 3);
    c.w[0] *= k;
    c.w[2] *= k;
  }
  /* a sky ring: pass through its disc (radius RING_R) in the air for a feat and a burst of boost */
  const RING_R = 3.8;
  /* the rally: the next gate counts when the craft passes within GATE_R of it */
  const GATE_R = 9;
  function stepRally(m) {
    if (!m.rally || m.over) return;
    const g = m.posts[m.rally.next];
    if (!g) return;
    const c = m.craft;
    if (Math.hypot(c.p[0] - g.x, c.p[2] - g.z) > GATE_R) return;
    g.lit = true;
    m.rally.next++;
    feat(m, 300, 1, "gate");
    shard(m, 1, g.x, g.z);
    emit(m, { t: "post", id: g.id, x: g.x, z: g.z, kind: "gate" });
    if (m.rally.next >= m.posts.length) end(m, true, KINDS.rally.won);
  }
  function stepRings(m, prev) {
    const c = m.craft;
    for (const r of m.rings) {
      if (m.t < r.cd) continue;
      const fx = Math.sin(r.yaw);
      const fz = Math.cos(r.yaw);
      const a = (prev[0] - r.x) * fx + (prev[2] - r.z) * fz;
      const b = (c.p[0] - r.x) * fx + (c.p[2] - r.z) * fz;
      if ((a < 0) === (b < 0)) continue; // did not cross the ring's plane this step
      const u = a / (a - b || 1);
      const px = prev[0] + (c.p[0] - prev[0]) * u;
      const py = prev[1] + (c.p[1] - prev[1]) * u;
      const pz = prev[2] + (c.p[2] - prev[2]) * u;
      if (Math.hypot(px - r.x, py - r.y, pz - r.z) > RING_R) continue;
      r.cd = m.t + 3;
      c.boost = Math.max(c.boost, 1.4);
      m.stats.rings++;
      feat(m, 250, 1, "ring");
      emit(m, { t: "ring", id: r.id, x: r.x, y: r.y, z: r.z });
    }
  }
  // Slipstream: ride close behind a rolling rig (a Marauder, a Juggernaut, the Warlord) and its wake
  // pulls you along; hold it for DRAFT_T and you slingshot out with a boost
  const DRAFT_T = 0.9;
  function stepDraft(m, dt) {
    const c = m.craft;
    const sp = Math.hypot(c.v[0], c.v[2]);
    let inWake = false;
    if (sp > 14 && !c.air) {
      for (const f of m.foes) {
        if (f.hp <= 0 || !FOES[f.type] || !FOES[f.type].car) continue;
        const fx = Math.sin(f.yaw);
        const fz = Math.cos(f.yaw);
        const dx = c.p[0] - f.x;
        const dz = c.p[2] - f.z;
        const back = -(dx * fx + dz * fz); // metres behind the rig
        const side = Math.abs(dx * fz - dz * fx);
        if (back > 3 && back < 20 && side < 3.2 + back * 0.12) {
          inWake = true;
          break;
        }
      }
    }
    if (!inWake) {
      m.draft = m.draft < 0 ? Math.min(0, m.draft + dt) : Math.max(0, m.draft - dt * 2);
      return;
    }
    m.draft += dt;
    if (m.draft >= DRAFT_T) {
      m.draft = -1.5; // a breath before the next slingshot
      c.boost = Math.max(c.boost, 1.2);
      m.stats.drafts++;
      feat(m, 150, 1, "draft");
      emit(m, { t: "draft", x: c.p[0], z: c.p[2] });
    }
  }
  function stepPads(m) {
    const c = m.craft;
    for (const p of m.pads) {
      if (m.t < p.cd) continue;
      if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) > 3.6) continue;
      if (c.p[1] - m.land.h(c.p[0], c.p[2]) > 3) continue;
      p.cd = m.t + 1.5;
      c.boost = Math.max(c.boost, 1.1);
      const fx = Math.sin(p.yaw);
      const fz = Math.cos(p.yaw);
      // a shove along the pad's arrow, more if you already ride its way
      c.v[0] += fx * 6;
      c.v[2] += fz * 6;
      m.stats.pads++;
      feat(m, 100, 1, "pad");
      emit(m, { t: "pad", id: p.id, x: p.x, z: p.z });
    }
  }
  function stepFoes(m, dt) {
    const c = m.craft;
    for (const f of m.foes) {
      if (!f.alive) continue;
      const d = FOES[f.type];
      f.y = m.land.h(f.x, f.z);
      if (f.lob > 0) {
        f.lob = Math.max(0, f.lob - dt);
        const u = 1 - f.lob / (f.lobT || 1);
        f.y += 4 * TOSS_H * u * (1 - u);
        if (f.lob === 0) {
          f.lobT = 0;
          emit(m, { t: "thud", id: f.id, x: f.x, y: f.y, z: f.z });
        }
      }
      if (d.fly) {
        // in the air out of a ram's reach, unless it has dived
        f.alt =
          (f.alt == null ? d.fly : f.alt) +
          ((f.grounded ? 0 : d.fly) - (f.alt == null ? d.fly : f.alt)) *
            Math.min(1, dt * 3);
        f.y += f.alt;
      }
      if (f.elite === "mending" && m.t - f.hit > 2 && f.hp < f.maxHp)
        f.hp = Math.min(f.maxHp, f.hp + f.maxHp * 0.08 * dt);
      if (f.lob > 0) {
        // in the air it only flies where it was thrown
        f.vx *= 1 - dt * 0.6;
        f.vz *= 1 - dt * 0.6;
        f.x = clamp(f.x + f.vx * dt, 35, 477);
        f.z = clamp(f.z + f.vz * dt, 35, 477);
        continue;
      }
      if (!d.speed || f.still || f.grounded || f.surf) {
        f.vx *= 0.8;
        f.vz *= 0.8;
        continue;
      }
      if (d.car) {
        driveRig(m, f, d, dt);
        continue;
      }
      const dx = c.p[0] - f.x;
      const dz = c.p[2] - f.z;
      const dist = Math.hypot(dx, dz) || 1;
      let tx = dx / dist;
      let tz = dz / dist;
      let want = d.speed * (f.elite === "swift" ? 1.5 : 1) * (f.rage ? (f.type === "coil" ? 1.1 : 1.25) : 1);
      if (d.keep) {
        // a stinger keeps its range: closer than it likes, it backs off
        if (dist < d.keep - 6) {
          tx = -tx;
          tz = -tz;
        } else if (dist < d.keep + 6) want = 2;
      }
      if (dist > 150) want *= 0.35; // far from the craft a foe idles near its post
      if (d.leash && f.home) {
        // the Maw keeps to its ground: it follows the craft only so far from home
        const hx = f.home[0] - f.x;
        const hz = f.home[1] - f.z;
        const hd = Math.hypot(hx, hz);
        if (hd > d.leash) {
          tx = hx / hd;
          tz = hz / hd;
        }
      }
      // a Fold rift drags foes near it toward its heart
      for (const r of isBoss(f) ? [] : m.rifts) {
        const rx = r.x - f.x;
        const rz = r.z - f.z;
        const rd = Math.hypot(rx, rz);
        if (rd < 16 && rd > 0.5) {
          tx = (rx / rd) * 3;
          tz = (rz / rd) * 3;
          want = Math.max(want, 9);
        }
      }
      // keep apart from each other
      for (const o of m.foes) {
        if (o === f || !o.alive) continue;
        const ox = f.x - o.x;
        const oz = f.z - o.z;
        const od = Math.hypot(ox, oz);
        if (od > 0 && od < 5) {
          tx += (ox / od) * (5 - od) * 0.4;
          tz += (oz / od) * (5 - od) * 0.4;
        }
      }
      const tl = Math.hypot(tx, tz) || 1;
      const water = m.land.h(f.x, f.z) < m.land.water ? 0.45 : 1;
      const ax = (tx / tl) * want * water - f.vx;
      const az = (tz / tl) * want * water - f.vz;
      const k = Math.min(1, dt * 3);
      f.vx += ax * k;
      f.vz += az * k;
      f.x = clamp(f.x + f.vx * dt, 35, 477);
      f.z = clamp(f.z + f.vz * dt, 35, 477);
      if (Math.hypot(f.vx, f.vz) > 0.5) f.yaw = Math.atan2(f.vx, f.vz);
    }
  }

  /* A Marauder drives like a car: it turns at most RIG_TURN radians a second toward a point that circles the
     craft at its keeping range, so a sharp turn or a jump loses it, and a straight line lets it line up. */
  const RIG_TURN = 1.5;
  function driveRig(m, f, d, dt) {
    const c = m.craft;
    const dx = c.p[0] - f.x;
    const dz = c.p[2] - f.z;
    const dist = Math.hypot(dx, dz) || 1;
    // aim beside the craft, on the side it is already on, so it circles rather than drives at it
    const side = f.side || (f.side = f.id % 2 ? 1 : -1);
    let gx = c.p[0] - (dz / dist) * d.keep * side - (dx / dist) * (dist < d.keep ? d.keep : 0);
    let gz = c.p[2] + (dx / dist) * d.keep * side - (dz / dist) * (dist < d.keep ? d.keep : 0);
    let race = false;
    if (f.race != null && f.race < m.posts.length) {
      // a rival: drive the gates in order, wide of the middle on its own side
      race = true;
      const g = m.posts[f.race];
      gx = g.x;
      gz = g.z;
      if (Math.hypot(g.x - f.x, g.z - f.z) < 9) {
        f.race++;
        emit(m, { t: "rivalGate", id: f.id, n: f.race });
        if (f.race >= m.posts.length) return end(m, false, "A Marauder crossed the last gate first.");
      }
    } else if (dist > 150) {
      gx = f.home ? f.home[0] : f.x;
      gz = f.home ? f.home[1] : f.z;
    }
    const want = Math.atan2(gx - f.x, gz - f.z);
    let turn = want - f.yaw;
    while (turn > Math.PI) turn -= Math.PI * 2;
    while (turn < -Math.PI) turn += Math.PI * 2;
    const tr = RIG_TURN * (d.turn || 1);
    f.yaw += clamp(turn, -tr * dt, tr * dt);
    const water = m.land.h(f.x, f.z) < m.land.water ? 0.45 : 1;
    const top = race
      ? d.speed * 1.5 * f.pace * water
      : d.speed * (f.elite === "swift" ? 1.5 : 1) * (f.rage ? 1.2 : 1) * water * (dist > 150 ? 0.3 : 1);
    // slows into a hard turn, like anything on wheels
    const sp = top * (1 - 0.45 * Math.min(1, Math.abs(turn) / 1.2));
    const k = Math.min(1, dt * 2);
    f.vx += (Math.sin(f.yaw) * sp - f.vx) * k;
    f.vz += (Math.cos(f.yaw) * sp - f.vz) * k;
    // pulled by rifts like anything else
    for (const r of m.rifts) {
      const rx = r.x - f.x;
      const rz = r.z - f.z;
      const rd = Math.hypot(rx, rz);
      if (rd < 16 && rd > 0.5) {
        f.vx += (rx / rd) * 20 * dt;
        f.vz += (rz / rd) * 20 * dt;
      }
    }
    f.x = clamp(f.x + f.vx * dt, 35, 477);
    f.z = clamp(f.z + f.vz * dt, 35, 477);
    if (f.x <= 35 || f.x >= 477 || f.z <= 35 || f.z >= 477) f.yaw += Math.PI * dt;
  }

  /* ── the craft against the foes: a ram ── */
  function collide(m) {
    const c = m.craft;
    for (const f of m.foes) {
      if (!f.alive) continue;
      const d = FOES[f.type];
      const dx = f.x - c.p[0];
      const dz = f.z - c.p[2];
      const dy = f.y + d.r * 0.6 - c.p[1];
      const dist = Math.hypot(dx, dz);
      if (dist > d.r + 1.8 || Math.abs(dy) > d.r + 1.5) continue;
      const nx = dx / (dist || 1);
      const nz = dz / (dist || 1);
      const closing = (c.v[0] - f.vx) * nx + (c.v[2] - f.vz) * nz;
      const own = c.v[0] * nx + c.v[2] * nz; // a ram is the craft driving in, not a foe walking into it
      if (closing <= 1 || own < 4) {
        // resting against it: just push apart
        f.x = c.p[0] + nx * (d.r + 1.8);
        f.z = c.p[2] + nz * (d.r + 1.8);
        continue;
      }
      // damage grows with the closing speed; a boost hits harder
      let n = Math.max(
        1,
        Math.round(
          (Math.floor((closing - 4) / 3.2) + (c.boost > 0 ? 2 : 0)) *
            (c.spec.ram || 1) *
            m.build.ram,
        ),
      );
      if (m.charged > 0) n += 3;
      if (c.boost > 0) n += m.build.turboRam;
      if (f.still) n *= 2;
      m.stats.rams++;
      emit(m, {
        t: "ram",
        id: f.id,
        n,
        x: f.x,
        y: f.y + d.r * 0.5,
        z: f.z,
        speed: closing,
        shatter: !!f.still,
        charged: m.charged > 0,
      });
      hurtFoe(m, f, n, "ram");
      if (m.charged > 0) {
        // the charge sparks on to the nearest other foe
        const o = nearest(m, f.x, f.z, 25, f);
        if (o) {
          emit(m, {
            t: "arc",
            fromXYZ: [f.x, f.y + 1.2, f.z],
            id: o.id,
            x: o.x,
            y: o.y,
            z: o.z,
          });
          hurtFoe(m, o, 3, "arc");
        }
      }
      // the craft loses some speed into the foe; a heavy one stops it harder
      const heavy =
        f.type === "brute" ||
        f.type === "nest" ||
        isBoss(f) ||
        f.type === "shellback" ||
        f.type === "juggernaut" ||
        f.type === "warlord";
      const keep = f.alive ? (heavy ? 0.25 : 0.6) : heavy ? 0.5 : 0.85;
      c.v[0] -= nx * closing * (1 - keep);
      c.v[2] -= nz * closing * (1 - keep);
      if (f.alive && f.type !== "nest" && !isBoss(f)) {
        f.vx += nx * closing * 0.8;
        f.vz += nz * closing * 0.8;
        f.x += nx * 2;
        f.z += nz * 2;
      }
      if (heavy && f.alive && !isBoss(f) && (c.spec.ram || 1) < 1.5)
        hurtCraft(m, 1, "ram");
    }
  }

  function nearest(m, x, z, r, not) {
    let best = null;
    let bd = r;
    for (const f of m.foes) {
      if (!f.alive || f === not) continue;
      const d = Math.hypot(f.x - x, f.z - z);
      if (d < bd) {
        bd = d;
        best = f;
      }
    }
    return best;
  }

  /* ── goals that are not posts: caches taken by touch, nests and the boss done when they fall ── */
  function goals(m) {
    const c = m.craft;
    for (const p of m.posts) {
      if (p.lit) continue;
      if (p.kind === "cache") {
        if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) < 6 + m.build.reach * 0.5) {
          p.lit = true;
          m.hull = Math.min(m.maxHull, m.hull + (m.kind === "survive" ? 4 : 1));
          if (m.kind === "survive") p.back = m.beat.n + 8;
          feat(m, 200, 1, "cache");
          shard(m, 2, p.x, p.z);
          mint(m, "A", "salvage");
          emit(m, { t: "post", id: p.id, x: p.x, z: p.z, kind: "cache" });
        }
      } else if (p.foe) {
        const f = m.foes.find((x) => x.id === p.foe);
        if (f) {
          p.x = f.x;
          p.z = f.z;
        }
        if (!f || !f.alive) {
          p.lit = true;
          emit(m, { t: "post", id: p.id, x: p.x, z: p.z, kind: p.kind });
        }
      }
    }
    if (
      m.kind !== "posts" &&
      m.kind !== "boss" &&
      m.kind !== "survive" &&
      m.posts.every((p) => p.lit)
    )
      end(m, true, KINDS[m.kind].won);
    if (m.kind === "boss" && m.posts.every((p) => p.lit))
      end(m, true, KINDS.boss.won);
  }

  /* ── the gun: fires by itself at the best foe in its cone ── */
  function gun(m, dt) {
    const G = m.relic ? RELICS[m.relic.kind] : GUNS[m.vehicle];
    const g = m.gun;
    const c = m.craft;
    g.cd = Math.max(0, g.cd - dt);
    if (g.over > 0) {
      g.over = Math.max(0, g.over - dt);
      g.heat = g.over / OVERHEAT;
      if (!g.over) emit(m, { t: "cooled" });
    } else g.heat = Math.max(0, g.heat - dt * 0.25);
    // shells in flight
    for (const s of m.shells) s.t += dt;
    for (const s of m.shells.filter((s) => s.t >= s.at)) {
      emit(m, { t: "shell", x: s.x, z: s.z, r: s.r });
      for (const p of m.pods) if (p.up && Math.hypot(p.x - s.x, p.z - s.z) < s.r) burst(m, p);
      for (const f of m.foes)
        if (f.alive && Math.hypot(f.x - s.x, f.z - s.z) < s.r) {
          hurtFoe(m, f, s.dmg * (f.still ? 2 : 1) * m.build.gun.dmg, "gun");
          if (s.toss && f.alive) toss(f, s.toss);
        }
    }
    m.shells = m.shells.filter((s) => s.t < s.at);
    if (g.over || g.cd > 0) return;
    const fwd = TO.Q.rot(c.q, [0, 0, 1]);
    const fl = Math.hypot(fwd[0], fwd[2]) || 1;
    const fx = fwd[0] / fl;
    const fz = fwd[2] / fl;
    let best = null;
    let bs = Infinity;
    for (const f of m.foes) {
      if (!f.alive) continue;
      const dx = f.x - c.p[0];
      const dz = f.z - c.p[2];
      const d = Math.hypot(dx, dz);
      if (d > G.range || d < 1 || f.under) continue;
      const a = Math.acos(clamp((dx * fx + dz * fz) / d, -1, 1));
      if (a > G.cone) continue;
      const s = d + a * 40;
      if (s < bs) {
        bs = s;
        best = f;
      }
    }
    // an ember pod ahead with two or more foes about it is a better shot than any one of them
    for (const p of m.pods) {
      if (!p.up) continue;
      const dx = p.x - c.p[0];
      const dz = p.z - c.p[2];
      const d = Math.hypot(dx, dz);
      if (d > G.range || d < 4) continue;
      if (Math.acos(clamp((dx * fx + dz * fz) / d, -1, 1)) > G.cone) continue;
      let near = 0;
      for (const f of m.foes) if (f.alive && !f.under && Math.hypot(f.x - p.x, f.z - p.z) < POD_R) near++;
      if (near < 2) continue;
      g.cd = G.every;
      emit(m, { t: "shot", kind: G.kind === "mortar" ? "bolt" : G.kind, from: [c.p[0], c.p[1] + 0.9, c.p[2]], x: p.x, y: m.land.h(p.x, p.z), z: p.z });
      burst(m, p);
      return;
    }
    if (!best) return;
    const ol = m.overload > 0;
    g.cd = G.every * (ol ? 0.5 : 1);
    if (!ol && !m.relic) g.heat += G.heat * m.build.gun.heat;
    m.stats.shots++;
    const mul = (f) => (f.still ? 2 : 1) * m.build.gun.dmg * (ol ? 1.25 : 1);
    const from = [c.p[0], c.p[1] + 0.9, c.p[2]];
    if (G.kind === "mortar") {
      m.shells.push({
        id: ++m.uid,
        x: best.x + best.vx * G.flight,
        z: best.z + best.vz * G.flight,
        t: 0,
        at: G.flight,
        r: G.splashR,
        dmg: G.dmg,
        toss: G.toss || 0,
        fx: from[0],
        fy: from[1],
        fz: from[2],
      });
      emit(m, {
        t: "shot",
        kind: G.kind,
        from,
        x: best.x,
        y: best.y,
        z: best.z,
      });
    } else if (G.kind === "lance") {
      const dx = best.x - c.p[0];
      const dz = best.z - c.p[2];
      const d = Math.hypot(dx, dz);
      const ux = dx / d;
      const uz = dz / d;
      const end = [c.p[0] + ux * G.range, best.y + 1, c.p[2] + uz * G.range];
      emit(m, {
        t: "shot",
        kind: G.kind,
        from,
        x: end[0],
        y: end[1] - 1,
        z: end[2],
      });
      // the Needle Lance focuses: each hit in a row on the same foe burns 15% hotter, up to +90%
      // (a borrowed Storm Rail does not)
      const focus = !m.relic;
      if (focus) {
        const was = g.fn;
        g.fn = g.fid === best.id ? Math.min(FOCUS_MAX, g.fn + 1) : 0;
        g.fid = best.id;
        if (g.fn === FOCUS_MAX && was < FOCUS_MAX) emit(m, { t: "focus", x: best.x, y: best.y, z: best.z });
      }
      for (const f of m.foes) {
        if (!f.alive) continue;
        const px = f.x - c.p[0];
        const pz = f.z - c.p[2];
        const along = px * ux + pz * uz;
        if (along < 0 || along > G.range) continue;
        if (Math.abs(px * uz - pz * ux) < FOES[f.type].r + 0.6)
          hurtFoe(m, f, G.dmg * mul(f) * (focus && f === best ? 1 + 0.15 * g.fn : 1), "gun");
      }
    } else {
      emit(m, {
        t: "shot",
        kind: G.kind,
        from,
        x: best.x,
        y: best.y,
        z: best.z,
      });
      hurtFoe(m, best, G.dmg * mul(best), "gun");
      if (G.splash)
        for (const f of m.foes)
          if (
            f.alive &&
            f !== best &&
            Math.hypot(f.x - best.x, f.z - best.z) < G.splashR
          )
            hurtFoe(m, f, G.splash * mul(f), "gun");
    }
    if (g.heat >= 1) {
      g.heat = 1;
      g.over = OVERHEAT;
      emit(m, { t: "overheat" });
    }
  }

  /* ── the drift: hold a slide and let go for a free burst of speed, longer the longer it was held ── */
  function driftTurbo(m, input, dt) {
    const c = m.craft;
    const fwd = TO.Q.rot(c.q, [0, 0, 1]);
    const right = TO.Q.rot(c.q, [1, 0, 0]);
    const side = Math.abs(V.dot(c.v, right));
    const along = V.dot(c.v, fwd);
    const ground =
      c.wheels.filter((w) => w.contact).length >= 2 ||
      (c.spec.hover && c.air === 0);
    if (input.handbrake && ground && along > 9 && side > 2.5) {
      const before = m.drift;
      m.drift += dt;
      for (const tier of [0.8, 1.6, 2.6])
        if (before < tier && m.drift >= tier)
          emit(m, { t: "driftTier", tier: tier < 1 ? 1 : tier < 2 ? 2 : 3 });
    } else if (!input.handbrake && m.drift > 0) {
      const tier =
        m.drift >= 2.6 ? 3 : m.drift >= 1.6 ? 2 : m.drift >= 0.8 ? 1 : 0;
      m.drift = 0;
      if (tier) {
        c.boost = Math.max(c.boost, [0, 0.7, 1.3, 2.0][tier]);
        emit(m, { t: "turbo", tier });
        if (tier >= 2) feat(m, 100 * tier, 1, "drift");
        if (tier >= 2 && m.build.staticTyres) {
          // the slide's charge leaps to the nearest foes
          const near = m.foes
            .filter(
              (f) => f.alive && Math.hypot(f.x - c.p[0], f.z - c.p[2]) < 30,
            )
            .sort(
              (a, z) =>
                Math.hypot(a.x - c.p[0], a.z - c.p[2]) -
                Math.hypot(z.x - c.p[0], z.z - c.p[2]),
            );
          near.slice(0, tier).forEach((f) => {
            emit(m, {
              t: "arc",
              fromXYZ: [c.p[0], c.p[1] + 1, c.p[2]],
              id: f.id,
              x: f.x,
              y: f.y,
              z: f.z,
            });
            hurtFoe(m, f, 4, "arc");
          });
        }
      }
    } else if (!ground || along < 6) m.drift = Math.max(0, m.drift - dt * 2);
  }

  /* ── the Slam: a landing after real air shakes the ground; after an Upheaval it is far stronger ── */
  function slam(m, air) {
    const c = m.craft;
    const stomp = m.stomp;
    m.stomp = 0;
    const armed = m.slam > 0 || stomp || (m.build.hangTime && air >= 1.0);
    if (air < (stomp ? 0.2 : armed ? 0.5 : 1.2)) return;
    const r = armed ? 8 + 2 * m.ranks.M : 6;
    const dmg = armed ? 3 + 2 * m.ranks.M : 2;
    m.slam = 0;
    m.stats.slams++;
    let n = 0;
    for (const f of m.foes) {
      if (!f.alive) continue;
      const dx = f.x - c.p[0];
      const dz = f.z - c.p[2];
      const d = Math.hypot(dx, dz);
      if (d > r) continue;
      n++;
      hurtFoe(m, f, dmg * (f.still ? 2 : 1), "slam");
      if (f.alive && f.type !== "nest" && !isBoss(f)) {
        f.vx += (dx / (d || 1)) * 14;
        f.vz += (dz / (d || 1)) * 14;
        toss(f, 0.6);
      }
    }
    emit(m, { t: "slam", x: c.p[0], z: c.p[2], r, n, armed });
  }

  /* ── one step ── */
  /* ── tricks: rotation gathered in the air, paid in minted dice on a clean landing ── */
  function tricks(m, wasAir, dt) {
    const c = m.craft;
    if (c.air > 0.15) {
      if (!m.trick) m.trick = { yaw: 0, pitch: 0, roll: 0, t: 0 };
      const wb = TO.Q.inv(c.q, c.w);
      m.trick.pitch += wb[0] * dt;
      m.trick.yaw += wb[1] * dt;
      m.trick.roll += wb[2] * dt;
      m.trick.t = c.air;
    } else if (m.trick && c.air === 0) {
      const t = m.trick;
      m.trick = null;
      if (!c.flipped) slam(m, t.t);
      if (c.flipped || t.t < 0.6) return;
      const turns = (x) => Math.floor(Math.abs(x) / (Math.PI * 2) + 0.3);
      const names = [];
      const spin = turns(t.yaw);
      const flip = turns(t.pitch);
      const barrel = turns(t.roll);
      if (spin) names.push(spin > 1 ? `${spin * 360} spin` : "360 spin");
      if (flip)
        names.push(
          flip > 1
            ? `${flip}× ${t.pitch > 0 ? "front" : "back"}flip`
            : t.pitch > 0
              ? "frontflip"
              : "backflip",
        );
      if (barrel)
        names.push(barrel > 1 ? `${barrel}× barrel roll` : "barrel roll");
      const big = t.t >= 1.6;
      if (!names.length && !big) return;
      m.stats.tricks++;
      feat(
        m,
        150 * Math.max(1, spin + flip * 2 + barrel * 2),
        Math.max(1, names.length),
        "trick",
      );
      const score = spin + flip * 2 + barrel * 2 + (big ? 1 : 0);
      emit(m, { t: "trick", names, air: t.t, score });
      // the reward: AP for air, Omni for a rotation, a second Omni for a combo
      if (big || names.length) mint(m, "A", "air");
      if (names.length) mint(m, "O", names.join(" + "));
      if (score >= 4) mint(m, "O", "combo");
      if (names.length && (m.gun.heat > 0 || m.gun.over)) {
        m.gun.heat = 0;
        m.gun.over = 0;
        emit(m, { t: "vent" });
      }
    }
  }

  function step(m, input, dt) {
    m.events = [];
    if (m.over) return m;
    input = input || {};
    m.steer = input.steer || 0;
    if (input.act) act(m, input.act);
    m.t += dt;
    m.tick++;
    const wasAir = m.craft.air;
    const prevP = m.craft.p.slice();
    TO.Craft.step(m.craft, m.land, input, dt);
    stepRings(m, prevP);
    stepRally(m);
    stepDraft(m, dt);
    if (m.craft.glide > 0 && m.craft.air > 0) m.stats.glide += dt;
    glide(m.craft, dt);
    tricks(m, wasAir, dt);
    TO.Land.step(m.land, dt);
    stepPads(m);
    stepSpires(m);
    stepRelics(m, dt);
    stepPods(m);
    if (m.wake && m.t >= (m.wakeT || 0)) {
      // the road behind the craft, a point every quarter second for four seconds, for the Coil
      m.wakeT = m.t + 0.25;
      m.wake.push([m.craft.p[0], m.craft.p[2]]);
      if (m.wake.length > 16) m.wake.shift();
    }
    stepConvoy(m, dt);
    stepAlly(m, dt);
    if (m.craft.air > 0) m.stats.air += dt;
    // a craft left on its roof rights itself after a moment
    const cs = m.craft;
    m.flipT = cs.flipped && Math.hypot(cs.v[0], cs.v[2]) < 4 ? m.flipT + dt : 0;
    if (m.flipT > 1.2) {
      TO.Craft.right(cs, m.land);
      m.flipT = 0;
      emit(m, { t: "righted" });
    }
    stepFoes(m, dt);
    collide(m);
    gun(m, dt);
    goals(m);
    if (m.tempest > 0) {
      m.tempest = Math.max(0, m.tempest - dt);
      m.tempestT -= dt;
      if (m.tempestT <= 0) {
        m.tempestT = 1 / 3;
        const c = m.craft;
        const live = m.foes.filter(
          (f) => f.alive && Math.hypot(f.x - c.p[0], f.z - c.p[2]) < 60,
        );
        if (live.length) {
          const f = live[Math.floor(draw(m, "foes") * live.length)];
          emit(m, { t: "strike", id: f.id, x: f.x, y: f.y, z: f.z });
          hurtFoe(m, f, 3 * (f.still ? 2 : 1), "od");
        }
      }
    }
    driftTurbo(m, input, dt);
    if (m.combo.t > 0) {
      m.combo.t = Math.max(0, m.combo.t - dt);
      if (!m.combo.t) {
        if (m.combo.n >= 3) emit(m, { t: "comboEnd", n: m.combo.n });
        m.combo.n = 0;
      }
    }
    if (m.over) return m;
    m.charged = Math.max(0, m.charged - dt);
    m.overload = Math.max(0, m.overload - dt);
    if (m.tick % 30 === 0) {
      const c = m.craft;
      m.past.push({
        p: c.p.slice(),
        v: c.v.slice(),
        q: c.q.slice(),
        hull: m.hull,
      });
      if (m.past.length > 17) m.past.shift();
    }
    if (m.slam > 0 && m.craft.air === 0 && !m.trick)
      m.slam = Math.max(0, m.slam - dt);
    // the beat
    const b = m.beat;
    const before = b.t / BEAT;
    b.t += dt;
    const now = b.t / BEAT;
    if (before < 0.3 && now >= 0.3) {
      for (const f of m.foes) if (f.alive && !f.plan) plan(m, f);
      weather(m);
    }
    // a mark that follows the craft does so until the plant
    if (!b.planted)
      for (const zn of m.zones) {
        if (!zn.follows || zn.kind === "brute") continue;
        const c = m.craft;
        zn.x += (c.p[0] + c.v[0] * 1.2 - zn.x) * Math.min(1, dt * 1.6);
        zn.z += (c.p[2] + c.v[2] * 1.2 - zn.z) * Math.min(1, dt * 1.6);
      }
    for (const zn of m.zones) {
      if (zn.kind !== "brute") continue;
      const f = m.foes.find((x) => x.id === zn.by);
      if (f && !b.planted) {
        zn.x = f.x;
        zn.z = f.z;
      }
    }
    if (before < PLANT && now >= PLANT) {
      b.planted = true;
      m.zones.forEach((z) => (z.planted = true));
      emit(m, { t: "plant" });
    }
    if (b.t >= BEAT) {
      downbeat(m);
      if (!m.over) beatBegin(m);
    }
    // the craft fell into deep water or off the world
    if (m.craft.p[1] < m.land.water - 6) end(m, false, "The craft sank.");
    return m;
  }

  TO.Mission = {
    make,
    step,
    act,
    can,
    spend,
    mint,
    addFoe,
    BEAT,
    PLANT,
    HZ,
    POST_R,
    FOES,
    AFFIXES,
    KINDS,
    CASTS,
    VARIANTS,
    castOf,
    OVERDRIVES,
    GUNS,
    RELICS,
    MOVES,
    OVERHEAT,
    PILOTS,
    TIERS,
    ELS,
  };
})(typeof window !== "undefined" ? window : globalThis);
