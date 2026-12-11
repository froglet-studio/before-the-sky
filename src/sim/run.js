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
    { tier: 2, kind: "salvage", name: "The Scrapfields" },
    { tier: 2, kind: "hunt", name: "The Nesting Hills" },
    { tier: 3, kind: "posts", name: "The Long Dark" },
    { tier: 3, kind: "boss", name: "The Heart of the Tumult", boss: true },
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
  });

  const EN = { M: "Mass", C: "Charge", S: "Space", T: "Time" };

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
    beacon: {
      el: "A",
      name: "Beacon Tuning",
      max: (b) => !b.reach,
      text: () => "Posts light from 4 m further out.",
      apply: (b) => (b.reach = 4),
    },
  };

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
      leg: 0,
      legs: LEGS.length,
      hull: TO.Mission.PILOTS[pilot].hull,
      build: baseBuild(),
      rngs: { offer: seed * 7 + 5 },
      offer: null,
      taken: [],
      results: [],
      over: false,
      won: false,
    };
  }
  const maxHull = (run) => TO.Mission.PILOTS[run.pilot].hull + run.build.hull;

  function missionOpts(run) {
    const L = LEGS[run.leg];
    return {
      seed: run.seed * 101 + run.leg * 17 + 3,
      tier: L.tier,
      kind: L.kind,
      bossType: run.seed % 2 ? "maw" : "crown",
      pilot: run.pilot,
      vehicle: run.vehicle,
      build: run.build,
      hull: run.hull,
      boss: !!L.boss,
      leg: run.leg,
      legName: L.name,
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
    });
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
    // the haven mends half of what was lost
    const mx = maxHull(run);
    run.hull = Math.min(mx, m.hull + Math.ceil((mx - m.hull) / 2));
    run.offer = offer(run);
    return run;
  }

  /** Three different cards the build can still take; a cast rank for the pilot's own element is likelier. */
  function offer(run) {
    const b = run.build;
    const el = TO.Mission.PILOTS[run.pilot].el;
    const open = Object.keys(CARDS).filter((k) => CARDS[k].max(b));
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
    run.offer = null;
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
    EN,
  };
})(typeof window !== "undefined" ? window : globalThis);
