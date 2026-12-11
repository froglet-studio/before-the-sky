/* The field guide: what lives on the land, what the land does, and what each mission asks.
   Plain text for the menu; numbers are read from the sim so the guide cannot drift from it. */
(function () {
  const TO = (window.TO = window.TO || {});

  const FOES = [
    ["biter", "Fast and close. At each downbeat it marks a small circle where you are now. Keep moving and it misses."],
    ["leaper", "Fragile and quick. It marks where you will be two seconds from now, so turning or braking late slips it."],
    ["stinger", "Keeps its distance and marks from far off. Close in fast, or let a cast find it."],
    ["brute", "Slow and heavy, with a wide mark. Break it with a ram, a slam or a cast; guns take a while."],
    ["shellback", "Armoured: guns barely scratch it. Ram it, slam onto it, or hit it with a spell."],
    ["lancer", "Draws a lane of marks ahead of it, then charges down the lane at the downbeat. Cross the lane, never ride it."],
    ["marauder", "An enemy rig: a fast armoured car that circles you at range. On the drum it tears down a long lane of marks through where you are going. It turns wide, so a hard turn or a jump loses it, and it can be rammed. Roams the open land from tier 2."],
    ["juggernaut", "A slow, heavy rig behind a plough blade. Guns and rams from in front of it do a third; from the side or behind, full. It brawls close, turns slowly, and on the drum charges a short, wide lane. One leads the rigs at tier 3."],
    ["burrower", "Travels underground, where guns cannot reach it and spells do half. It bursts up at the downbeat. Hit it then."],
    ["nest", "Does not move, but breeds biters and leapers. Break it and the hills go quiet."],
  ];
  const BOSSES = [
    ["coil", "Strikes the road you drove a moment ago, and keeps one mark waiting ahead of you. Every fourth drum it dives and bursts up under where you are going, then lies open for a beat."],
    ["maw", "Shielded by every unlit anchor post. Light the anchors, then bring it down while it stomps and calls its brood."],
    ["crown", "Flies above the land and cages you in rings of marks with one gap. Every third drum it dives into a great mark and stays down for a beat: ram it then."],
    ["warlord", "A war rig the size of a house, shielded by the anchors. It circles at range and turns slowly; it lays a broadside, a wall of marks across your road with one gap, and every third beat charges a long lane. Furious, it calls two Marauders. Its plough front does not glance: it is just big."],
  ];
  const RAGE = "At half hull every boss turns furious: faster, its brood answers at once, and its great strike comes sooner.";
  const LAND = [
    ["Juggling", "A slam, a Quake, a Blink Strike or an Overdrive throws foes into the air. A thrown foe cannot steer, and every hit lands half again as hard until it falls. Jump to ram it up there."],
    ["Marks", "Red circles set before the downbeat. Where you stand at the drum is all that counts: be outside, or in the air."],
    ["Boost pads", "Glowing chevrons. Drive over one for a burst of speed and a feat."],
    ["Launch ramps", "Lanes of a pad and a ramp. Hit them at speed for big air and trick points."],
    ["Storm", "Lightning marks the ground twice a drum. It strikes foes as well as you, so lead them under it."],
    ["Quake", "Every fourth drum the faults open: lines of marks, and the ground heaves. Foes standing on them are hurt too."],
    ["Caches", "Glowing crates of shards. Drive through to take them."],
    ["Crystal spires", "Groves of violet crystal. Smash through them at speed for a feat; every fourth one gives a shard. On a boost or in the air you lose no speed."],
    ["Weapon crates", "Armoured boxes under a pillar of light. Drive through one and your gun becomes a heavy weapon for 10 s that gathers no heat: the Storm Rail beam, the Swarm Pod darts or the Quake Mortar, which tosses what it hits. The crate refills in 45 s with the next of the three."],
    ["Slipstream", "Drive close behind a rolling rig (a Marauder, a Juggernaut, the Warlord) at speed and its wake pulls you along. Hold it for about a second and you slingshot out with a boost and 150 points. Best in a Rally, but mind a Juggernaut's plough when you pass."],
    ["Sky rings", "Hoops of light hung in the arc past each ramp. Fly through one for 250 points and a burst of boost; hit the ramp fast and straight. A ring rests 3 s after it is used."],
    ["Air casts", "Any spell cast while you are high in the air, more than 3 m up, works one rank higher than its card. Ramps, rings, hops and Upheaval are spell boosters."],
    ["Ember pods", "Clusters of swollen orange crystal near the goals. Ram one, shoot it, or let a foe's blow land on it, and it bursts for 7 to every foe within 8 m and throws them, setting off any pod beside it. It never hurts you, but its blast burns any shards the foes carried. Your gun picks a pod with two or more foes about it."],
  ];
  const MISSIONS = [
    ["Signal posts", "Drive into each post to light it before nightfall."],
    ["Salvage", "Pick up the salvage scattered across the land."],
    ["Nest hunt", "Break every nest. Their guards wake when you come near."],
    ["Convoy", "Ride beside the convoy from waypoint to waypoint. It only moves while you are close, and foes mark its road too."],
    ["Rally", "Race three Marauder rigs through the gates in order; only the next gate counts. They strafe anyone near them on the drum and are built tough. Cross the last gate first. No nightfall."],
    ["Survival", "Hold out against waves that grow each fourth beat. Mend caches come back eight beats after you take one. The score is the wave you reach."],
    ["Boss", "Light the anchors, then break the boss that holds the land."],
  ];

  function foeName(k) {
    const F = TO.Mission && TO.Mission.FOES && TO.Mission.FOES[k];
    return F ? F.name : k;
  }
  function foeStats(k) {
    const F = TO.Mission && TO.Mission.FOES && TO.Mission.FOES[k];
    if (!F) return "";
    const bits = [`${F.hp} hull`];
    if (F.dmg) bits.push(`${F.dmg} a hit`);
    if (F.speed) bits.push(F.speed >= 14 ? "fast" : F.speed <= 8 ? "slow" : "steady");
    return bits.join(" · ");
  }

  const TABS = { foes: "Foes", elites: "Elites", land: "The land", missions: "Missions" };

  function entry(title, sub, text, art) {
    return `<button class="g-entry" data-go="gnote">${art ? `<i class="g-art" style="background-image:url('assets/foes/${art}.webp')"></i>` : ""}<div><b>${title}</b>${sub ? `<em>${sub}</em>` : ""}<span>${text}</span></div></button>`;
  }

  const ART = { biter: 1, brute: 1, stinger: 1 };

  function body(tab) {
    if (tab === "foes")
      return (
        FOES.map(([k, t]) => entry(foeName(k), foeStats(k), t, ART[k] ? k : "")).join("") +
        `<h3>Bosses</h3><p class="g-note">${RAGE}</p>` +
        BOSSES.map(([k, t]) => entry(foeName(k), foeStats(k), t)).join("")
      );
    if (tab === "elites") {
      const A = (TO.Mission && TO.Mission.AFFIXES) || {};
      return (
        `<p class="g-note">Elites glow with a ring and carry a name. They have far more hull, drop extra shards, and each has one affix. Heat brings more of them.</p>` +
        Object.keys(A)
          .map((k) => entry(A[k].name, "", A[k].text[0].toUpperCase() + A[k].text.slice(1) + "."))
          .join("")
      );
    }
    if (tab === "land") return LAND.map(([n, t]) => entry(n, "", t)).join("");
    return MISSIONS.map(([n, t]) => entry(n, "", t)).join("");
  }

  function render(tab) {
    tab = TABS[tab] ? tab : "foes";
    return `<div class="pause guide"><h2>Field guide</h2>
      <div class="kinds">${Object.keys(TABS)
        .map((k) => `<button class="kindb ${k === tab ? "on" : ""}" data-go="guide" data-arg="${k}">${TABS[k]}</button>`)
        .join("")}</div>
      <div class="g-list">${body(tab)}</div>
      <button class="btn" data-go="title">Back</button></div>`;
  }

  TO.Guide = { render, TABS };
})();
