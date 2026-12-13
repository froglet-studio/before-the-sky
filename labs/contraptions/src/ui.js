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
  let crankNear = null;

  function load(ix) {
    sceneIx = (ix + LAB.SCENES.length) % LAB.SCENES.length;
    W = LAB.SCENES[sceneIx].build();
    const v = W.vessel.chassis;
    const f = W.focus ? W.focus() : null;
    hand = f ? { x: f[0] + 1.5, y: f[1] } : { x: v.x + 3, y: v.y + 1.5 };
    cam.x = f ? f[0] : v.x + 4;
    cam.y = f ? f[1] : v.y + 2;
    W.sing = false;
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
        const g0 = W.grab.b;
        g0.wake = true;
        W.grab = null;
        // let go over a container: it goes in, if there is room
        const box = W.bodies.find((o) => o !== g0 && o.spec.container && LAB.contains(o, hand.x, hand.y, 0.3));
        if (box) say(LAB.store(W, box, g0) ? `In the chest (${box.contents.length})` : "No room inside");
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
      if (kind === "rope" || kind === "wire") {
        if (!ropeStart) {
          if (A) ropeStart = { b: A, x: hand.x, y: hand.y };
          else if (hand.y <= LAB.landH(W.land, hand.x) + 0.3) ropeStart = { b: null, x: hand.x, y: Math.min(hand.y, LAB.landH(W.land, hand.x)) };
          if (ropeStart) say(`${kind === "wire" ? "Wire" : "Rope"}: now point at the other end and join again`);
          return;
        }
        const s = ropeStart;
        ropeStart = null;
        const B = bodyAt(hand.x, hand.y, 0.1, s.b);
        const onLand = !B && hand.y <= LAB.landH(W.land, hand.x) + 0.3;
        if (kind === "wire") {
          if (s.b && B) {
            LAB.addJoint(W, "wire", s.b, B, s.x, s.y, { bx: hand.x, by: hand.y });
            return say("Wired (a wire takes the face it touches: + or −)");
          }
          return say("A wire runs from a part to a part");
        }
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
      const verb = { weld: "Welded", hinge: "Hinged", tension: "Clamped (crank to stretch or squeeze)", bend: "Clamped to bend (crank it)" }[kind];
      say(`${verb} to ${B ? (B.kind === "vessel" || B.kind === "wheel" ? "the vessel" : "a part") : "the land"}`);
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
    use() {
      // light or douse a lamp, or take something out of a chest, under the hand
      const b = bodyAt(hand.x, hand.y, 0.3);
      if (!b) return say("Nothing to use here");
      if (b.spec.glowW) {
        b.on = !b.on;
        return say(b.on ? "Lamp lit" : "Lamp out");
      }
      if (b.spec.container) {
        const o = LAB.unstore(W, b);
        return say(o ? `Took one out (${b.contents.length} left)` : "It is empty");
      }
      say("Nothing to use on that");
    },
    nextJoint(d = 1) {
      const n = LAB.JOINT_KINDS.length;
      jointIx = (jointIx + d + n) % n;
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
    else if (k === "KeyU") act.use();
    else if (k === "KeyV") W.sing = true;
    else if (/^Digit[1-6]$/.test(k)) {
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
  addEventListener("keyup", (e) => {
    keys.delete(e.code);
    if (e.code === "KeyV") W.sing = false;
  });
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
    // RB / LB: with a part in hand, stretch or squeeze it; empty-handed, RB sings (hold) and LB uses
    if (W.grab) {
      if (press(5)) act.strain(0.25);
      if (press(4)) act.strain(-0.25);
    } else {
      if (press(4)) act.use();
      W.sing = b(5) || keys.has("KeyV");
    }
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
    // the crank turns the winch or tensioner nearest the hand (all of the scene's, if none is near)
    const cranks = W.joints.filter((j) => j.winch || j.kind === "tension" || j.kind === "bend");
    let near = null;
    for (const j of cranks) {
      const [pa, pb] = LAB.jointPoints(j);
      const d = Math.min(Math.hypot(pa[0] - hand.x, pa[1] - hand.y), Math.hypot(pb[0] - hand.x, pb[1] - hand.y), Math.hypot(j.A.x - hand.x, j.A.y - hand.y));
      if (d < 4 && (!near || d < near.d)) near = { j, d };
    }
    crankNear = near ? near.j : null;
    for (const j of cranks) {
      const c = near ? (j === near.j ? crank : 0) : crank;
      if (j.winch) j.crank = c;
      else if (c) LAB.crankTensioner(j, c * 0.6 * Math.min(0.1, dt));
    }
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
      if (e.type === "convert") say(`${e.name}: ${LAB.NAMES[e.from]} turned to ${LAB.NAMES[e.to]}`);
      else if (e.type === "crushed") say("The room shrank: something inside was crushed");
      else say(e.why === "land" ? "The land gave way under a joint" : e.why === "stretched" ? "A wire pulled loose" : `A ${e.kind} broke (${(e.force / 1000 / LAB.G0).toFixed(2)} t)`);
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
    const foc = W.focus && Math.abs(v.x - W.vessel.x0) < 3 ? W.focus() : null; // a device scene looks at its device until you drive off
    if (W.vessel.x0 === undefined) W.vessel.x0 = v.x;
    const bx = foc ? foc[0] - 3 : v.x,
      by = foc ? foc[1] - 2.5 : v.y;
    const fx = bx + (hand.x - bx) * lean + 3,
      fy = by + (hand.y - by) * lean + 2.5;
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
    // water tanks and their pipes (the hum pump)
    for (const t of W.tanks || []) {
      const hgt = 1.6,
        x0t = t.x - t.w / 2;
      ctx.fillStyle = "rgba(90,160,220,0.55)";
      const lv = Math.min(hgt, t.level * (t.area / t.w) / 1);
      ctx.fillRect(sx(x0t), sy(t.floor + lv), S(t.w), S(lv));
      ctx.strokeStyle = "rgba(255,255,255,0.5)";
      ctx.lineWidth = 2 * dpr;
      ctx.beginPath();
      ctx.moveTo(sx(x0t), sy(t.floor + hgt));
      ctx.lineTo(sx(x0t), sy(t.floor));
      ctx.lineTo(sx(x0t + t.w), sy(t.floor));
      ctx.lineTo(sx(x0t + t.w), sy(t.floor + hgt));
      ctx.stroke();
    }
    for (const pm of W.pumps || []) {
      ctx.strokeStyle = pm.flow > 1e-5 ? "rgba(120,190,255,0.9)" : "rgba(200,200,200,0.35)";
      ctx.lineWidth = 5 * dpr;
      ctx.beginPath();
      ctx.moveTo(sx(pm.from.x + pm.from.w / 2), sy(pm.from.floor + 0.2));
      ctx.lineTo(sx(pm.bladder.x), sy(pm.bladder.y));
      ctx.lineTo(sx(pm.to.x - pm.to.w / 2), sy(pm.to.floor + 1.4));
      ctx.stroke();
    }
    // field lines: what a part projects (Lines), in its element's colour
    for (const bm of W.beams || []) {
      const col = LAB.COLORS[bm.el] || "#fff";
      ctx.strokeStyle = col;
      ctx.globalAlpha = 0.25 + 0.5 * bm.a;
      ctx.lineWidth = (bm.channel ? 6 : 2) * dpr;
      ctx.setLineDash(bm.channel ? [] : [8 * dpr, 6 * dpr]);
      ctx.beginPath();
      ctx.moveTo(sx(bm.x0), sy(bm.y0));
      ctx.lineTo(sx(bm.x1), sy(bm.y1));
      ctx.stroke();
      if (!bm.channel) {
        // an open field spreads
        const dx = bm.x1 - bm.x0,
          dy = bm.y1 - bm.y0,
          l = Math.hypot(dx, dy) || 1;
        const r = Math.min(l, 8),
          w = Math.tan(LAB.ETHER.lineCone) * r;
        ctx.globalAlpha = 0.08 + 0.12 * bm.a;
        ctx.fillStyle = col;
        ctx.beginPath();
        ctx.moveTo(sx(bm.x0), sy(bm.y0));
        ctx.lineTo(sx(bm.x0 + (dx / l) * r - (dy / l) * w), sy(bm.y0 + (dy / l) * r + (dx / l) * w));
        ctx.lineTo(sx(bm.x0 + (dx / l) * r + (dy / l) * w), sy(bm.y0 + (dy / l) * r - (dx / l) * w));
        ctx.closePath();
        ctx.fill();
      }
      ctx.setLineDash([]);
      ctx.globalAlpha = 1;
    }
    // bodies
    for (const b of W.bodies) drawBody(b);
    // joints
    for (const j of W.joints) {
      const [pa, pb] = LAB.jointPoints(j);
      const load = Math.min(1, j.force / j.rating);
      const col = `hsl(${120 - 120 * load},80%,60%)`;
      if (j.kind === "wire") {
        // a wire sags; it glows while current runs
        const mx = (pa[0] + pb[0]) / 2,
          my = Math.min(pa[1], pb[1]) - 0.3;
        ctx.strokeStyle = "#d08a5a";
        ctx.lineWidth = 1.5 * dpr;
        ctx.beginPath();
        ctx.moveTo(sx(pa[0]), sy(pa[1]));
        ctx.quadraticCurveTo(sx(mx), sy(my), sx(pb[0]), sy(pb[1]));
        ctx.stroke();
        continue;
      }
      if (j.kind === "tension" || j.kind === "bend") {
        // a clamp: its set shows warm (stretch) or cool (squeeze); a bend clamp draws as an arc
        const c = j.set > 0.02 ? "#ff8a5c" : j.set < -0.02 ? "#7cc8ff" : "#ccc";
        ctx.strokeStyle = c;
        ctx.fillStyle = "#111";
        ctx.lineWidth = (2 + 2 * Math.abs(j.set)) * dpr;
        ctx.beginPath();
        if (j.kind === "bend") ctx.arc(sx(pa[0]), sy(pa[1]), 7 * dpr, Math.PI * 0.15, Math.PI * 0.85);
        else ctx.rect(sx(pa[0]) - 5 * dpr, sy(pa[1]) - 5 * dpr, 10 * dpr, 10 * dpr);
        ctx.fill();
        ctx.stroke();
        if (j === crankNear) {
          ctx.strokeStyle = "#ffe27a";
          ctx.lineWidth = dpr;
          ctx.beginPath();
          ctx.arc(sx(pa[0]), sy(pa[1]), 12 * dpr, 0, 7);
          ctx.stroke();
        }
        continue;
      }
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
    drawExtras(b);
    if (b.shape === "circle") {
      ctx.strokeStyle = "rgba(255,255,255,0.4)";
      ctx.beginPath();
      ctx.moveTo(sx(b.x), sy(b.y));
      ctx.lineTo(sx(b.x + Math.cos(b.a) * b.r * b.s), sy(b.y + Math.sin(b.a) * b.r * b.s));
      ctx.stroke();
    }
  }

  function faceLine(b, f, col, w) {
    // a line along one face of a box: the + face (f 0) or the − face (f 1)
    const c = LAB.corners(b);
    const n = LAB.faceNormal(b);
    const pts = c
      .map((p) => [p, (p[0] - b.x) * n[0] + (p[1] - b.y) * n[1]])
      .filter(([, d]) => (f === 0 ? d > 0 : d < 0))
      .map(([p]) => p);
    if (pts.length < 2) return;
    ctx.strokeStyle = col;
    ctx.lineWidth = w * dpr;
    ctx.beginPath();
    ctx.moveTo(sx(pts[0][0]), sy(pts[0][1]));
    ctx.lineTo(sx(pts[1][0]), sy(pts[1][1]));
    ctx.stroke();
  }
  function label(x, y, text, col = "rgba(255,255,255,0.85)") {
    ctx.font = `${11 * dpr}px system-ui, sans-serif`;
    ctx.fillStyle = col;
    ctx.textAlign = "center";
    ctx.fillText(text, sx(x), sy(y));
  }
  function drawExtras(b) {
    if (b.shape !== "box") return;
    // a bent part: one face stretched (warm), the other squeezed (cool)
    if (b.faces && Math.abs(b.bend) > 0.05) {
      faceLine(b, 0, b.faces.sp > 0 ? "#ff8a5c" : "#7cc8ff", 3);
      faceLine(b, 1, b.faces.sm > 0 ? "#ff8a5c" : "#7cc8ff", 3);
    }
    // heat: a red glow above 60 °C
    if (b.temp > 60) {
      shapePath(b);
      ctx.fillStyle = `rgba(255,${Math.max(40, 200 - b.temp / 4)},40,${Math.min(0.8, (b.temp - 60) / 600)})`;
      ctx.fill();
    }
    // doors: acid green, base blue
    if (Math.abs(b.open) > 0.1) {
      shapePath(b);
      ctx.setLineDash([4 * dpr, 3 * dpr]);
      ctx.strokeStyle = b.open > 0 ? "#c6e85a" : "#5ad6e8";
      ctx.lineWidth = 2 * dpr;
      ctx.stroke();
      ctx.setLineDash([]);
    }
    // charge on each face
    for (let f = 0; f < 2; f++) {
      const q = b.qb[f] + b.qf[f];
      if (Math.abs(q) < 1e-6) continue;
      const n = LAB.faceNormal(b);
      const e = b.hw >= b.hh ? b.hh : b.hw;
      const s = f === 0 ? 1 : -1;
      label(b.x + n[0] * (e + 0.15) * s, b.y + n[1] * (e + 0.15) * s - 0.05, q > 0 ? "+" : "−", LAB.COLORS.C);
    }
    // light: lamps, and slowed glass giving back what it kept
    const glow = b.spec.glowW ? (b.on ? 1 : 0) : b.spec.lamp ? Math.min(1, Math.log10(1 + (b.lightP || 0) * 100) / 3) : b.spec.pane ? Math.min(1, (b.glow || 0) / 30) : 0;
    if (glow > 0.01) {
      shapePath(b);
      ctx.shadowColor = "#ffe9a8";
      ctx.shadowBlur = 30 * glow * dpr;
      ctx.fillStyle = `rgba(255,236,170,${0.3 + 0.7 * glow})`;
      ctx.fill();
      ctx.shadowBlur = 0;
    }
    if (b.spec.pane && b.store && b.store.length) label(b.x, b.y + 0.25, `holds ${b.store.reduce((a, q) => a + q.E, 0).toFixed(1)} J of light`);
    // sound: a sung reed shivers
    if (b.spec.pitch && b.soundP > 0) {
      ctx.strokeStyle = "#fff";
      ctx.lineWidth = dpr;
      for (let k = 1; k <= 3; k++) {
        ctx.globalAlpha = 0.5 / k;
        ctx.beginPath();
        ctx.arc(sx(b.x), sy(b.y), S(0.2 * k + 0.1 * Math.sin(W.t * b.spec.pitch * 6.28)), 0, 7);
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
    }
    if (b.osc && b.e.S) label(b.x, b.y - 0.5, `rings ${(b.osc.A * 100).toFixed(0)}%`);
    // rooms and clocks
    if (b.spec.container) label(b.x, b.y + b.hh + 0.25, `room ×${b.room.toFixed(2)} · ${b.contents.length} inside`);
    if (b.e.T && Math.abs(b.rate - 1) > 0.02) label(b.x, b.y + (b.hh || b.r) + 0.3, `clock ×${b.rate.toFixed(2)} · age ${b.age.toFixed(0)} s`, LAB.COLORS.T);
    if (b.e.M && Math.abs(b.fM - 1) > 0.02) label(b.x, b.y - (b.hh || b.r) - 0.25, `×${b.fM.toFixed(2)} mass`, LAB.COLORS.M);
    if (b.sliding) {
      ctx.strokeStyle = LAB.COLORS.S;
      ctx.globalAlpha = 0.6;
      for (let k = 0; k < 3; k++) {
        ctx.beginPath();
        ctx.moveTo(sx(b.x - 0.4 - k * 0.3), sy(b.y - 0.3 + k * 0.3));
        ctx.lineTo(sx(b.x - 1.2 - k * 0.3), sy(b.y - 0.3 + k * 0.3));
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
      b.sliding = 0;
    }
    if (b.lineF > 0.01) {
      shapePath(b);
      ctx.strokeStyle = LAB.COLORS.M;
      ctx.lineWidth = 2 * dpr;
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
      if (Math.abs(t.bend) > 0.02) parts.push(`bent ${t.bend >= 0 ? "+" : ""}${t.bend.toFixed(2)}`);
      if (t.bank > 1) parts.push(`strain store ${t.bank.toFixed(0)} J`);
      if (Math.abs(t.temp - W.tempC) > 0.5) parts.push(`${t.temp.toFixed(0)} °C`);
      if (Math.abs(t.open) > 0.05) parts.push(t.open > 0 ? "acid-washed" : "base-sealed");
      const dV = LAB.voltage(t, 0) - LAB.voltage(t, 1);
      if (Math.abs(dV) > 1) parts.push(`${dV.toFixed(0)} V across`);
      const inf = LAB.ELEMENTS.filter((e) => t.e[e]).map((e) => `<i style="color:${LAB.COLORS[e]}">${LAB.NAMES[e]} ${t.e[e]}</i>`);
      if (inf.length) parts.push("infused: " + inf.join(" "));
      read = parts.join(" · ");
    }
    hud.innerHTML =
      `<div class="title">${sc.name} <span>${sc.tags ? sc.tags + " · " : ""}${(W.gScale).toFixed(1)} g${W.wind ? ` · wind ${W.wind} m/s` : ""}</span></div>` +
      `<div class="note">${sc.note}</div>` +
      `<div class="read">${read || "&nbsp;"}</div>` +
      `<div class="tools">Make <b>${partName(LAB.PART_KINDS[partIx])}</b> · Join with <b>${LAB.JOINT_KINDS[jointIx]}</b>${ropeStart ? " (choose the other end)" : ""}${crankNear ? ` · Crank turns <b>${crankNear.winch ? "the winch" : crankNear.kind === "bend" ? "a bending clamp" : "a clamp"}</b>${crankNear.winch ? "" : ` (set ${crankNear.set >= 0 ? "+" : ""}${crankNear.set.toFixed(2)})`}` : ""}${W.sing ? " · <b>singing</b>" : ""}</div>` +
      `<div class="ledger">Ledger ${LAB.ELEMENTS.map((e) => `<i style="color:${LAB.COLORS[e]}">${e} ${L[e]}</i>`).join(" ")} · spent or leaked ${LAB.ELEMENTS.map((e) => W.ambient[e]).join("/")}</div>`;
  }

  resize();
  load(0);
  setTimeout(() => help.dataset.touched || help.classList.add("hide"), 15000);
  requestAnimationFrame(frame);
  const aim = (x, y) => { if (!isFinite(x) || !isFinite(y)) return; mouse = null; hand.x = x; hand.y = y; }; // put the hand somewhere, as a stick would
  g.LAB.page = { get W() { return W; }, get hand() { return hand; }, load, act, cam, aim };
})(window);
