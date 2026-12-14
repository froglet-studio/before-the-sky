/* Shared etherion rules for every lab (and, later, the game): one table, so a contraption's crystal and a vessel's cast
   follow the same laws and convert by the same table. PROVISIONAL (VISION 9.3): every number here is a tuning knob.

   The five laws (the Atlas keeps their text; this file keeps only mechanics, which are not canon):
   I Ledger: units are never made or destroyed, only moved (or converted one for one, see `convert`); every strain has
      a mirror in whatever holds it.
   II Stretch and squeeze: tension shows more of an element, compression less; raising it costs the energy it holds;
      holding is free; changing the world drains the strain.
   III Downhill: uneven property pushes things (Mass toward the heavier side, Charge + to −, Space toward the squeezed
      side, Time bends paths toward the slower side). Bending makes the gradient: every machine starts as a bow.
   IV Lines: a body's state leaves it only along a field line (an electric field aims it, ~1/r² in the open; a magnetic
      field confines it into a channel).
   V Doors: acid opens, base shuts each element's door; heat shakes infusions loose, cold holds them.

   Load it before a lab's own files; it sets globalThis.ETHERION. */
(function (g) {
  "use strict";
  const E = (g.ETHERION = g.ETHERION || {});
  E.elements = ["M", "C", "S", "T"];
  E.names = { M: "Mass", C: "Charge", S: "Space", T: "Time", O: "Omni" };
  // the prototype's HUD colours (src/ui/style.css), which players already know
  E.colors = { M: "#e0533d", C: "#f2c14e", S: "#5ec8d8", T: "#b07cf0", O: "#ffffff" };
  // what each element is (the four plain meanings, already the game's stats)
  E.meaning = {
    M: "how much substance: weight and inertia",
    C: "how strongly it grips: voltage, the bite of a hit",
    S: "how much room: size, distance, reach",
    T: "how fast it runs: clock rate, ageing, reaction",
  };
  // Law V: each element's door is its own flow
  E.door = { M: "diffusion", C: "electrical conduction", S: "heat conduction", T: "fluidity" };
  // Law III: which way each element's unevenness pushes
  E.downhill = {
    M: "toward the heavier side (gravity)",
    C: "positive toward negative (current)",
    S: "toward the squeezed side, without pushing the ground (a slide)",
    T: "paths bend toward the slower side (light into glass)",
  };

  /* The rates. Shown property on a face: factor = exp(k × units × σ) for M, S, T (σ from −1 squeezed to +1 stretched);
     charge is linear and signed, k.C coulombs per unit at σ = 1. */
  E.rates = {
    joulesPerUnit: 200, // a rise in the world's energy that the strain cannot pay is billed in units at this rate
    shedRate: 240, // units/s a crystal sheds (stretched) or draws (squeezed) at full strain
    shedThreshold: 0.15, // below this strain a crystal holds
    k: { M: 0.03, S: 0.012, T: 0.012, C: 2e-6 },
    clamp: { M: [0.001, 50], S: [0.25, 4], T: [0.02, 20] },
    maxRate: { M: 3, S: 0.6, T: 6, C: 0.02 }, // the most a property moves per second (log-factor; C in coulombs/s)
    leak: { M: 0.003, C: 0.003, S: 0.003, T: 0.003 }, // fraction per second at leakRefC
    leakRefC: 15,
    leakDoubleC: 10, // heat is noise: the leak doubles every 10 °C…
    leakHeatMax: 4, // …up to this many times (the noise saturates; past it, an infusion is annealed only slowly)
    leakDoor: 5, // × 2^(open × leakDoor): acid lets an infusion out 32 times as fast, base holds it 32 times as long
    doorBits: 6, // an element's door is 2^(open × doorBits), open from −1 (base) to +1 (acid)
    diffusion: 0.02, // Downhill for infusion itself, across a joint, per second
  };

  /* What each material is to each element (round 4; PROVISIONAL, adopted by Garrett on 14 Dec 2026; the values stay tunable). The law is the same for all
     matter, factor = exp(k × take × units × σ); the material sets four things:
       give  how easily it strains under load (its `strength`, in each lab's own materials table)
       take  how strongly it shows a unit of each element (this table: 1 full, 0 refuses)
       hold  how long an infusion stays (× the leak: under 1 keeps, over 1 fades)
       pass  what crosses it (conduction, heat, light, field lines: each lab's materials table)
     One line each, so a player can keep them in mind: lead drinks Mass; copper carries Charge; soft and fibrous things
     swell with Space; glass, fired clay and old oak keep Time; timber takes anything but Charge; lodestone takes
     nothing and steers what passes. A material not listed takes everything fully and holds as timber does. */
  E.take = {
    //            Mass     Charge   Space    Time
    timber: { M: 1, C: 0.15, S: 0.7, T: 0.7 },
    oak: { M: 1, C: 0.15, S: 0.6, T: 1 },
    ash: { M: 1, C: 0.15, S: 1, T: 0.6 },
    cedar: { M: 1, C: 0.15, S: 1, T: 0.6 },
    spruce: { M: 1, C: 0.15, S: 0.7, T: 0.6 },
    reed: { M: 0.3, C: 0.15, S: 1, T: 0.6 },
    rock: { M: 1, C: 0.2, S: 0.3, T: 0.5 },
    terracotta: { M: 0.6, C: 0.2, S: 0.5, T: 1 },
    glass: { M: 0.4, C: 0.5, S: 0.4, T: 1 },
    felt: { M: 0.3, C: 0.3, S: 1, T: 0.6 },
    hide: { M: 0.5, C: 0.3, S: 1, T: 0.5 },
    silk: { M: 1, C: 0.3, S: 1, T: 0.5 },
    metal: { M: 1, C: 0.7, S: 0.3, T: 0.3 },
    steel: { M: 1, C: 0.8, S: 0.3, T: 0.3 },
    copper: { M: 0.6, C: 1, S: 0.4, T: 0.4 },
    lead: { M: 1.25, C: 0.3, S: 0.2, T: 0.3 },
    lodestone: { M: 0, C: 0, S: 0, T: 0 },
  };
  /* how long an infusion stays (× the leak; at 15 °C a unit's half-life is 3.9 min ÷ hold). Wide on purpose, so the
     difference can be seen: reed and silk fade in under half a minute (timers), felt and hide in a couple of minutes, timber and
     the metals in a few minutes, stone and lead in ten, glass and fired clay in most of an hour (stores). */
  E.hold = { terracotta: 0.1, glass: 0.1, rock: 0.4, lead: 0.4, lodestone: 0.4, felt: 2, hide: 2, reed: 10, silk: 10 };
  E.takeOf = (mat, el) => (E.take[mat] && E.take[mat][el] !== undefined ? E.take[mat][el] : 1);
  E.holdOf = (mat) => E.hold[mat] ?? 1;
  E.materialLine = {
    lead: "drinks Mass", metal: "takes Mass, carries some Charge", steel: "takes Mass, carries Charge", copper: "carries Charge best",
    timber: "takes anything but Charge", oak: "keeps Time", ash: "springs with Space", cedar: "roomy with Space", spruce: "light, takes Mass",
    reed: "Space and song; fades fast", rock: "takes Mass, holds long", terracotta: "keeps Time, holds longest", glass: "keeps Time, shows light",
    felt: "swells with Space; fades fast", hide: "swells with Space, bounces", silk: "holds gas, swells", lodestone: "takes nothing; steers field lines", crystal: "stores units",
  };

  /* Every handle on every element (the laws' interaction calculator). `law` names the law it comes from. */
  E.handles = {
    stretch: { law: "II", M: "heavier", C: "goes positive", S: "roomier, bigger", T: "runs fast, ages fast" },
    squeeze: { law: "II", M: "lighter", C: "goes negative", S: "smaller", T: "runs slow, keeps" },
    bend: {
      law: "II+III",
      M: "one face heavy, one light",
      C: "a battery: + face and − face",
      S: "slides toward the squeezed face; turns the wind",
      T: "bends light toward the slow face",
    },
    sound: { law: "II (rhythm)", M: "swings heavy and light", C: "arcs at each swing", S: "swells and shrinks: pumps", T: "strobes" },
    acid: { law: "V", M: "infusion diffuses freely", C: "conducts", S: "conducts heat", T: "flows thin" },
    base: { law: "V", M: "holds its infusion", C: "insulates", S: "insulates heat", T: "thickens" },
    heat: { law: "V", M: "leaks", C: "leaks", S: "leaks", T: "leaks; and infusion drifts to the cold side" },
    field: { law: "IV", M: "projects weight: pins what it hits", C: "projects charge", S: "projects room", T: "projects its clock" },
    magnet: { law: "IV", M: "confined: carried far", C: "confined: carried far", S: "confined", T: "confined" },
  };

  /* One element brought onto matter that holds another (a cast onto infused ground, a crystal shedding into an infused
     part): the incoming element acts as a handle on what is there (Mass presses = squeeze; Space swells = stretch;
     Charge puts a field across it = projects what it shows; Time slows it = holds it, it leaks and fades slower), and
     where `convert` lists the pair, the held element turns into the incoming one.

     Conversion (Garrett, 2026-12-13: "converting those effects of different elements"; PROVISIONAL, his call pending):
     conserved one unit for one, so the Ledger balances by total units, not per element. `rate` is the share of the held
     units that convert per unit brought in (1 = one for one, the whole held store at most). Both labs read this table. */
  E.incoming = { M: "squeeze", S: "stretch", C: "field", T: "hold" };
  E.convert = {
    // "C>M" reads "Charge brought onto Mass-laid matter"
    "C>M": { to: "C", rate: 1, name: "Live rock", text: "Charge turns Mass-laid matter into charged matter" },
    "S>M": { to: "S", rate: 1, name: "Hollow", text: "Space hollows Mass-laid matter: room where weight was" },
  };
  E.allowConversion = true; // a flag, so a lab (or Garrett) can turn conversion off and keep the handles
  E.react = function (incoming, held) {
    const handle = E.incoming[incoming];
    const fx = handle === "hold" ? "holds: leaks and fades slower" : E.handles[handle][held];
    const cv = E.allowConversion ? E.convert[`${incoming}>${held}`] : null;
    return {
      handle,
      law: handle === "hold" ? "V" : E.handles[handle].law,
      effect: `${E.names[held]}-laid matter ${fx}`,
      convert: cv ? { from: held, to: cv.to, rate: cv.rate, name: cv.name, text: cv.text } : null,
    };
  };
  /** convert n units of `from` held in a store (an object keyed by element) into `to`, one for one; returns how many */
  E.convertUnits = function (store, from, to, n) {
    const k = Math.max(0, Math.min(store[from] | 0, Math.floor(n)));
    store[from] -= k;
    store[to] = (store[to] | 0) + k;
    return k;
  };
})(typeof window !== "undefined" ? window : globalThis);
