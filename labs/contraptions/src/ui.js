/* Contraptions lab — the page (round 3): a free eye in a 3D workshop. The eye flies; the hand is a ray through the
   middle of the screen (a gamepad) or the pointer (a mouse). Everything the hand does is LAB.tools over the sim, so the
   bars build with the same moves. This file is input, camera, readouts and sound; it never changes a rule. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const T = LAB.tools;
  const V = LAB.vec;
  const X = LAB.ETHER;
  const ELS = LAB.ELEMENTS;
  const NAMES = g.ETHERION.names;
  const COL = g.ETHERION.colors;
  const $ = (id) => document.getElementById(id);
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
  const canvas = $("view");
  const view = LAB.View(canvas);

  /* ── state ── */
  let W = null;
  let scene = null;
  let H = T.makeHand();
  const eye = { p: [0, 3, 12], yaw: 0, pitch: -0.12 };
  const chase = { p: [0, 4, 10], yaw: 0, t: [0, 0, 0] };
  let mode = "build"; // or "drive"
  let frozen = false;
  let slow = 1;
  let device = "keys"; // what the player last touched: "pad" or "keys" (the hints follow it)
  let turnAxis = 0;
  let ledgerBase = null;
  let acc = 0;
  let last = performance.now();
  let stepMs = 0;
  let lastEvents = 0;
  const JOINT_ABOUT = {
    weld: "rigid",
    hinge: "turns on a pin",
    rope: "two ends, a winch",
    wire: "current and lines",
    tension: "clamp: stretch or squeeze",
    bend: "clamp: bow it",
  };
  const AXIS_NAMES = ["upright", "sideways", "roll"];

  /* ── names ── */
  const PART_NAMES = {
    crystalM: "Mass crystal", crystalC: "Charge crystal", crystalS: "Space crystal", crystalT: "Time crystal", crystalO: "Omni crystal",
    cell: "felt cell", lamp: "lamp", oilLamp: "signal lamp", pane: "glass pane", lodestone: "lodestone", reed: "low reed", reedHigh: "high reed",
    bladder: "bladder", chest: "chest", hoop: "steel hoop", acidPot: "acid pot", basePot: "base pot", forge: "forge", lattice: "reed lattice",
    wheel: "wheel", bar: "copper bar", bow: "ash bow", stave: "oak stave", beam: "timber beam", plank: "timber plank", block: "rock block",
    weight: "iron weight", rod: "copper rod", bob: "lead bob", jar: "jar", plate: "iron plate", porter: "courier",
  };
  const specKind = new Map(Object.entries(LAB.PARTS).map(([k, s]) => [s, k]));
  function nameOf(b) {
    if (!b) return "the land";
    if (b.kind === "vessel") return "vessel";
    if (b.kind === "wheel") return "vessel wheel";
    if (b.spec.label) return b.spec.label;
    const k = specKind.get(b.spec);
    if (k) return PART_NAMES[k] || k;
    for (const [s, kk] of specKind) if (s.mat === b.mat && s.hw === b.spec.hw && s.hh === b.spec.hh && s.shape === b.spec.shape && !!s.crystal === !!b.spec.crystal) return PART_NAMES[kk] || kk;
    if (b.crystal) return `${NAMES[b.crystal.el]} crystal`;
    return `${b.mat} ${b.fixed ? "frame" : b.shape === "circle" ? "ball" : "part"}`;
  }

  /* ── sound: small synthesised voices, so the physics can be heard ── */
  const snd = (function () {
    let ctx = null,
      master = null,
      noise = null,
      on = true;
    const voices = {};
    function start() {
      if (ctx || !on) return;
      const AC = g.AudioContext || g.webkitAudioContext;
      if (!AC) return;
      try {
        ctx = new AC();
      } catch (e) {
        return;
      }
      master = ctx.createGain();
      master.gain.value = 0.5;
      const comp = ctx.createDynamicsCompressor();
      master.connect(comp);
      comp.connect(ctx.destination);
      const n = ctx.sampleRate;
      noise = ctx.createBuffer(1, n, n);
      const d = noise.getChannelData(0);
      let s = 1234567;
      for (let i = 0; i < n; i++) {
        s = (s * 1664525 + 1013904223) >>> 0;
        d[i] = s / 2147483648 - 1;
      }
    }
    const now = () => ctx.currentTime;
    function burst(freq, q, gain, dur, type = "bandpass") {
      if (!ctx) return;
      const src = ctx.createBufferSource();
      src.buffer = noise;
      src.loop = true;
      src.loopStart = (freq * 7.13) % 0.8;
      const f = ctx.createBiquadFilter();
      f.type = type;
      f.frequency.value = freq;
      f.Q.value = q;
      const a = ctx.createGain();
      a.gain.setValueAtTime(gain, now());
      a.gain.exponentialRampToValueAtTime(0.0008, now() + dur);
      src.connect(f);
      f.connect(a);
      a.connect(master);
      src.start(now(), src.loopStart);
      src.stop(now() + dur + 0.02);
    }
    function ping(freq, gain, dur, type = "sine", glide = 1) {
      if (!ctx) return;
      const o = ctx.createOscillator();
      o.type = type;
      o.frequency.setValueAtTime(freq, now());
      if (glide !== 1) o.frequency.exponentialRampToValueAtTime(freq * glide, now() + dur);
      const a = ctx.createGain();
      a.gain.setValueAtTime(gain, now());
      a.gain.exponentialRampToValueAtTime(0.0008, now() + dur);
      o.connect(a);
      a.connect(master);
      o.start();
      o.stop(now() + dur + 0.02);
    }
    const HIT = {
      // material → [band Hz, Q, ring Hz (0 none), ring seconds]
      timber: [520, 2.5, 0, 0], oak: [430, 2.5, 0, 0], ash: [600, 3, 0, 0], spruce: [680, 3, 0, 0], cedar: [560, 2.5, 0, 0], reed: [1100, 3, 0, 0],
      rock: [260, 1.2, 0, 0], stone: [220, 1.2, 0, 0], terracotta: [900, 4, 1350, 0.12], lodestone: [300, 1.5, 0, 0],
      metal: [1700, 5, 1180, 0.5], steel: [2300, 6, 1760, 0.7], copper: [1400, 5, 880, 0.6], lead: [300, 1, 0, 0],
      glass: [3200, 8, 2640, 0.5], crystal: [3600, 9, 3136, 0.9], felt: [180, 0.8, 0, 0], hide: [240, 1, 0, 0], silk: [200, 0.8, 0, 0],
      soil: [140, 0.8, 0, 0],
    };
    let hitBudget = 0;
    function hit(v, mat, m) {
      if (!ctx || hitBudget > 5) return;
      hitBudget++;
      const h = HIT[mat] || HIT.rock;
      const gain = clamp((v - 0.8) / 9, 0.02, 0.9) * clamp(0.35 + Math.log10(Math.max(1, m)) / 4, 0.3, 1);
      const big = clamp(1.25 - Math.log10(Math.max(1, m)) / 6, 0.6, 1.3); // heavier things sound lower
      burst(h[0] * big, h[1], gain, 0.07 + 0.1 * gain);
      if (m > 80) burst(90, 0.7, gain * 0.7, 0.18, "lowpass");
      if (h[2]) {
        ping(h[2] * big, gain * 0.22, h[3]);
        ping(h[2] * big * 2.76, gain * 0.08, h[3] * 0.6);
      }
    }
    // a held voice: an oscillator whose loudness and pitch follow a value, made on first use
    function voice(id, type, make) {
      if (!ctx) return null;
      if (voices[id]) return voices[id];
      const o = ctx.createOscillator();
      o.type = type;
      const a = ctx.createGain();
      a.gain.value = 0;
      let out = a;
      if (make) out = make(a);
      o.connect(a);
      out.connect(master);
      o.start();
      return (voices[id] = { o, a });
    }
    function hold(id, type, freq, gain, make) {
      const vc = voice(id, type, make);
      if (!vc) return;
      vc.o.frequency.setTargetAtTime(freq, now(), 0.04);
      vc.a.gain.setTargetAtTime(gain, now(), 0.06);
    }
    let wind = null;
    function windBed(u) {
      if (!ctx) return;
      if (!wind) {
        const src = ctx.createBufferSource();
        src.buffer = noise;
        src.loop = true;
        const f = ctx.createBiquadFilter();
        f.type = "lowpass";
        f.frequency.value = 300;
        const a = ctx.createGain();
        a.gain.value = 0;
        src.connect(f);
        f.connect(a);
        a.connect(master);
        src.start();
        wind = { f, a };
      }
      wind.a.gain.setTargetAtTime(clamp(u / 40, 0, 0.5), now(), 0.3);
      wind.f.frequency.setTargetAtTime(220 + u * 22, now(), 0.3);
    }
    const lp = (hz) => (a) => {
      const f = ctx.createBiquadFilter();
      f.type = "lowpass";
      f.frequency.value = hz;
      a.connect(f);
      return f;
    };
    return {
      start,
      frame() {
        hitBudget = 0;
        if (ctx && ctx.state === "suspended") ctx.resume();
      },
      hit,
      snap(force) {
        burst(2600, 1.5, 0.5, 0.09, "highpass");
        burst(160, 0.8, clamp(force / 40000, 0.2, 0.8), 0.22, "lowpass");
      },
      tick(up) {
        burst(up ? 2100 : 1500, 6, 0.16, 0.035);
      },
      ui(kind) {
        if (kind === "grab") ping(330, 0.1, 0.08, "triangle", 1.5);
        else if (kind === "drop") ping(300, 0.09, 0.09, "triangle", 0.6);
        else if (kind === "join") {
          burst(900, 3, 0.25, 0.06);
          ping(660, 0.12, 0.12, "triangle");
          ping(990, 0.07, 0.16, "triangle");
        } else if (kind === "cut") {
          burst(4200, 4, 0.22, 0.05, "highpass");
          ping(520, 0.08, 0.1, "triangle", 0.5);
        } else if (kind === "make") ping(440, 0.12, 0.14, "sine", 1.8);
        else if (kind === "unmake") ping(500, 0.12, 0.2, "sine", 0.3);
        else if (kind === "no") ping(150, 0.12, 0.1, "square", 0.9);
        else if (kind === "move") ping(880, 0.04, 0.03, "triangle");
        else if (kind === "light") ping(1320, 0.08, 0.25, "sine");
      },
      sing(onNow) {
        hold("sing1", "sawtooth", 196, onNow ? 0.09 : 0, lp(900));
        hold("sing2", "triangle", 294 + Math.sin(performance.now() / 90) * 3, onNow ? 0.07 : 0);
      },
      reed(i, pitch, amp) {
        hold("reed" + i, "triangle", pitch * 44, clamp(amp, 0, 0.12));
      },
      strain(s) {
        // a taut creak that climbs as the hand stretches, sinks as it squeezes
        hold("strain", "sawtooth", 82 * Math.pow(2, s * 0.9), Math.abs(s) > 0.02 ? 0.035 + 0.03 * Math.abs(s) : 0, lp(520));
      },
      hum(P) {
        hold("hum", "sine", 120, clamp(Math.sqrt(P) / 25, 0, 0.06));
      },
      wind: windBed,
      toggle() {
        on = !on;
        if (master) master.gain.value = on ? 0.5 : 0;
        return on;
      },
      get on() {
        return on;
      },
    };
  })();

  /* ── toasts ── */
  let toastT = 0;
  function say(text) {
    const t = $("toast");
    t.textContent = text;
    t.classList.add("on");
    toastT = 2.2;
  }

  /* ── scenes ── */
  function lookAt(p, from) {
    if (from) eye.p = from.slice();
    const d = [p[0] - eye.p[0], p[1] - eye.p[1], p[2] - eye.p[2]];
    const l = Math.hypot(d[0], d[1], d[2]) || 1;
    eye.yaw = Math.atan2(d[0], -d[2]);
    eye.pitch = clamp(Math.asin(d[1] / l), -1.45, 1.45);
  }
  function load(id, opts) {
    const ix = typeof id === "number" ? ((id % LAB.SCENES.length) + LAB.SCENES.length) % LAB.SCENES.length : LAB.SCENES.findIndex((s) => s.id === id);
    scene = LAB.SCENES[Math.max(0, ix)];
    W = scene.build(opts || {});
    H = T.makeHand();
    mode = "build";
    acc = 0;
    lastEvents = W.events.length;
    view.setWorld(W);
    const vw = W.view;
    if (vw && vw.fixed) lookAt(vw.look, vw.eye);
    else if (vw) {
      // frame the device: keep the scene's chosen angle, stand as near as shows all of it
      let lo = vw.look.slice(),
        hi = vw.look.slice();
      for (const b of W.bodies) {
        if (b.kind === "vessel" || b.kind === "wheel") continue;
        const a = LAB.aabb(b);
        for (let i = 0; i < 3; i++) {
          lo[i] = Math.min(lo[i], a[i]);
          hi[i] = Math.max(hi[i], a[i + 3]);
        }
      }
      {
        const c = [(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2];
        const r = Math.max(2.2, Math.hypot(hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]) / 2);
        const d = [vw.eye[0] - vw.look[0], vw.eye[1] - vw.look[1], vw.eye[2] - vw.look[2]];
        const l = Math.hypot(d[0], d[1], d[2]) || 1;
        const dist = (r / Math.sin((26 * Math.PI) / 180)) * 1.08;
        const e = [c[0] + (d[0] / l) * dist, c[1] + (d[1] / l) * dist, c[2] + (d[2] / l) * dist];
        e[1] = Math.max(e[1], LAB.landH(W.land, e[0], e[2]) + 1.4);
        lookAt([c[0], c[1] + r * 0.05, c[2]], e);
      }
    } else {
      const f = W.focus ? W.focus() : [0, 2.5];
      lookAt([f[0], f[1], f[2] || 0], [f[0], f[1] + 1.8, (f[2] || 0) + 11]);
    }
    ledgerBase = LAB.ledger(W);
    if (W.drive) {
      mode = "drive";
      chase.p = eye.p.slice();
      const c = W.vessel.chassis;
      chase.t = [c.x, c.y, c.z];
    }
    drawScene();
    hudT = 0;
  }
  const restart = () => load(scene.id);

  /* ── input ── */
  const keys = new Set();
  const mouse = { x: 0, y: 0, nx: 0, ny: 0, look: false, moved: 0, on: false };
  const pp = []; // the pad's buttons last frame
  const held = {}; // seconds each pad button or key action has been down
  let padNow = null;
  const dz = (v) => (Math.abs(v) < 0.16 ? 0 : (v - Math.sign(v) * 0.16) / 0.84);
  const pb = (i) => !!(padNow && padNow.buttons[i] && (padNow.buttons[i].pressed || padNow.buttons[i].value > 0.4));
  const pv = (i) => (padNow && padNow.buttons[i] ? padNow.buttons[i].value || (padNow.buttons[i].pressed ? 1 : 0) : 0);
  const pressed = (i) => pb(i) && !pp[i];
  const released = (i) => !pb(i) && pp[i];
  let repeatT = 0;
  let wheelOpen = false;
  let overlay = null; // "palette" | "menu" | null
  let crankTick = 0;
  let crankHeld = null;

  /* what the hand can do: every verb in one place, used by the pad, the keys and the bars' page hooks */
  const act = {
    grab() {
      snd.start();
      if (W.grab) {
        const r = T.drop(W, H);
        if (r && r.stored) say(`Put the ${nameOf(r.b)} in the ${nameOf(r.box)}`);
        else if (r && r.box) say("No room inside for that");
        snd.ui("drop");
        return;
      }
      const b = H.hit && H.hit.b;
      if (b && b.fixed) {
        if (!act.use()) say(`The ${nameOf(b)} is fixed in place`), snd.ui("no");
        return;
      }
      if (T.grab(W, H)) {
        snd.ui("grab");
        turnAxis = 0;
      }
    },
    join() {
      const kind = H.joint;
      const r = T.join(W, H, kind);
      if (!r) {
        say(kind === "rope" || kind === "wire" ? `Point at a part or the land to start a ${kind}` : W.grab || (H.hit && H.hit.b) ? "Nothing within reach to join to: hold it against something" : "Hold a part against another, then join");
        snd.ui("no");
        return null;
      }
      if (r.first) {
        say(`${kind === "rope" ? "Rope" : "Wire"}: now point at the other end and join again`);
        snd.ui("move");
        return r;
      }
      const j = r.j;
      say(`${kind === "weld" ? "Welded" : kind === "hinge" ? "Hinged" : kind === "rope" ? "Roped" : kind === "wire" ? "Wired" : kind === "tension" ? "Clamped" : "Bow-clamped"} the ${nameOf(j.A)} to ${j.B ? "the " + nameOf(j.B) : "the land"}`);
      snd.ui("join");
      view.burst(LAB.jointPoints(j)[0], "#ffe7a8", 10, 1.6, 0.4, 2);
      return r;
    },
    cut() {
      const r = T.cut(W, H);
      if (!r) return snd.ui("no"), null;
      if (r.cancelled) return say("Let the line go"), r;
      say(`Cut the ${r.j.kind === "tension" || r.j.kind === "bend" ? "clamp" : r.j.kind}`);
      snd.ui("cut");
      return r;
    },
    unmake() {
      const b = T.unmake(W, H);
      if (!b) return snd.ui("no"), null;
      view.burst([b.x, b.y, b.z], "#cfd8e6", 16, 2.5, 0.5, 1);
      say(`Unmade the ${nameOf(b)}${ELS.some((e) => b.e[e]) ? ": its infusion went back to the air" : ""}`);
      snd.ui("unmake");
      return b;
    },
    use() {
      const r = T.use(W, H);
      if (!r) return null;
      if (r.lamp) say(r.on ? "Lit the lamp" : "Doused the lamp"), snd.ui("light");
      if (r.switch) say(r.on ? "Switch closed: the circuit is whole" : "Switch open"), snd.tick(r.on), snd.snap(r.on ? 9000 : 5000);
      else if (r.took) say(`Took the ${nameOf(r.took)} out`), snd.ui("grab");
      else if (r.empty) say("The chest is empty"), snd.ui("no");
      else if (r.washed) say(`Washed the ${nameOf(r.washed)} in ${r.with.spec.wash > 0 ? "acid: its doors open" : "base: its doors shut"}`), snd.ui("light");
      return r;
    },
    turn(steps) {
      if (!W.grab) return;
      T.turn(H, turnAxis, steps);
      snd.ui("move");
    },
    axis() {
      turnAxis = (turnAxis + 1) % 3;
      say(`Turning ${AXIS_NAMES[turnAxis]}`);
    },
    square() {
      if (W.grab) T.square(H), snd.ui("move");
    },
    joint(d) {
      const k = LAB.JOINT_KINDS;
      H.joint = k[(k.indexOf(H.joint) + d + k.length) % k.length];
      if (H.rope && H.joint !== "rope" && H.joint !== "wire") H.rope = null;
      snd.ui("move");
      drawTool();
    },
    setJoint(kind) {
      H.joint = kind;
      if (H.rope && kind !== "rope" && kind !== "wire") H.rope = null;
      drawTool();
    },
    make(spec, infuse) {
      snd.start();
      const b = T.make(W, H, spec, true);
      if (infuse) b.e[infuse] = { M: 60, S: 60, T: 150, C: 200 }[infuse];
      ledgerBase = LAB.ledger(W);
      turnAxis = 0;
      snd.ui("make");
      view.burst([b.x, b.y, b.z], "#ffffff", 10, 1.5, 0.35, 0);
      return b;
    },
    drive() {
      if (!W.vessel) return;
      if (W.grab) T.drop(W, H);
      mode = mode === "drive" ? "build" : "drive";
      if (mode === "drive") {
        const c = W.vessel.chassis;
        chase.p = [eye.p[0], eye.p[1], eye.p[2]];
        chase.t = [c.x, c.y, c.z];
        say("Driving: left stick steers, RT and LT are the throttle");
      } else {
        // step off beside the vessel, looking where it looks
        const c = W.vessel.chassis;
        lookAt([c.x, c.y + 0.5, c.z], chase.p);
      }
    },
    freeze() {
      frozen = !frozen;
      if (!frozen) LAB.ghostOverlaps(W); // what was built overlapping passes through until it is clear
      say(frozen ? "Time stopped: build in peace, then start it again" : "Time runs");
      drawScene();
    },
    restart,
  };

  /* ── the part palette ── */
  const SPECIALS = [
    { id: "crystal", name: "Crystal", variants: [["Mass", "crystalM"], ["Charge", "crystalC"], ["Space", "crystalS"], ["Time", "crystalT"], ["Omni", "crystalO"]], about: "Holds 600 units. Stretch it and it sheds them into whatever it touches; squeeze it and it draws them back." },
    { id: "cell", name: "Felt cell", part: "cell", about: "Soft felt takes an infusion easily and strains under a light load, or in your hand." },
    { id: "bar", name: "Copper bar", part: "bar", about: "Infuse it with Charge and bow it: one face goes positive, the other negative. A battery." },
    { id: "bow", name: "Ash bow", part: "bow", about: "Springy ash for a bending clamp: every machine starts as a bow." },
    { id: "lamp", name: "Lamp", part: "lamp", about: "Wire its two faces into a circuit and it lights with the current." },
    { id: "jar", name: "Jar", part: "jar", about: "Wire its two faces to a bent bar's and it takes a share of the charge. Cut the wires and carry it: it keeps what it took." },
    { id: "switch", name: "Switch", part: "switch", about: "Wire one face to each half of a circuit. Open, it holds a charge back; closed, the charge goes all at once." },
    { id: "oilLamp", name: "Signal lamp", part: "oilLamp", about: "A lamp you light by hand. Its light travels through panes." },
    { id: "pane", name: "Glass pane", part: "pane", about: "Light passes through. Infused with Time and squeezed, it holds the light inside for a while." },
    { id: "lodestone", name: "Lodestone", part: "lodestone", about: "Confines a field line into a channel. A row of them is a rail a line follows round a corner." },
    { id: "reed", name: "Tuned reed", variants: [["Low, 5 Hz", "reed"], ["High, 11 Hz", "reedHigh"]], about: "Rings when you sing or the wind blows, and shakes whatever it is joined to." },
    { id: "bladder", name: "Bladder", part: "bladder", about: "Rings at 5 Hz. Infused with Space it swells and shrinks with the note: the heart of a pump." },
    { id: "chest", name: "Chest", part: "chest", about: "Drop parts in. Infuse it with Space and stretch it: the room inside grows while the outside stays." },
    { id: "hoop", name: "Steel hoop", part: "hoop", about: "Stiff steel to clamp round a chest or a stave and hold a strain for nothing." },
    { id: "stave", name: "Oak stave", part: "stave", about: "A tall oak stave for frames and for clamping." },
    { id: "acidPot", name: "Acid pot", part: "acidPot", about: "Hold a part, point at the pot and use it: acid opens the part's doors, so it leaks and conducts more." },
    { id: "basePot", name: "Base pot", part: "basePot", about: "Base shuts a part's doors: it holds its infusion and conducts less." },
    { id: "forge", name: "Forge", part: "forge", about: "Held at 900 °C. Heat shakes infusions loose; cold holds them." },
    { id: "lattice", name: "Reed lattice", part: "lattice", about: "A wide lattice the wind blows through. Infused, it changes the wind in its lee." },
    { id: "wheel", name: "Wheel", part: "wheel", about: "A hide wheel. Hinge it to a frame and it rolls." },
  ];
  const palItems = [...Object.entries(LAB.SHAPES).map(([id, s]) => ({ id, name: s.name, shape: s })), ...SPECIALS];
  const pal = { row: 0, item: 0, variant: {}, size: 1, infuse: 0 };
  const SIZES = ["Small", "Medium", "Large"];
  const INFUSE = [null, "M", "C", "S", "T"];
  function palSpec() {
    const it = palItems[pal.item];
    const vi = pal.variant[it.id] || 0;
    if (it.shape) return LAB.shapeSpec(it.id, it.shape.mats[vi], pal.size);
    return LAB.PARTS[it.variants ? it.variants[vi][1] : it.part];
  }
  function palRows() {
    const it = palItems[pal.item];
    const rows = [{ id: "item", n: palItems.length }];
    if (it.shape) rows.push({ id: "variant", n: it.shape.mats.length }, { id: "size", n: 3 });
    else if (it.variants) rows.push({ id: "variant", n: it.variants.length });
    if (!(it.id === "crystal")) rows.push({ id: "infuse", n: INFUSE.length });
    return rows;
  }
  function drawPalette() {
    const it = palItems[pal.item];
    const rows = palRows();
    pal.row = clamp(pal.row, 0, rows.length - 1);
    const vi = pal.variant[it.id] || 0;
    const sel = (id) => (rows[pal.row].id === id ? " sel" : "");
    const opt = (row, i, on, text, extra = "", cls = "") => `<div class="opt${on ? " on" : ""}${cls}" data-row="${row}" data-i="${i}">${extra}${text}</div>`;
    let h = `<h2>Make a part</h2>`;
    h += `<div class="prow${sel("item")}"><label>Part</label><div class="opts">${palItems.map((p, i) => opt("item", i, i === pal.item, p.name, "", i === Object.keys(LAB.SHAPES).length ? " gap" : "")).join("")}</div></div>`;
    if (it.shape)
      h += `<div class="prow${sel("variant")}"><label>Material</label><div class="opts">${it.shape.mats.map((m, i) => opt("variant", i, i === vi, m, `<i style="background:${LAB.MATERIALS[m].color}"></i>`)).join("")}</div></div>`;
    else if (it.variants)
      h += `<div class="prow${sel("variant")}"><label>Kind</label><div class="opts">${it.variants.map((v, i) => opt("variant", i, i === vi, v[0], it.id === "crystal" ? `<i style="background:${COL[v[1].slice(-1)]}"></i>` : "")).join("")}</div></div>`;
    if (it.shape) h += `<div class="prow${sel("size")}"><label>Size</label><div class="opts">${SIZES.map((s, i) => opt("size", i, i === pal.size, s)).join("")}</div></div>`;
    if (it.id !== "crystal")
      h += `<div class="prow${sel("infuse")}"><label>Infused</label><div class="opts">${INFUSE.map((e, i) => opt("infuse", i, i === pal.infuse, e ? NAMES[e] : "Plain", e ? `<i style="background:${COL[e]}"></i>` : "")).join("")}</div></div>`;
    const spec = palSpec();
    const m = LAB.MATERIALS[spec.mat];
    const vol = spec.shape === "circle" ? (4 / 3) * Math.PI * spec.r ** 3 : 8 * spec.hw * spec.hh * ((spec.depth || 0.5) / 2);
    const mass = spec.mass || m.density * vol;
    const dims = spec.shape === "circle" ? `${(spec.r * 2).toFixed(2)} m across` : `${(spec.hw * 2).toFixed(2)} × ${(spec.hh * 2).toFixed(2)} × ${(spec.depth || 0.5).toFixed(2)} m`;
    const soft = m.strength <= 2e4 ? "strains at a touch" : m.strength <= 2e5 ? "strains readily" : m.strength <= 1e6 ? "stiff" : "very stiff";
    const about = it.about || `${it.name} of ${spec.mat}.`;
    h += `<div class="about"><div><b>${mass >= 100 ? mass.toFixed(0) : mass.toFixed(1)} kg</b> · ${dims} · ${spec.mat}, ${soft}${spec.conductor || /copper|steel|metal|lead/.test(spec.mat) ? " · carries current" : ""}<br>${about}${pal.infuse && it.id !== "crystal" ? ` Made holding ${NAMES[INFUSE[pal.infuse]]}: stretch it to show more, squeeze it to show less.` : ""}</div><div class="go">${glyph("A", "Enter")}<span class="btn" data-go="1">Make it</span></div></div>`;
    $("palette").firstElementChild.innerHTML = h;
  }
  function palMove(dx, dy) {
    const rows = palRows();
    if (dy) pal.row = clamp(pal.row + dy, 0, rows.length - 1);
    if (dx) palSet(rows[pal.row].id, null, dx);
    snd.ui("move");
    drawPalette();
  }
  function palSet(row, i, d = 0) {
    const it = palItems[pal.item];
    const wrap = (v, n) => ((v % n) + n) % n;
    if (row === "item") pal.item = i ?? wrap(pal.item + d, palItems.length);
    else if (row === "variant") pal.variant[it.id] = i ?? wrap((pal.variant[it.id] || 0) + d, it.shape ? it.shape.mats.length : it.variants.length);
    else if (row === "size") pal.size = i ?? clamp(pal.size + d, 0, 2);
    else if (row === "infuse") pal.infuse = i ?? wrap(pal.infuse + d, INFUSE.length);
  }
  function palGo() {
    const it = palItems[pal.item];
    closeOverlay();
    const b = act.make(palSpec(), it.id === "crystal" ? null : INFUSE[pal.infuse]);
    say(`Made a ${nameOf(b)}`);
  }
  $("palette").addEventListener("click", (e) => {
    const o = e.target.closest("[data-row]");
    if (o) {
      const rows = palRows();
      pal.row = Math.max(0, rows.findIndex((r) => r.id === o.dataset.row));
      palSet(o.dataset.row, +o.dataset.i);
      drawPalette();
    } else if (e.target.closest("[data-go]")) palGo();
    else if (e.target === $("palette")) closeOverlay();
  });

  /* ── the menu ── */
  let menuIx = 0;
  let menuItems = [];
  function buildMenu() {
    menuItems = [
      { name: "Back to the workshop", do: closeOverlay },
      { name: "Start this scene again", do: () => (restart(), closeOverlay()) },
      { name: () => `Time: ${frozen ? "stopped" : "running"}`, hint: "stop it to build without things falling", do: () => (act.freeze(), drawMenu()) },
      { name: () => `Speed: ${slow === 1 ? "full" : "quarter"}`, hint: "slow motion, to watch a hit or a break", do: () => ((slow = slow === 1 ? 0.25 : 1), drawScene(), drawMenu()) },
      { name: () => `Sound: ${snd.on ? "on" : "off"}`, do: () => (snd.toggle(), drawMenu()) },
    ];
    const group = (title, list) => {
      menuItems.push({ title });
      for (const s of list) menuItems.push({ name: s.name, hint: s.tags || "", scene: s.id, do: () => (load(s.id), closeOverlay()) });
    };
    const dev = new Set(LAB.DEVICES);
    group("Workshop", LAB.SCENES.filter((s) => s.id.startsWith("toybox") || s.id === "workshop"));
    group("Worked devices", LAB.SCENES.filter((s) => dev.has(s.id)));
    group("Benches", LAB.SCENES.filter((s) => !dev.has(s.id) && !s.id.startsWith("toybox") && s.id !== "workshop"));
    menuIx = 0;
  }
  const glyph = (padName, key) => (device === "pad" ? `<kbd class="${padName.length === 1 ? padName : ""}">${padName}</kbd>` : `<kbd class="key">${key}</kbd>`);
  function helpRows() {
    const r = (a, b, text) => `<tr><td>${glyph(a, b)}</td><td>${text}</td></tr>`;
    return (
      r("LS", "W A S D", "move the eye") +
      r("RS", "right-drag", "look around") +
      r("LT RT", "Shift Space", "down and up; with a part in hand, pull it in or push it out (the wheel)") +
      r("A", "click", "grab what you point at; again to let go (over a chest: put it in)") +
      r("X", "F", "join what you hold to what it touches; hold X, or 1 to 6, to pick the joint") +
      r("B", "X", "cut the nearest joint; hold to unmake the part") +
      r("Y", "Tab", "make a part; with one in hand, pick the axis it turns about") +
      r("◄ ►", "◄ ► or R", "turn the held part by 15°") +
      r("▲ ▼", "▲ ▼", "crank the nearest winch or clamp") +
      r("RB", "C", "stretch the part you hold or point at; on the land, raise it") +
      r("LB", "Z", "squeeze it; on the land, dig; both together bend it. A tap uses a lamp, chest or pot (E)") +
      r("R3", "V", "sing (hold): reeds ring") +
      r("L3", "G", "drive the vessel, and step off again") +
      r("View", "P", "stop and start time") +
      r("Menu", "Esc", "this menu")
    );
  }
  function drawMenu() {
    let list = "";
    menuItems.forEach((m, i) => {
      if (m.title) list += `<h3>${m.title}</h3>`;
      else list += `<div class="item${i === menuIx ? " sel" : ""}${m.scene === scene.id ? " cur" : ""}" data-i="${i}"><b>${typeof m.name === "function" ? m.name() : m.name}</b><small>${m.hint || ""}</small></div>`;
    });
    const laws = `<div class="laws"><b>The five laws, as this lab plays them.</b> <b>Ledger:</b> units of Mass, Charge, Space and Time are only ever moved, and every strain has a mirror in whatever holds it. <b>Stretch and squeeze:</b> a stretched part shows more of what it holds (heavier, bigger, faster, more charged), a squeezed part less; raising it costs work, holding is free. <b>Downhill:</b> bend a part and its two faces differ, which pushes things. <b>Lines:</b> a part's state leaves it only along a field line, which lodestone can channel. <b>Doors:</b> acid opens, base shuts; heat shakes an infusion loose.</div>`;
    $("menu").firstElementChild.innerHTML = `<div><h2>Contraptions lab</h2><div class="list">${list}</div></div><div class="help"><h2>Controls</h2><table>${helpRows()}</table>${laws}</div>`;
    const selEl = $("menu").querySelector(".item.sel");
    if (selEl) selEl.scrollIntoView({ block: "nearest" });
  }
  function menuMove(d) {
    let i = menuIx;
    do i = (i + d + menuItems.length) % menuItems.length;
    while (menuItems[i].title);
    menuIx = i;
    snd.ui("move");
    drawMenu();
  }
  $("menu").addEventListener("click", (e) => {
    const o = e.target.closest("[data-i]");
    if (o) menuItems[+o.dataset.i].do();
    else if (e.target === $("menu")) closeOverlay();
  });
  function openOverlay(which) {
    snd.start();
    overlay = which;
    $("palette").classList.toggle("on", which === "palette");
    $("menu").classList.toggle("on", which === "menu");
    if (which === "palette") drawPalette();
    if (which === "menu") {
      buildMenu();
      menuIx = Math.max(0, menuItems.findIndex((m) => m.scene === scene.id));
      drawMenu();
    }
  }
  function closeOverlay() {
    overlay = null;
    $("palette").classList.remove("on");
    $("menu").classList.remove("on");
    canvas.focus();
  }

  /* ── keys and mouse ── */
  addEventListener("keydown", (e) => {
    if (e.metaKey || e.ctrlKey) return;
    device = "keys";
    snd.start();
    const k = e.code;
    if (["Tab", "Space", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Backspace"].includes(k)) e.preventDefault();
    if (overlay === "palette") {
      if (k === "Escape" || k === "Tab") closeOverlay();
      else if (k === "Enter" || k === "Space") palGo();
      else if (k === "ArrowLeft" || k === "KeyA") palMove(-1, 0);
      else if (k === "ArrowRight" || k === "KeyD") palMove(1, 0);
      else if (k === "ArrowUp" || k === "KeyW") palMove(0, -1);
      else if (k === "ArrowDown" || k === "KeyS") palMove(0, 1);
      return;
    }
    if (overlay === "menu") {
      if (k === "Escape") closeOverlay();
      else if (k === "Enter" || k === "Space") menuItems[menuIx].do();
      else if (k === "ArrowUp" || k === "KeyW") menuMove(-1);
      else if (k === "ArrowDown" || k === "KeyS") menuMove(1);
      return;
    }
    if (e.repeat) {
      if (k === "ArrowLeft" || k === "ArrowRight" || k === "KeyR") {
        if (W.grab) act.turn(k === "ArrowLeft" ? -1 : k === "ArrowRight" ? 1 : e.shiftKey ? -1 : 1);
      }
      return;
    }
    keys.add(k);
    if (k === "Escape") openOverlay("menu");
    else if (k === "Tab") openOverlay("palette");
    else if (k === "KeyG") act.drive();
    else if (k === "KeyP") act.freeze();
    else if (k === "Backspace") restart();
    else if (mode === "drive") return;
    else if (k === "KeyF") act.join();
    else if (k === "KeyE") act.use() || snd.ui("no");
    else if (k === "Delete") act.unmake();
    else if (k === "KeyT") W.grab ? act.axis() : null;
    else if (k === "KeyB") act.square();
    else if (k === "KeyR") act.turn(e.shiftKey ? -1 : 1);
    else if (k === "ArrowLeft") W.grab ? act.turn(-1) : act.joint(-1);
    else if (k === "ArrowRight") W.grab ? act.turn(1) : act.joint(1);
    else if (/^Digit[1-6]$/.test(k)) act.setJoint(LAB.JOINT_KINDS[+k.slice(5) - 1]), snd.ui("move");
  });
  addEventListener("keyup", (e) => {
    const k = e.code;
    if (k === "KeyX" && keys.has(k) && !overlay && mode === "build") {
      if ((held.keyX || 0) < 0.5) act.cut();
    }
    keys.delete(k);
  });
  addEventListener("blur", () => keys.clear());
  canvas.addEventListener("contextmenu", (e) => e.preventDefault());
  canvas.addEventListener("mousedown", (e) => {
    device = "keys";
    mouse.on = true;
    snd.start();
    canvas.focus();
    if (e.button === 2 || e.button === 1) {
      mouse.look = true;
      e.preventDefault();
    } else if (e.button === 0 && !overlay && mode === "build") {
      setMouse(e);
      aim();
      act.grab();
    }
  });
  addEventListener("mouseup", (e) => {
    if (e.button === 2 || e.button === 1) mouse.look = false;
  });
  function setMouse(e) {
    mouse.x = e.clientX;
    mouse.y = e.clientY;
    mouse.nx = (e.clientX / innerWidth) * 2 - 1;
    mouse.ny = 1 - (e.clientY / innerHeight) * 2;
  }
  addEventListener("mousemove", (e) => {
    if (mouse.look) {
      eye.yaw += e.movementX * 0.0042;
      eye.pitch = clamp(eye.pitch - e.movementY * 0.0042, -1.45, 1.45);
    }
    if (Math.abs(e.movementX) + Math.abs(e.movementY) > 0) {
      device = "keys";
      mouse.on = true;
    }
    setMouse(e);
  });
  canvas.addEventListener(
    "wheel",
    (e) => {
      e.preventDefault();
      const d = -Math.sign(e.deltaY);
      if (W.grab) H.holdDist = clamp(H.holdDist + d * 0.5, 1.2, H.reach);
      else {
        const f = dir();
        for (let i = 0; i < 3; i++) eye.p[i] += f[i] * d * 1.2;
      }
    },
    { passive: false },
  );

  const dir = () => [Math.sin(eye.yaw) * Math.cos(eye.pitch), Math.sin(eye.pitch), -Math.cos(eye.yaw) * Math.cos(eye.pitch)];
  function camNow() {
    if (mode === "drive") return { pos: chase.p, target: chase.t };
    const d = dir();
    return { pos: eye.p, target: [eye.p[0] + d[0], eye.p[1] + d[1], eye.p[2] + d[2]] };
  }
  function aim() {
    if (mode === "drive") {
      H.hit = null;
      H.crank = null;
      return;
    }
    if (device === "keys" && mouse.on && !mouse.look) {
      const r = view.ray(mouse.nx, mouse.ny);
      T.aim(W, H, eye.p.slice(), r[1]);
    } else T.aim(W, H, eye.p.slice(), dir());
  }

  /* ── one frame of input: the pad and the held keys ── */
  function input(dt) {
    const pads = navigator.getGamepads ? navigator.getGamepads() : [];
    padNow = null;
    for (const p of pads) if (p && p.connected && p.buttons.length >= 16) padNow = padNow || p;
    const out = { mx: 0, mz: 0, my: 0, lx: 0, ly: 0, grip: 0, bend: 0, crank: 0, sing: false, throttle: 0, steer: 0, brake: false, dig: 0 };
    const k = (c) => keys.has(c);
    if (padNow) {
      const ax = padNow.axes.map(dz);
      if (ax.some((v) => v) || padNow.buttons.some((b) => b.pressed)) {
        if (device !== "pad") hudT = 0;
        device = "pad";
        snd.start();
      }
      // overlays take the pad
      if (overlay) {
        repeatT -= dt;
        const dx = (pb(15) ? 1 : 0) - (pb(14) ? 1 : 0) || Math.sign(ax[0]);
        const dy = (pb(13) ? 1 : 0) - (pb(12) ? 1 : 0) || Math.sign(ax[1]);
        if (!dx && !dy) repeatT = 0;
        else if (repeatT <= 0) {
          repeatT = 0.2;
          if (overlay === "palette") palMove(Math.abs(dy) ? 0 : dx, dy);
          else if (dy) menuMove(dy);
        }
        if (pressed(0)) overlay === "palette" ? palGo() : menuItems[menuIx].do();
        else if (pressed(1) || pressed(9) || (overlay === "palette" && pressed(3))) closeOverlay();
        if (overlay === "palette") {
          if (pressed(5)) palSet("item", null, 1), drawPalette();
          if (pressed(4)) palSet("item", null, -1), drawPalette();
        }
      } else if (mode === "drive") {
        out.steer = ax[0];
        out.throttle = pv(7) - pv(6);
        out.brake = pb(0);
        out.lx = ax[2];
        out.crank = (pb(12) ? 1 : 0) - (pb(13) ? 1 : 0);
        if (pressed(10) || pressed(1)) act.drive();
        if (pressed(9)) openOverlay("menu");
        if (pressed(8)) act.freeze();
      } else {
        out.mx = ax[0];
        out.mz = -ax[1];
        out.lx = ax[2];
        out.ly = -ax[3];
        const trig = pv(7) - pv(6);
        if (W.grab) H.holdDist = clamp(H.holdDist + trig * 6 * dt, 1.2, H.reach);
        else out.my = trig;
        if (pressed(0)) act.grab();
        // X: a tap joins; held, it opens the joint strip
        if (pb(2)) {
          held.x = (held.x || 0) + dt;
          if (held.x > 0.3 && !wheelOpen) (wheelOpen = true), drawWheel();
          if (wheelOpen && (pressed(15) || pressed(14))) act.joint(pressed(15) ? 1 : -1), drawWheel();
        } else {
          if (pp[2] && !wheelOpen) act.join();
          if (wheelOpen) (wheelOpen = false), drawWheel();
          held.x = 0;
        }
        // B: a tap cuts; held, it unmakes
        if (pb(1)) {
          held.b = (held.b || 0) + dt;
          if (held.b >= 0.55 && held.b - dt < 0.55) act.unmake();
        } else {
          if (pp[1] && held.b < 0.55) act.cut();
          held.b = 0;
        }
        if (pressed(3)) W.grab ? act.axis() : openOverlay("palette");
        if (!wheelOpen) {
          repeatT -= dt;
          const d = (pb(15) ? 1 : 0) - (pb(14) ? 1 : 0);
          if (!d) repeatT = 0;
          else if (repeatT <= 0) {
            repeatT = pressed(15) || pressed(14) ? 0.3 : 0.11;
            W.grab ? act.turn(d) : pressed(15) || pressed(14) ? act.joint(d) : null;
          }
        }
        out.crank = (pb(12) ? 1 : 0) - (pb(13) ? 1 : 0);
        const rb = pb(5),
          lb = pb(4);
        if (rb && lb) out.bend = 1;
        else out.grip = (rb ? 1 : 0) - (lb ? 1 : 0);
        if (lb) held.lb = (held.lb || 0) + dt;
        else {
          if (pp[4] && held.lb < 0.25) act.use();
          held.lb = 0;
        }
        out.sing = pb(11);
        if (pressed(10)) act.drive();
        if (pressed(9)) openOverlay("menu");
        if (pressed(8)) act.freeze();
      }
      for (let i = 0; i < padNow.buttons.length; i++) pp[i] = pb(i);
    }
    if (!overlay) {
      if (mode === "drive") {
        out.throttle += (k("KeyW") ? 1 : 0) - (k("KeyS") ? 1 : 0);
        out.steer += (k("KeyD") ? 1 : 0) - (k("KeyA") ? 1 : 0);
        out.brake = out.brake || k("Space");
        if (k("ArrowUp")) out.crank = 1;
        if (k("ArrowDown")) out.crank = -1;
      } else {
        out.mx += (k("KeyD") ? 1 : 0) - (k("KeyA") ? 1 : 0);
        out.mz += (k("KeyW") ? 1 : 0) - (k("KeyS") ? 1 : 0);
        out.my += (k("Space") ? 1 : 0) - (k("ShiftLeft") ? 1 : 0);
        if (k("ArrowUp")) out.crank = 1;
        if (k("ArrowDown")) out.crank = -1;
        const c = k("KeyC"),
          z = k("KeyZ");
        if (c && z) out.bend = 1;
        else if (c || z) out.grip = (c ? 1 : 0) - (z ? 1 : 0);
        out.sing = out.sing || k("KeyV");
        if (k("KeyX")) {
          held.keyX = (held.keyX || 0) + dt;
          if (held.keyX >= 0.5 && held.keyX - dt < 0.5) act.unmake();
        } else held.keyX = 0;
      }
    }
    return out;
  }

  /* ── the frame ── */
  let hudT = 0;
  let gripWas = 0;
  function frame(now) {
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    snd.frame();
    const inp = input(dt);
    const c = W.vessel && W.vessel.chassis;
    if (mode === "build") {
      // the eye
      eye.yaw += inp.lx * 2.3 * dt;
      eye.pitch = clamp(eye.pitch + inp.ly * 1.7 * dt, -1.45, 1.45);
      const sp = 7 * dt;
      const fx = Math.sin(eye.yaw),
        fz = -Math.cos(eye.yaw);
      eye.p[0] += (fx * inp.mz - fz * inp.mx) * sp;
      eye.p[2] += (fz * inp.mz + fx * inp.mx) * sp;
      eye.p[1] += inp.my * 5 * dt;
      eye.p[0] = clamp(eye.p[0], -95, 95);
      eye.p[2] = clamp(eye.p[2], -28, 28);
      eye.p[1] = clamp(eye.p[1], LAB.landH(W.land, eye.p[0], eye.p[2]) + 0.5, 60);
      if (c) LAB.driveVessel(W, W.vessel, 0, true, 0);
    } else if (c) {
      LAB.driveVessel(W, W.vessel, clamp(inp.throttle, -1, 1), inp.brake, clamp(inp.steer, -1, 1));
      // the chase camera sits behind and above, and eases after the vessel
      const f = V.qrot(c.o, 1, 0, 0);
      const hy = Math.atan2(f[2], f[0]) + inp.lx * 1.2;
      const want = [c.x - Math.cos(hy) * 7.5, c.y + 3.4, c.z - Math.sin(hy) * 7.5];
      want[1] = Math.max(want[1], LAB.landH(W.land, want[0], want[2]) + 1);
      const e = 1 - Math.exp(-dt * 4);
      for (let i = 0; i < 3; i++) chase.p[i] += (want[i] - chase.p[i]) * e;
      const tg = [c.x + f[0] * 2, c.y + 0.9, c.z + f[2] * 2];
      const e2 = 1 - Math.exp(-dt * 10);
      for (let i = 0; i < 3; i++) chase.t[i] += (tg[i] - chase.t[i]) * e2;
    }
    aim();
    if (mode === "build" && !overlay) {
      // the grip: on a part, strain; on the land, shape it
      const onLand = H.hit && !H.hit.b && !W.grab;
      if (onLand && (inp.grip || inp.bend)) {
        T.grip(W, H, 0, 0);
        if (inp.grip) T.dig(W, H, inp.grip * 1.6 * dt, 1.7);
      } else T.grip(W, H, inp.grip, inp.bend);
      const gs = W.grab || (H.hit && H.hit.b) ? inp.grip || (inp.bend ? 0.5 : 0) : 0;
      snd.strain(gs);
      gripWas = gs;
      // while the crank is held it stays on the clamp it started on (things move as they strain; the crank must not
      // jump to a neighbour's clamp half way)
      if (inp.crank) {
        if (!crankHeld || !W.joints.includes(crankHeld)) crankHeld = H.crank;
        H.crank = crankHeld;
      } else crankHeld = null;
      const j = T.crank(W, H, inp.crank, dt);
      if (j && inp.crank) {
        crankTick -= dt;
        if (crankTick <= 0) (crankTick = 0.09), snd.tick(inp.crank > 0);
      }
      W.sing = inp.sing;
    } else {
      T.grip(W, H, 0, 0);
      T.crank(W, H, 0, dt);
      W.sing = false;
      snd.strain(0);
      // at the wheel, the crank turns every clamp the vessel carries (a coat of plates squeezed for the climb)
      if (mode === "drive" && inp.crank && W.vessel && !frozen) {
        const c = W.vessel.chassis;
        let any = false;
        for (const j of W.joints)
          if ((j.kind === "tension" || j.kind === "bend") && Math.hypot(j.A.x - c.x, j.A.y - c.y, j.A.z - c.z) < 3.5) {
            LAB.crankTensioner(j, inp.crank * 0.6 * dt);
            any = true;
          }
        crankTick -= dt;
        if (any && crankTick <= 0) (crankTick = 0.09), snd.tick(inp.crank > 0);
      }
    }
    snd.sing(!!W.sing);
    H.plan = mode === "build" && (W.grab || H.rope || wheelOpen || keys.has("KeyF")) ? T.joinPlan(W, H) : null;
    H.cut = mode === "build" && !W.grab && !H.rope ? T.cutTarget(W, H) : null;

    // the sim: fixed 120 Hz steps
    if (!frozen) {
      acc += dt * slow;
      let n = 0;
      const t0 = performance.now();
      while (acc >= LAB.DT && n < 5) {
        LAB.step(W);
        for (const h of W.hits) if (h.v > 0.9) snd.hit(h.v, h.a ? h.a.mat : "rock", h.m);
        acc -= LAB.DT;
        n++;
      }
      if (n) stepMs += ((performance.now() - t0) / n - stepMs) * 0.05;
      if (n === 5) acc = 0;
    } else T.carryFrozen(W);

    // what happened
    while (lastEvents < W.events.length) {
      const e = W.events[lastEvents++];
      if (e.type === "convert") say(`${e.name}: ${NAMES[e.from]} turned to ${NAMES[e.to]}`);
      else if (e.type === "crushed") say("The room shrank: something inside was crushed"), snd.snap(30000);
      else if (e.type === "break") {
        say(e.why === "land" ? "The land gave way under a joint" : e.why === "stretched" ? "A wire pulled loose" : `A ${e.kind === "tension" || e.kind === "bend" ? "clamp" : e.kind} broke at ${(e.force / 1000 / LAB.G0).toFixed(2)} t`);
        snd.snap(e.force || 20000);
      }
    }
    // the bill, said once in a while: a part paying units for its own rise
    for (const b of W.bodies)
      if (b.billT !== undefined && W.t - b.billT < 0.2 && !(W.t - (b.billSaid ?? -1e9) < 15)) {
        b.billSaid = W.t;
        say(`${nameOf(b)} is spending ${NAMES[b.billEl]} to rise: it stands ${LAB.fallHeight(W, b).toFixed(1)} m above the ground. On the ground it is free.`);
      }
    // held voices: reeds, lamps, the wind
    let ri = 0,
      lampP = 0;
    const seen = {};
    for (const b of W.bodies) {
      if (b.spec.pitch && b.soundP > 0 && !seen[b.spec.pitch] && ri < 3) {
        seen[b.spec.pitch] = 1;
        snd.reed(ri++, b.spec.pitch, 0.03 + Math.sqrt(b.soundP) / 80);
      }
      lampP += b.lightP || 0;
    }
    for (; ri < 3; ri++) snd.reed(ri, 5, 0);
    snd.hum(lampP);
    const cp = camNow();
    snd.wind(W.wind ? Math.abs(LAB.windAt(W, cp.pos[0], cp.pos[1], cp.pos[2])) : 0);

    view.render(dt, cp, mode === "build" ? H : null);
    labels();
    toastT -= dt;
    if (toastT <= 0) $("toast").classList.remove("on");
    hudT -= dt;
    if (hudT <= 0) {
      hudT = 0.1;
      hud();
      checkTasks();
    }
    requestAnimationFrame(frame);
  }

  /* ── readouts ── */
  const fmt = (v, d = 1) => (Math.abs(v) >= 100 ? v.toFixed(0) : v.toFixed(d));
  const times = (f) => (f >= 10 ? f.toFixed(0) : f >= 2 ? f.toFixed(1) : f.toFixed(2));
  function drawScene() {
    const st = [];
    if (frozen) st.push(`<span class="chip hot">time stopped</span>`);
    if (slow !== 1) st.push(`<span class="chip hot">quarter speed</span>`);
    if (W.g !== undefined && Math.abs((W.g ?? 1) - 1) > 0.01) st.push(`<span class="chip">${W.g} g</span>`);
    if (W.wind) st.push(`<span class="chip">wind ${W.wind} m/s</span>`);
    if (Math.abs((W.tempC ?? 15) - 15) > 1) st.push(`<span class="chip">${W.tempC} °C</span>`);
    // one experiment at a time (the first not yet tried), with a row of dots for the rest
    let tk = "";
    if (W.tasks) {
      const next = W.tasks.find((t) => !t.ok);
      const dots = W.tasks.map((t) => `<i class="${t.ok ? "ok" : t === next ? "now" : ""}"></i>`).join("");
      tk = `<div class="try"><b>${next ? "Try" : "All tried"}</b>${next ? keysFor(next.text) : "Open the Workshop from the menu and build your own."}</div><div class="dots">${dots}<span>${W.tasks.filter((t) => t.ok).length} of ${W.tasks.length}</span></div>`;
    }
    $("scene").innerHTML = `<h1>${scene.name}</h1>${scene.tags ? `<div class="tags">${scene.tags}</div>` : ""}<p>${noteFor(scene)}</p>${tk}${st.length ? `<div class="state">${st.join("")}</div>` : ""}`;
  }
  // experiments a scene lists (W.tasks): ticked the moment the sim sees them done, and they stay ticked
  function checkTasks() {
    if (!W.tasks) return;
    let news = null;
    for (const t of W.tasks)
      if (!t.ok && t.done()) {
        t.ok = true;
        news = t;
      }
    if (news) {
      drawScene();
      snd.ui("join");
      const left = W.tasks.filter((t) => !t.ok).length;
      say(left ? `Tried. ${left} more to find.` : "Every experiment tried. The Workshop is next: build your own.");
    }
  }
  const keysFor = (t) => (device === "pad" ? t : t.replace(/crank up/g, "crank ▲").replace(/crank the (\w+) lane down/g, "crank the $1 lane ▼"));
  // a scene's note is written with pad names; with keys in hand, say the keys
  function noteFor(s) {
    let n = s.note3 || s.note || "";
    if (device === "pad") return n;
    return n
      .replace(/\(d-pad up\)/g, "(▲)")
      .replace(/\(d-pad down\)/g, "(▼)")
      .replace(/d-pad up/g, "▲")
      .replace(/d-pad down/g, "▼")
      .replace(/\bRB\b/g, "C")
      .replace(/\bLB\b/g, "Z")
      .replace(/\(B\)/g, "(X)")
      .replace(/\(A\)/g, "(click)")
      .replace(/\bR3\b/g, "V");
  }
  function drawTool() {
    const r = H.rope ? " · choose the other end" : "";
    $("tool").innerHTML = `Joint: <b>${H.joint === "tension" ? "tension clamp" : H.joint === "bend" ? "bending clamp" : H.joint}</b> <span style="color:var(--dim)">${JOINT_ABOUT[H.joint]}${r}</span>`;
  }
  function drawWheel() {
    const w = $("wheel");
    w.classList.toggle("on", wheelOpen);
    if (wheelOpen) w.innerHTML = LAB.JOINT_KINDS.map((k) => `<div class="${k === H.joint ? "sel" : ""}"><b>${k === "tension" ? "Clamp" : k === "bend" ? "Bow clamp" : k[0].toUpperCase() + k.slice(1)}</b><small>${JOINT_ABOUT[k]}</small></div>`).join("");
  }
  function hud() {
    // the ledger
    const L = LAB.ledger(W);
    const ok = ledgerBase && ELS.every((e) => L[e] === ledgerBase[e]);
    const tot = ELS.reduce((a, e) => a + L[e], 0),
      tot0 = ledgerBase ? ELS.reduce((a, e) => a + ledgerBase[e], 0) : tot;
    const balanced = ok || tot === tot0;
    let h = `<div class="cap"><span>Ledger</span><span style="color:${balanced ? "#8fe39a" : "#ff8f7f"}">${ok ? "nothing made or lost" : tot === tot0 ? "converted, total kept" : "out of balance"}</span></div><div class="els">`;
    for (const e of ELS) h += `<div style="color:${COL[e]}"><i>${NAMES[e]}</i><span>${L[e]}</span></div>`;
    h += `</div>`;
    const wk = W.work || {};
    if (wk.player || W.paid) h += `<div class="rowline"><em>your cranking</em><span>${fmt((wk.player || 0) / 1000, 2)} kJ</span></div>`;
    if (W.paid > 1) h += `<div class="rowline"><em>paid in units</em><span>${fmt(W.paid / 1000, 2)} kJ</span></div>`;
    if (Math.abs(wk.land || 0) > 100) h += `<div class="rowline"><em>carried by the land</em><span>${fmt(wk.land / 1000, 2)} kJ</span></div>`;
    h += `<div class="rowline"><em>step</em><span>${stepMs.toFixed(2)} ms · ${W.bodies.length} parts</span></div>`;
    $("ledger").innerHTML = h;

    // the inspector: what the hand holds or points at
    const b = mode === "build" ? (W.grab ? W.grab.b : H.hit && H.hit.b) : null;
    W.look = b; // what the player is looking at (an experiment may ask them to look)
    const el = $("inspect");
    el.classList.toggle("hide", !b);
    const cross = $("cross");
    cross.classList.toggle("hide", !(mode === "build" && (device === "pad" || mouse.look || !mouse.on)));
    cross.className = cross.className.replace(/ ?(part|held)/g, "") + (W.grab ? " held" : b && !b.fixed ? " part" : "");
    if (b) {
      const m = LAB.MATERIALS[b.mat];
      const e3 = LAB.extent(b);
      let s = `<h2>${nameOf(b)}</h2><div class="sub">${b.mat}${b.fixed ? " · fixed" : ""}${W.grab && W.grab.b === b ? " · in hand" : ""} · ${b.shape === "circle" ? `${(e3[0] * 2).toFixed(2)} m` : `${(e3[0] * 2).toFixed(2)} × ${(e3[1] * 2).toFixed(2)} × ${(e3[2] * 2).toFixed(2)} m`}</div>`;
      const line = (name, val, col) => `<div class="rowline"><em>${name}</em><span${col ? ` style="color:${col}"` : ""}>${val}</span></div>`;
      s += line("weight", `<span class="big">${fmt(b.m)} kg</span>${Math.abs(b.fM - 1) > 0.02 ? ` · ×${times(b.fM)}` : ""}`, Math.abs(b.fM - 1) > 0.02 ? COL.M : "");
      if (Math.abs(b.s - 1) > 0.01) s += line("size", `×${times(b.s)}`, COL.S);
      if (Math.abs(b.rate - 1) > 0.01) s += line("clock", `×${times(b.rate)}`, COL.T);
      const v0 = LAB.voltage(b, 0),
        v1 = LAB.voltage(b, 1);
      if (Math.abs(v0) > 0.5 || Math.abs(v1) > 0.5) s += line("faces", `${v0 >= 0 ? "+" : ""}${fmt(v0, 0)} V / ${v1 >= 0 ? "+" : ""}${fmt(v1, 0)} V`, COL.C);
      if (Math.abs(b.temp - (W.tempC ?? 15)) > 2) s += line("heat", `${fmt(b.temp, 0)} °C`, b.temp > 100 ? "#ff9a5a" : "");
      if (b.open) s += line("doors", b.open > 0 ? `acid-washed, open ${b.open.toFixed(1)}` : `base-washed, shut ${(-b.open).toFixed(1)}`);
      if (b.spec.container) s += line("inside", `${b.contents.length} part${b.contents.length === 1 ? "" : "s"} · room ×${times(b.room)}`);
      if (b.bank > 1) s += line("strain store", `${fmt(b.bank / 1000, 2)} kJ`);
      // strain and bend
      const st = clamp(b.strain, -1.5, 1.5),
        bd = clamp(b.bend, -1.5, 1.5);
      const gauge = (v, name) => {
        const w = Math.abs(v) / 1.5 / 2;
        return `<div class="rowline"><em>${name}</em><span>${v > 0.01 ? "stretched" : v < -0.01 ? "squeezed" : "at rest"} ${v >= 0 ? "+" : "−"}${Math.abs(v).toFixed(2)}</span></div><div class="bar mid" style="color:${v >= 0 ? "#ffb36b" : "#7fb6ff"}"><i style="left:${(v >= 0 ? 0.5 : 0.5 - w) * 100}%;width:${w * 100}%"></i></div>`;
      };
      if (!b.fixed || Math.abs(st) > 0.01) s += gauge(st, "strain");
      if (!b.fixed && !b.crystal) {
        // the grip is a force: say how far the hand can take this part, so nobody squeezes iron and wonders
        const ks = LAB.handShare(b, false),
          kb = LAB.handShare(b, true);
        const pc = (v) => (v >= 1 ? "in full" : `${Math.max(1, Math.round(v * 100))}%`);
        s += line("your grip", `stretch ${pc(ks)} · bend ${pc(kb)}`, ks < 0.15 && kb < 0.15 ? "#ffb36b" : "");
        if (ks < 0.15 && kb < 0.15) s += `<div class="sub" style="margin:2px 0 0">Too stiff for the hand. Clamp it, or use a thinner piece.</div>`;
      }
      if (b.billed) s += line("spent rising", `${b.billed} unit${b.billed === 1 ? "" : "s"} · ${LAB.fallHeight(W, b).toFixed(1)} m above the ground`, COL[b.billEl]);
      if (Math.abs(bd) > 0.01) s += gauge(bd, "bend").replace("stretched", "bowed").replace("squeezed", "bowed");
      // infusion
      const full = (e) => (e === "C" ? `${fmt((X.k.C * LAB.take(b, "C") * b.e.C * 1e6) / 2, 0)} µC a face` : `×${times(Math.min(X.clamp[e][1], Math.exp(X.k[e] * LAB.take(b, e) * b.e[e])))}`);
      const inf = ELS.filter((e) => b.e[e] > 0);
      if (b.crystal) {
        const ce = b.crystal.el;
        s += `<div class="rowline"><em>${NAMES[ce]} stored</em><span style="color:${COL[ce]}">${b.crystal.store}</span></div><div class="bar" style="color:${COL[ce]}"><i style="width:${clamp(b.crystal.store / (b.spec.store || 600), 0, 1) * 100}%"></i></div>`;
      }
      for (const e of inf) s += `<div class="rowline"><em>${NAMES[e]} held</em><span style="color:${COL[e]}">${b.e[e]} · stretched, ${full(e)}</span></div><div class="bar" style="color:${COL[e]}"><i style="width:${clamp(b.e[e] / 300, 0, 1) * 100}%"></i></div>`;
      if (inf.length && !b.crystal) {
        const hl = LAB.halfLife(W, b, inf[0]);
        s += line("keeps", `half fades in ${hl < 90 ? `${Math.round(hl)} s` : hl < 5400 ? `${(hl / 60).toFixed(hl < 600 ? 1 : 0)} min` : `${(hl / 3600).toFixed(1)} h`}${b.open < 0 ? " · base-washed" : b.open > 0 ? " · acid-washed" : ""}`);
      }
      if (!inf.length && !b.crystal && !b.fixed) s += `<div class="sub" style="margin:4px 0 0">Plain: stretch a crystal against it to infuse it.</div>`;
      el.innerHTML = s;
    }
    hints();
    drawTool();
  }
  function hints() {
    const out = [];
    const p = (a, key, text) => out.push(`<span>${glyph(a, key)}${text}</span>`);
    const b = H.hit && H.hit.b;
    if (overlay) {
      $("hints").classList.add("hide");
      return;
    }
    $("hints").classList.remove("hide");
    if (mode === "drive") {
      p("LS", "A D", "steer");
      p("RT", "W", "go");
      p("LT", "S", "back");
      p("A", "Space", "brake");
      if (W.vessel && W.joints.some((j) => (j.kind === "tension" || j.kind === "bend") && Math.hypot(j.A.x - W.vessel.chassis.x, j.A.z - W.vessel.chassis.z) < 3.5)) p("↑↓", "↑ ↓", "crank the clamps aboard");
      p("L3", "G", "step off");
    } else if (W.grab) {
      const pl = H.plan;
      p("A", "click", "let go");
      p("X", "F", pl && !pl.first ? `${H.joint} to ${pl.B === W.grab.b ? nameOf(pl.A) : pl.B ? nameOf(pl.B) : "the land"}` : `join (${H.joint})`);
      p("◄►", "◄►", `turn ${AXIS_NAMES[turnAxis]}`);
      p("Y", "T", "turn axis");
      p("LT RT", "wheel", "pull, push");
      p("RB", "C", "stretch");
      p("LB", "Z", "squeeze");
      if (H.crank) p("▲▼", "▲▼", H.crank.winch ? "winch" : "clamp");
      p("B", "X", "hold: unmake");
    } else {
      if (H.rope) p("X", "F", `tie the ${H.joint} here`), p("B", "X", "let it go");
      else if (b && !b.fixed) {
        p("A", "click", `grab the ${nameOf(b)}`);
        p("RB", "C", "stretch");
        p("LB", "Z", "squeeze");
        if (b.spec.glowW || b.spec.container || b.spec.wash) p("LB", "E", b.spec.glowW ? "tap: light" : b.spec.container ? "tap: take out" : "tap: wash");
      } else if (b && (b.spec.glowW || b.spec.container)) p("A", "click", b.spec.glowW ? "light or douse" : "take a part out");
      else if (H.hit) p("RB", "C", "raise the land"), p("LB", "Z", "dig");
      if (H.cut) p("B", "X", `cut the ${H.cut.kind === "tension" || H.cut.kind === "bend" ? "clamp" : H.cut.kind}`);
      if (H.crank) p("▲▼", "▲▼", H.crank.winch ? "reel the winch" : "crank the clamp");
      if (!H.rope && (H.joint === "rope" || H.joint === "wire") && H.hit) p("X", "F", `start a ${H.joint}`);
      p("Y", "Tab", "make a part");
      if (W.bodies.some((o) => o.spec.pitch)) p("R3", "V", "sing");
      p("L3", "G", "drive");
      p("Menu", "Esc", "scenes, help");
    }
    $("hints").innerHTML = out.join("");
  }

  /* floating labels: what a part shows, written on it (only what differs from plain) */
  const labelPool = [];
  function labels() {
    const box = $("labels");
    const cp = camNow();
    const want = [];
    const add = (p, text, col, pri) => want.push({ p, text, col, pri });
    if (W) {
      for (const b of W.bodies) {
        const d = Math.hypot(b.x - cp.pos[0], b.y - cp.pos[1], b.z - cp.pos[2]);
        if (d > 40) continue;
        const parts = [];
        let col = null;
        if (Math.abs(Math.log(b.fM)) > 0.08) parts.push(`×${times(b.fM)} weight`), (col = col || COL.M);
        if (Math.abs(Math.log(b.s)) > 0.04) parts.push(`×${times(b.s)} size`), (col = col || COL.S);
        if (Math.abs(Math.log(b.rate)) > 0.08) parts.push(`×${times(b.rate)} clock`), (col = col || COL.T);
        if (b.spec.container && Math.abs(Math.log(b.room)) > 0.04) parts.push(`room ×${times(b.room)}`), (col = col || COL.S);
        const v0 = LAB.voltage(b, 0),
          v1 = LAB.voltage(b, 1);
        if (Math.abs(v0 - v1) > 5) parts.push(`${fmt(Math.abs(v0 - v1), 0)} V`), (col = col || COL.C);
        if (b.temp > (W.tempC ?? 15) + 40 && b.spec.heat === undefined) parts.push(`${fmt(b.temp, 0)} °C`), (col = col || "#ff9a5a");
        if (!parts.length) continue;
        const e = LAB.extent(b);
        add([b.x, b.y + Math.max(e[0], e[1], e[2]) * 0.6 + 0.35, b.z], parts.join(" · "), col, d);
      }
      const j = mode === "build" ? H.crank : null;
      if (j) {
        const [pa, pb2] = LAB.jointPoints(j);
        const mid = [(pa[0] + pb2[0]) / 2, (pa[1] + pb2[1]) / 2 + 0.3, (pa[2] + pb2[2]) / 2];
        add(mid, j.winch ? `winch ${j.L.toFixed(2)} m` : `${j.kind === "bend" ? "bow" : "clamp"} ${j.set >= 0 ? "+" : "−"}${Math.abs(j.set).toFixed(2)}`, "#ffd98a", 0);
      }
      for (const t of W.tanks || []) add([t.x, t.floor + t.level + 0.4, t.z || 0], `${(t.level * t.area * 1000).toFixed(0)} L`, "#7fc6ff", 5);
    }
    want.sort((a, b) => a.pri - b.pri);
    let n = 0;
    const placed = []; // labels already on screen this frame: a later one that would cover one moves up clear of it
    for (const w of want) {
      if (n >= 18) break;
      const s = view.project(w.p);
      if (!s) continue;
      const wpx = w.text.length * 6.6 + 22;
      let sx = s[0] * innerWidth,
        sy = s[1] * innerHeight;
      for (let tries = 0; tries < 6; tries++) {
        const hit = placed.find((q) => Math.abs(q.x - sx) < (q.w + wpx) / 2 && Math.abs(q.y - sy) < 22);
        if (!hit) break;
        sy = hit.y - 23;
      }
      placed.push({ x: sx, y: sy, w: wpx });
      s[0] = sx / innerWidth;
      s[1] = sy / innerHeight;
      let el = labelPool[n];
      if (!el) box.appendChild((el = labelPool[n] = document.createElement("div")));
      if (el.textContent !== w.text) el.textContent = w.text;
      el.style.color = w.col;
      el.style.display = "";
      el.style.transform = `translate(${(s[0] * innerWidth).toFixed(1)}px, ${(s[1] * innerHeight).toFixed(1)}px) translate(-50%, -100%)`;
      n++;
    }
    for (; n < labelPool.length; n++) labelPool[n].style.display = "none";
    // a scene's signs (W.signs): names standing in the world, on lanes and columns
    const sg = (W && W.signs) || [];
    let m = 0;
    for (const w of sg) {
      const d = Math.hypot(w.p[0] - cp.pos[0], w.p[1] - cp.pos[1], w.p[2] - cp.pos[2]);
      const s = d < 60 ? view.project(w.p) : null;
      if (!s) continue;
      let el = signPool[m];
      if (!el) box.appendChild((el = signPool[m] = document.createElement("div")));
      const html = `<b>${w.text}</b>${w.sub && d < 30 ? `<i>${w.sub}</i>` : ""}`;
      if (el._h !== html) el.innerHTML = el._h = html;
      el.className = "sign " + (w.kind || "");
      el.style.color = w.col || "";
      el.style.display = "";
      el.style.opacity = d > 40 ? "0.5" : "1";
      el.style.transform = `translate(${(s[0] * innerWidth).toFixed(1)}px, ${(s[1] * innerHeight).toFixed(1)}px) translate(-50%, -50%)`;
      m++;
    }
    for (; m < signPool.length; m++) signPool[m].style.display = "none";
  }
  const signPool = [];

  /* ── start ── */
  function resize() {
    view.resize(innerWidth, innerHeight, Math.min(2, g.devicePixelRatio || 1));
  }
  addEventListener("resize", resize);
  resize();
  load(location.hash ? location.hash.slice(1) : LAB.SCENES[0].id);
  drawTool();
  requestAnimationFrame(frame);

  /* hooks for the page checks (tools/pad-check.js) and for poking at the lab from the console */
  LAB.page = {
    get W() {
      return W;
    },
    get hand() {
      return H;
    },
    get mode() {
      return mode;
    },
    get frozen() {
      return frozen;
    },
    eye,
    act,
    load,
    view,
    /** look at a world point (optionally from a place): the hand's ray then runs to it */
    aim(x, y, z = 0, from) {
      device = "pad";
      mouse.on = false;
      lookAt([x, y, z], from);
      aim();
    },
    open: openOverlay,
    close: closeOverlay,
  };
})(typeof window !== "undefined" ? window : globalThis);
