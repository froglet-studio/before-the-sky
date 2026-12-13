/* Contraptions lab — the page: input (gamepad first, keyboard and mouse too), a side-view canvas and the readouts.
   It only reads the sim and calls the same functions the bars call; it never reaches into the solver. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const cv = document.getElementById("view");
  const ctx = cv.getContext("2d");
  const hud = document.getElementById("hud");
  const help = document.getElementById("help");
  const toast = document.getElementById("toast");

  let sceneIx = 0;
  let W = null;
  let hand = { x: 0, y: 2 }; // world metres
  let partIx = 0,
    jointIx = 0;
  let ropeStart = null; // a rope is made in two presses: here, then there
  let acc = 0,
    last = performance.now();
  let mouse = null;
  let ppm = 40; // pixels per metre
  const cam = { x: 0, y: 3 };
  let toastT = 0;
  let lastEvents = 0;

  function load(ix) {
    sceneIx = (ix + LAB.SCENES.length) % LAB.SCENES.length;
    W = LAB.SCENES[sceneIx].build();
    const v = W.vessel.chassis;
    hand = { x: v.x + 3, y: v.y + 1.5 };
    cam.x = v.x + 4;
    cam.y = v.y + 2;
    ropeStart = null;
    lastEvents = 0;
    say(LAB.SCENES[sceneIx].name);
  }
  function say(t) {
    toast.textContent = t;
    toast.style.opacity = 1;
    toastT = 2.2;
  }

  /* ── picking ── */
  function bodyAt(x, y, pad = 0.1, skip) {
    let best = null;
    for (const b of W.bodies) {
      if (b === skip) continue;
      if (LAB.contains(b, x, y, pad)) {
        // prefer the smallest thing under the hand (a crystal on a beam, not the beam)
        const e = LAB.extent(b);
        const a = e[0] * e[1];
        if (!best || a < best.a) best = { b, a };
      }
    }
    return best && best.b;
  }
  const held = () => (W.grab ? W.grab.b : null);
  const target = () => held() || bodyAt(hand.x, hand.y);

  /* ── actions (the same calls the bars make) ── */
  const act = {
    grab() {
      if (W.grab) {
        W.grab.b.wake = true;
        W.grab = null;
        return;
      }
      const b = bodyAt(hand.x, hand.y);
      if (b && !b.fixed && b.kind !== "vessel" && b.kind !== "wheel") {
        W.grab = { b, l: LAB.toLocal(b, hand.x, hand.y), tx: hand.x, ty: hand.y, maxForce: 30000, angle: b.a };
        b.wake = true;
      } else if (!b) {
        const kind = LAB.PART_KINDS[partIx];
        const p = LAB.PARTS[kind];
        if (hand.y < LAB.landH(W.land, hand.x) + 0.2) return say("Too close to the ground");
        const nb = LAB.addBody(W, p, hand.x, hand.y, 0);
        say(`Made a ${kind.replace(/crystal(.)/, (m, e) => LAB.NAMES[e] + " crystal")}`);
        nb.wake = true;
      }
    },
    join() {
      const kind = LAB.JOINT_KINDS[jointIx];
      const A = target();
      if (kind === "rope") {
        if (!ropeStart) {
          if (A) ropeStart = { b: A, x: hand.x, y: hand.y };
          else if (hand.y <= LAB.landH(W.land, hand.x) + 0.3) ropeStart = { b: null, x: hand.x, y: Math.min(hand.y, LAB.landH(W.land, hand.x)) };
          if (ropeStart) say("Rope: now point at the other end and join again");
          return;
        }
        const s = ropeStart;
        ropeStart = null;
        const B = bodyAt(hand.x, hand.y, 0.1, s.b);
        const onLand = !B && hand.y <= LAB.landH(W.land, hand.x) + 0.3;
        if (s.b && (B || onLand)) {
          LAB.addJoint(W, "rope", s.b, B || null, s.x, s.y, { bx: hand.x, by: onLand ? Math.min(hand.y, LAB.landH(W.land, hand.x)) : hand.y });
          return say("Roped");
        }
        if (!s.b && B) {
          LAB.addJoint(W, "rope", B, null, hand.x, hand.y, { bx: s.x, by: s.y });
          return say("Roped to the land");
        }
        return say("Nothing to tie the rope to");
      }
      if (!A) return say("Point at a part to join it");
      const B = bodyAt(hand.x, hand.y, 0.25, A);
      const ground = LAB.landH(W.land, hand.x);
      if (B) LAB.addJoint(W, kind, A, B, hand.x, hand.y);
      else if (hand.y <= ground + 0.3) LAB.addJoint(W, kind, A, null, hand.x, Math.min(hand.y, ground));
      else return say("It has to touch something: a part, the vessel or the land");
      if (W.grab && W.grab.b === A) W.grab = null;
      say(`${kind[0].toUpperCase() + kind.slice(1)}ed to ${B ? (B.kind === "vessel" || B.kind === "wheel" ? "the vessel" : "a part") : "the land"}`);
    },
    cut() {
      let best = null;
      for (const j of W.joints) {
        if (j.unbreakable) continue;
        const [pa, pb] = LAB.jointPoints(j);
        let d;
        if (j.kind === "rope") {
          const ex = pb[0] - pa[0],
            ey = pb[1] - pa[1];
          const t = Math.max(0, Math.min(1, ((hand.x - pa[0]) * ex + (hand.y - pa[1]) * ey) / (ex * ex + ey * ey || 1)));
          d = Math.hypot(pa[0] + t * ex - hand.x, pa[1] + t * ey - hand.y);
        } else d = Math.hypot(pa[0] - hand.x, pa[1] - hand.y);
        if (d < 0.8 && (!best || d < best.d)) best = { j, d };
      }
      if (best) {
        LAB.removeJoint(W, best.j);
        say("Cut");
      } else say("No joint near the hand");
    },
    strain(d) {
      const b = target();
      if (!b || b.fixed) return;
      b.strainSet = Math.max(-1, Math.min(1, Math.round((b.strainSet + d) * 4) / 4));
      b.wake = true;
      say(b.strainSet > 0 ? `Stretched ${b.strainSet}` : b.strainSet < 0 ? `Squeezed ${-b.strainSet}` : "Let go of the strain");
    },
    rotate(d) {
      if (W.grab) W.grab.angle += (d * Math.PI) / 12;
    },
    nextPart() {
      partIx = (partIx + 1) % LAB.PART_KINDS.length;
      say("Make: " + partName(LAB.PART_KINDS[partIx]));
    },
    nextJoint(d = 1) {
      jointIx = (jointIx + d + 3) % 3;
      ropeStart = null;
      say("Join with: " + LAB.JOINT_KINDS[jointIx]);
    },
    land(amount) {
      LAB.dig(W, hand.x, 1.2, amount);
    },
  };
  const partName = (k) => k.replace(/crystal(.)/, (m, e) => LAB.NAMES[e] + " crystal");

  /* ── input ── */
  const keys = new Set();
  addEventListener("keydown", (e) => {
    if (e.repeat) return;
    keys.add(e.code);
    const k = e.code;
    if (k === "KeyN") load(sceneIx + 1);
    else if (k === "KeyR") load(sceneIx);
    else if (k === "KeyJ") act.join();
    else if (k === "KeyK" || k === "KeyX") act.cut();
    else if (k === "KeyE") act.strain(0.25);
    else if (k === "KeyQ") act.strain(-0.25);
    else if (k === "KeyZ") act.rotate(1);
    else if (k === "KeyC") act.rotate(-1);
    else if (k === "Tab") act.nextPart();
    else if (k === "Digit1" || k === "Digit2" || k === "Digit3") {
      jointIx = +k.slice(5) - 1;
      ropeStart = null;
      say("Join with: " + LAB.JOINT_KINDS[jointIx]);
    } else if (k === "KeyG") act.land(-0.4);
    else if (k === "KeyT") act.land(0.4);
    else if (k === "KeyH") {
      help.dataset.touched = 1;
      help.classList.toggle("hide");
    }
    else if (k === "Space") act.grab();
    else return;
    e.preventDefault();
  });
  addEventListener("keyup", (e) => keys.delete(e.code));
  cv.addEventListener("mousemove", (e) => (mouse = [e.offsetX, e.offsetY]));
  cv.addEventListener("mousedown", (e) => {
    mouse = [e.offsetX, e.offsetY];
    toWorldMouse();
    if (e.button === 0) act.grab();
    else if (e.button === 2) act.join();
  });
  cv.addEventListener("contextmenu", (e) => e.preventDefault());
  cv.addEventListener("wheel", (e) => {
    ppm = Math.max(14, Math.min(90, ppm * (e.deltaY > 0 ? 0.9 : 1.1)));
    e.preventDefault();
  });
  function toWorldMouse() {
    if (!mouse) return;
    hand.x = cam.x + (mouse[0] - cv.width / 2 / dpr) / ppm;
    hand.y = cam.y - (mouse[1] - cv.height / 2 / dpr) / ppm;
  }

  const padPrev = [];
  let viewHeld = 0;
  function readPad(dt) {
    const pads = navigator.getGamepads ? navigator.getGamepads() : [];
    let p = null;
    for (const q of pads) if (q && q.connected) p = p || q;
    const out = { throttle: 0, brake: false, crank: 0 };
    if (!p) return out;
    const b = (i) => p.buttons[i] && (p.buttons[i].pressed || p.buttons[i].value > 0.5);
    const val = (i) => (p.buttons[i] ? p.buttons[i].value : 0);
    const press = (i) => b(i) && !padPrev[i];
    const dz = (v) => (Math.abs(v) < 0.15 ? 0 : v);
    out.throttle = val(7) - val(6) + dz(p.axes[0] || 0);
    const rx = dz(p.axes[2] || 0),
      ry = dz(p.axes[3] || 0);
    if (rx || ry) {
      mouse = null;
      hand.x += rx * 9 * dt;
      hand.y -= ry * 9 * dt;
    }
    if (!mouse) {
      const hw = innerWidth / ppm / 2 - 0.5,
        hh = innerHeight / ppm / 2 - 0.5;
      hand.x = Math.max(cam.x - hw, Math.min(cam.x + hw, hand.x));
      hand.y = Math.max(cam.y - hh, Math.min(cam.y + hh, hand.y));
    }
    if (press(0)) act.grab();
    if (press(2)) act.join();
    if (press(1)) act.cut();
    if (press(3)) act.nextPart();
    if (press(5)) act.strain(0.25);
    if (press(4)) act.strain(-0.25);
    if (press(14)) W.grab ? act.rotate(1) : act.nextJoint(-1);
    if (press(15)) W.grab ? act.rotate(-1) : act.nextJoint(1);
    if (b(12)) out.crank = 1;
    if (b(13)) out.crank = -1;
    if (press(10)) act.land(0.4);
    if (press(11)) act.land(-0.4);
    if (press(9)) load(sceneIx + 1);
    // View: tap to start the scene again, hold to show the controls
    if (b(8)) viewHeld += dt;
    else {
      if (padPrev[8] && viewHeld < 0.5) load(sceneIx);
      viewHeld = 0;
    }
    if (viewHeld >= 0.5 && viewHeld - dt < 0.5) {
      help.dataset.touched = 1;
      help.classList.toggle("hide");
    }
    for (let i = 0; i < p.buttons.length; i++) padPrev[i] = b(i);
    return out;
  }

  /* ── the loop: fixed 120 Hz steps, drawn at the screen's rate ── */
  function frame(now) {
    const dt = Math.min(0.1, (now - last) / 1000);
    last = now;
    const pad = readPad(dt);
    toWorldMouse();
    let throttle = pad.throttle;
    if (keys.has("KeyD") || keys.has("ArrowRight")) throttle += 1;
    if (keys.has("KeyA") || keys.has("ArrowLeft")) throttle -= 1;
    const brake = keys.has("ShiftLeft") || keys.has("ShiftRight") || pad.brake;
    let crank = pad.crank;
    if (keys.has("KeyW") || keys.has("ArrowUp")) crank = 1;
    if (keys.has("KeyS") || keys.has("ArrowDown")) crank = -1;
    // the crank turns the winch or motor nearest the hand (all of the scene's winches if none is near)
    const cranks = W.joints.filter((j) => j.winch);
    let near = null;
    for (const j of cranks) {
      const [pa, pb] = LAB.jointPoints(j);
      const d = Math.min(Math.hypot(pa[0] - hand.x, pa[1] - hand.y), Math.hypot(pb[0] - hand.x, pb[1] - hand.y));
      if (d < 4 && (!near || d < near.d)) near = { j, d };
    }
    for (const j of cranks) j.crank = near ? (j === near.j ? crank : 0) : crank;
    LAB.driveVessel(W, W.vessel, Math.max(-1, Math.min(1, throttle)), brake);
    if (W.grab) {
      W.grab.tx = hand.x;
      W.grab.ty = hand.y;
    }
    acc += dt;
    let n = 0;
    while (acc >= LAB.DT && n < 12) {
      LAB.step(W);
      acc -= LAB.DT;
      n++;
    }
    if (n === 12) acc = 0;
    if (W.events.length > lastEvents) {
      const e = W.events[W.events.length - 1];
      say(e.why === "land" ? "The land gave way under a joint" : `A ${e.kind} broke (${(e.force / 1000 / LAB.G0).toFixed(2)} t)`);
      lastEvents = W.events.length;
    }
    if (toastT > 0) {
      toastT -= dt;
      if (toastT <= 0) toast.style.opacity = 0;
    }
    // camera: follow the vessel; with a stick, lean toward the hand (a mouse hand is pinned to the screen, so leaning
    // toward it would chase it off the edge)
    const v = W.vessel.chassis;
    const lean = mouse ? 0.25 : 0.5;
    const fx = v.x + (hand.x - v.x) * lean + 3,
      fy = v.y + (hand.y - v.y) * lean + 2.5;
    cam.x += (fx - cam.x) * Math.min(1, dt * 3);
    cam.y += (fy - cam.y) * Math.min(1, dt * 3);
    draw();
    drawHud();
    requestAnimationFrame(frame);
  }

  /* ── drawing ── */
  let dpr = 1;
  function resize() {
    dpr = Math.min(2, g.devicePixelRatio || 1);
    cv.width = innerWidth * dpr;
    cv.height = innerHeight * dpr;
    ppm = Math.max(18, Math.min(60, innerHeight / 16));
  }
  addEventListener("resize", resize);
  const sx = (x) => (cv.width / 2 / dpr + (x - cam.x) * ppm) * dpr;
  const sy = (y) => (cv.height / 2 / dpr - (y - cam.y) * ppm) * dpr;
  const S = (m) => m * ppm * dpr;

  function dominant(b) {
    let best = null;
    for (const el of LAB.ELEMENTS) if (b.e[el] > 0 && (!best || b.e[el] > b.e[best])) best = el;
    return best;
  }
  function draw() {
    const w = cv.width,
      h = cv.height;
    const sky = ctx.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, "#0d1b2a");
    sky.addColorStop(1, "#2b3d52");
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);
    // a grid, one metre
    ctx.strokeStyle = "rgba(255,255,255,0.04)";
    ctx.lineWidth = 1;
    const x0 = Math.floor(cam.x - w / dpr / ppm / 2),
      x1 = Math.ceil(cam.x + w / dpr / ppm / 2);
    for (let x = x0; x <= x1; x++) {
      ctx.beginPath();
      ctx.moveTo(sx(x), 0);
      ctx.lineTo(sx(x), h);
      ctx.stroke();
    }
    // wind streaks
    if (W.wind) {
      ctx.strokeStyle = "rgba(220,235,255,0.18)";
      const t = W.t;
      for (let i = 0; i < 40; i++) {
        const yy = cam.y - 8 + ((i * 7.3) % 16);
        const xx = x0 + ((i * 13.7 + t * W.wind) % (x1 - x0 + 10)) - 5;
        const u = LAB.windAt(W, xx, yy) / W.wind;
        ctx.globalAlpha = u;
        ctx.beginPath();
        ctx.moveTo(sx(xx), sy(yy));
        ctx.lineTo(sx(xx + 1.5 * u), sy(yy));
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
    }
    // land
    const L = W.land;
    ctx.beginPath();
    ctx.moveTo(sx(x0 - 1), h);
    for (let x = x0 - 1; x <= x1 + 1; x += L.dx) ctx.lineTo(sx(x), sy(LAB.landH(L, x)));
    ctx.lineTo(sx(x1 + 1), h);
    ctx.closePath();
    ctx.fillStyle = LAB.MATERIALS[L.mat[0]].color;
    ctx.fill();
    ctx.strokeStyle = "#8fa86a";
    ctx.lineWidth = 2 * dpr;
    ctx.stroke();
    // bodies
    for (const b of W.bodies) drawBody(b);
    // joints
    for (const j of W.joints) {
      const [pa, pb] = LAB.jointPoints(j);
      const load = Math.min(1, j.force / j.rating);
      const col = `hsl(${120 - 120 * load},80%,60%)`;
      if (j.kind === "rope") {
        ctx.strokeStyle = col;
        ctx.lineWidth = (1 + 2 * load) * dpr;
        ctx.beginPath();
        ctx.moveTo(sx(pa[0]), sy(pa[1]));
        ctx.lineTo(sx(pb[0]), sy(pb[1]));
        ctx.stroke();
      } else if (j.kind === "hinge") {
        ctx.fillStyle = "#111";
        ctx.strokeStyle = col;
        ctx.lineWidth = 2 * dpr;
        ctx.beginPath();
        ctx.arc(sx(pa[0]), sy(pa[1]), 4 * dpr, 0, 7);
        ctx.fill();
        ctx.stroke();
      } else {
        ctx.fillStyle = col;
        ctx.fillRect(sx(pa[0]) - 4 * dpr, sy(pa[1]) - 4 * dpr, 8 * dpr, 8 * dpr);
      }
      if (!j.B && j.land) {
        ctx.strokeStyle = "rgba(0,0,0,0.5)";
        ctx.beginPath();
        ctx.moveTo(sx(pb[0]), sy(pb[1]));
        ctx.lineTo(sx(pb[0]), sy(pb[1] - 0.4));
        ctx.stroke();
      }
    }
    if (ropeStart) {
      ctx.setLineDash([6 * dpr, 6 * dpr]);
      ctx.strokeStyle = "#fff";
      ctx.beginPath();
      ctx.moveTo(sx(ropeStart.x), sy(ropeStart.y));
      ctx.lineTo(sx(hand.x), sy(hand.y));
      ctx.stroke();
      ctx.setLineDash([]);
    }
    // the hand
    const t = target();
    ctx.strokeStyle = W.grab ? "#ffe27a" : t ? "#fff" : "rgba(255,255,255,0.6)";
    ctx.lineWidth = 2 * dpr;
    ctx.beginPath();
    ctx.arc(sx(hand.x), sy(hand.y), (W.grab ? 9 : 12) * dpr, 0, 7);
    ctx.stroke();
    if (W.grab) {
      const [px, py] = LAB.toWorld(W.grab.b, W.grab.l[0], W.grab.l[1]);
      ctx.beginPath();
      ctx.moveTo(sx(px), sy(py));
      ctx.lineTo(sx(hand.x), sy(hand.y));
      ctx.stroke();
    }
  }
  function shapePath(b) {
    ctx.beginPath();
    if (b.shape === "circle") ctx.arc(sx(b.x), sy(b.y), S(b.r * b.s), 0, 7);
    else {
      const c = LAB.corners(b);
      ctx.moveTo(sx(c[0][0]), sy(c[0][1]));
      for (let i = 1; i < 4; i++) ctx.lineTo(sx(c[i][0]), sy(c[i][1]));
      ctx.closePath();
    }
  }
  function drawBody(b) {
    const mat = LAB.MATERIALS[b.mat];
    shapePath(b);
    if (b.crystal) {
      const col = LAB.COLORS[b.crystal.el];
      ctx.shadowColor = col;
      ctx.shadowBlur = (8 + 20 * Math.min(1, b.crystal.store / 600)) * dpr;
      ctx.fillStyle = col;
      ctx.globalAlpha = 0.35 + 0.65 * Math.min(1, b.crystal.store / 600);
      ctx.fill();
      ctx.globalAlpha = 1;
      ctx.shadowBlur = 0;
    } else {
      ctx.fillStyle = b.kind === "vessel" ? "#3d5a80" : b.kind === "wheel" ? "#222" : mat.color;
      ctx.fill();
      const el = dominant(b);
      if (el) {
        // infusion glows in its element's colour; brighter as it shows (strain × infusion)
        ctx.fillStyle = LAB.COLORS[el];
        ctx.globalAlpha = Math.min(0.75, 0.15 + b.e[el] / 500 + 0.4 * Math.abs(b.strain));
        ctx.fill();
        ctx.globalAlpha = 1;
      }
    }
    // strain: warm when stretched, cool when squeezed
    const sgn = b.strain;
    ctx.lineWidth = (1 + 3 * Math.abs(sgn)) * dpr;
    ctx.strokeStyle = Math.abs(sgn) < 0.05 ? "rgba(0,0,0,0.45)" : sgn > 0 ? "#ff8a5c" : "#7cc8ff";
    ctx.stroke();
    if (b.strainSet) {
      ctx.setLineDash([3 * dpr, 3 * dpr]);
      ctx.strokeStyle = "#fff";
      ctx.lineWidth = dpr;
      ctx.stroke();
      ctx.setLineDash([]);
    }
    if (b.shape === "circle") {
      ctx.strokeStyle = "rgba(255,255,255,0.4)";
      ctx.beginPath();
      ctx.moveTo(sx(b.x), sy(b.y));
      ctx.lineTo(sx(b.x + Math.cos(b.a) * b.r * b.s), sy(b.y + Math.sin(b.a) * b.r * b.s));
      ctx.stroke();
    }
  }

  function drawHud() {
    const sc = LAB.SCENES[sceneIx];
    const t = target();
    const L = LAB.ledger(W);
    let read = "";
    if (t) {
      const parts = [`<b>${t.crystal ? LAB.NAMES[t.crystal.el] + " crystal" : t.kind === "vessel" ? "vessel" : t.mat}</b>`];
      parts.push(`${t.m.toFixed(0)} kg${t.fM !== 1 ? ` (×${t.fM.toFixed(2)})` : ""}`);
      if (t.s !== 1) parts.push(`size ×${t.s.toFixed(2)}`);
      if (t.rate !== 1) parts.push(`clock ×${t.rate.toFixed(2)}`);
      if (t.q) parts.push(`charge ${(t.q * 1e6).toFixed(0)} µC`);
      parts.push(`strain ${t.strain >= 0 ? "+" : ""}${t.strain.toFixed(2)}${t.strainSet ? ` (set ${t.strainSet})` : ""}`);
      if (t.crystal) parts.push(`holds ${t.crystal.store}`);
      const inf = LAB.ELEMENTS.filter((e) => t.e[e]).map((e) => `<i style="color:${LAB.COLORS[e]}">${LAB.NAMES[e]} ${t.e[e]}</i>`);
      if (inf.length) parts.push("infused: " + inf.join(" "));
      read = parts.join(" · ");
    }
    hud.innerHTML =
      `<div class="title">${sc.name} <span>${(W.gScale).toFixed(1)} g${W.wind ? ` · wind ${W.wind} m/s` : ""}</span></div>` +
      `<div class="note">${sc.note}</div>` +
      `<div class="read">${read || "&nbsp;"}</div>` +
      `<div class="tools">Make <b>${partName(LAB.PART_KINDS[partIx])}</b> · Join with <b>${LAB.JOINT_KINDS[jointIx]}</b>${ropeStart ? " (choose the other end)" : ""}</div>` +
      `<div class="ledger">Ledger ${LAB.ELEMENTS.map((e) => `<i style="color:${LAB.COLORS[e]}">${e} ${L[e]}</i>`).join(" ")} · spent or leaked ${LAB.ELEMENTS.map((e) => W.ambient[e]).join("/")}</div>`;
  }

  resize();
  load(0);
  setTimeout(() => help.dataset.touched || help.classList.add("hide"), 15000);
  requestAnimationFrame(frame);
  g.LAB.page = { get W() { return W; }, get hand() { return hand; }, load, act, cam };
})(window);
