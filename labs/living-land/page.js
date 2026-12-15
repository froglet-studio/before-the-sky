/* Living land lab — the playable page: input (gamepad first), a chase camera, the land's chunks, the water, the
   craft and the foes, and a HUD with the lab's live numbers. The page may use Math.random; nothing here reaches the
   sim.

   Pad: RT/LT drive/brake, LS steer (and pitch in the air), A hop, Y ramp (Mass), LB fill (Mass), RB pour liquid
   (Mass), B trench (Space), X bore a tunnel (Space), d-pad left/right move toward heavier/lighter g, d-pad down
   switches layered heightfield / voxel volume (the casts so far are replayed onto the other), View puts the craft
   back on its wheels (as in the game), Start resets everything.
   Keys: W/S or arrows, A/D steer, Space hop, 1 ramp, 2 fill, 3 pour, 4 trench, 5 bore, Tab switch, [ ] g, C right the craft, R reset. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const THREE = g.THREE;
  const DT = 1 / 120;
  const RULES = TO.LL.RULES;
  const KEYS = new Set();
  const PRESSED = [];
  addEventListener("keydown", (e) => {
    if (e.repeat) return;
    KEYS.add(e.code);
    PRESSED.push(e.code);
    if (
      [
        "Space",
        "Tab",
        "ArrowUp",
        "ArrowDown",
        "ArrowLeft",
        "ArrowRight",
      ].includes(e.code)
    )
      e.preventDefault();
  });
  addEventListener("keyup", (e) => KEYS.delete(e.code));
  addEventListener("blur", () => KEYS.clear());
  let padPrev = [];

  function readInput() {
    const acts = [];
    while (PRESSED.length) {
      const k = PRESSED.shift();
      const map = {
        Digit1: "ramp",
        Digit2: "fill",
        Digit3: "pour",
        Digit4: "trench",
        Digit5: "bore",
      };
      if (map[k]) acts.push(map[k]);
      if (k === "Tab") acts.push("switch");
      if (k === "KeyR") acts.push("reset");
      if (k === "KeyC") acts.push("right");
      if (k === "BracketLeft") acts.push("heavier");
      if (k === "BracketRight") acts.push("lighter");
      if (k === "Space") acts.push("hop");
    }
    const k = (a, b) => (KEYS.has(a) || KEYS.has(b) ? 1 : 0);
    const inp = {
      throttle: k("KeyW", "ArrowUp") - k("KeyS", "ArrowDown"),
      steer: k("KeyD", "ArrowRight") - k("KeyA", "ArrowLeft"),
      pitch: k("KeyW", "ArrowUp") - k("KeyS", "ArrowDown"),
      handbrake: KEYS.has("ShiftLeft"),
    };
    const pads = navigator.getGamepads ? navigator.getGamepads() : [];
    const p = [...pads].find((x) => x && x.connected);
    if (p) {
      const b = (i) => !!(p.buttons[i] && p.buttons[i].pressed);
      const v = (i) => (p.buttons[i] ? p.buttons[i].value : 0);
      const dz = (x) => (Math.abs(x) < 0.15 ? 0 : x);
      const edge = (i) => b(i) && !padPrev[i];
      const rt = v(7);
      const lt = v(6);
      if (rt || lt) inp.throttle = rt - lt;
      if (dz(p.axes[0])) inp.steer = dz(p.axes[0]);
      if (dz(p.axes[1])) inp.pitch = -dz(p.axes[1]);
      if (edge(0)) acts.push("hop");
      if (edge(3)) acts.push("ramp");
      if (edge(4)) acts.push("fill");
      if (edge(5)) acts.push("pour");
      if (edge(1)) acts.push("trench");
      if (edge(2)) acts.push("bore");
      if (edge(8)) acts.push("right");
      if (edge(13)) acts.push("switch");
      if (edge(9)) acts.push("reset");
      if (edge(14)) acts.push("heavier");
      if (edge(15)) acts.push("lighter");
      padPrev = p.buttons.map((x) => x.pressed);
    }
    inp.acts = acts;
    return inp;
  }

  /* ── the scene ── */
  const canvas = document.getElementById("view");
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true });
  renderer.setPixelRatio(Math.min(2, devicePixelRatio || 1));
  const scene = new THREE.Scene();
  scene.background = new THREE.Color("#9fc4dc");
  scene.fog = new THREE.Fog("#9fc4dc", 90, 230);
  const camera = new THREE.PerspectiveCamera(62, 1, 0.1, 600);
  scene.add(new THREE.HemisphereLight("#e8f2ff", "#6a5a44", 0.85));
  const sun = new THREE.DirectionalLight("#fff3dc", 0.9);
  sun.position.set(-40, 80, 30);
  scene.add(sun);
  const landMat = new THREE.MeshLambertMaterial({ vertexColors: true });
  const waterMat = new THREE.MeshLambertMaterial({
    color: "#3a86b8",
    transparent: true,
    opacity: 0.72,
    side: THREE.DoubleSide,
  });

  function resize() {
    renderer.setSize(innerWidth, innerHeight, false);
    camera.aspect = innerWidth / innerHeight;
    camera.updateProjectionMatrix();
  }
  addEventListener("resize", resize);
  resize();

  // the gravity field, painted on the land: warm and dark toward the pole (10 g), pale and cool toward the
  // rim (0.1 g), with a faint line at each whole step of the field (10, 3, 1, 0.3, 0.1 g)
  const tintFor = (W) => (x) => {
    const gg = W.field.g(x) / 9.81;
    const t = (Math.log10(gg) + 1) / 2; // 0 at 0.1 g, 1 at 10 g
    const line = Math.abs(((t * 4 + 0.5) % 1) - 0.5) < 0.012 ? 0.8 : 1;
    return [
      (0.95 + 0.25 * t) * line * (1.15 - 0.35 * t),
      (1.05 - 0.1 * t) * line * (1.15 - 0.35 * t),
      (1.25 - 0.45 * t) * line * (1.15 - 0.35 * t),
    ];
  };

  let W = null;
  let M = null;
  const chunks = new Map();
  let water = null;
  let craftObj = null;
  const foeObjs = [];
  const stats = { step: 0, mesh: 0, meshN: 0 };

  function chunkMesh(key, cx, cy, cz) {
    const t0 = performance.now();
    const m = M.chunk(cx, cy, cz);
    stats.mesh = performance.now() - t0;
    const old = chunks.get(key);
    if (old) {
      scene.remove(old);
      old.geometry.dispose();
    }
    if (!m.idx.length) return chunks.delete(key);
    const geo = new THREE.BufferGeometry();
    geo.setAttribute("position", new THREE.BufferAttribute(m.pos, 3));
    geo.setAttribute("normal", new THREE.BufferAttribute(m.nrm, 3));
    geo.setAttribute("color", new THREE.BufferAttribute(m.col, 3));
    geo.setIndex(new THREE.BufferAttribute(m.idx, 1));
    const mesh = new THREE.Mesh(geo, landMat);
    scene.add(mesh);
    chunks.set(key, mesh);
  }
  const queue = new Map();
  function remesh(box) {
    for (const [cx, cy, cz] of M.dirtyChunks(box))
      queue.set(`${cx},${cy},${cz}`, [cx, cy, cz]);
  }
  function drainQueue(budgetMs) {
    const t0 = performance.now();
    for (const [key, c] of queue) {
      chunkMesh(key, ...c);
      queue.delete(key);
      if (performance.now() - t0 > budgetMs) break;
    }
  }

  function buildWater() {
    const N = W.land.n;
    const geo = new THREE.PlaneGeometry(N - 1, N - 1, N - 1, N - 1);
    geo.rotateX(-Math.PI / 2);
    geo.translate((N - 1) / 2, 0, (N - 1) / 2);
    if (water) scene.remove(water);
    waterIdx = null;
    water = new THREE.Mesh(geo, waterMat);
    scene.add(water);
  }
  let waterIdx = null;
  function updateWater() {
    const N = W.land.n;
    const geo = water.geometry;
    const pos = geo.attributes.position;
    const w = W.water;
    const wet = (c) => w.d[c] > w.wet;
    for (let j = 0; j < N; j++)
      for (let i = 0; i < N; i++) {
        const c = j * N + i;
        let y = w.b[c] - 0.3;
        if (wet(c)) y = w.b[c] + w.d[c];
        else {
          // a dry vertex at a shore takes its wet neighbour's level, which lies under this column's ground
          for (const n of [
            c - 1,
            c + 1,
            c - N,
            c + N,
            c - N - 1,
            c - N + 1,
            c + N - 1,
            c + N + 1,
          ])
            if (n >= 0 && n < N * N && wet(n))
              y = Math.min(y, w.b[n] + w.d[n], w.b[c] - 0.02);
        }
        pos.setY(c, y);
      }
    pos.needsUpdate = true;
    // draw only the cells that hold water
    if (!waterIdx) waterIdx = new Uint32Array((N - 1) * (N - 1) * 6);
    let n = 0;
    for (let j = 0; j < N - 1; j++)
      for (let i = 0; i < N - 1; i++) {
        const a = j * N + i;
        if (!(wet(a) || wet(a + 1) || wet(a + N) || wet(a + N + 1))) continue;
        waterIdx[n++] = a;
        waterIdx[n++] = a + N;
        waterIdx[n++] = a + 1;
        waterIdx[n++] = a + 1;
        waterIdx[n++] = a + N;
        waterIdx[n++] = a + N + 1;
      }
    if (!geo.index || geo.index.array !== waterIdx)
      geo.setIndex(new THREE.BufferAttribute(waterIdx, 1));
    geo.index.needsUpdate = true;
    geo.setDrawRange(0, n);
    geo.computeVertexNormals();
  }

  // the arena's edge, drawn: a faint wall of force from the ground to the sky
  function buildEdge() {
    const N = RULES.arena.n;
    const e = TO.LL.World.EDGE;
    const L = N - 1 - 2 * e;
    const mat = new THREE.MeshBasicMaterial({
      color: "#bfe8ff",
      transparent: true,
      opacity: 0.14,
      side: THREE.DoubleSide,
      depthWrite: false,
    });
    for (const [x, z, ry] of [
      [N / 2 - 0.5, e, 0],
      [N / 2 - 0.5, N - 1 - e, 0],
      [e, N / 2 - 0.5, Math.PI / 2],
      [N - 1 - e, N / 2 - 0.5, Math.PI / 2],
    ]) {
      const m = new THREE.Mesh(new THREE.PlaneGeometry(L, 120), mat);
      m.position.set(x, 50, z);
      m.rotation.y = ry;
      scene.add(m);
    }
  }
  buildEdge();

  function buildCraft() {
    const g0 = new THREE.Group();
    const body = new THREE.Mesh(
      new THREE.BoxGeometry(2, 0.9, 4),
      new THREE.MeshLambertMaterial({ color: "#e0b030" }),
    );
    g0.add(body);
    const cab = new THREE.Mesh(
      new THREE.BoxGeometry(1.6, 0.6, 1.6),
      new THREE.MeshLambertMaterial({ color: "#2b3440" }),
    );
    cab.position.set(0, 0.7, -0.3);
    g0.add(cab);
    for (const [x, , z] of W.craft.spec.wheels) {
      const wh = new THREE.Mesh(
        new THREE.CylinderGeometry(0.42, 0.42, 0.35, 14),
        new THREE.MeshLambertMaterial({ color: "#222" }),
      );
      wh.rotation.z = Math.PI / 2;
      wh.position.set(x, -0.45, z);
      g0.add(wh);
    }
    if (craftObj) scene.remove(craftObj);
    craftObj = g0;
    scene.add(g0);
    for (const o of foeObjs) scene.remove(o);
    foeObjs.length = 0;
    for (let q = 0; q < W.foes.length; q++) {
      const o = new THREE.Mesh(
        new THREE.IcosahedronGeometry(RULES.foes.r, 1),
        new THREE.MeshLambertMaterial({ color: "#c0392b", flatShading: true }),
      );
      scene.add(o);
      foeObjs.push(o);
    }
  }

  function start(kind, keep) {
    for (const [, m] of chunks) {
      scene.remove(m);
      m.geometry.dispose();
    }
    chunks.clear();
    queue.clear();
    if (keep) TO.LL.World.switchLand(W, kind);
    else
      W = TO.LL.World.make({ kind, seed: 1, start: [64, 0, 76], yaw: Math.PI });
    M = TO.LL.Mesh.make(W.land, RULES, tintFor(W));
    for (let cz = 0; cz < M.nx; cz++)
      for (let cx = 0; cx < M.nx; cx++)
        for (let cy = 0; cy < M.ny; cy++)
          chunkMesh(`${cx},${cy},${cz}`, cx, cy, cz);
    W.land.dirty = null;
    if (!keep) {
      buildWater();
      buildCraft();
    }
  }

  /* ── the HUD ── */
  const hud = document.getElementById("hud");
  const m3 = (v) => (v / 1000).toFixed(1);
  function drawHud() {
    const L = W.land;
    const c = W.craft;
    const gg = W.field.g(c.p[0]) / 9.81;
    const held =
      L.hold.amt
        .map((v, q) => (v > 0 ? `${RULES.materials[q].id} ${m3(v)}` : null))
        .filter(Boolean)
        .join(", ") || "empty";
    const now = L.recount().reduce((a, b) => a + b, 0);
    const start = L.start.reduce((a, b) => a + b, 0);
    const drift = now + L.hold.total() - start - L.hold.conjured;
    hud.innerHTML = `
      <div class="big">${L.kind === "strata" ? "Layered heightfield" : "Voxel volume"} <span>(d-pad ▼ / Tab switches)</span></div>
      <div>gravity here <b>${gg >= 1 ? gg.toFixed(1) : gg.toFixed(2)} g</b> &nbsp; speed ${Math.hypot(c.v[0], c.v[2]).toFixed(0)} m/s ${c.air > 0.2 ? `&nbsp; air ${c.air.toFixed(1)} s` : ""}</div>
      <div>hold: ${held}</div>
      <div>material ledger: ${drift === 0 ? "exact" : `off by ${drift} mm·m²`} &nbsp; water ${W.water.volume().toFixed(1)} of ${W.water.poured.toFixed(1)} m³ laid</div>
      <div>sim step ${stats.step.toFixed(3)} ms &nbsp; last chunk mesh ${stats.mesh.toFixed(1)} ms &nbsp; casts ${W.log.length} (${W.log.length * 21} bytes on the wire)</div>
      ${L.kind === "strata" ? `<div>spans used at most ${L.spansMax} of ${RULES.strata.spans}; refused ${L.refused}</div>` : `<div>voxels ${(L.bytes() / 1048576).toFixed(1)} MB + collision columns ${(L.cacheBytes() / 1048576).toFixed(1)} MB</div>`}`;
  }

  /** Put the craft back on its wheels where it is, facing the way it faced, clear of the land under it. */
  let stuck = 0;
  function rightCraft() {
    W.surf.setProbe(W.craft.p[1] + 1);
    TO.Craft.right(W.craft, W.surf);
    stuck = 0;
  }
  for (const [id, act] of [
    ["btn-right", "right"],
    ["btn-reset", "reset"],
  ])
    document.getElementById(id).addEventListener("click", (e) => {
      e.currentTarget.blur();
      PRESSED.push(act === "right" ? "KeyC" : "KeyR");
    });

  /* ── the loop ── */
  let acc = 0;
  let last = performance.now();
  let hop = false;
  function frame(t) {
    requestAnimationFrame(frame);
    const inp = readInput();
    for (const a of inp.acts) {
      if (a === "right") rightCraft();
      else if (a === "switch")
        start(W.land.kind === "strata" ? "volume" : "strata", true);
      else if (a === "reset") start(W.land.kind);
      else if (a === "hop") hop = true;
      else if (a === "heavier" || a === "lighter") {
        const c = W.craft;
        c.p[0] = TO.clamp(c.p[0] + (a === "heavier" ? -16 : 16), 8, 119);
        c.p[1] = W.land.ground(c.p[0], 99, c.p[2]) + 1.5;
        c.v = [0, 0, 0];
      } else TO.LL.World.cast(W, a);
    }
    const fdt = Math.min(0.1, (t - last) / 1000);
    acc += fdt;
    last = t;
    let n = 0;
    const t0 = performance.now();
    while (acc >= DT) {
      TO.LL.World.step(W, Object.assign({}, inp, { hop }), DT);
      hop = false;
      acc -= DT;
      n++;
    }
    if (n) stats.step = stats.step * 0.9 + ((performance.now() - t0) / n) * 0.1;
    // stuck on its side or roof for two seconds: back on its wheels
    const upY = TO.Q.rot(W.craft.q, [0, 1, 0])[1];
    stuck = upY < 0.5 && Math.hypot(...W.craft.v) < 2 ? stuck + fdt : 0;
    if (stuck > 2) rightCraft();
    if (W.land.dirty) {
      remesh(W.land.dirty);
      W.land.dirty = null;
    }
    drainQueue(6);
    updateWater();
    // the craft, foes and a chase camera
    const c = W.craft;
    craftObj.position.set(c.p[0], c.p[1], c.p[2]);
    craftObj.quaternion.set(c.q[0], c.q[1], c.q[2], c.q[3]);
    W.foes.forEach((f, q) => foeObjs[q].position.set(f.p[0], f.p[1], f.p[2]));
    const f = TO.Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(f[0], f[2]);
    const want = new THREE.Vector3(
      c.p[0] - Math.sin(yaw) * 11,
      c.p[1] + 5,
      c.p[2] - Math.cos(yaw) * 11,
    );
    const roof = W.land.ceil(c.p[0], c.p[1], c.p[2]);
    if (roof < want.y + 0.5) want.y = Math.max(c.p[1] + 1.2, roof - 0.6); // stay under a tunnel's roof
    camera.position.lerp(want, 0.12);
    camera.lookAt(
      c.p[0] + Math.sin(yaw) * 6,
      c.p[1] + 1,
      c.p[2] + Math.cos(yaw) * 6,
    );
    drawHud();
    renderer.render(scene, camera);
  }
  // for the screenshot script and the console: the live world
  g.LAB = { world: () => W, scene };
  start("strata");
  document.getElementById("loading").remove();
  requestAnimationFrame(frame);
})(typeof window !== "undefined" ? window : globalThis);
