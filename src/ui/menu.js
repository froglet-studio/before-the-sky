/* Before the Sky — the screens around the drive: title, pilot and country, briefing, pause, the end.

     const M = TO.Menu.make(root, handlers)
     M.title() · M.pilots() · M.brief(m) · M.pause(m) · M.end(m, record) · M.hide()

   handlers: { start(opts), resume(), restart(), quit(), audio } */
(function (g) {
  "use strict";
  const TO = g.TO;
  const I = () => TO.Icons;
  const TIER_NAMES = {
    1: ["Calm", "Four posts, few foes. Learn the beat."],
    2: ["Rising", "Five posts. Brutes walk the land."],
    3: ["Tumult", "Six posts, four nests. The land fights back."],
  };
  const CONTROLS = [
    ["Drive / brake", "W S  or  ↑ ↓", "RT / LT"],
    ["Steer", "A D  or  ← →", "left stick"],
    ["Hop / vehicle move", "Space", "A"],
    ["Boost (1 AP)", "Shift", "RB"],
    ["Upheaval (ramp)", "1", "Y"],
    ["Arc (lightning)", "2  or  E", "X"],
    ["Fold (blink)", "3", "B"],
    ["Still (hold foes)", "4", "LB"],
    ["Tricks in the air", "W S tip · A D spin", "left stick"],
    ["Drift turbo", "hold Ctrl, let go", "hold LT while steering, let go"],
    ["Overdrive (when full)", "F", "d-pad up, or R3"],
    ["Focus (slow time)", "hold Q", "left stick click"],
    ["Look around", "—", "right stick"],
    ["Pause", "Esc", "Start"],
  ];

  function make(root, H) {
    let lastGoals = [];
    let opts = {
      pilot: "rosh",
      tier: 1,
      seed: 1 + Math.floor(Math.random() * 999),
    };
    try {
      Object.assign(
        opts,
        JSON.parse(localStorage.getItem("overland_opts") || "{}"),
      );
    } catch (e) {
      /* fine */
    }
    const save = () => {
      try {
        localStorage.setItem("overland_opts", JSON.stringify(opts));
      } catch (e) {
        /* fine */
      }
    };
    const bestWave = (p) => ((records().waves || {})[p] || 0);
    const records = () => {
      try {
        return JSON.parse(localStorage.getItem("overland_records") || "{}");
      } catch (e) {
        return {};
      }
    };
    const show = (html, cls) => {
      root.innerHTML = html;
      root.className = "menu show " + (cls || "");
      root.querySelectorAll("[data-go]").forEach((b) => {
        b.addEventListener("mouseenter", () => H.audio.ui("hover"));
        b.addEventListener("click", (e) => {
          H.audio.unlock();
          H.audio.ui("click");
          go(b.dataset.go, b.dataset.arg, e);
        });
      });
    };
    const hide = () => {
      root.className = "menu";
      root.innerHTML = "";
    };

    const hasRun = () => {
      try {
        const r = JSON.parse(localStorage.getItem("overland_run") || "null");
        return r && !r.over;
      } catch (e) {
        return false;
      }
    };
    function controlsTable() {
      return `<table class="controls"><tr><th></th><th>Keyboard</th><th>Gamepad</th></tr>${CONTROLS.map((r) => `<tr><td>${r[0]}</td><td><kbd>${r[1]}</kbd></td><td><kbd>${r[2]}</kbd></td></tr>`).join("")}</table>`;
    }
    function sound() {
      const v = H.audio.vol;
      const row = (k, name) =>
        `<label class="slider"><span>${name}</span><input type="range" min="0" max="1" step="0.05" value="${v[k]}" data-vol="${k}"></label>`;
      return `<div class="sound">${row("master", "Volume")}${row("music", "Music")}${row("sfx", "Effects")}${H.input ? `<button class="btn small" data-go="rumble">Controller rumble: ${H.input.rumbleOn() ? "on" : "off"}</button>` : ""}</div>`;
    }
    function bindSliders() {
      root
        .querySelectorAll("[data-vol]")
        .forEach((s) =>
          s.addEventListener("input", () =>
            H.audio.setVol(s.dataset.vol, +s.value),
          ),
        );
    }

    function title() {
      show(
        `<div class="title-wrap">
          <div class="logo"><div class="logo-main">BEFORE THE SKY</div><div class="logo-sub">TUMULT</div></div>
          <p class="tagline">The land is alive. The beat is a drum. Every sixth second, what the foes have marked comes down.</p>
          <div class="title-btns">
            ${hasRun() ? '<button class="btn big" data-go="continue">Continue expedition</button>' : ""}
            ${TO.Train.trained() ? "" : '<button class="btn big" data-go="train">First drive</button>'}
            <button class="btn ${hasRun() || !TO.Train.trained() ? "" : "big"}" data-go="pilots">Drive</button>
            ${TO.Train.trained() ? '<button class="btn" data-go="quick">Quick rally</button>' : ""}
            ${TO.Train.trained() ? '<button class="btn" data-go="train">First drive</button>' : ""}
            <button class="btn" data-go="guide">Field guide</button>
            <button class="btn" data-go="goals">Goals · ${TO.Goals.count()}/${TO.Goals.LIST.length}</button>
            <button class="btn" data-go="controls">Controls</button>
            <button class="btn" data-go="sound">Sound</button>
          </div>
          <div class="title-foot">A Froglet game set on Tumult · music and effects from Cosmic Shore</div>
        </div>`,
        "title",
      );
    }

    // the daily expedition: one seed per UTC day, the same for everyone
    const today = () => new Date().toISOString().slice(0, 10);
    const dailySeed = (d) => 1 + (Number(d.replace(/-/g, "")) % 997);
    const HEAT_TEXT = (h) =>
      h
        ? `Foes ${h * 10}% tougher, ${h} more elite${h > 1 ? "s" : ""} each leg${h >= 2 ? `, ${Math.floor(h / 2)} beat${h >= 4 ? "s" : ""} less daylight` : ""}.`
        : "The expedition as it comes.";
    function pilots() {
      const P = TO.Mission.PILOTS;
      const rec = records();
      const card = (k) => {
        const p = P[k];
        const C = TO.Mission.CASTS[p.el];
        const best = rec[`${k}:${opts.tier}`];
        return `<button class="pilot ${opts.pilot === k ? "on" : ""}" data-go="pick" data-arg="${k}" style="--scene:url('assets/scenes/${p.art}.webp')">
          <div class="pilot-scene"></div>
          <img class="pilot-face" src="assets/pilots/${p.art}.jpg" alt="">
          <div class="pilot-body">
            <div class="pilot-name">${p.name}</div>
            <div class="pilot-title">${p.title}</div>
            <div class="pilot-stats"><span>${I().icon(p.el, 16)} ${I().NAME[p.el]}</span><span>Hull ${p.hull}</span></div>
            ${(() => {
              const xp = (rec.xp || {})[k] || 0;
              const L = TO.Run.levelOf(xp);
              const M = TO.Run.MASTERY;
              const next = M[L];
              const prev = M[L - 1].xp;
              const pct = next
                ? Math.round((100 * (xp - prev)) / (next.xp - prev))
                : 100;
              return `<div class="pilot-level" title="${next ? `Level ${L + 1}: ${next.text}` : "Mastered"}"><span>Level ${L}</span><i><b style="width:${pct}%"></b></i></div>`;
            })()}
            <div class="pilot-line">${p.line}</div>
            <div class="pilot-cast">Element die favours <b>${C.name}</b></div>
            ${best ? `<div class="pilot-best">Best: lit in ${best} beats</div>` : ""}
          </div>
        </button>`;
      };
      show(
        `<div class="pick-wrap">
          <h2>Choose your pilot</h2>
          <div class="pilots">${Object.keys(P).map(card).join("")}</div>
          <div class="vehicles">${Object.keys(TO.Craft.VEHICLES)
            .map((k) => {
              const V = TO.Craft.VEHICLES[k];
              const on = (opts.vehicle || P[opts.pilot].vehicle) === k;
              const own = Object.keys(P).find((pk) => P[pk].vehicle === k);
              return `<button class="veh ${on ? "on" : ""}" data-go="veh" data-arg="${k}"><b>${V.name}</b><span>${V.text}</span><em>${TO.Mission.GUNS[k].name} · ${TO.Mission.GUNS[k].text}</em><em>${TO.Mission.MOVES[k].name} · ${TO.Mission.MOVES[k].text}</em>${own ? `<i>${P[own].name}'s own</i>` : ""}</button>`;
            })
            .join("")}</div>
          <div class="pick-row">
            <div class="kinds">${["posts", "salvage", "hunt", "convoy", "rally", "boss", "survive"].map((k) => `<button class="kindb ${(opts.kind || "posts") === k ? "on" : ""}" data-go="kind" data-arg="${k}">${{ posts: "Signal posts", salvage: "Salvage", hunt: "Nest hunt", convoy: "Convoy", rally: "Rally", boss: "Boss", survive: "Survival" }[k]}</button>`).join("")}</div>
            <div class="kinds allies"><span>Squadmate</span>${["", ...Object.keys(P).filter((k) => k !== opts.pilot)].map((k) => `<button class="kindb ${(opts.ally || "") === k ? "on" : ""}" data-go="ally" data-arg="${k}">${k ? P[k].name : "None"}</button>`).join("")}</div>
            <div class="kinds allies"><span>Paint</span>${TO.Goals.paints().map((p) => `<button class="kindb ${(opts.paint || "") === p.id ? "on" : ""}" data-go="paint" data-arg="${p.id}"><i class="swatch" style="background:${p.id || "linear-gradient(135deg,#ffd34d,#5fe8ff)"}"></i>${p.name}</button>`).join("")}</div>
            <div class="tiers">${[1, 2, 3].map((t) => `<button class="tier ${opts.tier === t ? "on" : ""}" data-go="tier" data-arg="${t}"><b>${TIER_NAMES[t][0]}</b><span>${TIER_NAMES[t][1]}</span></button>`).join("")}</div>
            <div class="country">
              <div class="country-lbl">Country</div>
              <div class="country-n">No. ${opts.seed}</div>
              <button class="btn small" data-go="reroll">New country</button>
            </div>
          </div>
          ${
            (rec.heat || 0) > 0
              ? `<div class="heats"><span>Expedition heat</span>${Array.from({ length: Math.min(5, rec.heat) + 1 }, (_, h) => `<button class="heat ${(opts.heat || 0) === h ? "on" : ""}" data-go="heat" data-arg="${h}" title="${HEAT_TEXT(h)}">${h}</button>`).join("")}<em>${HEAT_TEXT(opts.heat || 0)}</em></div>`
              : ""
          }
          <div class="pick-btns">
            <button class="btn" data-go="title">Back</button>
            <button class="btn" data-go="start">Single run</button>
            <button class="btn" data-go="daily" title="Everyone gets the same countries today">Daily · ${today()}</button>
            <button class="btn big" data-go="expedition">Expedition · ${TO.Run.LEGS.length} legs</button>
          </div>
        </div>`,
        "pick",
      );
    }

    const bossOf = (m) =>
      (m.foes.find((f) => TO.Mission.FOES[f.type].boss) || { type: "maw" })
        .type;
    function brief(m) {
      const P = TO.Mission.PILOTS[m.pilot];
      show(
        `<div class="brief">
          <div class="brief-head">${m.leg != null ? `Leg ${m.leg + 1} of ${TO.Run.LEGS.length} · ${m.legName}` : `${TIER_NAMES[m.tier][0]} · Country No. ${m.seed}`}</div>
          <h2>${m.kind === "rally" ? `Race three Marauders through ${m.posts.length} gates` : m.kind === "survive" ? "Hold out as long as you can" : m.kind === "posts" ? `Light ${m.posts.length} signal posts before nightfall` : m.kind === "hunt" ? `Break ${m.posts.length} nests before nightfall` : m.kind === "salvage" ? `Gather ${m.posts.length} caches before nightfall` : `Bring down ${TO.Mission.FOES[bossOf(m)].name}`}</h2>
          ${m.kind !== "posts" ? `<p class="brief-goal">${m.kind === "rally" ? "Drive through the gates in order; only the next one counts, and the arrow points to it. Three rival rigs race the same gates and strafe anyone near them on the drum. Wreck one and it is out of the race, but each is built tough. Cross the last gate first. There is no nightfall." : m.kind === "hunt" ? "Nests breed foes every few beats. Ram them, shoot them, slam them." : m.kind === "salvage" ? "Drive through each glowing cache to take it, at any time. Each gives a minted AP. The clock is shorter." : m.kind === "survive" ? `A wave comes every fourth beat, larger and stranger each time; every fourth wave brings an elite. Four mend caches give 4 hull and come back eight beats after you take one. There is no nightfall: the score is how long you last.${bestWave(m.pilot) ? ` Your best with this pilot: wave ${bestWave(m.pilot)}.` : ""}` : m.kind === "convoy" ? "The convoy rolls toward each waystone while you are within 60 m of it, and waits if you go further. Foes mark where it will be at the drum: fell or hold them first. If it is lost, so is the leg." : bossOf(m) === "warlord" ? "Three anchor posts shield the Warlord: every unlit anchor divides the damage it takes. It is a war rig that circles at range and turns slowly. It lays a broadside, a wall of marks across your road with one gap; every third beat it charges down a long lane. Furious, it calls two Marauders. Get alongside it, not in front." : bossOf(m) === "coil" ? "Three anchor posts shield the Coil: every unlit anchor divides the damage it takes. It strikes the road you drove a moment ago, so never double back, and one mark always waits ahead of you. Every fourth beat it dives and bursts up under where you are going, then lies open for a beat: hit it then." : bossOf(m) === "crown" ? "Three anchor posts shield the Stormcrown: every unlit anchor divides the damage it takes. It flies out of reach of a ram and cages you in rings of marks with one gap. Every third beat it dives into a great mark and stays grounded for a beat: that is when to ram it." : "Three anchor posts shield the Maw: every unlit anchor divides the damage it takes. Light them at the downbeat, then ram, slam and shoot it down. It stomps, it furrows the ground in lines of marks, and it calls its brood."}</p>` : ""}
          ${(() => {
            const el = m.foes.filter((f) => f.elite);
            return el.length || m.heat
              ? `<p class="brief-goal">${m.heat ? `<b>Heat ${m.heat}.</b> ` : ""}${el.length ? `${el.length} elite${el.length > 1 ? "s" : ""} here: ${[...new Set(el.map((f) => TO.Mission.AFFIXES[f.elite].name))].join(", ")}.` : ""}</p>`
              : "";
          })()}
          <ol class="rules">
            <li><b>The beat.</b> Every 6 seconds the drum falls.${m.clock < 9999 ? ` You have ${m.clock} beats.` : ""}</li>
            ${m.kind === "rally" ? "<li><b>Gates</b> count the moment you pass through the next one, at any time.</li>" : m.kind === "survive" ? "<li><b>Mend caches</b> heal 4 hull when you drive through them.</li>" : "<li><b>Posts</b> light when you are inside their ring <i>at the downbeat</i>. Each heals your hull.</li>"}
            <li><b>Foes mark the ground</b> with circles. Two-thirds into the beat the marks are set; at the downbeat they land. Be out of every circle, or in the air.</li>
            <li><b>Dice.</b> Four roll each beat: AP for Boost, element dice for casts. ${P.name}'s element die favours ${I().icon(P.el, 14)} ${TO.Mission.CASTS[P.el].name}.</li>
          </ol>
          <div class="brief-casts">${["M", "C", "S", "T"]
            .map(
              (e) =>
                `<div class="bc"><div class="bc-h">${I().icon(e, 18)} <b>${["M", "C", "S", "T"].indexOf(e) + 1} · ${TO.Mission.castOf(m, e).name}</b></div><div>${TO.Mission.castOf(m, e).text(m.ranks[e])}</div></div>`,
            )
            .join("")}</div>
          <button class="btn big" data-go="go">Drive <span class="kbd-hint">(any key)</span></button>
        </div>`,
        "brief",
      );
    }

    function pause() {
      show(
        `<div class="pause">
          <h2>Paused</h2>
          <div class="pause-btns">
            <button class="btn big" data-go="resume">Resume</button>
            <button class="btn" data-go="restart">Restart</button>
            <button class="btn" data-go="quit">Quit to title</button>
          </div>
          ${sound()}
          ${controlsTable()}
        </div>`,
        "pause",
      );
      bindSliders();
    }

    function end(m, rec) {
      const s = m.stats;
      let waveRec = false;
      if (m.kind === "survive") {
        const r = records();
        r.waves = r.waves || {};
        if ((m.wave || 0) > (r.waves[m.pilot] || 0)) {
          r.waves[m.pilot] = m.wave;
          waveRec = true;
          try {
            localStorage.setItem("overland_records", JSON.stringify(r));
          } catch (e) {
            /* fine */
          }
        }
        rec = waveRec;
      }
      const head = m.kind === "survive"
        ? `WAVE ${m.wave}`
        : m.won
        ? "THE WAY IS OPEN"
        : /wreck/.test(m.why)
          ? "WRECKED"
          : /sank/.test(m.why)
            ? "SUNK"
            : "NIGHTFALL";
      const lit = m.posts.filter((p) => p.lit).length;
      show(
        `<div class="end ${m.won ? "won" : "lost"}">
          <div class="end-head">${head}</div>
          <div class="end-why">${m.why}${rec ? ' <b class="newrec">New best!</b>' : ""}</div>
          ${TO.Goals.metHtml(lastGoals)}
          <div class="end-score">${m.score.toLocaleString()}<span>score · best combo ×${m.combo.best}</span></div>
          <div class="end-stats">
            <div><b>${lit}/${m.posts.length}</b><span>goals done</span></div>
            <div><b>${m.beat.n}</b><span>beats</span></div>
            <div><b>${s.kills}</b><span>foes felled</span></div>
            <div><b>${s.rams}</b><span>rams</span></div>
            <div><b>${s.casts}</b><span>casts</span></div>
            <div><b>${s.dodged}</b><span>marks dodged in the air</span></div>
            <div><b>${s.air.toFixed(1)} s</b><span>airtime</span></div>
            <div><b>${s.taken}</b><span>hull lost</span></div>
            ${s.smashed ? `<div><b>${s.smashed}</b><span>spires smashed</span></div>` : ""}
            ${s.juggles ? `<div><b>${s.juggles}</b><span>juggles</span></div>` : ""}
            ${s.relics ? `<div><b>${s.relics}</b><span>weapon crates</span></div>` : ""}
            ${s.pods ? `<div><b>${s.pods}</b><span>ember pods burst</span></div>` : ""}
            ${s.skykills ? `<div><b>${s.skykills}</b><span>sky kills</span></div>` : ""}
            ${s.drafts ? `<div><b>${s.drafts}</b><span>slipstream slingshots</span></div>` : ""}
            ${(() => {
              const r = m.foes.filter((f) => (f.type === "marauder" || f.type === "juggernaut") && !f.alive).length;
              return r ? `<div><b>${r}</b><span>rigs wrecked</span></div>` : "";
            })()}
          </div>
          <div class="end-btns">
            <button class="btn" data-go="pilots">Pilots</button>
            <button class="btn" data-go="again">Same country</button>
            <button class="btn" data-go="newland">New country</button>
            ${m.won && m.tier < 3 ? '<button class="btn big" data-go="next">Next tier</button>' : '<button class="btn big" data-go="again">Again</button>'}
          </div>
        </div>`,
        "end",
      );
    }

    /** Between legs: the haven. A third of the damage is mended; a choice on the road, a shop for shards, and the cards. */
    function haven(run, m) {
      const mx = TO.Run.maxHull(run);
      const b = run.build;
      const next = TO.Run.legOf(run, run.leg + 1);
      const base = TO.Run.LEGS[run.leg + 1];
      const KN = { posts: "signal posts", salvage: "salvage", hunt: "nest hunt", convoy: "convoy", boss: "boss" };
      const forkOpt = (L, i, on) =>
        `<button class="btn road-opt fork ${on ? "on" : ""}" data-go="road" data-arg="${i}"><b>${L.name}</b><span>${KN[L.kind]}${L.weather ? ` · ${L.weather}` : ""}${L.heat ? ` · heat +${L.heat}` : ""}${L.tier > base.tier ? " · harder country" : ""}${L.bonus ? ` · <i class="shard-ic"></i>+${L.bonus} shards if crossed` : " · the usual way"}</span></button>`;
      const fork =
        base && base.alt
          ? `<div class="road fork-box"><div class="road-title">The road forks</div><div class="road-opts">${forkOpt(base, 0, next === base)}${forkOpt(Object.assign({}, base, base.alt), 1, next !== base)}</div></div>`
          : "";
      const card = (k, i) => {
        const C = TO.Run.CARDS[k];
        const ic = C.el === "E" ? TO.Mission.PILOTS[run.pilot].el : C.el;
        return `<button class="card el-${ic}" data-go="choose" data-arg="${i}">
          <div class="card-icon">${C.ally ? `<img class="card-face" src="assets/pilots/${TO.Mission.PILOTS[C.ally].art}.jpg" alt="">` : I().icon(ic, 34)}</div>
          <div class="card-name">${C.name}</div>
          <div class="card-text">${C.text(b)}</div>
          <div class="card-key">${["1", "2", "3"][i]}</div>
        </button>`;
      };
      const E = run.event && TO.Run.EVENTS[run.event.k];
      const road = E
        ? `<div class="road">
            <div class="road-title">${E.title}</div>
            <p>${E.text}</p>
            ${
              run.event.done
                ? `<div class="road-done">${E.opts[run.event.pick].label}: ${E.opts[run.event.pick].text}</div>`
                : `<div class="road-opts">${E.opts
                    .map((o, i) => {
                      const ok = !o.can || o.can(run);
                      return `<button class="btn road-opt" data-go="event" data-arg="${i}" ${ok ? "" : "disabled"}><b>${o.label}</b><span>${o.text}</span></button>`;
                    })
                    .join("")}</div>`
            }
          </div>`
        : "";
      const shop = Object.keys(TO.Run.SHOP)
        .map((k) => {
          const S = TO.Run.SHOP[k];
          const c = S.cost(run);
          const ok = S.can(run) && run.shards >= c;
          return `<button class="btn shop-item" data-go="buy" data-arg="${k}" ${ok ? "" : "disabled"}><b>${S.name}</b><span>${S.text(run)}</span><em><i></i>${c}</em></button>`;
        })
        .join("");
      const chooseText =
        run.picks > 1
          ? "Choose two"
          : run.taken.length && run.offer.length < 3
            ? "Choose one more"
            : "Choose one";
      show(
        `<div class="haven">
          <div class="end-head">LEG ${run.leg + 1} CLEARED</div>
          <div class="end-why">${m.why} · ${m.stats.kills} foes felled · ${m.stats.tricks} tricks${m.score ? ` · ${m.score.toLocaleString()} points` : ""}</div>
          ${TO.Goals.metHtml(lastGoals)}
          <h2>The haven</h2>
          <div class="haven-hull"><span>Hull</span><div class="hull-bar"><i style="width:${(100 * run.hull) / mx}%"></i><span>${run.hull} / ${mx}</span></div><em class="haven-shards"><i></i>${run.shards} shards</em></div>
          <div class="haven-build">${["M", "C", "S", "T"].map((e) => `<span>${I().icon(e, 14)} ${(b.variant && b.variant[e] ? TO.Mission.VARIANTS : TO.Mission.CASTS)[e].name} ${"I".repeat(b.ranks[e])}</span>`).join("")}<span>Dice: ${4 - b.dice.el - b.dice.omni} d20 · ${b.dice.el} d8${b.dice.omni ? ` · ${b.dice.omni} d12` : ""}</span></div>
          ${fork}
          <div class="haven-mid">${road}<div class="shop"><div class="road-title">Spend shards</div>${shop}</div></div>
          <p class="haven-lead">${chooseText}, then on to <b>${next.name}</b>${next.boss ? `, where ${TO.Mission.FOES[TO.Run.BOSSES[run.seed % TO.Run.BOSSES.length]].name} waits` : ""}.</p>
          <div class="cards">${run.offer.map(card).join("")}</div>
        </div>`,
        "haven",
      );
    }

    /** The expedition is over: how far it went. */
    function runEnd(run) {
      const legs = TO.Run.LEGS;
      let unlocked = "";
      const total = run.results.reduce((a, r) => a + (r.score || 0), 0);
      if (!run.xpGiven) {
        // mastery: a thousand points is one; a won expedition counts half again
        run.xpGiven = 1;
        const r = records();
        r.xp = r.xp || {};
        const before = r.xp[run.pilot] || 0;
        const gain = Math.round((total / 1000) * (run.won ? 1.5 : 1));
        r.xp[run.pilot] = before + gain;
        try {
          localStorage.setItem("overland_records", JSON.stringify(r));
        } catch (e) {
          /* fine */
        }
        const L0 = TO.Run.levelOf(before);
        const L1 = TO.Run.levelOf(before + gain);
        unlocked += `<div class="heat-unlock">${TO.Mission.PILOTS[run.pilot].name} +${gain} mastery${L1 > L0 ? ` · <b>Level ${L1}</b>: ${TO.Run.MASTERY[L1 - 1].text}` : ""}</div>`;
      }
      if (run.daily) {
        const r = records();
        r.daily = r.daily || {};
        const best = r.daily[run.daily] || 0;
        if (total > best) r.daily[run.daily] = total;
        try {
          localStorage.setItem("overland_records", JSON.stringify(r));
        } catch (e) {
          /* fine */
        }
        unlocked += `<div class="heat-unlock">Daily ${run.daily}: ${total > best ? "a new best for today" : `today's best is ${best.toLocaleString()}`}</div>`;
      }
      if (run.won) {
        const r = records();
        if ((r.heat || 0) < Math.min(5, (run.heat || 0) + 1)) {
          r.heat = Math.min(5, (run.heat || 0) + 1);
          unlocked += `<div class="heat-unlock">Heat ${r.heat} unlocked: ${HEAT_TEXT(r.heat)}</div>`;
          try {
            localStorage.setItem("overland_records", JSON.stringify(r));
          } catch (e) {
            /* fine */
          }
        }
      }
      show(
        `<div class="end ${run.won ? "won" : "lost"}">
          <div class="end-head">${run.won ? "THE TUMULT IS CROSSED" : "THE EXPEDITION ENDS"}</div>
          <div class="end-why">${TO.Mission.PILOTS[run.pilot].name} ${run.won ? "crossed every country." : `fell in ${TO.Run.legOf(run, run.results.length - 1).name}.`}</div>
          ${TO.Goals.metHtml(lastGoals)}
          <div class="legs">${legs
            .map((L, i) => {
              const r = run.results[i];
              return `<div class="leg ${r ? (r.won ? "won" : "lost") : ""}"><b>${i + 1}</b><span>${TO.Run.legOf(run, i).name}</span><em>${r ? (r.won ? `${r.beats} beats · ${r.kills} felled` : "fell here") : ""}</em></div>`;
            })
            .join("")}</div>
          ${unlocked}
          <div class="end-score">${run.results.reduce((a, r) => a + (r.score || 0), 0).toLocaleString()}<span>expedition score${run.heat ? ` · heat ${run.heat}` : ""} · best combo ×${Math.max(0, ...run.results.map((r) => r.combo || 0))}</span></div>
          <div class="end-stats"><div><b>${run.taken.length}</b><span>cards taken</span></div><div><b>${run.results.reduce((a, r) => a + r.kills, 0)}</b><span>foes felled</span></div><div><b>${run.results.reduce((a, r) => a + r.tricks, 0)}</b><span>tricks</span></div></div>
          <div class="end-btns">
            <button class="btn" data-go="title">Title</button>
            <button class="btn" data-go="pilots">Pilots</button>
            <button class="btn big" data-go="expedition">New expedition</button>
          </div>
        </div>`,
        "end",
      );
    }

    function go(what, arg) {
      if (what === "pilots") pilots();
      else if (what === "title") title();
      else if (what === "gnote") return;
      else if (what === "quick")
        // straight into a tier 2 rally on a new course, with the pilot, vehicle and paint last chosen
        H.start(Object.assign({}, opts, { kind: "rally", tier: 2, seed: 1 + Math.floor(Math.random() * 997) }));
      else if (what === "train")
        H.start({ pilot: "rosh", tier: 1, seed: 7, kind: "posts", clockBonus: 40, train: true });
      else if (what === "goals") show(TO.Goals.render(), "pause");
      else if (what === "paint") {
        opts.paint = arg;
        save();
        pilots();
      }
      else if (what === "guide") show(TO.Guide.render(arg), "pause");
      else if (what === "controls")
        show(
          `<div class="pause"><h2>Controls</h2>${controlsTable()}<button class="btn" data-go="title">Back</button></div>`,
          "pause",
        );
      else if (what === "sound") {
        show(
          `<div class="pause"><h2>Sound</h2>${sound()}<button class="btn" data-go="title">Back</button></div>`,
          "pause",
        );
        bindSliders();
      } else if (what === "rumble") {
        H.input.setRumble(!H.input.rumbleOn());
        const b = root.querySelector('[data-go="rumble"]');
        if (b)
          b.textContent = `Controller rumble: ${H.input.rumbleOn() ? "on" : "off"}`;
      } else if (what === "veh") {
        opts.vehicle = arg;
        save();
        pilots();
      } else if (what === "pick") {
        opts.pilot = arg;
        opts.vehicle = null; // a pilot comes with their own vehicle until another is chosen
        save();
        pilots();
      } else if (what === "tier") {
        opts.tier = +arg;
        save();
        pilots();
      } else if (what === "ally") {
        opts.ally = arg || undefined;
        save();
        pilots();
      } else if (what === "kind") {
        opts.kind = arg;
        save();
        pilots();
      } else if (what === "heat") {
        opts.heat = +arg;
        save();
        pilots();
      } else if (what === "reroll") {
        opts.seed = 1 + Math.floor(Math.random() * 999);
        save();
        pilots();
      } else if (what === "start" || what === "again") H.start(opts);
      else if (what === "newland") {
        opts.seed = 1 + Math.floor(Math.random() * 999);
        save();
        H.start(opts);
      } else if (what === "next") {
        opts.tier = Math.min(3, opts.tier + 1);
        save();
        H.start(opts);
      } else if (what === "daily") {
        H.expedition(
          Object.assign({}, opts, {
            seed: dailySeed(today()),
            daily: today(),
            heat: 0,
          }),
        );
      } else if (what === "expedition") {
        // an expedition's squadmate is earned at a haven, not brought
        opts.seed = 1 + Math.floor(Math.random() * 999);
        save();
        H.expedition(opts);
      } else if (what === "continue") H.continueRun();
      else if (what === "choose") H.choose(+arg);
      else if (what === "event") H.event(+arg);
      else if (what === "buy") H.buy(arg);
      else if (what === "road") H.road(+arg);
      else if (what === "go") H.go();
      else if (what === "resume") H.resume();
      else if (what === "restart") H.restart();
      else if (what === "quit") H.quit();
    }

    // gamepad: move focus between buttons, A presses, B goes back
    function pad(inp) {
      if (!root.classList.contains("show")) return;
      const btns = Array.from(
        root.querySelectorAll("[data-go]:not([disabled])"),
      );
      if (!btns.length) return;
      let i = btns.indexOf(document.activeElement);
      if (inp.nav) {
        if (i < 0)
          i = Math.max(
            0,
            btns.findIndex((b) => b.classList.contains("big")),
          );
        else {
          // the nearest button in the pressed direction
          const r0 = btns[i].getBoundingClientRect();
          const c0 = [r0.left + r0.width / 2, r0.top + r0.height / 2];
          const dir = {
            up: [0, -1],
            down: [0, 1],
            left: [-1, 0],
            right: [1, 0],
          }[inp.nav];
          let best = -1;
          let bd = 1e9;
          btns.forEach((b, j) => {
            if (j === i) return;
            const r = b.getBoundingClientRect();
            const dx = r.left + r.width / 2 - c0[0];
            const dy = r.top + r.height / 2 - c0[1];
            const along = dx * dir[0] + dy * dir[1];
            if (along <= 4) return;
            const d = along + Math.abs(dx * dir[1] + dy * dir[0]) * 2.5;
            if (d < bd) {
              bd = d;
              best = j;
            }
          });
          if (best >= 0) i = best;
        }
        btns[i].focus();
        H.audio.ui("hover");
      }
      const pick = { M: 1, C: 2, S: 3 }[inp.act];
      if (pick && root.classList.contains("haven") && !inp.padAct) {
        const b = root.querySelector(
          `[data-go="choose"][data-arg="${pick - 1}"]`,
        );
        if (b) return b.click();
      }
      if (inp.tab) {
        // LB / RB: the next tab in the field guide, or the next pilot on the pilot screen
        const tabs = Array.from(root.querySelectorAll('[data-go="guide"]'));
        const on = tabs.findIndex((b) => b.classList.contains("on"));
        if (tabs.length && on >= 0) {
          tabs[(on + inp.tab + tabs.length) % tabs.length].click();
          H.audio.ui("hover");
          return;
        }
        const ps = Array.from(root.querySelectorAll('[data-go="pick"]'));
        const po = ps.findIndex((b) => b.classList.contains("on"));
        if (ps.length && po >= 0) {
          ps[(po + inp.tab + ps.length) % ps.length].click();
          H.audio.ui("hover");
          return;
        }
      }
      if (inp.ok) {
        const b =
          i >= 0
            ? btns[i]
            : btns.find((x) => x.classList.contains("big")) || btns[0];
        b.click();
      }
      if (inp.back) {
        const back = btns.find(
          (b) =>
            ["title", "resume", "pilots"].includes(b.dataset.go) &&
            !b.classList.contains("big"),
        );
        if (back) back.click();
      }
    }

    return {
      title,
      pilots,
      brief,
      pause,
      end,
      haven,
      runEnd,
      hide,
      pad,
      opts: () => opts,
      setGoals: (g) => (lastGoals = g || []),
      records,
      saveRecord: (k, v) => {
        const r = records();
        const better = !r[k] || v < r[k];
        if (better) r[k] = v;
        try {
          localStorage.setItem("overland_records", JSON.stringify(r));
        } catch (e) {
          /* fine */
        }
        return better;
      },
    };
  }
  TO.Menu = { make };
})(typeof window !== "undefined" ? window : globalThis);
