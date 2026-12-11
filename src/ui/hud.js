/* Tumult: Overland — the HUD: the beat dial, hull, dice, casts, posts, minimap, markers and banners.

     const H = TO.Hud.make(root, view)
     H.setMission(m)
     H.update(m, events, dt, focus)
     H.banner(text, sub, kind)
     H.hint(text)        a short first-time hint (each shown once per browser) */
(function (g) {
  "use strict";
  const TO = g.TO;
  const I = () => TO.Icons;

  const CAST_KEYS = [
    {
      a: "hop",
      key: "Space",
      pad: "A",
      el: null,
      name: "Hop",
      text: "Jump. One hop a beat: time it to the drum and the marks pass under you.",
    },
    {
      a: "boost",
      key: "Shift",
      pad: "RB",
      el: "A",
      name: "Boost",
      text: "2.5 s of thrust. Costs 1 AP.",
    },
    { a: "M", key: "1", pad: "Y", el: "M", name: "Upheaval" },
    { a: "C", key: "2", pad: "X", el: "C", name: "Arc" },
    { a: "S", key: "3", pad: "B", el: "S", name: "Fold" },
    { a: "T", key: "4", pad: "LB", el: "T", name: "Still" },
  ];

  function make(root, view) {
    root.innerHTML = `
      <div class="hud-top">
        <div class="hud-posts" id="hPosts"></div>
        <div class="hud-beat" id="hBeat">
          <svg viewBox="0 0 120 120" width="120" height="120">
            <circle cx="60" cy="60" r="50" class="beat-track"/>
            <circle cx="60" cy="60" r="50" class="beat-arc" id="hArc" pathLength="100" stroke-dasharray="0 100"/>
            <line x1="60" y1="4" x2="60" y2="18" class="beat-plant" id="hPlantTick"/>
          </svg>
          <div class="beat-num" id="hClock">26</div>
          <div class="beat-lbl" id="hClockLbl">beats to nightfall</div>
          <div class="focus-bar" id="hFocus"><i></i></div>
        </div>
        <canvas class="hud-mini" id="hMini" width="180" height="180"></canvas>
      </div>
      <div class="boss-bar" id="hBoss"><div class="boss-name"><b id="hBossName">The Maw</b> <span id="hShield"></span></div><div class="boss-hp"><i id="hBossFill"></i></div></div>
      <div class="hud-markers" id="hMarkers"></div>
      <div class="hud-nums" id="hNums"></div>
      <div class="hud-combo" id="hCombo"><b></b><span>combo</span><i></i></div>
      <div class="hud-score" id="hScore">0</div>
      <div class="hud-shards" id="hShards" title="Shards: spend them at the haven"><i></i><span>0</span></div>
      <div class="hud-banner" id="hBanner"><div class="b-main"></div><div class="b-sub"></div></div>
      <div class="hud-hint" id="hHint"></div>
      <div class="hud-bottom">
        <div class="hud-hull">
          <img class="hull-face" id="hFace" alt="">
          <img class="ally-face" id="hAlly" alt="">
          <div>
            <div class="hull-name" id="hName"></div>
            <div class="hull-bar"><i id="hHullFill"></i><span id="hHullNum"></span></div>
            <div class="hull-speed"><b id="hSpeed">0</b> km/h <span id="hAir"></span></div>
            <div class="gun-row"><span class="gun-name" id="hGunName"></span><div class="gun-heat" id="hHeat"><i></i></div></div>
            <div class="od-row" id="hOd"><span class="od-name"></span><div class="od-bar"><i></i></div><kbd class="od-key"></kbd></div>
            <div class="buffs" id="hBuffs"></div>
          </div>
        </div>
        <div class="hud-dice">
          <div class="dice-row" id="hDice"></div>
          <div class="dice-lbl"><span id="hPool">15</span> in the pool · 4 roll each beat</div>
        </div>
        <div class="hud-casts" id="hCasts"></div>
      </div>
      <canvas class="hud-speed" id="hStreaks"></canvas>
      <div class="hud-vignette" id="hVig"></div>
      <div class="hud-speed" id="hLines"></div>
    `;
    const $ = (id) => root.querySelector("#" + id);
    const el = {
      gunName: $("hGunName"),
      lines: $("hLines"),
      od: $("hOd"),
      nums: $("hNums"),
      combo: $("hCombo"),
      score: $("hScore"),
      shards: $("hShards"),
      boss: $("hBoss"),
      bossFill: $("hBossFill"),
      shield: $("hShield"),
      bossName: $("hBossName"),
      heat: $("hHeat"),
      buffs: $("hBuffs"),
      posts: $("hPosts"),
      arc: $("hArc"),
      plantTick: $("hPlantTick"),
      clock: $("hClock"),
      beat: $("hBeat"),
      focus: $("hFocus"),
      mini: $("hMini"),
      markers: $("hMarkers"),
      banner: $("hBanner"),
      hint: $("hHint"),
      face: $("hFace"),
      name: $("hName"),
      hullFill: $("hHullFill"),
      hullNum: $("hHullNum"),
      speed: $("hSpeed"),
      air: $("hAir"),
      dice: $("hDice"),
      pool: $("hPool"),
      casts: $("hCasts"),
      vig: $("hVig"),
      streaks: $("hStreaks"),
    };
    // the plant tick sits at 65% of the way round
    const pa = TO.Mission.PLANT * Math.PI * 2;
    el.plantTick.setAttribute(
      "transform",
      `rotate(${(pa * 180) / Math.PI} 60 60)`,
    );

    el.casts.innerHTML = CAST_KEYS.map((k) => {
      const C = TO.Mission.CASTS[k.a];
      const tip = C ? C.text : k.text;
      return `<div class="cast" data-a="${k.a}" title="${tip}">
        <div class="cast-key"><span class="kb">${k.key}</span><span class="pb pb-${k.pad}">${k.pad}</span></div>
        ${k.el ? I().icon(k.el, 22) : '<svg class="ico" width="22" height="22" viewBox="0 0 24 24"><path fill="#b8ff7a" d="M12 2 20 12h-5v9H9v-9H4z"/></svg>'}
        <div class="cast-name">${k.name}</div>
      </div>`;
    }).join("");
    const castEls = Array.from(el.casts.querySelectorAll(".cast"));

    let m = null;
    let miniBase = null;
    let lastDice = "";
    let lastPosts = "";
    let bannerT = 0;
    let hintT = 0;
    let vig = 0;
    let markerEls = [];
    let arrowEl = null;
    let hullShown = -1;

    function buildMini(land) {
      const c = document.createElement("canvas");
      c.width = 128;
      c.height = 128;
      const x = c.getContext("2d");
      const img = x.createImageData(128, 128);
      for (let j = 0; j < 128; j++)
        for (let i = 0; i < 128; i++) {
          const wx = (i + 0.5) * 4;
          const wz = (j + 0.5) * 4;
          const h = land.h(wx, wz);
          const hx = land.h(wx + 4, wz) - land.h(wx - 4, wz);
          const shade = TO.clamp(0.75 - hx * 0.08, 0.35, 1.1);
          let r;
          let gg;
          let b;
          if (h < land.water) [r, gg, b] = [30, 110, 125];
          else if (h < land.water + 2) [r, gg, b] = [200, 170, 110];
          else if (h > 30) [r, gg, b] = [150, 120, 160];
          else [r, gg, b] = [110 + h * 2, 140 - h, 80 + h];
          const k = (j * 128 + i) * 4;
          img.data[k] = r * shade;
          img.data[k + 1] = gg * shade;
          img.data[k + 2] = b * shade;
          img.data[k + 3] = 255;
        }
      x.putImageData(img, 0, 0);
      return c;
    }

    // the first close look at a boss names it and says how it fights
    const BOSS_TELL = {
      maw: "shielded by the anchors · light them, then strike",
      crown: "it flies · ram it when it dives into its great mark",
      coil: "it dives and bursts up ahead · hit it while it lies open",
      warlord: "broadsides with one gap · a charge every third beat",
    };
    let bossMet = false;
    function setMission(mm) {
      m = mm;
      bossMet = false;
      const P = TO.Mission.PILOTS[m.pilot];
      el.face.src = `assets/pilots/${P.art}.jpg`;
      const allyImg = root.querySelector("#hAlly");
      if (m.ally) {
        allyImg.src = `assets/pilots/${TO.Mission.PILOTS[m.ally.pilot].art}.jpg`;
        allyImg.title = `${TO.Mission.PILOTS[m.ally.pilot].name}, your squadmate`;
        allyImg.style.display = "block";
      } else allyImg.style.display = "none";
      el.name.innerHTML = `${P.name} <span class="el-chip">${I().icon(P.el, 14)}</span>`;
      el.gunName.textContent = TO.Mission.GUNS[m.vehicle].name;
      // the hop button is the vehicle's own move
      const mv = TO.Mission.MOVES[m.vehicle] || TO.Mission.MOVES.buggy;
      const hb = castEls[0];
      hb.querySelector(".cast-name").textContent = mv.name;
      hb.title = `${mv.name}: ${mv.text}. One a beat: time it to the drum and the marks pass under you.`;
      // a cast swapped for its element's second spell shows that spell's name
      castEls.slice(2).forEach((ce) => {
        const C = TO.Mission.castOf(m, ce.dataset.a);
        ce.querySelector(".cast-name").textContent = C.name;
        ce.title = C.text(m.ranks[ce.dataset.a]);
      });
      el.od.querySelector(".od-name").textContent =
        TO.Mission.OVERDRIVES[P.el].name;
      el.od.className = "od-row el-" + P.el;
      miniBase = buildMini(m.land);
      lastDice = "";
      lastPosts = "";
      hullShown = -1;
      el.markers.innerHTML = "";
      el.nums.innerHTML = "";
      odTold = false;
      nums.length = 0;
      markerEls = m.posts.map(() => {
        const d = document.createElement("div");
        d.className = "marker";
        d.innerHTML = "<i></i><span></span>";
        el.markers.appendChild(d);
        return d;
      });
      arrowEl = document.createElement("div");
      arrowEl.className = "edge-arrow";
      arrowEl.innerHTML = "<i></i><span></span>";
      el.markers.appendChild(arrowEl);
    }

    function banner(main, sub, kind) {
      el.banner.querySelector(".b-main").textContent = main || "";
      el.banner.querySelector(".b-sub").textContent = sub || "";
      el.banner.className = "hud-banner show " + (kind || "");
      bannerT = kind === "big" ? 2.2 : 1.4;
    }
    const seenHints = (() => {
      try {
        return JSON.parse(localStorage.getItem("overland_hints") || "{}");
      } catch (e) {
        return {};
      }
    })();
    const hintQueue = [];
    let odTold = false;
    function hint(key, text, force) {
      if (seenHints[key] && !force) return false;
      seenHints[key] = 1;
      if (hintT > 2) {
        // one at a time: the newer waits its turn
        if (!hintQueue.some((h) => h[0] === key)) hintQueue.push([key, text]);
        return true;
      }
      try {
        localStorage.setItem("overland_hints", JSON.stringify(seenHints));
      } catch (e) {
        /* fine */
      }
      el.hint.innerHTML = text;
      el.hint.classList.add("show");
      hintT = 6.5;
      return true;
    }

    // floating numbers over what was hit: one per foe, gathered while hits keep coming
    const nums = [];
    function num(e, text, cls) {
      let n =
        e.id && nums.find((x) => x.id === e.id && x.age < 0.3 && x.cls === cls);
      if (n) {
        n.v += e.n;
        n.el.textContent = n.v >= 1 ? Math.round(n.v) : n.v.toFixed(1);
        n.age = 0;
        return;
      }
      if (nums.length > 36) {
        const old = nums.shift();
        old.el.remove();
      }
      const d = document.createElement("div");
      d.className = "num " + (cls || "");
      d.textContent = text;
      el.nums.appendChild(d);
      nums.push({
        id: e.id,
        v: e.n,
        el: d,
        age: 0,
        x: e.x,
        y: (e.y || m.land.h(e.x, e.z)) + 2.5,
        z: e.z,
        cls,
        dx: (Math.random() - 0.5) * 30,
      });
    }
    function stepNums(dt) {
      for (let i = nums.length - 1; i >= 0; i--) {
        const n = nums[i];
        n.age += dt;
        const life = n.cls === "feat" ? 1.3 : 0.9;
        if (n.age > life) {
          n.el.remove();
          nums.splice(i, 1);
          continue;
        }
        const p = view.project(
          n.x,
          n.y + n.age * (n.cls === "feat" ? 1.2 : 3),
          n.z,
        );
        if (!p) {
          n.el.style.display = "none";
          continue;
        }
        n.el.style.display = "block";
        n.el.style.opacity = String(Math.min(1, (life - n.age) * 3));
        n.el.style.transform = `translate(${p.x + n.dx * n.age}px, ${p.y}px) translate(-50%, -50%) scale(${1 + Math.max(0, 0.15 - n.age) * 3})`;
      }
    }

    // the first time each thing happens, a line on what it means
    const FIRST = {
      shot: () =>
        `<b>Your ${TO.Mission.GUNS[m.vehicle].name}</b> fires by itself at foes ahead. It heats as it fires; land a trick to vent it.`,
      overheat: () =>
        "<b>Overheated.</b> The gun is locked for two seconds. A clean trick landing vents it at once.",
      slamArmed: () =>
        "<b>Slam armed.</b> Drive off the ramp: where you land, the ground breaks under every foe near you.",
      charged: () =>
        "<b>Charged.</b> For a few seconds every ram hits +3 and sparks on to the next foe.",
      rift: () =>
        "<b>A rift stays open</b> where you folded from. It drags foes in and bursts at the downbeat.",
      still: () =>
        "<b>Held foes shatter:</b> rams, slams and fire on them hit twice as hard.",
      trick: () =>
        "<b>Tricks mint dice.</b> Air gives an AP; a spin or flip gives an Omni. In the air, steer to spin and tip the stick to flip.",
      feat: () =>
        "<b>Combo.</b> Kills, tricks, posts and dodges in quick succession build a chain: every eighth link mints an Omni.",
      cache: () =>
        "<b>Salvage</b> is taken by driving through it, any time. Each gives a minted AP.",
    };
    function onEvents(evs) {
      for (const e of evs) {
        if (e.t === "od")
          banner(e.name.toUpperCase(), "overdrive", "big bcast el-" + e.el);
        if (e.t === "turbo" && e.tier >= 2)
          banner("", ["", "", "super turbo", "ultra turbo"][e.tier], "good");
        if (e.t === "close") banner("", "close call", "good");
        if (e.t === "skykill") {
          banner("", "sky kill", "good");
          hint("skykill", "<b>Sky kill.</b> Fell a foe while you are high in the air for style points. Ramps and hops set them up; so does a Stomp.");
        }
        if (e.t === "focus") {
          banner("", "lance focused", "good");
          hint("focus", "<b>Focus.</b> The Needle Lance burns 15% hotter with each hit in a row on the same foe, up to +90%. Keep your nose on one target.");
        }
        if (e.t === "draft") {
          banner("", "slipstream · slingshot", "good");
          hint("draft", "<b>Slipstream.</b> Ride close behind a rolling rig and its wake pulls you along; hold it a moment and you slingshot out with a boost.");
        }
        if (e.t === "aircast") {
          banner("", "air cast · rank up", "good");
          hint("aircast", "<b>Air cast.</b> A spell cast high in the air works one rank higher. Ramps, rings and hops are spell boosters.");
        }
        if (e.t === "relic") {
          const R = TO.Mission.RELICS[e.kind];
          banner(R.name.toUpperCase(), "weapon crate", "good");
          hint("relic", `<b>${R.name}</b>: ${R.text} Yours for 10 s, and it gathers no heat. The crate refills in 45 s with the next weapon.`);
        }
        if (e.t === "feat" && m.od >= 1 && !odTold) {
          odTold = true;
          hint(
            "od",
            `<b>Overdrive is full.</b> Press <b>${root.classList.contains("pad") ? "d-pad up" : "F"}</b> to unleash ${TO.Mission.OVERDRIVES[TO.Mission.PILOTS[m.pilot].el].name}: ${TO.Mission.OVERDRIVES[TO.Mission.PILOTS[m.pilot].el].text}`,
          );
        }
        if (e.t === "driftTier" && e.tier === 1)
          hint(
            "drift",
            "<b>Drift turbo.</b> Hold the drift: the sparks turn blue, then orange, then violet. Let go for a free burst of speed.",
          );
        if (e.t === "shot") hint("gun", FIRST.shot());
        else if (e.t === "overheat") hint("overheat", FIRST.overheat());
        else if (e.t === "cast" && e.el === "M")
          hint("slam", FIRST.slamArmed());
        else if (e.t === "cast" && e.el === "C")
          hint("charged", FIRST.charged());
        else if (e.t === "fold") hint("rift", FIRST.rift());
        else if (e.t === "still") hint("still", FIRST.still());
        else if (e.t === "trick") hint("trick", FIRST.trick());
        else if (e.t === "feat" && m.combo.n >= 2) hint("combo", FIRST.feat());
        else if (e.t === "post" && e.kind === "cache")
          hint("cache", FIRST.cache());
        if (e.t === "hit")
          num(
            e,
            e.n >= 1 ? String(Math.round(e.n)) : e.n.toFixed(1),
            e.how === "gun" ? "gun" : e.how === "ram" ? "ram" : "cast",
          );
        if (e.t === "feat" && e.what !== "gun" && e.pts >= 150)
          num(
            {
              x: m.craft.p[0],
              y: m.craft.p[1] - 0.5,
              z: m.craft.p[2],
              n: e.pts,
            },
            `+${e.pts}`,
            "feat",
          );
        if (e.t === "convoyHit") {
          num({ x: e.x, y: e.y, z: e.z, n: e.n }, `-${e.n}`, "convoy");
          hint(
            "convoy",
            "Foes mark where the <b>convoy</b> will be at the downbeat. Fell or hold the foe before the drum and its mark is gone.",
          );
        }
        if (e.t === "mark" && e.kind === "bolt")
          hint(
            "storm",
            "A <b>storm</b>: lightning marks the ground each beat, one where you are heading. It strikes foes too, so drag them under it.",
          );
        if (e.t === "mark" && e.kind === "fault")
          hint(
            "quake",
            "A <b>quake</b>: every fourth beat a fault line of marks crosses your path and heaves at the drum. Hop it or go round its end.",
          );
        if (e.t === "mark" && e.kind === "juggernaut")
          hint(
            "juggernaut",
            "A <b>Juggernaut</b>: its plough turns guns and rams from the front. Get to its side or behind it; it turns slowly. On the drum it charges a short, wide lane.",
          );
        if (e.t === "glance") hint("glance", "<b>Glancing off.</b> Hit the Juggernaut from the side or behind for full damage.");
        if (e.t === "mark" && e.kind === "marauder")
          hint(
            "marauder",
            "A <b>Marauder</b> rig is hunting you. It marks a long lane and tears down it at the drum. It turns wide: cut hard across its lane, or ram it.",
          );
        if (e.t === "mark" && e.kind === "lancer")
          hint(
            "lancer",
            "A <b>Lancer</b> marks a lane through you and charges down it at the drum. Cross the lane, do not run along it.",
          );
        if (e.t === "mark" && e.kind === "burrower")
          hint(
            "burrower",
            "A <b>Burrower</b> tunnels after you with its mark on you until the marks set. Then move: it surfaces there and stays up for a beat, open to a ram.",
          );
        if (e.t === "allyCast")
          banner(e.name.toUpperCase(), "squadmate", "bcast");
        if (e.t === "shard")
          num({ x: e.x, z: e.z, n: e.n }, `+${e.n} ◆`, "shard");
        if (e.t === "combo")
          banner(`COMBO ×${e.n}`, "an Omni die minted", "good trick");
        if (e.t === "post") {
          const left = m.posts.filter((p) => !p.lit).length;
          if (e.kind === "cache")
            banner(
              "SALVAGE",
              left ? `${left} to go · +1 AP` : "all aboard",
              "good",
            );
          else if (e.kind === "boss")
            banner(
              `${TO.Mission.FOES[(m.foes.find((f) => f.id === m.posts.find((p) => p.kind === "boss").foe) || { type: "maw" }).type].name.toUpperCase()} FALLS`,
              "",
              "big good",
            );
          else if (e.kind === "gate") {
            const left = m.posts.length - m.rally.next;
            banner("", left ? `gate · ${left} to go` : "finish!", "good");
          } else if (e.kind === "way")
            banner(
              "WAYSTONE",
              left ? `${left} to go · hull +3` : "the convoy is through",
              "good",
            );
          else if (e.kind !== "nest")
            banner(
              m.kind === "boss" ? "ANCHOR LIT" : "POST LIT",
              m.kind === "boss"
                ? left > 1
                  ? `its shield weakens · ${left - 1} to go`
                  : "the shield is down: bring it down"
                : left
                  ? `${left} to go · hull +4`
                  : "every post burns",
              "good",
            );
        } else if (e.t === "hurt") vig = Math.min(1, vig + 0.5 + e.n * 0.06);
        else if (e.t === "dodge")
          banner("AIRBORNE", "the mark passed under you", "good");
        else if (e.t === "trick")
          banner(
            e.names.length ? e.names.join(" + ").toUpperCase() : "BIG AIR",
            `${e.air.toFixed(1)} s in the air · dice minted`,
            "good trick",
          );
        else if (e.t === "righted") banner("", "righted", "warn");
        else if (e.t === "no") banner("", e.why, "warn");
        else if (e.t === "slam" && e.armed)
          banner(
            "SLAM",
            e.n
              ? `${e.n} foe${e.n > 1 ? "s" : ""} thrown`
              : "the ground shakes",
            "bcast el-M",
          );
        else if (e.t === "overheat") banner("", "gun overheated", "warn");
        else if (e.t === "hop" && m.vehicle === "glider")
          hint(
            "glide",
            `<b>Glide.</b> While you are in the air, press <b>${root.classList.contains("pad") ? "A" : "Space"}</b> again to spread the wings: one glide a jump, and the stick still steers.`,
          );
        else if (e.t === "ring")
          hint("ring", "<b>Sky ring.</b> Fly through one past a ramp for points and a burst of boost. Hit the ramp fast and straight.");
        else if (e.t === "pod")
          hint("pod", "<b>Ember pod.</b> It bursts on a ram, a shot, or a foe's blow, and throws every foe near it, though it burns the shards they carried. Lure them in first: your gun picks a pod with two foes beside it.");
        else if (e.t === "smash")
          hint("smash", "<b>Spires smashed.</b> Drive through a whole grove for a chain; every fourth spire gives a shard.");
        else if (e.t === "rage")
          banner(
            `${TO.Mission.FOES[e.kind].name.toUpperCase()} IS FURIOUS`,
            "faster, and its brood answers",
            "big bad",
          );
        else if (e.t === "wave")
          banner(`WAVE ${e.n}`, `${e.foes} foes`, e.n % 4 === 0 ? "warn" : "");
        else if (e.t === "juggle")
          hint(
            "juggle",
            "<b>Juggle!</b> A thrown foe takes half again as much from every hit until it lands. Throw them with a slam or a cast, then shoot or jump into them.",
          );
        else if (e.t === "vent") banner("", "trick vented the gun", "good");
        else if (e.t === "ram" && e.shatter)
          banner("SHATTER", `${e.n} damage`, "bcast el-T");
        else if (e.t === "plant" && m.zones.length) {
          if (
            !hint(
              "plant",
              "<b>The marks are set.</b> Where you stand at the downbeat is all that counts. Get out of every circle, or be in the air.",
            )
          ) {
            /* already seen */
          }
        } else if (e.t === "cast")
          banner(e.name.toUpperCase(), "", "bcast el-" + e.el);
        else if (e.t === "boost") banner("BOOST", "", "bcast el-A");
        else if (e.t === "die" && (e.kind === "nest" || e.kind === "brute"))
          banner(e.kind === "nest" ? "NEST BROKEN" : "BRUTE DOWN", "", "good");
      }
    }

    function drawMini() {
      const x = el.mini.getContext("2d");
      const S = el.mini.width;
      const k = S / m.land.size;
      x.clearRect(0, 0, S, S);
      x.save();
      x.beginPath();
      x.arc(S / 2, S / 2, S / 2 - 2, 0, Math.PI * 2);
      x.clip();
      x.globalAlpha = 0.92;
      x.drawImage(miniBase, 0, 0, S, S);
      x.globalAlpha = 1;
      for (const z of m.zones) {
        x.beginPath();
        x.arc(z.x * k, z.z * k, Math.max(2, z.r * k), 0, Math.PI * 2);
        x.fillStyle = z.planted
          ? "rgba(255,60,90,0.55)"
          : "rgba(255,120,60,0.25)";
        x.fill();
      }
      for (const p of m.posts) {
        if (
          p.lit &&
          (p.kind === "cache" || p.kind === "nest" || p.kind === "boss")
        )
          continue;
        x.beginPath();
        x.arc(
          p.x * k,
          p.z * k,
          p.kind === "boss" ? 8 : p.kind === "cache" ? 3.5 : 5,
          0,
          Math.PI * 2,
        );
        x.fillStyle = p.lit ? "#ffc65a" : "#0b2a33";
        x.strokeStyle = p.lit ? "#fff3cc" : "#5ee6ff";
        x.lineWidth = 2;
        x.fill();
        x.stroke();
      }
      if (m.convoy) {
        // the convoy, and the road to its next waystone
        const v = m.convoy;
        const w = m.posts[v.next];
        if (w) {
          x.setLineDash([3, 3]);
          x.strokeStyle = "rgba(157,255,176,0.7)";
          x.lineWidth = 1.5;
          x.beginPath();
          x.moveTo(v.x * k, v.z * k);
          x.lineTo(w.x * k, w.z * k);
          x.stroke();
          x.setLineDash([]);
        }
        x.beginPath();
        x.arc(v.x * k, v.z * k, 5, 0, Math.PI * 2);
        x.fillStyle = "#9dffb0";
        x.strokeStyle = "#0b2a1a";
        x.lineWidth = 2;
        x.fill();
        x.stroke();
      }
      // ember pods: tiny orange dots
      x.fillStyle = "#ff7a2a";
      for (const p of m.pods || []) if (p.up) x.fillRect(p.x * k - 1.5, p.z * k - 1.5, 3, 3);
      // weapon crates: a small diamond in the weapon's colour while full
      for (const p of m.relics || []) {
        if (p.back > m.t) continue;
        x.fillStyle = TO.Models.RELIC_COL[p.kind];
        x.save();
        x.translate(p.x * k, p.z * k);
        x.rotate(Math.PI / 4);
        x.fillRect(-3, -3, 6, 6);
        x.restore();
      }
      for (const f of m.foes) {
        if (!f.alive) continue;
        x.fillStyle = TO.Models.FOE_GLOW[f.type];
        const r = f.type === "nest" ? 3.5 : f.type === "brute" ? 3 : 2;
        x.fillRect(f.x * k - r / 2, f.z * k - r / 2, r, r);
      }
      const c = m.craft;
      const yaw = TO.Craft.yawOf ? TO.Craft.yawOf(c) : 0;
      x.save();
      x.translate(c.p[0] * k, c.p[2] * k);
      x.rotate(-yaw);
      x.beginPath();
      x.moveTo(0, 7);
      x.lineTo(4.5, -4.5);
      x.lineTo(0, -2);
      x.lineTo(-4.5, -4.5);
      x.closePath();
      x.fillStyle = "#ffffff";
      x.strokeStyle = "#000";
      x.lineWidth = 1.5;
      x.stroke();
      x.fill();
      x.restore();
      x.restore();
      x.beginPath();
      x.arc(S / 2, S / 2, S / 2 - 2, 0, Math.PI * 2);
      x.strokeStyle = "rgba(255,255,255,0.35)";
      x.lineWidth = 2;
      x.stroke();
    }

    // streaks rushing past the edges of the screen when the craft is fast, more on a boost or a turbo
    const streaks = [];
    function drawSpeed(dt) {
      const cv = el.streaks;
      const c = m.craft;
      const sp = Math.hypot(c.v[0], c.v[2]);
      const want = TO.clamp((sp - 20) / 22, 0, 1) + (c.boost > 0 ? 0.5 : 0);
      const W = cv.clientWidth;
      const Hh = cv.clientHeight;
      if (cv.width !== W || cv.height !== Hh) {
        cv.width = W;
        cv.height = Hh;
      }
      const x = cv.getContext("2d");
      x.clearRect(0, 0, W, Hh);
      if (want <= 0 && !streaks.length) return;
      const n = Math.floor(want * 40 * dt * 60 * 0.25 + Math.random());
      for (let i = 0; i < n; i++) {
        const a = Math.random() * Math.PI * 2;
        streaks.push({ a, r: 0.35 + Math.random() * 0.25, life: 0, len: 0.06 + Math.random() * 0.1 });
      }
      const cx = W / 2;
      const cy = Hh * 0.52;
      const R = Math.hypot(W, Hh) / 2;
      x.lineCap = "round";
      for (let i = streaks.length - 1; i >= 0; i--) {
        const s = streaks[i];
        s.life += dt;
        s.r += dt * (1.6 + want * 1.4);
        if (s.r > 1.1) {
          streaks.splice(i, 1);
          continue;
        }
        const ca = Math.cos(s.a);
        const sa = Math.sin(s.a);
        const r0 = s.r * R;
        const r1 = (s.r + s.len) * R;
        x.strokeStyle = `rgba(235,240,255,${(0.10 + 0.22 * Math.min(1, want)) * Math.min(1, s.life * 8)})`;
        x.lineWidth = 1.2 + s.r * 2;
        x.beginPath();
        x.moveTo(cx + ca * r0, cy + sa * r0 * 0.75);
        x.lineTo(cx + ca * r1, cy + sa * r1 * 0.75);
        x.stroke();
      }
    }

    function update(mm, evs, dt, focus) {
      if (!m) return;
      if (evs && evs.length) onEvents(evs);
      if (dt > 0) drawSpeed(dt);
      if (!bossMet) {
        const bp = m.posts.find((p) => p.kind === "boss");
        const bf = bp && m.foes.find((f) => f.id === bp.foe);
        if (!bf) bossMet = true;
        else if (m.t > 3 && Math.hypot(bf.x - m.craft.p[0], bf.z - m.craft.p[2]) < 90) {
          bossMet = true;
          banner(TO.Mission.FOES[bf.type].name.toUpperCase(), BOSS_TELL[bf.type] || "", "big");
        }
      }
      const b = m.beat.t / TO.Mission.BEAT;
      el.arc.setAttribute("stroke-dasharray", `${(b * 100).toFixed(1)} 100`);
      el.beat.classList.toggle("planted", m.beat.planted);
      el.beat.classList.toggle("danger", m.beat.planted && m.zones.length > 0);
      if (m.kind === "survive") {
        el.clock.textContent = m.wave;
        if (!el.clockLbl) el.clockLbl = $("hClockLbl");
        el.clockLbl.textContent = "wave";
      } else if (m.rally) {
        // the place: rivals still racing that are ahead on gates, or level and nearer their next gate
        const me = m.rally.next;
        const g = m.posts[Math.min(me, m.posts.length - 1)];
        const myD = Math.hypot(g.x - m.craft.p[0], g.z - m.craft.p[2]);
        let place = 1;
        for (const f of m.foes)
          if (f.alive && f.race != null) {
            const fg = m.posts[Math.min(f.race, m.posts.length - 1)];
            if (f.race > me || (f.race === me && Math.hypot(fg.x - f.x, fg.z - f.z) < myD)) place++;
          }
        el.clock.textContent = `${place}${["", "st", "nd", "rd", "th"][Math.min(4, place)]}`;
        if (!el.clockLbl) el.clockLbl = $("hClockLbl");
        el.clockLbl.textContent = `gate ${Math.min(me + 1, m.posts.length)} of ${m.posts.length}`;
        el.beat.classList.toggle("late", place > 1);
      } else {
        el.clock.textContent = m.clock;
        if (el.clockLbl) el.clockLbl.textContent = "beats to nightfall";
        el.beat.classList.toggle("late", m.clock <= 5);
      }
      // posts
      const ps = m.posts.map((p) => (p.lit ? 1 : 0)).join("");
      if (ps !== lastPosts) {
        lastPosts = ps;
        const lit = m.posts.filter((p) => p.lit).length;
        el.posts.innerHTML = `<div class="posts-lbl">${m.kind === "boss" ? "Anchors" : TO.Mission.KINDS[m.kind].label}</div><div class="posts-pips">${m.posts.map((p) => `<i class="${p.lit ? "lit" : ""}"></i>`).join("")}</div><div class="posts-n">${lit} / ${m.posts.length}</div>`;
      }
      // hull
      if (m.hull !== hullShown) {
        const was = hullShown;
        hullShown = m.hull;
        el.hullFill.style.width = `${(100 * m.hull) / m.maxHull}%`;
        el.hullNum.textContent = `${m.hull} / ${m.maxHull}`;
        el.hullFill.parentNode.classList.toggle(
          "low",
          m.hull <= m.maxHull * 0.3,
        );
        if (was > m.hull) {
          el.hullFill.parentNode.classList.remove("hit");
          void el.hullFill.offsetWidth;
          el.hullFill.parentNode.classList.add("hit");
        }
      }
      const c = m.craft;
      el.speed.textContent = Math.round(Math.hypot(c.v[0], c.v[2]) * 3.6);
      el.air.textContent = c.air > 0.4 ? `AIR ${c.air.toFixed(1)}s` : "";
      const maw =
        m.kind === "boss" && m.foes.find((f) => TO.Mission.FOES[f.type].boss);
      const cv = m.convoy;
      el.boss.style.display = maw || cv ? "block" : "none";
      el.boss.classList.toggle("convoy", !!cv);
      if (cv) {
        el.bossFill.style.width = `${Math.max(0, (100 * cv.hp) / cv.maxHp)}%`;
        el.bossName.textContent = "The convoy";
        const far = Math.hypot(c.p[0] - cv.x, c.p[2] - cv.z) > 60;
        el.shield.textContent = far
          ? "· waiting for you"
          : `· ${cv.next} of ${m.posts.length} waystones${m.t - cv.hit < 0.6 ? " · hit!" : ""}`;
        el.boss.classList.toggle("open", true);
        el.boss.classList.toggle("hurt", m.t - cv.hit < 0.6);
      } else if (maw) {
        el.bossFill.style.width = `${Math.max(0, (100 * maw.hp) / maw.maxHp)}%`;
        el.bossName.textContent =
          TO.Mission.FOES[maw.type].name +
          (maw.grounded || (maw.type === "coil" && maw.surf) ? " · open" : maw.under ? " · below" : "") +
          (maw.rage ? " · furious" : "");
        const sh = m.posts.filter((p) => p.kind === "post" && !p.lit).length;
        el.shield.textContent = sh
          ? `· shielded by ${sh} anchor${sh > 1 ? "s" : ""} — light them`
          : "· shield down";
        el.boss.classList.toggle("open", !sh);
      }
      el.od.querySelector("i").style.width = `${Math.round(m.od * 100)}%`;
      el.od.classList.toggle("full", m.od >= 1);
      el.od.querySelector(".od-key").textContent = root.classList.contains(
        "pad",
      )
        ? "↑"
        : "F";
      // high in the air the spells cast a rank higher: the cast buttons say so
      const cc = m.craft;
      el.casts.classList.toggle("lofted", cc.air > 0.3 && cc.p[1] - m.land.h(cc.p[0], cc.p[2]) > 3 && !cc.flipped);
      const g = m.gun;
      const R = m.relic && TO.Mission.RELICS[m.relic.kind];
      const gn = R
        ? `${R.name} · ${Math.ceil(m.relic.t)}`
        : TO.Mission.GUNS[m.vehicle].name + (m.vehicle === "skimmer" && g.fn ? " " + "▮".repeat(g.fn) : "");
      if (el.gunName.textContent !== gn) el.gunName.textContent = gn;
      el.gunName.classList.toggle("relic", !!R);
      el.heat.classList.toggle("relic", !!R);
      if (R) {
        el.heat.firstChild.style.width = `${Math.round((m.relic.t / 10) * 100)}%`;
        el.heat.classList.remove("over", "hot");
      } else
      el.heat.firstChild.style.width = `${Math.round(g.heat * 100)}%`;
      if (!R) {
        el.heat.classList.toggle("over", g.over > 0);
        el.heat.classList.toggle("hot", g.heat > 0.7);
      }
      const buffs =
        (m.slam > 0 ? '<span class="buff el-M">SLAM ARMED</span>' : "") +
        (m.charged > 0
          ? `<span class="buff el-C">CHARGED ${m.charged.toFixed(1)}</span>`
          : "") +
        (m.overload > 0
          ? `<span class="buff el-C">OVERLOAD ${m.overload.toFixed(1)}</span>`
          : "") +
        (m.rifts.length ? '<span class="buff el-S">RIFT OPEN</span>' : "");
      if (buffs !== el.buffs._h) el.buffs.innerHTML = el.buffs._h = buffs;
      // dice
      const ds =
        m.held.join("") + "|" + m.pool + "|" + m.mint.map((x) => x.d).join("");
      if (ds !== lastDice) {
        const prev = lastDice.split("|")[0] || "";
        lastDice = ds;
        const order = ["A", "M", "C", "S", "T", "O"];
        const sorted = m.held
          .slice()
          .sort((a, z) => order.indexOf(a) - order.indexOf(z));
        el.dice.innerHTML =
          sorted
            .map((d) => `<div class="die die-${d}">${I().icon(d, 22)}</div>`)
            .join("") +
            m.mint
              .map(
                (x) =>
                  `<div class="die die-${x.d} minted" title="Minted: spent first, gone after next beat">${I().icon(x.d, 22)}</div>`,
              )
              .join("") || '<div class="dice-none">no dice held</div>';
        el.pool.textContent = m.pool;
        if (m.held.length > prev.length)
          (el.dice.classList.remove("rolled"),
            void el.dice.offsetWidth,
            el.dice.classList.add("rolled"));
      }
      castEls.forEach((ce) => {
        const a = ce.dataset.a;
        const ok =
          a === "hop"
            ? m.hops > 0
            : a === "boost"
              ? TO.Mission.can(m, "A") && !(c.boost > 0)
              : TO.Mission.can(m, a);
        ce.classList.toggle("ready", ok);
        ce.classList.toggle("active", a === "boost" && c.boost > 0);
      });
      el.focus.style.display = focus && focus.shown ? "block" : "none";
      if (focus) el.focus.firstChild.style.width = `${focus.meter * 100}%`;
      drawMini();
      // markers over the unlit posts, and an arrow to the nearest when it is off screen
      let nearest = null;
      let nd = 1e9;
      m.posts.forEach((p, i) => {
        const mk = markerEls[i];
        const y = m.land.h(p.x, p.z) + 13;
        const s = view.project(p.x, y, p.z);
        const d = Math.hypot(p.x - c.p[0], p.z - c.p[2]);
        if (!p.lit && d < nd) {
          nd = d;
          nearest = p;
        }
        const W = window.innerWidth;
        const H = window.innerHeight;
        // in a rally only the next gate, and the one after it faintly, are marked
        const far = m.rally && p.id !== m.rally.next && p.id !== m.rally.next + 1;
        if (far || !s || s.x < 0 || s.x > W || s.y < 0 || s.y > H || d < 16) {
          mk.style.display = "none";
          return;
        }
        mk.style.display = "block";
        mk.className = "marker" + (p.lit ? " lit" : "");
        mk.style.transform = `translate(${s.x}px, ${s.y}px)`;
        mk.lastChild.textContent = p.lit ? "" : `${Math.round(d)} m`;
      });
      if (m.rally && m.posts[m.rally.next]) {
        nearest = m.posts[m.rally.next];
        nd = Math.hypot(nearest.x - c.p[0], nearest.z - c.p[2]);
      }
      if (m.convoy) {
        // with a convoy the arrow points at it while you are out of its reach, else at its next waystone
        const v = m.convoy;
        const dv = Math.hypot(v.x - c.p[0], v.z - c.p[2]);
        const w = m.posts[v.next];
        if (dv > 60 || !w) ((nearest = { x: v.x, z: v.z }), (nd = dv));
        else ((nearest = w), (nd = Math.hypot(w.x - c.p[0], w.z - c.p[2])));
      }
      if (nearest) {
        const y = m.land.h(nearest.x, nearest.z) + 13;
        const s = view.project(nearest.x, y, nearest.z);
        const W = window.innerWidth;
        const H = window.innerHeight;
        const off = !s || s.x < 30 || s.x > W - 30 || s.y < 30 || s.y > H - 30;
        arrowEl.style.display = off && nd > 16 ? "block" : "none";
        if (off) {
          const a = view.bearing(nearest.x, nearest.z);
          const R = Math.min(W, H) * 0.38;
          const ax = W / 2 + Math.sin(a) * R;
          const ay = H / 2 - Math.cos(a) * R;
          arrowEl.style.transform = `translate(${ax}px, ${ay}px)`;
          arrowEl.firstChild.style.transform = `rotate(${(a * 180) / Math.PI}deg)`;
          arrowEl.lastChild.textContent = `${Math.round(nd)} m`;
        }
      } else arrowEl.style.display = "none";
      // timers
      if (bannerT > 0) {
        bannerT -= dt;
        if (bannerT <= 0) el.banner.classList.remove("show");
      }
      if (hintT > 0) {
        hintT -= dt;
        if (hintT <= 0) el.hint.classList.remove("show");
      } else if (hintQueue.length) {
        const [, text] = hintQueue.shift();
        el.hint.innerHTML = text;
        el.hint.classList.add("show");
        hintT = 6.5;
      }
      vig = Math.max(0, vig - dt * 1.6);
      // low hull: the edges beat red with the drum
      if (m.hull / m.maxHull < 0.25 && !m.over)
        vig = Math.max(
          vig,
          0.25 +
            0.2 *
              Math.max(0, Math.cos((m.beat.t / TO.Mission.BEAT) * Math.PI * 4)),
        );
      stepNums(dt);
      // the first elite in sight
      if (!seenHints.elite && m.tick % 30 === 0) {
        const e = m.foes.find(
          (f) =>
            f.alive &&
            f.elite &&
            Math.hypot(f.x - m.craft.p[0], f.z - m.craft.p[2]) < 50,
        );
        if (e)
          hint(
            "elite",
            `A foe in a <b>coloured ring</b> is an elite: tougher, worth double, and it drops 5 shards. This one is <b>${TO.Mission.AFFIXES[e.elite].name}</b>: it ${TO.Mission.AFFIXES[e.elite].text}.`,
          );
      }
      // speed lines: from 30 m/s, and always while boosting
      const sp = Math.hypot(c.v[0], c.v[2]);
      const lineA = TO.clamp((sp - 28) / 18, 0, 0.7) + (c.boost > 0 ? 0.35 : 0);
      el.lines.style.opacity = Math.min(0.9, lineA).toFixed(2);
      const k = m.combo;
      el.combo.classList.toggle("show", k.n >= 2);
      if (k.n >= 2) {
        el.combo.firstChild.textContent = `×${k.n}`;
        el.combo.lastChild.style.width = `${(k.t / 3.5) * 100}%`;
        el.combo.classList.toggle("hot", k.n >= 5);
      }
      if (el.shards._v !== m.shards) {
        el.shards._v = m.shards;
        el.shards.lastChild.textContent = m.shards;
        el.shards.classList.remove("pop");
        void el.shards.offsetWidth;
        el.shards.classList.add("pop");
      }
      if (el.score._v !== m.score) {
        el.score._v = m.score;
        el.score.textContent = m.score.toLocaleString();
      }
      el.vig.style.opacity = vig.toFixed(3);
      root.classList.toggle("focusing", !!(focus && focus.on));
    }

    return {
      setMission,
      update,
      banner,
      hint,
      root,
      show: (on) => root.classList.toggle("hidden", !on),
    };
  }

  TO.Hud = { make, CAST_KEYS };
})(typeof window !== "undefined" ? window : globalThis);
