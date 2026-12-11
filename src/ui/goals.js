/* Goals: things worth trying, met once and kept. Each goal met counts toward paints for the craft.
   Kept in localStorage (overland_goals) as { id: "YYYY-MM-DD" }. */
(function () {
  const TO = (window.TO = window.TO || {});
  const KEY = "overland_goals";

  const bossOf = (m) => {
    const p = m.posts.find((x) => x.kind === "boss");
    const f = p && m.foes.find((x) => x.id === p.foe);
    return f ? f.type : "";
  };

  // each test reads a finished mission (or, with run, a finished expedition)
  const LIST = [
    { id: "chain10", name: "Chain of ten", text: "Reach a ×10 combo.", test: (m) => m.combo.best >= 10 },
    { id: "grove", name: "Grove breaker", text: "Smash 12 crystal spires in one mission.", test: (m) => m.stats.smashed >= 12 },
    { id: "arsenal", name: "Arsenal", text: "Take 3 weapon crates in one mission.", test: (m) => m.stats.relics >= 3 },
    { id: "pods", name: "Chain reaction", text: "Burst 4 ember pods in one mission.", test: (m) => m.stats.pods >= 4 },
    { id: "rigs", name: "Road warrior", text: "Wreck 2 Marauders in one mission.", test: (m) => m.foes.filter((f) => f.type === "marauder" && !f.alive).length >= 2 },
    { id: "jug", name: "Giant killer", text: "Wreck a Juggernaut.", test: (m) => m.foes.some((f) => f.type === "juggernaut" && !f.alive) },
    { id: "warlord", name: "Warbreaker", text: "Bring down the Warlord.", test: (m) => m.won && bossOf(m) === "warlord" },
    { id: "rings", name: "Ringmaster", text: "Fly through 4 sky rings in one mission.", test: (m) => m.stats.rings >= 4 },
    { id: "skykill", name: "Dive bomber", text: "Make 8 sky kills in one mission.", test: (m) => m.stats.skykills >= 8 },
    { id: "draft", name: "Slipstreamer", text: "Slingshot out of a rig's slipstream 3 times in one mission.", test: (m) => m.stats.drafts >= 3 },
    { id: "aircast", name: "Sky caster", text: "Make 5 air casts in one mission.", test: (m) => m.stats.aircasts >= 5 },
    { id: "rally", name: "Chequered flag", text: "Win a rally at tier 2 or 3.", test: (m) => m.kind === "rally" && m.won && m.tier >= 2 },
    { id: "juggler", name: "Juggler", text: "Juggle 6 thrown foes in one mission.", test: (m) => m.stats.juggles >= 6 },
    { id: "glide", name: "Long glide", text: "Glide for 6 seconds in one mission (Kitewing).", test: (m) => m.stats.glide >= 6 },
    { id: "air", name: "Highflyer", text: "Spend 30 seconds in the air in one mission.", test: (m) => m.stats.air >= 30 },
    { id: "wreck", name: "Wrecking crew", text: "Fell 25 foes in one mission.", test: (m) => m.stats.kills >= 25 },
    { id: "waves", name: "Unbroken", text: "Hold out to wave 15 in Survival.", test: (m) => m.kind === "survive" && m.wave >= 15 },
    { id: "convoy", name: "Safe passage", text: "Bring a convoy home.", test: (m) => m.won && m.kind === "convoy" },
    { id: "clean", name: "Untouched", text: "Win at Tumult (tier 3) losing 3 hull or less.", test: (m) => m.won && m.tier === 3 && m.stats.taken <= 3 },
    { id: "maw", name: "The Maw falls", text: "Bring down the Maw.", test: (m) => m.won && bossOf(m) === "maw" },
    { id: "crown", name: "The Stormcrown falls", text: "Bring down the Stormcrown.", test: (m) => m.won && bossOf(m) === "crown" },
    { id: "coil", name: "The Coil falls", text: "Bring down the Coil.", test: (m) => m.won && bossOf(m) === "coil" },
    { id: "across", name: "Across the Tumult", text: "Win an expedition.", run: (r) => r.won },
    { id: "fire", name: "Into the fire", text: "Win an expedition at heat 3 or more.", run: (r) => r.won && (r.heat || 0) >= 3 },
  ];

  // paints for the craft, each opened by a number of goals met
  const PAINTS = [
    { id: "", name: "Element", need: 0 },
    { id: "#ff6a3d", name: "Ember", need: 2 },
    { id: "#8fe6ff", name: "Glacier", need: 4 },
    { id: "#7dff8a", name: "Verdant", need: 6 },
    { id: "#ff5fd2", name: "Orchid", need: 8 },
    { id: "#fff3c4", name: "Pearl", need: 11 },
    { id: "#3a3550", name: "Obsidian", need: 14 },
    { id: "#ffd84a", name: "Sunflare", need: 17 },
  ];

  function load() {
    try {
      return JSON.parse(localStorage.getItem(KEY) || "{}") || {};
    } catch (e) {
      return {};
    }
  }
  function save(g) {
    try {
      localStorage.setItem(KEY, JSON.stringify(g));
    } catch (e) {
      /* a private window: goals last this visit only */
    }
  }
  function mark(pass) {
    const g = load();
    const day = new Date().toISOString().slice(0, 10);
    const met = LIST.filter((x) => !g[x.id] && pass(x));
    met.forEach((x) => (g[x.id] = day));
    if (met.length) save(g);
    return met;
  }
  /** Goals newly met by a finished mission. */
  function check(m) {
    return mark((x) => x.test && x.test(m));
  }
  /** Goals newly met by a finished expedition. */
  function checkRun(run) {
    return mark((x) => x.run && x.run(run));
  }
  const count = () => Object.keys(load()).length;
  const paints = () => PAINTS.filter((p) => count() >= p.need);

  function metHtml(met) {
    if (!met || !met.length) return "";
    return `<div class="goals-met">${met.map((x) => `<div><i>★</i><b>${x.name}</b><span>${x.text}</span></div>`).join("")}</div>`;
  }

  function render() {
    const g = load();
    const n = count();
    const next = PAINTS.find((p) => p.need > n);
    return `<div class="pause guide"><h2>Goals</h2>
      <p class="g-note">${n} of ${LIST.length} met.${next ? ` ${next.need - n} more to open the <b>${next.name}</b> paint.` : " Every paint is open."}</p>
      <div class="g-list">${LIST.map(
        (x) =>
          `<button class="g-entry goal ${g[x.id] ? "done" : ""}" data-go="gnote"><i class="g-star">${g[x.id] ? "★" : "☆"}</i><div><b>${x.name}</b><span>${x.text}</span></div></button>`,
      ).join("")}
      <h3>Paints</h3>
      <div class="paints">${PAINTS.map((p) => `<span class="paint ${n >= p.need ? "" : "locked"}"><i style="background:${p.id || "linear-gradient(135deg,#ffd34d,#5fe8ff)"}"></i>${p.name}${n >= p.need ? "" : ` · ${p.need}`}</span>`).join("")}</div>
      </div>
      <button class="btn" data-go="title">Back</button></div>`;
  }

  TO.Goals = { LIST, PAINTS, check, checkRun, count, paints, render, metHtml };
})();
