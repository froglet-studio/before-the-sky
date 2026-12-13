/* Vessel kits lab — the view: the prototype's land, sky and water (src/view/land.js), with the lab's own vessels,
   rigs, crystal spires and cast effects drawn over it. The view may use Math.random: nothing reaches the sim.

     const V = TO.LabView.make(canvas)
     V.attach(L)          (again after a reset)
     V.frame(L, dt, look) look: { x, y } from the right stick, -1..1 */
(function (g) {
  "use strict";
  const TO = g.TO;
  const THREE = g.THREE;
  const K = () => TO.KITS;

  function make(canvas) {
    const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: "high-performance" });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 1.75));
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.05;
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;

    const scene = new THREE.Scene();
    scene.fog = new THREE.Fog(new THREE.Color("#d7977f"), 160, 900);
    const camera = new THREE.PerspectiveCamera(62, 1, 0.3, 5000);
    const sunDir = new THREE.Vector3(0.55, 0.42, 0.72).normalize();
    const sun = new THREE.DirectionalLight("#ffd9b0", 2.6);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -60, right: 60, top: 60, bottom: -60, near: 1, far: 400 });
    sun.shadow.bias = -0.0006;
    sun.shadow.normalBias = 0.04;
    scene.add(sun, sun.target);
    scene.add(new THREE.HemisphereLight("#b9a6ff", "#6b4a3a", 0.9));
    const camFill = new THREE.DirectionalLight("#ffe6d0", 0.8);
    scene.add(camFill, camFill.target);

    let land = null;
    let LV = null;
    let world = null; // everything made for one lab, removed on reset
    let lab = null;
    const vessels = {};
    const rigs = [];
    const spires = [];
    const fx = [];
    const cam = { p: new THREE.Vector3(), yaw: 0, ready: false };

    /* ── the vessels: Terminal craft, dark hulls with lit edges in their element colours (Cosmic Shore's cues) ── */
    const glowMat = (c, k) =>
      new THREE.MeshStandardMaterial({ color: c, emissive: c, emissiveIntensity: k || 2.2, roughness: 0.4 });
    function edges(mesh, colour) {
      const e = new THREE.LineSegments(
        new THREE.EdgesGeometry(mesh.geometry, 25),
        new THREE.LineBasicMaterial({ color: colour, transparent: true, opacity: 0.9 }),
      );
      e.position.copy(mesh.position);
      e.rotation.copy(mesh.rotation);
      e.scale.copy(mesh.scale);
      return e;
    }
    function buildVessel(id) {
      const v = K().vessels[id];
      const spec = Object.assign({}, TO.Craft.SPEC, TO.Craft.VEHICLES[v.body]);
      const [hx, hy, hz] = spec.half;
      const root = new THREE.Group();
      const hull = new THREE.MeshStandardMaterial({ color: v.look.hull, roughness: 0.45, metalness: 0.15 });
      const parts = [];
      if (id === "hauler") {
        // a long armoured slab with a raised cab and a ploughing prow
        parts.push(new THREE.Mesh(new THREE.BoxGeometry(hx * 2, hy * 1.6, hz * 2), hull));
        const cab = new THREE.Mesh(new THREE.BoxGeometry(hx * 1.5, hy * 1.2, hz * 0.7), hull);
        cab.position.set(0, hy * 1.3, -hz * 0.2);
        parts.push(cab);
        const prow = new THREE.Mesh(new THREE.CylinderGeometry(0.2, hy * 1.1, hx * 2.2, 3), hull);
        prow.rotation.set(0, 0, Math.PI / 2);
        prow.position.set(0, -hy * 0.1, hz + 0.2);
        parts.push(prow);
      } else {
        // a narrow dart: a flattened wedge with swept fins
        const geo = new THREE.ConeGeometry(1, hz * 2.3, 4);
        geo.rotateY(Math.PI / 4);
        geo.rotateX(Math.PI / 2); // the tip forward, along +z
        geo.scale(hx * 1.2, hy * 1.1, 1);
        const body = new THREE.Mesh(geo, hull);
        parts.push(body);
        for (const s of [-1, 1]) {
          const fin = new THREE.Mesh(new THREE.BoxGeometry(hx * 1.4, 0.06, hz * 0.8), hull);
          fin.position.set(s * hx * 0.9, -0.05, -hz * 0.55);
          fin.rotation.set(0, s * 0.5, s * -0.12);
          parts.push(fin);
        }
        const canopy = new THREE.Mesh(new THREE.SphereGeometry(0.42, 16, 8), glowMat(v.look.glow, 0.8));
        canopy.scale.set(0.8, 0.5, 1.6);
        canopy.position.set(0, hy * 0.7, 0.1);
        parts.push(canopy);
      }
      for (const p of parts) {
        p.castShadow = true;
        root.add(p, edges(p, v.look.trim));
      }
      // wheels (or hover pads), and a glowing keel that shows what Time is doing
      const wheels = spec.wheels.map((w) => {
        const m = spec.hover
          ? new THREE.Mesh(new THREE.CylinderGeometry(spec.radius * 0.8, spec.radius, 0.12, 20), glowMat(v.look.glow, 1.2))
          : new THREE.Mesh(new THREE.CylinderGeometry(spec.radius, spec.radius, 0.5, 18), new THREE.MeshStandardMaterial({ color: "#16181e", roughness: 0.9 }));
        if (!spec.hover) m.rotation.z = Math.PI / 2;
        m.castShadow = true;
        const holder = new THREE.Group();
        holder.add(m);
        if (!spec.hover) {
          const hub = new THREE.Mesh(new THREE.TorusGeometry(spec.radius * 0.62, 0.05, 6, 20), glowMat(v.look.trim));
          hub.rotation.y = Math.PI / 2;
          hub.position.x = Math.sign(w[0]) * 0.27;
          holder.add(hub);
        }
        root.add(holder);
        return { holder, mesh: m, d: w };
      });
      const keel = new THREE.Mesh(new THREE.BoxGeometry(hx * 1.6, 0.06, hz * 1.8), glowMat(v.look.glow, 1.5));
      keel.position.y = -hy * 0.85;
      root.add(keel);
      // four slot lights on the back, in Cosmic Shore's order, lit while that tank holds a crystal
      const slots = {};
      K().order.forEach((el, i) => {
        const m = new THREE.Mesh(new THREE.BoxGeometry(0.28, 0.14, 0.06), glowMat(K().elements[el].colour, 2.5));
        m.position.set((i - 1.5) * 0.36, hy * (id === "hauler" ? 0.5 : 0.25), -hz - 0.02);
        root.add(m);
        slots[el] = m;
      });
      root.visible = false;
      scene.add(root);
      return { root, wheels, keel, slots, spec };
    }

    /* ── a practice rig: a squat dark drone on a glowing ring ── */
    function buildRig() {
      const g = new THREE.Group();
      const body = new THREE.Mesh(new THREE.OctahedronGeometry(1.4), new THREE.MeshStandardMaterial({ color: "#2a1b22", roughness: 0.5, metalness: 0.4 }));
      body.position.y = 2;
      body.scale.y = 0.7;
      body.castShadow = true;
      const ring = new THREE.Mesh(new THREE.TorusGeometry(1.6, 0.12, 8, 28), glowMat("#ff4a5a", 2));
      ring.rotation.x = Math.PI / 2;
      ring.position.y = 0.4;
      g.add(body, edges(body, "#ff6a7a"), ring);
      scene.add(g);
      return { g, body, ring, flash: 0 };
    }

    function buildSpire(el) {
      const g = new THREE.Group();
      const col = K().elements[el].colour;
      const c = new THREE.Mesh(new THREE.OctahedronGeometry(1), glowMat(col, 1.8));
      c.scale.set(0.8, 2.6, 0.8);
      c.position.y = 3;
      const base = new THREE.Mesh(new THREE.CylinderGeometry(1.6, 2.2, 0.8, 6), new THREE.MeshStandardMaterial({ color: "#3b3346", roughness: 0.8 }));
      base.position.y = 0.3;
      const beam = new THREE.Mesh(
        new THREE.CylinderGeometry(0.25, 0.25, 60, 8, 1, true),
        new THREE.MeshBasicMaterial({ color: col, transparent: true, opacity: 0.18, depthWrite: false }),
      );
      beam.position.y = 30;
      g.add(c, base, beam);
      scene.add(g);
      return { g, c, beam };
    }

    /* ── effects: short-lived meshes from the sim's events ── */
    function addFx(mesh, life, tick) {
      scene.add(mesh);
      fx.push({ mesh, life, t: 0, tick });
    }
    function ringFx(x, y, z, colour, r) {
      const m = new THREE.Mesh(
        new THREE.RingGeometry(0.8, 1, 48),
        new THREE.MeshBasicMaterial({ color: colour, transparent: true, side: THREE.DoubleSide, depthWrite: false }),
      );
      m.rotation.x = -Math.PI / 2;
      m.position.set(x, y + 0.3, z);
      addFx(m, 0.6, (f, k) => {
        f.mesh.scale.setScalar(1 + k * r);
        f.mesh.material.opacity = 1 - k;
      });
    }
    function boltFx(pts, colour) {
      const geo = new THREE.BufferGeometry();
      const out = [];
      for (let i = 0; i < pts.length - 1; i++) {
        const [a, b] = [pts[i], pts[i + 1]];
        // a jagged line between each pair
        let prev = a;
        for (let s = 1; s <= 8; s++) {
          const t = s / 8;
          const j = s === 8 ? 0 : 1.2;
          const p = [a[0] + (b[0] - a[0]) * t + (Math.random() - 0.5) * j, a[1] + (b[1] - a[1]) * t + (Math.random() - 0.5) * j, a[2] + (b[2] - a[2]) * t + (Math.random() - 0.5) * j];
          out.push(...prev, ...p);
          prev = p;
        }
      }
      geo.setAttribute("position", new THREE.Float32BufferAttribute(out, 3));
      const m = new THREE.LineSegments(geo, new THREE.LineBasicMaterial({ color: colour, transparent: true }));
      addFx(m, 0.35, (f, k) => (f.mesh.material.opacity = 1 - k));
    }
    function coneFx(L, e) {
      const len = e.range;
      const half = (e.cone * Math.PI) / 180;
      const shape = new THREE.Shape();
      shape.moveTo(0, 0);
      shape.absarc(0, 0, len, Math.PI / 2 - half, Math.PI / 2 + half, false);
      shape.lineTo(0, 0);
      const m = new THREE.Mesh(
        new THREE.ShapeGeometry(shape, 16),
        new THREE.MeshBasicMaterial({ color: K().elements.C.colour, transparent: true, opacity: 0.5, side: THREE.DoubleSide, depthWrite: false }),
      );
      // the shape's +y is the cone's axis: laid flat it points along +z, and the group turns it to the heading
      m.rotation.set(Math.PI / 2, 0, 0);
      const grp = new THREE.Group();
      grp.add(m);
      grp.rotation.y = e.yaw;
      grp.position.set(e.x, e.y, e.z);
      addFx(grp, 0.4, (f, k) => (m.material.opacity = 0.5 * (1 - k)));
    }
    function burstFx(x, y, z, colour) {
      const m = new THREE.Mesh(new THREE.IcosahedronGeometry(1, 1), new THREE.MeshBasicMaterial({ color: colour, transparent: true, depthWrite: false }));
      m.position.set(x, y, z);
      addFx(m, 0.45, (f, k) => {
        f.mesh.scale.setScalar(1 + k * 4);
        f.mesh.material.opacity = 0.9 * (1 - k);
      });
    }

    function events(L) {
      const col = (el) => K().elements[el].colour;
      for (const e of L.events) {
        if (e.t === "cast") {
          ringFx(e.x, L.land.h(e.x, e.z), e.z, col(e.el), e.el === "C" ? 10 : 6);
          if (e.id === "lance") coneFx(L, e);
          if (e.id === "bolt" && e.path.length) boltFx([[e.x, e.y + 0.6, e.z], ...e.path], col("C"));
          if (e.id === "scoop" || e.id === "bore") burstFx(e.x, e.y, e.z, col("S"));
        }
        if (e.t === "hit") {
          burstFx(e.x, e.y + 2, e.z, col("C"));
          const r = rigs.find((r) => Math.hypot(r.g.position.x - e.x, r.g.position.z - e.z) < 0.5);
          if (r) r.flash = 1;
        }
        if (e.t === "down") burstFx(e.x, e.y + 2, e.z, "#ff4a5a");
        if (e.t === "take") burstFx(e.x, e.y + 3, e.z, col(e.el));
      }
    }

    function attach(L) {
      if (world) {
        for (const o of world) scene.remove(o);
        for (const k of Object.keys(vessels)) delete vessels[k];
        rigs.length = 0;
        spires.length = 0;
      }
      const before = new Set(scene.children);
      lab = L;
      land = L.land;
      LV = TO.LandView.make(scene, land, sunDir);
      for (const id of Object.keys(K().vessels)) vessels[id] = buildVessel(id);
      for (let i = 0; i < L.rigs.length; i++) rigs.push(buildRig());
      for (const s of L.spires) spires.push(buildSpire(s.el));
      world = scene.children.filter((o) => !before.has(o));
      cam.ready = false;
    }

    const q = new THREE.Quaternion();
    let time = 0;
    function frame(L, dt, look) {
      time += dt;
      if (L !== lab) attach(L);
      events(L);
      LV.update(null, time, dt);
      const c = L.craft;
      for (const [id, v] of Object.entries(vessels)) {
        v.root.visible = id === L.vessel;
        if (!v.root.visible) continue;
        v.root.position.set(c.p[0], c.p[1], c.p[2]);
        q.set(c.q[0], c.q[1], c.q[2], c.q[3]);
        v.root.quaternion.copy(q);
        v.wheels.forEach((w, i) => {
          const wh = c.wheels[i];
          const ext = v.spec.rest - wh.comp;
          w.holder.position.set(w.d[0], w.d[1] - ext + (v.spec.hover ? 0.3 : 0), w.d[2]);
          w.holder.rotation.y = w.d[3] ? c.steer : 0;
          if (!v.spec.hover) w.mesh.rotation.x = wh.spin;
        });
        // Time: the keel burns while the Clamp or the Surge is on
        const on = L.fx.clamp > 0 || L.fx.surge > 0;
        v.keel.material.color.set(on ? K().elements.T.colour : K().vessels[id].look.glow);
        v.keel.material.emissive.copy(v.keel.material.color);
        v.keel.material.emissiveIntensity = on ? 4 + Math.sin(time * 30) * 1.5 : 1.2;
        for (const el of K().order) v.slots[el].visible = L.free || L.tanks[el] > 0;
        if (L.fx.surge > 0 && Math.floor(time * 30) % 2 === 0) {
          // afterimages: the Surge leaves ghosts of the vessel behind
          const ghost = v.root.clone();
          ghost.traverse((o) => {
            if (o.material) {
              o.material = new THREE.MeshBasicMaterial({ color: K().elements.T.colour, transparent: true, opacity: 0.35, depthWrite: false });
            }
          });
          addFx(ghost, 0.35, (f, k) => f.mesh.traverse((o) => o.material && (o.material.opacity = 0.35 * (1 - k))));
        }
      }
      L.rigs.forEach((r, i) => {
        const m = rigs[i];
        m.g.visible = r.alive;
        m.g.position.set(r.x, r.y, r.z);
        m.body.rotation.y = time * 1.5 + i;
        m.flash = Math.max(0, m.flash - dt * 4);
        m.ring.material.emissiveIntensity = 1 + (r.hp / K().rigs.hp) * 2 + m.flash * 6;
        m.ring.scale.setScalar(0.5 + 0.5 * (r.hp / K().rigs.hp));
      });
      L.spires.forEach((s, i) => {
        const m = spires[i];
        m.g.position.set(s.x, s.y, s.z);
        m.c.visible = s.ready;
        m.beam.visible = s.ready;
        m.c.rotation.y = time * 0.8 + i;
      });
      for (const f of fx) {
        f.t += dt;
        f.tick(f, Math.min(1, f.t / f.life));
      }
      for (let i = fx.length - 1; i >= 0; i--)
        if (fx[i].t >= fx[i].life) {
          scene.remove(fx[i].mesh);
          fx.splice(i, 1);
        }

      // the camera: behind and above, easing round to the vessel's heading; the right stick swings it
      const yaw = TO.Craft.yawOf(c);
      const lx = (look && look.x) || 0;
      const ly = (look && look.y) || 0;
      if (!cam.ready) cam.yaw = yaw;
      cam.yaw += TO.wrapAngle(yaw - cam.yaw) * Math.min(1, dt * 3.5);
      const a = cam.yaw + lx * Math.PI * 0.9;
      const dist = L.vessel === "hauler" ? 13 : 11;
      const hgt = 4.6 + ly * 4;
      const want = new THREE.Vector3(c.p[0] - Math.sin(a) * dist, c.p[1] + hgt, c.p[2] - Math.cos(a) * dist);
      want.y = Math.max(want.y, land.h(want.x, want.z) + 1.5);
      if (!cam.ready) cam.p.copy(want);
      cam.p.lerp(want, Math.min(1, dt * 6));
      cam.ready = true;
      camera.position.copy(cam.p);
      camera.lookAt(c.p[0], c.p[1] + 1.4, c.p[2]);
      sun.position.set(c.p[0] + sunDir.x * 150, c.p[1] + sunDir.y * 150, c.p[2] + sunDir.z * 150);
      sun.target.position.set(c.p[0], c.p[1], c.p[2]);
      camFill.position.copy(camera.position);
      camFill.target.position.set(c.p[0], c.p[1], c.p[2]);

      const w = canvas.clientWidth;
      const h = canvas.clientHeight;
      if (canvas.width !== Math.floor(w * renderer.getPixelRatio()) || canvas.height !== Math.floor(h * renderer.getPixelRatio())) {
        renderer.setSize(w, h, false);
        camera.aspect = w / h;
        camera.updateProjectionMatrix();
      }
      renderer.render(scene, camera);
    }

    return { attach, frame, renderer };
  }

  TO.LabView = { make };
})(typeof window !== "undefined" ? window : globalThis);
