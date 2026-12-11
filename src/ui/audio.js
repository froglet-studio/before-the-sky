/* Tumult: Overland — sound: an engine you can hear the throttle in, tyres, wind, the beat, Cosmic Shore's effects
   and music. Nothing plays until the first click or key (browsers require it).

     const A = TO.Audio.make()
     A.unlock()                 call from a user gesture
     A.music('menu' | 'drive' | null)
     A.sfx(name, vol, rate)
     A.update(m, input, dt)     the engine, tyres and wind from the craft's state
     A.events(m, events)        the beat and the sim's events */
(function (g) {
  "use strict";
  const TO = g.TO;
  const SFX = [
    "ally-mass",
    "ally-charge",
    "ally-space",
    "ally-time",
    "boost",
    "bump",
    "click",
    "hover",
    "confirm",
    "creature-hit",
    "crystal",
    "denied",
    "drift-release",
    "energy",
    "explosion",
    "game-over",
    "goal",
    "impact",
    "kill-1",
    "kill-3",
    "kill-5",
    "lets-go",
    "score",
    "shield-down",
    "spawn",
    "speed-burst",
    "switch",
    "laser",
  ];
  const MUSIC = {
    menu: "assets/music/cosmic-shore-3-loop.mp3",
    drive: "assets/music/sky-fire.mp3",
  };

  function make() {
    let ctx = null;
    let master;
    let sfxBus;
    let musicBus;
    let musicLP = null;
    let engineBus;
    const buffers = {};
    let eng = null;
    let musicEl = null;
    let musicName = null;
    const vol = { master: 0.9, music: 0.45, sfx: 0.8 };
    try {
      Object.assign(
        vol,
        JSON.parse(localStorage.getItem("overland_audio") || "{}"),
      );
    } catch (e) {
      /* no storage: the defaults */
    }

    function unlock() {
      if (ctx) {
        if (ctx.state === "suspended") ctx.resume();
        return;
      }
      const AC = g.AudioContext || g.webkitAudioContext;
      if (!AC) return;
      ctx = new AC();
      master = ctx.createGain();
      master.gain.value = vol.master;
      const comp = ctx.createDynamicsCompressor();
      comp.threshold.value = -14;
      comp.ratio.value = 4;
      master.connect(comp).connect(ctx.destination);
      sfxBus = ctx.createGain();
      sfxBus.gain.value = vol.sfx;
      sfxBus.connect(master);
      engineBus = ctx.createGain();
      engineBus.gain.value = vol.sfx * 0.9;
      engineBus.connect(master);
      musicBus = ctx.createGain();
      musicBus.gain.value = vol.music;
      // the music runs through a low-pass that opens with the fight: muffled at the haven and on quiet roads,
      // full when foes close in, a boss is near, or night is a few beats off
      musicLP = ctx.createBiquadFilter();
      musicLP.type = "lowpass";
      musicLP.frequency.value = 1400;
      musicLP.Q.value = 0.7;
      musicBus.connect(musicLP).connect(master);
      SFX.forEach((n) =>
        fetch(`assets/sfx/${n}.mp3`)
          .then((r) => (r.ok ? r.arrayBuffer() : Promise.reject(r.status)))
          .then((b) => ctx.decodeAudioData(b))
          .then((buf) => (buffers[n] = buf))
          .catch(() => {}),
      );
      buildEngine();
      if (musicName) {
        const n = musicName;
        musicName = null;
        music(n);
      }
    }

    function noiseBuffer() {
      const b = ctx.createBuffer(1, ctx.sampleRate * 2, ctx.sampleRate);
      const d = b.getChannelData(0);
      for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
      return b;
    }
    function buildEngine() {
      // two detuned saws and a sub, through a filter the throttle opens
      const o1 = ctx.createOscillator();
      const o2 = ctx.createOscillator();
      const sub = ctx.createOscillator();
      o1.type = "sawtooth";
      o2.type = "sawtooth";
      sub.type = "sine";
      const filt = ctx.createBiquadFilter();
      filt.type = "lowpass";
      filt.Q.value = 4;
      const eg = ctx.createGain();
      eg.gain.value = 0;
      const sg = ctx.createGain();
      sg.gain.value = 0;
      o1.connect(filt);
      o2.connect(filt);
      filt.connect(eg).connect(engineBus);
      sub.connect(sg).connect(engineBus);
      // tyres: band-passed noise; wind: low-passed noise
      const nb = noiseBuffer();
      const tyre = ctx.createBufferSource();
      tyre.buffer = nb;
      tyre.loop = true;
      const tf = ctx.createBiquadFilter();
      tf.type = "bandpass";
      tf.frequency.value = 1400;
      tf.Q.value = 1.5;
      const tg = ctx.createGain();
      tg.gain.value = 0;
      tyre.connect(tf).connect(tg).connect(engineBus);
      const wind = ctx.createBufferSource();
      wind.buffer = nb;
      wind.loop = true;
      wind.playbackRate.value = 0.7;
      const wf = ctx.createBiquadFilter();
      wf.type = "lowpass";
      wf.frequency.value = 500;
      const wg = ctx.createGain();
      wg.gain.value = 0;
      wind.connect(wf).connect(wg).connect(engineBus);
      [o1, o2, sub, tyre, wind].forEach((o) => o.start());
      eng = { o1, o2, sub, filt, eg, sg, tg, tf, wg, wf, rpm: 0 };
    }

    function sfx(name, v, rate) {
      if (!ctx || !buffers[name]) return;
      const s = ctx.createBufferSource();
      s.buffer = buffers[name];
      s.playbackRate.value = rate || 1;
      const gn = ctx.createGain();
      gn.gain.value = v == null ? 1 : v;
      s.connect(gn).connect(sfxBus);
      s.start();
    }
    // synthesised hits for the beat: a soft tick, and a deep drum for the downbeat
    function tick(strong) {
      if (!ctx) return;
      const t = ctx.currentTime;
      const o = ctx.createOscillator();
      const gn = ctx.createGain();
      o.type = "triangle";
      o.frequency.value = strong ? 880 : 660;
      gn.gain.setValueAtTime(strong ? 0.12 : 0.06, t);
      gn.gain.exponentialRampToValueAtTime(0.0001, t + 0.08);
      o.connect(gn).connect(sfxBus);
      o.start(t);
      o.stop(t + 0.1);
    }
    function drum(big) {
      if (!ctx) return;
      const t = ctx.currentTime;
      const o = ctx.createOscillator();
      const gn = ctx.createGain();
      o.type = "sine";
      o.frequency.setValueAtTime(big ? 120 : 90, t);
      o.frequency.exponentialRampToValueAtTime(38, t + 0.35);
      gn.gain.setValueAtTime(big ? 0.9 : 0.5, t);
      gn.gain.exponentialRampToValueAtTime(0.0001, t + 0.6);
      o.connect(gn).connect(sfxBus);
      o.start(t);
      o.stop(t + 0.65);
    }

    // a note per combo link, climbing a pentatonic scale, so a chain sounds like it is going somewhere
    const PENTA = [0, 2, 4, 7, 9];
    let lastNote = 0;
    function note(n, loud) {
      if (!ctx) return;
      const t = ctx.currentTime;
      if (t - lastNote < 0.05) return;
      lastNote = t;
      const k = Math.min(n, 24) - 1;
      const semi = 12 * Math.floor(k / 5) + PENTA[k % 5];
      const o = ctx.createOscillator();
      const o2 = ctx.createOscillator();
      const gn = ctx.createGain();
      o.type = "triangle";
      o2.type = "sine";
      o.frequency.value = 392 * Math.pow(2, semi / 12);
      o2.frequency.value = o.frequency.value * 2;
      gn.gain.setValueAtTime(0, t);
      gn.gain.linearRampToValueAtTime(loud ? 0.12 : 0.07, t + 0.01);
      gn.gain.exponentialRampToValueAtTime(0.0001, t + 0.35);
      o.connect(gn);
      o2.connect(gn);
      gn.connect(sfxBus);
      o.start(t);
      o2.start(t);
      o.stop(t + 0.4);
      o2.stop(t + 0.4);
    }
    // a low double thump when the hull is nearly gone
    let nextBeat = 0;
    function heart(m) {
      if (!ctx || !m || m.over || m.hull / m.maxHull > 0.25) return;
      const t = ctx.currentTime;
      if (t < nextBeat) return;
      nextBeat = t + 0.9;
      [0, 0.18].forEach((d, i) => {
        const o = ctx.createOscillator();
        const gn = ctx.createGain();
        o.type = "sine";
        o.frequency.setValueAtTime(i ? 52 : 60, t + d);
        gn.gain.setValueAtTime(i ? 0.25 : 0.35, t + d);
        gn.gain.exponentialRampToValueAtTime(0.0001, t + d + 0.2);
        o.connect(gn).connect(sfxBus);
        o.start(t + d);
        o.stop(t + d + 0.25);
      });
    }

    function music(name) {
      if (name === musicName) return;
      musicName = name;
      if (!ctx) return;
      const old = musicEl;
      if (old) {
        const og = old._g;
        og.gain.setTargetAtTime(0, ctx.currentTime, 0.4);
        setTimeout(() => old.pause(), 1500);
      }
      musicEl = null;
      if (!name || !MUSIC[name]) return;
      const el = new Audio(MUSIC[name]);
      el.loop = true;
      el.crossOrigin = "anonymous";
      const src = ctx.createMediaElementSource(el);
      const gn = ctx.createGain();
      gn.gain.value = 0;
      src.connect(gn).connect(musicBus);
      gn.gain.setTargetAtTime(1, ctx.currentTime, 0.6);
      el._g = gn;
      el.play().catch(() => {});
      musicEl = el;
    }

    function update(m, input, dt, live) {
      if (!ctx || !eng) return;
      const t = ctx.currentTime;
      if (musicLP) {
        let heat = 0;
        if (m && live) {
          const c0 = m.craft;
          const near = m.foes.filter(
            (f) =>
              f.alive &&
              f.type !== "nest" &&
              Math.hypot(f.x - c0.p[0], f.z - c0.p[2]) < 50,
          ).length;
          heat = Math.min(1, near / 4);
          if (m.kind === "boss") heat = Math.max(heat, 0.8);
          if (m.clock <= 5) heat = 1;
          if (m.od >= 1 || m.tempest > 0) heat = 1;
          heat = Math.max(heat, 0.35);
        }
        const hz = 700 * Math.pow(26, heat); // 700 Hz muffled … ~18 kHz open
        musicLP.frequency.setTargetAtTime(hz, t, heat > 0.6 ? 0.15 : 0.8);
      }
      if (!m || !live) {
        eng.eg.gain.setTargetAtTime(0, t, 0.1);
        eng.sg.gain.setTargetAtTime(0, t, 0.1);
        eng.tg.gain.setTargetAtTime(0, t, 0.1);
        eng.wg.gain.setTargetAtTime(0, t, 0.1);
        return;
      }
      const c = m.craft;
      const speed = Math.hypot(c.v[0], c.v[1], c.v[2]);
      const thr = Math.abs((input && input.throttle) || 0);
      // a pretend gearbox: rpm climbs with speed within a gear and drops at each shift
      const gear = Math.min(4, Math.floor(speed / 11));
      const inGear = (speed - gear * 11) / 11;
      const air = c.air > 0.2 ? 0.25 : 0;
      const target =
        0.18 + inGear * 0.6 + thr * 0.2 + air + (c.boost > 0 ? 0.25 : 0);
      eng.rpm += (target - eng.rpm) * Math.min(1, dt * 8);
      const f = 48 + eng.rpm * 110;
      eng.o1.frequency.setTargetAtTime(f, t, 0.03);
      eng.o2.frequency.setTargetAtTime(f * 1.012, t, 0.03);
      eng.sub.frequency.setTargetAtTime(f * 0.5, t, 0.03);
      eng.filt.frequency.setTargetAtTime(
        350 + thr * 1400 + eng.rpm * 900 + (c.boost > 0 ? 1500 : 0),
        t,
        0.05,
      );
      eng.eg.gain.setTargetAtTime(
        0.05 + thr * 0.08 + (c.boost > 0 ? 0.05 : 0),
        t,
        0.05,
      );
      eng.sg.gain.setTargetAtTime(0.18 + thr * 0.1, t, 0.05);
      const slip = c.wheels.reduce((a, w) => a + (w.contact ? w.slip : 0), 0);
      eng.tg.gain.setTargetAtTime(
        TO.clamp((slip - 2) / 10, 0, 1) * 0.35,
        t,
        0.05,
      );
      eng.tf.frequency.setTargetAtTime(900 + speed * 25, t, 0.1);
      eng.wg.gain.setTargetAtTime(TO.clamp(speed / 40, 0, 1) * 0.22, t, 0.1);
      eng.wf.frequency.setTargetAtTime(300 + speed * 30, t, 0.1);
    }

    let lastQuarter = -1;
    function events(m, evs) {
      if (!ctx || !m) return;
      // ticks on the beat's quarters, so the downbeat can be felt coming
      const q = Math.floor((m.beat.t / TO.Mission.BEAT) * 4);
      if (q !== lastQuarter && q > 0) tick(q === 3);
      lastQuarter = q;
      heart(m);
      for (const e of evs) {
        switch (e.t) {
          case "feat":
            if (e.what !== "gun" && e.n >= 2) note(e.n, e.n % 8 === 0);
            break;
          case "charge":
            if (e.kind === "marauder") {
              sfx("laser", 0.5, 0.5);
              sfx("explosion", 0.35, 1.4);
            }
            break;
          case "rage":
            drum(true);
            sfx("explosion", 0.7, 0.6);
            break;
          case "wave":
            drum(true);
            sfx("switch", 0.6, 0.5);
            break;
          case "mendBack":
            sfx("crystal", 0.35, 1.8);
            break;
          case "downbeat":
            drum(m.zones.length > 0);
            break;
          case "plant":
            sfx("switch", 0.5, 0.8);
            break;
          case "roll":
            sfx("crystal", 0.4, 1.1);
            break;
          case "hurt":
            sfx("shield-down", 0.8);
            sfx("impact", 0.9, 0.8);
            break;
          case "ram":
            sfx("bump", 0.8, 0.9 + Math.random() * 0.2);
            sfx("creature-hit", 0.6);
            break;
          case "hit":
            if (e.how !== "ram" && (e.how !== "gun" || Math.random() < 0.3))
              sfx("creature-hit", e.how === "gun" ? 0.3 : 0.5, 1.1);
            break;
          case "die":
            sfx(
              e.kind === "brute" || e.kind === "nest"
                ? "explosion"
                : ["kill-1", "kill-3", "kill-5"][Math.floor(Math.random() * 3)],
              0.8,
            );
            break;
          case "post":
            sfx("goal", 0.9);
            break;
          case "shard":
            sfx("crystal", 0.25, 1.5);
            break;
          case "win":
            sfx("score", 1);
            break;
          case "lose":
            sfx("game-over", 0.9);
            break;
          case "no":
            sfx("denied", 0.5);
            break;
          case "boost":
            sfx("speed-burst", 0.8);
            break;
          case "hop":
            sfx("boost", 0.6, 1.3);
            break;
          case "rewind":
            sfx("switch", 0.6, 0.6);
            break;
          case "dash":
            sfx("speed-burst", 0.5, 1.4);
            break;
          case "stomp":
            sfx("boost", 0.7, 0.7);
            break;
          case "trick":
            sfx("score", 0.7, 1.2);
            break;
          case "mint":
            sfx("energy", 0.5, e.d === "O" ? 1.3 : 1);
            break;
          case "cast":
            sfx(
              {
                M: "ally-mass",
                C: "ally-charge",
                S: "ally-space",
                T: "ally-time",
              }[e.el],
              0.9,
            );
            break;
          case "arc":
            sfx("laser", 0.35, 1.3);
            break;
          case "shot":
            if (e.kind === "bolt") sfx("laser", 0.1, 1.9 + Math.random() * 0.2);
            else if (e.kind === "scatter")
              (sfx("impact", 0.6, 1.5), sfx("laser", 0.2, 0.7));
            else if (e.kind === "lance") sfx("laser", 0.25, 0.75);
            else sfx("bump", 0.5, 1.4);
            break;
          case "od":
            sfx(
              {
                M: "ally-mass",
                C: "ally-charge",
                S: "ally-space",
                T: "ally-time",
              }[e.el],
              1,
              0.7,
            );
            sfx("explosion", 0.8, 0.7);
            break;
          case "strike":
            sfx("laser", 0.35, 0.6 + Math.random() * 0.3);
            break;
          case "glide":
            sfx("drift-release", 0.45, 0.7);
            break;
          case "juggle":
            sfx("switch", 0.45, 1.5);
            break;
          case "relic":
            sfx("speed-burst", 0.6, 0.7);
            sfx("crystal", 0.5, 0.6);
            break;
          case "relicEnd":
            sfx("switch", 0.35, 0.7);
            break;
          case "aircast":
            sfx("switch", 0.5, 2.0);
            break;
          case "skykill":
            sfx("switch", 0.45, 1.5);
            break;
          case "focus":
            sfx("switch", 0.4, 2.4);
            break;
          case "draft":
            sfx("speed-burst", 0.5, 1.1);
            break;
          case "ring":
            sfx("switch", 0.55, 1.8);
            sfx("speed-burst", 0.45, 1.3);
            break;
          case "pod":
            sfx("explosion", 0.7, 0.8 + Math.random() * 0.2);
            break;
          case "smash":
            sfx("crystal", 0.55, 0.8 + Math.random() * 0.5);
            break;
          case "pad":
            sfx("speed-burst", 0.5, 1.15);
            break;
          case "turbo":
            sfx("speed-burst", 0.4 + e.tier * 0.15, 0.9 + e.tier * 0.1);
            break;
          case "driftTier":
            sfx("switch", 0.4, 1 + e.tier * 0.2);
            break;
          case "close":
            sfx("drift-release", 0.5, 1.2);
            break;
          case "shell":
            sfx("explosion", 0.35, 1.3);
            break;
          case "slam":
            sfx("explosion", e.armed ? 0.8 : 0.4, e.armed ? 0.8 : 1.2);
            break;
          case "burst":
            sfx("ally-space", 0.6, 0.7);
            sfx("explosion", 0.4, 1.1);
            break;
          case "overheat":
            sfx("shield-down", 0.4, 1.4);
            break;
          case "vent":
            sfx("drift-release", 0.5, 1.4);
            break;
          case "spawn":
            sfx("spawn", 0.35);
            break;
          case "dodge":
            sfx("drift-release", 0.7);
            break;
          case "land": {
            const d = Math.hypot(e.x - m.craft.p[0], e.z - m.craft.p[2]);
            if (d < 60) sfx("impact", 0.5 * (1 - d / 60), 0.6);
            if (e.kind === "bolt" && d < 90)
              sfx("explosion", 0.35 * (1 - d / 90), 1.3);
            break;
          }
          default:
            break;
        }
      }
      if (m.craft.landed > 6)
        sfx("bump", TO.clamp((m.craft.landed - 6) / 8, 0.2, 1), 0.7);
    }

    function setVol(k, v) {
      vol[k] = v;
      try {
        localStorage.setItem("overland_audio", JSON.stringify(vol));
      } catch (e) {
        /* fine */
      }
      if (!ctx) return;
      if (k === "master") master.gain.value = v;
      if (k === "music") musicBus.gain.value = v;
      if (k === "sfx") {
        sfxBus.gain.value = v;
        engineBus.gain.value = v * 0.9;
      }
    }

    return {
      unlock,
      music,
      sfx,
      update,
      events,
      setVol,
      vol,
      ui: (n) => sfx(n || "click", 0.5),
    };
  }
  TO.Audio = { make };
})(typeof window !== "undefined" ? window : globalThis);
