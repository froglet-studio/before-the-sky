/* Vessel kits lab — the page: input (pad first, then keyboard), the HUD, and the fixed-step loop.

   Pad (standard mapping)                 Keyboard
     RT / LT   drive / brake                W S or ↑ ↓
     LS        steer (and pitch in the air) A D or ← →
     RS        look around                  —
     Y         Mass                         I
     X         Charge                       J
     B         Space                        L
     LB        Time                         U
     RB        handbrake                    Space
     A         swap vessel                  Tab or Q
     View      put back on its wheels       R
     d-pad ↓   free crystals on/off         F
     Start     a new lab (next seed)        Backspace
   window.__lab gives a test the live lab. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const K = TO.KITS;
  const DT = TO.Lab.DT;
  const $ = (id) => document.getElementById(id);

  let seed = 1;
  let L = TO.Lab.make(seed, { vessel: "hauler" });
  const view = TO.LabView.make($("view"));
  g.__lab = { get L() { return L; }, casts: [] };

  /* ── input ── */
  const keys = new Set();
  const queued = [];
  const KEYACT = { KeyI: "M", KeyJ: "C", KeyL: "S", KeyU: "T", Tab: "swap", KeyQ: "swap", KeyR: "right", KeyF: "free", Backspace: "reset" };
  addEventListener("keydown", (e) => {
    if (KEYACT[e.code] && !e.repeat) queued.push(KEYACT[e.code]);
    if (KEYACT[e.code] || e.code.startsWith("Arrow") || e.code === "Space") e.preventDefault();
    keys.add(e.code);
    usingPad = false;
  });
  addEventListener("keyup", (e) => keys.delete(e.code));
  addEventListener("blur", () => keys.clear());

  let padPrev = [];
  let usingPad = false;
  const PADACT = { 3: "M", 2: "C", 1: "S", 4: "T", 0: "swap", 8: "right", 13: "free", 9: "reset" };
  function read() {
    const k = (c) => keys.has(c);
    const out = {
      throttle: (k("KeyW") || k("ArrowUp") ? 1 : 0) - (k("KeyS") || k("ArrowDown") ? 1 : 0),
      steer: (k("KeyD") || k("ArrowRight") ? 1 : 0) - (k("KeyA") || k("ArrowLeft") ? 1 : 0),
      pitch: (k("KeyW") || k("ArrowUp") ? 1 : 0) - (k("KeyS") || k("ArrowDown") ? 1 : 0),
      handbrake: k("Space"),
      look: { x: 0, y: 0 },
    };
    const pads = (navigator.getGamepads && navigator.getGamepads()) || [];
    const gp = Array.from(pads).find((x) => x && x.connected);
    if (gp) {
      const b = gp.buttons.map((x) => x.pressed);
      const v = (i) => (gp.buttons[i] ? gp.buttons[i].value : 0);
      const lx = Math.abs(gp.axes[0]) > 0.12 ? gp.axes[0] : 0;
      const ly = Math.abs(gp.axes[1]) > 0.2 ? gp.axes[1] : 0;
      const thr = v(7) - v(6);
      if (Math.abs(thr) > 0.05 || lx || b.some(Boolean)) usingPad = true;
      if (usingPad) {
        out.throttle = thr;
        out.steer = Math.sign(lx) * Math.pow(Math.abs(lx), 1.6);
        out.pitch = ly ? -ly : 0;
        out.handbrake = !!b[5];
        out.look.x = Math.abs(gp.axes[2] || 0) > 0.2 ? gp.axes[2] : 0;
        out.look.y = Math.abs(gp.axes[3] || 0) > 0.2 ? gp.axes[3] : 0;
      }
      for (const [i, act] of Object.entries(PADACT)) if (b[i] && !padPrev[i]) queued.push(act);
      if (b.some((x, i) => x && !padPrev[i])) audio();
      padPrev = b;
    }
    return out;
  }

  /* ── sound: a few synthesized voices, one per element, so nothing is fetched ── */
  let ac = null;
  function audio() {
    if (!ac) {
      try {
        ac = new (window.AudioContext || window.webkitAudioContext)();
      } catch (e) {
        return null;
      }
    }
    if (ac.state === "suspended") ac.resume().catch(() => {});
    return ac;
  }
  addEventListener("pointerdown", audio);
  addEventListener("keydown", audio);
  function tone(f0, f1, dur, type, vol, noise) {
    const a = ac;
    if (!a || a.state !== "running") return;
    const t = a.currentTime;
    const g2 = a.createGain();
    g2.gain.setValueAtTime(vol, t);
    g2.gain.exponentialRampToValueAtTime(0.001, t + dur);
    g2.connect(a.destination);
    if (noise) {
      const buf = a.createBuffer(1, Math.floor(a.sampleRate * dur), a.sampleRate);
      const d = buf.getChannelData(0);
      for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
      const src = a.createBufferSource();
      src.buffer = buf;
      const bp = a.createBiquadFilter();
      bp.type = "bandpass";
      bp.frequency.setValueAtTime(f0, t);
      bp.frequency.exponentialRampToValueAtTime(f1, t + dur);
      src.connect(bp).connect(g2);
      src.start(t);
      return;
    }
    const o = a.createOscillator();
    o.type = type;
    o.frequency.setValueAtTime(f0, t);
    o.frequency.exponentialRampToValueAtTime(f1, t + dur);
    o.connect(g2);
    o.start(t);
    o.stop(t + dur);
  }
  const VOICE = {
    M: () => (tone(90, 40, 0.5, "sine", 0.5), tone(400, 120, 0.35, "", 0.25, true)),
    C: () => (tone(3000, 800, 0.25, "", 0.35, true), tone(880, 1760, 0.12, "square", 0.08)),
    S: () => (tone(1200, 90, 0.45, "", 0.3, true), tone(600, 150, 0.4, "triangle", 0.15)),
    T: () => (tone(440, 1320, 0.4, "sine", 0.15), tone(660, 1980, 0.5, "sine", 0.1)),
  };
  function rumble(strong, weak, ms) {
    const pads = (navigator.getGamepads && navigator.getGamepads()) || [];
    for (const gp of pads) {
      const a = gp && gp.vibrationActuator;
      if (!a || !a.playEffect) continue;
      try {
        a.playEffect("dual-rumble", { duration: ms, strongMagnitude: strong, weakMagnitude: weak }).catch(() => {});
      } catch (e) {
        /* not every pad rumbles */
      }
    }
  }

  /* ── the HUD ── */
  const PADKEY = { M: "Y", C: "X", S: "B", T: "LB" };
  const KEYKEY = { M: "I", C: "J", S: "L", T: "U" };
  function buildHud() {
    $("slots").innerHTML = K.order
      .map(
        (el) => `<div class="slot" id="slot-${el}" style="--c:${K.elements[el].colour}">
          <div class="btn"><span class="pad">${PADKEY[el]}</span><span class="key">${KEYKEY[el]}</span></div>
          <div class="el">${K.elements[el].name}</div>
          <div class="name"></div>
          <div class="pips"></div>
        </div>`,
      )
      .join("");
  }
  buildHud();
  const RX = K.ether.reactions;
  $("rx").innerHTML =
    `<div class="rxh">Reactions found</div>` +
    Object.entries(RX)
      .map(([key, r]) => {
        const [a, b] = key.split(">");
        const cv = g.ETHERION && g.ETHERION.convert[key];
        r = Object.assign({}, cv || {}, r);
        return `<div class="rx" id="rx-${key.replace(">", "")}" title="${r.text}"><i style="background:${K.elements[a].colour}"></i><i style="background:${K.elements[b].colour}"></i>${r.name}</div>`;
      })
      .join("");
  const found = new Set();
  let toastT = 0;
  function toast(s) {
    $("toast").textContent = s;
    $("toast").classList.add("on");
    toastT = 2.2;
  }
  let shownVessel = null;
  function hud(dt) {
    const v = K.vessels[L.vessel];
    if (shownVessel !== L.vessel) {
      shownVessel = L.vessel;
      $("vessel").textContent = v.name;
      $("vtext").textContent = v.text;
      for (const el of K.order) {
        const a = v.kit[el];
        $("slot-" + el).querySelector(".name").textContent = a.name;
        $("slot-" + el).title = a.text;
      }
      $("kittext").innerHTML = K.order.map((el) => `<div style="--c:${K.elements[el].colour}"><b>${v.kit[el].name}</b> ${v.kit[el].text}</div>`).join("");
    }
    for (const el of K.order) {
      const n = L.free ? K.ledger.tank : L.tanks[el];
      const s = $("slot-" + el);
      s.querySelector(".pips").innerHTML = Array.from({ length: K.ledger.tank }, (_, i) => `<i class="${i < n ? "on" : ""}"></i>`).join("");
      s.classList.toggle("empty", n < K.ledger.cost);
      const live = (el === "T" && (L.fx.clamp > 0 || L.fx.surge > 0)) || L.t - L.last[el] < 0.3;
      s.classList.toggle("live", live);
    }
    $("free").style.display = L.free ? "" : "none";
    $("speed").textContent = `${Math.round(TO.V.len(L.craft.v) * 3.6)} km/h`;
    $("ledger").textContent = `cast ${Object.values(L.ledger.casts).reduce((a, b) => a + b, 0)} · built ${Math.round(L.ledger.added)} m³ · cut ${Math.round(L.ledger.removed)} m³ · hits ${L.ledger.dmg}`;
    $("hint").textContent = usingPad ? "RT drive · LT brake · A swap vessel · View flip back over · d-pad ↓ free crystals · Start new lab" : "W/S drive · A/D steer · I J L U cast · Q swap · R flip back over · F free crystals · Backspace new lab";
    for (const e of L.events) {
      if (e.t === "no") toast(e.why);
      if (e.t === "take") toast(`+1 ${K.elements[e.el].name} crystal`);
      if (e.t === "swap") toast(`${K.vessels[e.vessel].name}: ${K.vessels[e.vessel].text}`);
      if (e.t === "cast") {
        g.__lab.casts.push(e.id);
        if (VOICE[e.el]) VOICE[e.el]();
        rumble(e.el === "M" ? 0.8 : 0.3, e.el === "C" ? 0.9 : 0.4, 180);
      }
      if (e.t === "react") {
        toast(`${e.name}: ${e.text}`);
        const [a2, b2] = e.key.split(">");
        if (VOICE[a2]) VOICE[a2]();
        if (VOICE[b2]) setTimeout(VOICE[b2], 90);
        rumble(1, 1, 320);
        if (!found.has(e.key)) {
          found.add(e.key);
          const el = $("rx-" + e.key.replace(">", ""));
          if (el) el.classList.add("on");
        }
      }
      if (e.t === "spring") (tone(180, 720, 0.35, "sine", 0.3), rumble(0.6, 0.2, 150));
      if (e.t === "down") tone(300, 60, 0.4, "sawtooth", 0.12);
    }
    toastT -= dt;
    if (toastT <= 0) $("toast").classList.remove("on");
  }

  /* ── the loop: fixed 120 Hz steps, one action per step ── */
  let acc = 0;
  let last = performance.now();
  function loop(now) {
    const dt = Math.min(0.1, (now - last) / 1000);
    last = now;
    const inp = read();
    acc += dt;
    while (acc >= DT) {
      acc -= DT;
      const act = queued.shift() || null;
      if (act === "reset") {
        seed++;
        L = TO.Lab.make(seed, { vessel: L.vessel, free: L.free });
        continue;
      }
      L.events.length = 0;
      TO.Lab.step(L, Object.assign({}, inp, { act }), DT);
      // the view and HUD read this step's events; a frame may run several steps, so gather them
      pending.push(...L.events);
    }
    L.events = pending.splice(0);
    view.frame(L, dt, inp.look);
    hud(dt);
    L.events.length = 0;
    requestAnimationFrame(loop);
  }
  const pending = [];
  $("loading").remove();
  requestAnimationFrame(loop);
})(typeof window !== "undefined" ? window : globalThis);
