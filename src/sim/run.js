/* Tumult: Overland — an expedition: legs in a row across rising country, and a haven between them.

     const run = TO.Run.make({ pilot, seed })
     TO.Run.missionOpts(run)          the options for this leg's TO.Mission.make
     TO.Run.finish(run, m)            after a leg: carry the hull, count it, and draw the haven's offer
     TO.Run.choose(run, i)            take offer i; the next leg is ready (or the expedition is won)

   A run is plain data, like a mission: it can be saved and resumed. Every random choice is drawn from
   run.rngs, never Math.random. The build in run.build is what the cards change; TO.Mission.make reads it. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const { draw } = TO;

  /* The legs. Each crosses a new country; the last is the Tumult itself. */
  const LEGS = [
    { tier: 1, kind: "posts", name: "The Shallows" },
    {
      tier: 2,
      kind: "salvage",
      name: "The Scrapfields",
      weather: "quake",
      alt: { tier: 3, kind: "posts", name: "The Glass Flats", weather: "storm", bonus: 8 },
    },
    {
      tier: 2,
      kind: "hunt",
      name: "The Nesting Hills",
      alt: { tier: 3, kind: "convoy", name: "The Pilgrim Road", heat: 1, bonus: 10 },
    },
    {
      tier: 3,
      kind: "convoy",
      name: "The Long Dark",
      alt: { kind: "hunt", name: "The Crystal Wastes", weather: "quake", heat: 1, bonus: 12 },
    },
    {
      tier: 3,
      kind: "boss",
      name: "The Heart of the Tumult",
      boss: true,
      weather: "storm",
    },
  ];

  const baseBuild = () => ({
    ranks: { M: 1, C: 1, S: 1, T: 1 },
    dice: { el: 1, omni: 0 }, // how many of the four rolled dice are element d8s, and Omni d12s; the rest are plain d20s
    gun: { dmg: 1, heat: 1 },
    hull: 0, // extra max hull
    hops: 1,
    ram: 1,
    boost: 1,
    scrap: 0, // hull mended per foe felled
    reach: 0, // extra metres of post ring
    turboRam: 0, // extra ram damage while boosting
    staticTyres: 0, // a super or ultra drift turbo arcs to nearby foes
    odRate: 1, // how fast Overdrive fills
    hangTime: 0, // any landing after 1 s of air is a full Slam
    afterimage: 0, // Fold leaves a rift at both ends
    deepStill: 0, // Still holds through two downbeats
    variant: {}, // elements whose second spell is swapped in
    ally: null, // a squadmate's pilot key
  });

  const EN = { M: "Mass", C: "Charge", S: "Space", T: "Time" };
  const ALLY_CAST = {
    M: "a quake about you",
    C: "an arc through three foes",
    S: "a rift on the nearest foe",
    T: "a hold on the two nearest foes",
  };

  /* The haven's cards. Each is a general improvement: none names the one problem it beats. */
  const CARDS = {
    rankM: {
      el: "M",
      name: "Upheaval II",
      max: (b) => b.ranks.M < 3,
      text: (b) =>
        `Upheaval rank ${b.ranks.M + 1}: ${TO.Mission.CASTS.M.text(b.ranks.M + 1)}`,
      apply: (b) => b.ranks.M++,
    },
    rankC: {
      el: "C",
      name: "Arc II",
      max: (b) => b.ranks.C < 3,
      text: (b) =>
        `Arc rank ${b.ranks.C + 1}: ${TO.Mission.CASTS.C.text(b.ranks.C + 1)}`,
      apply: (b) => b.ranks.C++,
    },
    rankS: {
      el: "S",
      name: "Fold II",
      max: (b) => b.ranks.S < 3,
      text: (b) =>
        `Fold rank ${b.ranks.S + 1}: ${TO.Mission.CASTS.S.text(b.ranks.S + 1)}`,
      apply: (b) => b.ranks.S++,
    },
    rankT: {
      el: "T",
      name: "Still II",
      max: (b) => b.ranks.T < 3,
      text: (b) =>
        `Still rank ${b.ranks.T + 1}: ${TO.Mission.CASTS.T.text(b.ranks.T + 1)}`,
      apply: (b) => b.ranks.T++,
    },
    awaken: {
      el: "E",
      name: "Awaken",
      max: (b) => b.dice.el < 3 && b.dice.el + b.dice.omni < 3,
      text: () =>
        "One plain d20 in your roll becomes another element d8: more of your own element, fewer AP.",
      apply: (b) => b.dice.el++,
    },
    omni: {
      el: "O",
      name: "Omni Core",
      max: (b) => b.dice.omni < 1 && b.dice.el + b.dice.omni < 3,
      text: () =>
        "One plain d20 becomes an ethereal d12: two of every symbol, Omni and AP among them.",
      apply: (b) => b.dice.omni++,
    },
    barrels: {
      el: "A",
      name: "Hot Barrels",
      max: (b) => b.gun.dmg < 2,
      text: () => "Your gun hits half again as hard.",
      apply: (b) => (b.gun.dmg += 0.5),
    },
    coolant: {
      el: "A",
      name: "Coolant Loop",
      max: (b) => b.gun.heat > 0.5,
      text: () => "Each shot heats the gun 30% less.",
      apply: (b) => (b.gun.heat = Math.round(b.gun.heat * 0.7 * 100) / 100),
    },
    plating: {
      el: "A",
      name: "Plating",
      max: (b) => b.hull < 18,
      text: () => "Six more hull, and the haven mends six now.",
      apply: (b, run) => ((b.hull += 6), (run.hull += 6)),
    },
    spikes: {
      el: "A",
      name: "Ram Spikes",
      max: (b) => b.ram < 1.8,
      text: () => "Rams hit 40% harder.",
      apply: (b) => (b.ram = Math.round((b.ram + 0.4) * 10) / 10),
    },
    coils: {
      el: "A",
      name: "Spring Coils",
      max: (b) => b.hops < 2,
      text: () => "Two hops a beat instead of one.",
      apply: (b) => (b.hops = 2),
    },
    burner: {
      el: "A",
      name: "Afterburner",
      max: (b) => b.boost < 1.5,
      text: () => "A boost lasts 4 s instead of 2.5.",
      apply: (b) => (b.boost = 1.6),
    },
    scrap: {
      el: "A",
      name: "Scrap Magnet",
      max: (b) => !b.scrap,
      text: () => "Each foe felled mends 1 hull.",
      apply: (b) => (b.scrap = 1),
    },
    turboRams: {
      el: "A",
      name: "Turbo Rams",
      max: (b) => !b.turboRam,
      text: () =>
        "While you boost, from the button or a drift turbo, rams hit 3 harder.",
      apply: (b) => (b.turboRam = 3),
    },
    staticTyres: {
      el: "C",
      name: "Static Tyres",
      max: (b) => !b.staticTyres,
      text: () =>
        "Let go of an orange or violet drift and its charge arcs to the 2 or 3 nearest foes, 4 each.",
      apply: (b) => (b.staticTyres = 1),
    },
    overcharger: {
      el: "O",
      name: "Overcharger",
      max: (b) => b.odRate < 1.5,
      text: () => "Overdrive fills half again as fast.",
      apply: (b) => (b.odRate = 1.5),
    },
    hangTime: {
      el: "M",
      name: "Hang Time",
      max: (b) => !b.hangTime,
      text: () =>
        "Any landing after a second in the air is a full Slam, ramp or no ramp.",
      apply: (b) => (b.hangTime = 1),
    },
    afterimage: {
      el: "S",
      name: "Afterimage",
      max: (b) => !b.afterimage,
      text: () =>
        "Fold leaves a rift where you land as well as where you left.",
      apply: (b) => (b.afterimage = 1),
    },
    deepStill: {
      el: "T",
      name: "Deep Still",
      max: (b) => !b.deepStill,
      text: () => "Still holds foes through two downbeats, not one.",
      apply: (b) => (b.deepStill = 1),
    },
    quake: {
      el: "M",
      name: "Quake",
      max: (b) => !(b.variant || {})["M"],
      text: (b) =>
        `Swap ${TO.Mission.CASTS.M.name} for Quake: ${TO.Mission.VARIANTS.M.text(b.ranks.M)}`,
      apply: (b) => (b.variant = Object.assign({}, b.variant, { M: 1 })),
    },
    overload: {
      el: "C",
      name: "Overload",
      max: (b) => !(b.variant || {})["C"],
      text: (b) =>
        `Swap ${TO.Mission.CASTS.C.name} for Overload: ${TO.Mission.VARIANTS.C.text(b.ranks.C)}`,
      apply: (b) => (b.variant = Object.assign({}, b.variant, { C: 1 })),
    },
    blink: {
      el: "S",
      name: "Blink Strike",
      max: (b) => !(b.variant || {})["S"],
      text: (b) =>
        `Swap ${TO.Mission.CASTS.S.name} for Blink Strike: ${TO.Mission.VARIANTS.S.text(b.ranks.S)}`,
      apply: (b) => (b.variant = Object.assign({}, b.variant, { S: 1 })),
    },
    rewind: {
      el: "T",
      name: "Rewind",
      max: (b) => !(b.variant || {})["T"],
      text: (b) =>
        `Swap ${TO.Mission.CASTS.T.name} for Rewind: ${TO.Mission.VARIANTS.T.text(b.ranks.T)}`,
      apply: (b) => (b.variant = Object.assign({}, b.variant, { T: 1 })),
    },
    ally_rosh: {
      el: TO.Mission.PILOTS.rosh.el,
      ally: "rosh",
      name: `${TO.Mission.PILOTS.rosh.name} joins`,
      max: (b, run) => !b.ally && run && run.pilot !== "rosh",
      text: () =>
        `${TO.Mission.PILOTS.rosh.name} joins you for the rest of the expedition: flies beside you, shoots the nearest foe, and every third drum casts ${ALLY_CAST[TO.Mission.PILOTS.rosh.el]}.`,
      apply: (b) => (b.ally = "rosh"),
    },
    ally_nedira: {
      el: TO.Mission.PILOTS.nedira.el,
      ally: "nedira",
      name: `${TO.Mission.PILOTS.nedira.name} joins`,
      max: (b, run) => !b.ally && run && run.pilot !== "nedira",
      text: () =>
        `${TO.Mission.PILOTS.nedira.name} joins you for the rest of the expedition: flies beside you, shoots the nearest foe, and every third drum casts ${ALLY_CAST[TO.Mission.PILOTS.nedira.el]}.`,
      apply: (b) => (b.ally = "nedira"),
    },
    ally_echo: {
      el: TO.Mission.PILOTS.echo.el,
      ally: "echo",
      name: `${TO.Mission.PILOTS.echo.name} joins`,
      max: (b, run) => !b.ally && run && run.pilot !== "echo",
      text: () =>
        `${TO.Mission.PILOTS.echo.name} joins you for the rest of the expedition: flies beside you, shoots the nearest foe, and every third drum casts ${ALLY_CAST[TO.Mission.PILOTS.echo.el]}.`,
      apply: (b) => (b.ally = "echo"),
    },
    ally_ekora: {
      el: TO.Mission.PILOTS.ekora.el,
      ally: "ekora",
      name: `${TO.Mission.PILOTS.ekora.name} joins`,
      max: (b, run) => !b.ally && run && run.pilot !== "ekora",
      text: () =>
        `${TO.Mission.PILOTS.ekora.name} joins you for the rest of the expedition: flies beside you, shoots the nearest foe, and every third drum casts ${ALLY_CAST[TO.Mission.PILOTS.ekora.el]}.`,
      apply: (b) => (b.ally = "ekora"),
    },
    beacon: {
      el: "A",
      name: "Beacon Tuning",
      max: (b) => !b.reach,
      text: () => "Posts light from 4 m further out.",
      apply: (b) => (b.reach = 4),
    },
  };

  /* Pilot mastery: experience earned across expeditions (a thousand points of score is one), and what each
     level gives a pilot at the start of an expedition. Small and general; the bars are measured at level 1. */
  const MASTERY = [
    { xp: 0, text: "No head start." },
    {
      xp: 10,
      text: "Set out with 12 shards.",
      apply: (run) => (run.shards += 12),
    },
    {
      xp: 30,
      text: "Four more hull for the whole expedition.",
      apply: (run) => ((run.build.hull += 4), (run.hull += 4)),
    },
    {
      xp: 60,
      text: "Your own cast starts at rank II.",
      apply: (run) => {
        const el = TO.Mission.PILOTS[run.pilot].el;
        run.build.ranks[el] = Math.max(run.build.ranks[el], 2);
      },
    },
    {
      xp: 100,
      text: "Your first haven offers a second card for free.",
      apply: (run) => (run.freeSecond = 1),
    },
  ];
  const levelOf = (xp) =>
    MASTERY.reduce((l, L, i) => (xp >= L.xp ? i + 1 : l), 1);

  function make(o) {
    o = o || {};
    const pilot = TO.Mission.PILOTS[o.pilot] ? o.pilot : "rosh";
    const vehicle = TO.Craft.VEHICLES[o.vehicle]
      ? o.vehicle
      : TO.Mission.PILOTS[pilot].vehicle;
    const seed = o.seed || 1;
    return {
      pilot,
      vehicle,
      seed,
      heat: Math.max(0, Math.min(5, o.heat || 0)), // a harder expedition: tougher foes, more elites, shorter days
      leg: 0,
      legs: LEGS.length,
      hull: TO.Mission.PILOTS[pilot].hull,
      build: baseBuild(),
      rngs: { offer: seed * 7 + 5, event: seed * 23 + 9 },
      shards: 0,
      picks: 1, // cards still to take at this haven
      rerolls: 0, // rerolls bought at this haven (each costs more)
      event: null, // { k, done } the haven's happening
      next: {}, // what an event leaves for the next leg: { od, clock }
      offer: null,
      taken: [],
      results: [],
      road: [], // the fork taken before each leg: 0 the usual way, 1 the harder road
      over: false,
      won: false,
      level: 1, // the pilot's mastery when the run began
      freeSecond: 0, // 1: the next haven offers a second card for free
    };
  }
  /** Apply a pilot's mastery to a new run: every level up to theirs. */
  function master(run, level) {
    run.level = level;
    for (let i = 1; i < Math.min(level, MASTERY.length); i++)
      MASTERY[i].apply(run);
    return run;
  }
  const maxHull = (run) => TO.Mission.PILOTS[run.pilot].hull + run.build.hull;

  /* The road forks before legs 2 to 4: the usual way, or a harder one that pays shards when crossed. */
  const BOSSES = ["crown", "maw", "coil", "warlord"];
  function legOf(run, i) {
    const L = LEGS[i];
    if (!L) return L;
    return L.alt && run.road && run.road[i] === 1 ? Object.assign({}, L, L.alt) : L;
  }
  function road(run, pick) {
    const i = run.leg + 1;
    if (!LEGS[i] || !LEGS[i].alt) return run;
    run.road = run.road || [];
    while (run.road.length <= i) run.road.push(0);
    run.road[i] = pick ? 1 : 0;
    return run;
  }
  function missionOpts(run) {
    const L = legOf(run, run.leg);
    return {
      seed: run.seed * 101 + run.leg * 17 + 3,
      tier: L.tier,
      kind: L.kind,
      bossType: BOSSES[run.seed % BOSSES.length],
      pilot: run.pilot,
      vehicle: run.vehicle,
      build: run.build,
      hull: run.hull,
      boss: !!L.boss,
      leg: run.leg,
      legName: L.name,
      weather: L.weather || null,
      ally: run.build.ally || null,
      heat: Math.min(5, (run.heat || 0) + (L.heat || 0)),
      odStart: run.next.od || 0,
      clockBonus: run.next.clock || 0,
    };
  }

  function finish(run, m) {
    run.results.push({
      leg: run.leg,
      won: m.won,
      beats: m.beat.n,
      kills: m.stats.kills,
      tricks: m.stats.tricks,
      taken: m.stats.taken,
      score: m.score,
      combo: m.combo.best,
      shards: m.shards,
    });
    run.shards += m.shards;
    const L = legOf(run, run.leg);
    if (m.won && L.bonus) run.shards += L.bonus;
    run.next = {};
    if (!m.won) {
      run.over = true;
      run.won = false;
      return run;
    }
    if (run.leg + 1 >= run.legs) {
      run.over = true;
      run.won = true;
      return run;
    }
    // the haven mends a third of what was lost; shards buy more
    const mx = maxHull(run);
    run.hull = Math.min(mx, m.hull + Math.ceil((mx - m.hull) / 3));
    run.offer = offer(run);
    run.picks = run.freeSecond ? 2 : 1;
    run.freeSecond = 0;
    run.rerolls = 0;
    run.mended = 0;
    const ek = Object.keys(EVENTS);
    run.event = {
      k: ek[Math.floor(draw(run, "event") * ek.length) % ek.length],
      done: false,
    };
    return run;
  }

  /* ── the haven's shop: shards buy hull, a fresh draw, or a second card ── */
  const SHOP = {
    mend: {
      name: "Mend",
      cost: () => 10,
      can: (run) => run.hull < maxHull(run),
      text: () => "Mend 8 hull.",
      apply: (run) => (run.hull = Math.min(maxHull(run), run.hull + 8)),
    },
    reroll: {
      name: "Redraw",
      cost: (run) => 8 + 4 * run.rerolls,
      can: (run) => run.offer && run.offer.length > 0,
      text: () => "Three new cards.",
      apply: (run) => {
        run.rerolls++;
        run.offer = offer(run);
      },
    },
    second: {
      name: "Second card",
      cost: () => 40,
      can: (run) => run.picks === 1 && run.offer && run.offer.length > 1,
      text: () => "Take two cards from this haven.",
      apply: (run) => (run.picks = 2),
    },
  };
  function buy(run, k) {
    const S = SHOP[k];
    if (!S || !run.offer || !S.can(run) || run.shards < S.cost(run))
      return false;
    run.shards -= S.cost(run);
    S.apply(run);
    return true;
  }

  /* ── haven events: a choice on the road, each side with a price ── */
  const EVENTS = {
    wreck: {
      title: "A wreck in the dunes",
      text: "A hauler lies on its side, engine still warm. Nobody aboard.",
      opts: [
        {
          label: "Strip it",
          text: "+10 shards.",
          apply: (run) => (run.shards += 10),
        },
        {
          label: "Take its plating",
          text: "Mend 6 hull.",
          apply: (run) => (run.hull = Math.min(maxHull(run), run.hull + 6)),
        },
      ],
    },
    shrine: {
      title: "A humming shrine",
      text: "Old stones by the road, and the ground bare around them. They want something bright.",
      opts: [
        {
          label: "Leave 12 shards",
          text: "Your own cast gains a rank. If it is already at III, the next leg starts with Overdrive full.",
          can: (run) => run.shards >= 12,
          apply: (run) => {
            run.shards -= 12;
            const el = TO.Mission.PILOTS[run.pilot].el;
            if (run.build.ranks[el] < 3) run.build.ranks[el]++;
            else run.next.od = 1;
          },
        },
        { label: "Walk on", text: "Nothing happens.", apply: () => {} },
      ],
    },
    brood: {
      title: "Fresh tracks",
      text: "A brood has dug in down a gully, close to the road. They have been feeding well.",
      opts: [
        {
          label: "Clear them out",
          text: "Lose 5 hull, gain 20 shards.",
          can: (run) => run.hull > 5,
          apply: (run) => ((run.hull -= 5), (run.shards += 20)),
        },
        { label: "Let them be", text: "Nothing happens.", apply: () => {} },
      ],
    },
    storm: {
      title: "A storm front",
      text: "Lightning walks the far ridge. The next country will be loud.",
      opts: [
        {
          label: "Ride the front",
          text: "Lose 3 hull; the next leg starts with Overdrive full.",
          can: (run) => run.hull > 3,
          apply: (run) => ((run.hull -= 3), (run.next.od = 1)),
        },
        {
          label: "Wait it out",
          text: "The next leg has 2 more beats before nightfall.",
          apply: (run) => (run.next.clock = 2),
        },
      ],
    },
    trader: {
      title: "A trader's rig",
      text: "Lights low, engine idling. The trader wants shards and has no time to talk.",
      opts: [
        {
          label: "Trade 15 shards",
          text: "Six more hull for the rest of the expedition, mended now.",
          can: (run) => run.shards >= 15 && run.build.hull < 18,
          apply: (run) => (
            (run.shards -= 15),
            (run.build.hull += 6),
            (run.hull += 6)
          ),
        },
        {
          label: "Sell 3 hull of parts",
          text: "+8 shards.",
          can: (run) => run.hull > 3,
          apply: (run) => ((run.hull -= 3), (run.shards += 8)),
        },
      ],
    },
  };
  function resolve(run, i) {
    const e = run.event && !run.event.done && EVENTS[run.event.k];
    const o = e && e.opts[i];
    if (!o || (o.can && !o.can(run))) return false;
    o.apply(run);
    run.event.done = true;
    run.event.pick = i;
    return true;
  }

  /** Three different cards the build can still take; a cast rank for the pilot's own element is likelier. */
  function offer(run) {
    const b = run.build;
    const el = TO.Mission.PILOTS[run.pilot].el;
    const open = Object.keys(CARDS).filter((k) => CARDS[k].max(b, run));
    const out = [];
    while (out.length < 3 && open.length) {
      const w = open.map((k) => (CARDS[k].el === el ? 3 : 1));
      let r = draw(run, "offer") * w.reduce((a, x) => a + x, 0);
      let i = 0;
      while (r > w[i]) r -= w[i++];
      out.push(open.splice(Math.min(i, open.length - 1), 1)[0]);
    }
    return out;
  }

  function choose(run, i) {
    const k = run.offer && run.offer[i];
    if (!k) return run;
    CARDS[k].apply(run.build, run);
    run.hull = Math.min(maxHull(run), run.hull);
    run.taken.push(k);
    run.picks--;
    run.offer.splice(i, 1);
    if (run.picks > 0 && run.offer.length) return run;
    run.offer = null;
    run.event = null;
    run.leg++;
    return run;
  }

  TO.Run = {
    make,
    missionOpts,
    finish,
    choose,
    offer,
    maxHull,
    CARDS,
    LEGS,
    BOSSES,
    legOf,
    road,
    SHOP,
    EVENTS,
    MASTERY,
    levelOf,
    master,
    buy,
    resolve,
    EN,
  };
})(typeof window !== "undefined" ? window : globalThis);
