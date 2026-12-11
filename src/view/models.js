/* Tumult: Overland — the models: the craft, the foes and the signal posts, built from simple solids.

     TO.Models.craft(el)        a THREE.Group with .wheels[4], .flame, .canopy, .sync(c, dt)
     TO.Models.foe(type)        a THREE.Group with .sync(f, t, dt)
     TO.Models.post()           a THREE.Group with .sync(p, t)

   The craft is drawn to the sim's own measures (body 2 × 0.9 × 4 m, wheels where the sim puts them).
   The foes are deliberately aphysical: dark carapace, burning eyes, bodies that float or scuttle. */
(function (g) {
  'use strict';
  const TO = g.TO;
  const THREE = g.THREE;
  const EL = { M: '#e0533d', C: '#f2c14e', S: '#5ec8d8', T: '#b07cf0', O: '#eef3f8' };
  const FOE_GLOW = { biter: '#ff7a24', stinger: '#ff3ddc', brute: '#ff2a3a', nest: '#c8ff3a' };

  const std = (o) => new THREE.MeshStandardMaterial(o);
  const shadow = (obj) => {
    obj.traverse((o) => {
      if (o.isMesh) {
        o.castShadow = true;
        o.receiveShadow = true;
      }
    });
    return obj;
  };

  /* ── the craft ── */
  function craft(el) {
    const accent = new THREE.Color(EL[el] || EL.C);
    const G = new THREE.Group();
    const body = new THREE.Group();
    G.add(body);
    const hull = std({ color: '#2b3040', metalness: 0.65, roughness: 0.32 });
    const paint = std({ color: accent, metalness: 0.4, roughness: 0.35 });
    const dark = std({ color: '#14161d', metalness: 0.3, roughness: 0.6 });
    const glass = std({ color: '#0b1a24', metalness: 0.9, roughness: 0.08, emissive: accent, emissiveIntensity: 0.35 });
    const glow = std({ color: '#ffffff', emissive: accent, emissiveIntensity: 2.2 });
    const lamp = std({ color: '#ffffff', emissive: '#fff4d8', emissiveIntensity: 3 });
    const tail = std({ color: '#ffffff', emissive: '#ff2a2a', emissiveIntensity: 2 });

    // the side profile (z forward, y up), extruded across the craft's width
    const sh = new THREE.Shape();
    sh.moveTo(-2.0, -0.2);
    sh.lineTo(2.05, -0.2);
    sh.lineTo(2.1, 0.05);
    sh.lineTo(1.2, 0.32);
    sh.lineTo(0.35, 0.42);
    sh.lineTo(-1.6, 0.46);
    sh.lineTo(-2.0, 0.3);
    sh.lineTo(-2.0, -0.2);
    const ex = new THREE.ExtrudeGeometry(sh, { depth: 1.7, bevelEnabled: true, bevelSize: 0.08, bevelThickness: 0.08, bevelSegments: 2 });
    ex.rotateY(-Math.PI / 2);
    ex.translate(0.85, 0, 0);
    const chassis = new THREE.Mesh(ex, hull);
    body.add(chassis);
    // a painted stripe down the middle
    const stripe = new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.05, 3.4), paint);
    stripe.position.set(0, 0.47, -0.1);
    stripe.rotation.x = 0.03;
    body.add(stripe);
    // the canopy: a faceted glass bubble
    const can = new THREE.Mesh(new THREE.SphereGeometry(0.62, 10, 6, 0, Math.PI * 2, 0, Math.PI / 2), glass);
    can.scale.set(1.05, 0.75, 1.6);
    can.position.set(0, 0.42, 0.05);
    body.add(can);
    // roll cage
    const bar = (x0, y0, z0, x1, y1, z1) => {
      const a = new THREE.Vector3(x0, y0, z0);
      const b = new THREE.Vector3(x1, y1, z1);
      const len = a.distanceTo(b);
      const m = new THREE.Mesh(new THREE.CylinderGeometry(0.045, 0.045, len, 6), dark);
      m.position.copy(a).add(b).multiplyScalar(0.5);
      m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), b.clone().sub(a).normalize());
      body.add(m);
    };
    bar(-0.7, 0.45, -0.9, -0.55, 1.05, -0.5);
    bar(0.7, 0.45, -0.9, 0.55, 1.05, -0.5);
    bar(-0.55, 1.05, -0.5, 0.55, 1.05, -0.5);
    bar(-0.55, 1.05, -0.5, -0.65, 0.42, 0.9);
    bar(0.55, 1.05, -0.5, 0.65, 0.42, 0.9);
    // rear wing
    const wing = new THREE.Mesh(new THREE.BoxGeometry(2.1, 0.06, 0.45), paint);
    wing.position.set(0, 1.0, -1.85);
    body.add(wing);
    for (const s of [-1, 1]) {
      const strut = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.55, 0.25), dark);
      strut.position.set(s * 0.75, 0.72, -1.8);
      body.add(strut);
    }
    // thrusters, glowing at the back
    const flames = [];
    for (const s of [-1, 1]) {
      const pod = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.24, 0.6, 10), dark);
      pod.rotation.x = Math.PI / 2;
      pod.position.set(s * 0.55, 0.15, -2.05);
      body.add(pod);
      const ring = new THREE.Mesh(new THREE.CircleGeometry(0.16, 12), glow);
      ring.position.set(s * 0.55, 0.15, -2.36);
      ring.rotation.y = Math.PI;
      body.add(ring);
      const fl = new THREE.Mesh(
        new THREE.ConeGeometry(0.17, 1.6, 10, 1, true),
        new THREE.MeshBasicMaterial({ color: accent.clone().lerp(new THREE.Color('#ffffff'), 0.4), transparent: true, opacity: 0.85, blending: THREE.AdditiveBlending, depthWrite: false })
      );
      fl.rotation.x = -Math.PI / 2;
      fl.position.set(s * 0.55, 0.15, -3.1);
      fl.visible = false;
      body.add(fl);
      flames.push(fl);
    }
    // lamps
    for (const s of [-1, 1]) {
      const l = new THREE.Mesh(new THREE.BoxGeometry(0.32, 0.09, 0.05), lamp);
      l.position.set(s * 0.58, 0.12, 2.1);
      body.add(l);
      const t = new THREE.Mesh(new THREE.BoxGeometry(0.35, 0.08, 0.05), tail);
      t.position.set(s * 0.6, 0.32, -2.06);
      body.add(t);
    }
    // the wheels: tyre, hub, glowing rim line
    const tyreGeo = new THREE.CylinderGeometry(0.42, 0.42, 0.36, 16);
    tyreGeo.rotateZ(Math.PI / 2);
    const tyreMat = std({ color: '#191a1f', roughness: 0.9 });
    const hubGeo = new THREE.CylinderGeometry(0.22, 0.22, 0.38, 6);
    hubGeo.rotateZ(Math.PI / 2);
    const rimGeo = new THREE.TorusGeometry(0.3, 0.025, 4, 16);
    rimGeo.rotateY(Math.PI / 2);
    const wheels = [];
    const spec = TO.Craft.SPEC;
    spec.wheels.forEach((wd) => {
      const steerer = new THREE.Group();
      steerer.position.set(wd[0], wd[1], wd[2]);
      const spinner = new THREE.Group();
      steerer.add(spinner);
      spinner.add(new THREE.Mesh(tyreGeo, tyreMat));
      spinner.add(new THREE.Mesh(hubGeo, hull));
      const rim = new THREE.Mesh(rimGeo, glow);
      rim.position.x = Math.sign(wd[0]) * 0.19;
      spinner.add(rim);
      // the suspension arm, from the body to the hub
      const arm = new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.06, 0.12), dark);
      arm.position.x = -Math.sign(wd[0]) * 0.25;
      steerer.add(arm);
      G.add(steerer);
      wheels.push({ steerer, spinner, wd });
    });
    // a pilot's light under the craft, the element's colour, for the ground glow
    const under = new THREE.PointLight(accent, 6, 9, 2);
    under.position.set(0, -0.2, 0);
    G.add(under);
    shadow(G);
    flames.forEach((f) => (f.castShadow = false));

    const q = new THREE.Quaternion();
    G.flames = flames;
    G.wheels = wheels;
    G.sync = (c, dt, p, qq) => {
      G.position.set(p ? p[0] : c.p[0], p ? p[1] : c.p[1], p ? p[2] : c.p[2]);
      const cq = qq || c.q;
      q.set(cq[0], cq[1], cq[2], cq[3]);
      G.quaternion.copy(q);
      wheels.forEach((w, i) => {
        const wh = c.wheels[i];
        // where the sim's ray put the hub: mount minus the spring's extension
        w.steerer.position.y = w.wd[1] - (spec.rest - (wh.comp || 0));
        w.steerer.rotation.y = w.wd[3] ? c.steer : 0;
        w.spinner.rotation.x = wh.spin || 0;
      });
      const boosting = c.boost > 0;
      flames.forEach((f) => {
        f.visible = boosting;
        if (boosting) f.scale.set(1, 0.8 + Math.random() * 0.5, 1);
      });
    };
    return G;
  }

  let GLOW = null;
  function glowTex() {
    if (GLOW) return GLOW;
    const c = document.createElement('canvas');
    c.width = c.height = 64;
    const x = c.getContext('2d');
    const gr = x.createRadialGradient(32, 32, 0, 32, 32, 32);
    gr.addColorStop(0, 'rgba(255,255,255,1)');
    gr.addColorStop(0.25, 'rgba(255,255,255,0.6)');
    gr.addColorStop(1, 'rgba(255,255,255,0)');
    x.fillStyle = gr;
    x.fillRect(0, 0, 64, 64);
    GLOW = new THREE.CanvasTexture(c);
    return GLOW;
  }

  /* ── foes ── */
  function eyes(G, glow, n, spread, y, z, size) {
    const geo = new THREE.SphereGeometry(size, 8, 6);
    for (let i = 0; i < n; i++) {
      const e = new THREE.Mesh(geo, glow);
      const x = n === 1 ? 0 : (i / (n - 1) - 0.5) * spread;
      e.position.set(x, y + Math.abs(x) * 0.2, z);
      G.add(e);
    }
  }
  function foe(type) {
    const G = new THREE.Group();
    const body = new THREE.Group();
    G.add(body);
    const col = new THREE.Color(FOE_GLOW[type] || '#ff7a24');
    const shell = std({ color: '#17121e', metalness: 0.35, roughness: 0.38, emissive: '#000000' });
    const glow = std({ color: '#ffffff', emissive: col, emissiveIntensity: 3 });
    const vein = std({ color: '#2a1020', emissive: col, emissiveIntensity: 1.1, roughness: 0.5 });
    const legs = [];
    if (type === 'biter') {
      const b = new THREE.Mesh(new THREE.IcosahedronGeometry(1.0, 1), shell);
      b.scale.set(1.0, 0.55, 1.35);
      b.position.y = 0.8;
      body.add(b);
      const back = new THREE.Mesh(new THREE.ConeGeometry(0.5, 1.0, 5), vein);
      back.position.set(0, 1.35, -0.2);
      back.rotation.x = -0.6;
      body.add(back);
      for (const s of [-1, 1]) {
        const jaw = new THREE.Mesh(new THREE.ConeGeometry(0.16, 0.9, 5), shell);
        jaw.rotation.x = Math.PI / 2;
        jaw.rotation.z = s * 0.35;
        jaw.position.set(s * 0.35, 0.7, 1.5);
        body.add(jaw);
      }
      eyes(body, glow, 4, 0.7, 1.05, 1.15, 0.09);
      for (let i = 0; i < 6; i++) {
        const s = i < 3 ? -1 : 1;
        const k = i % 3;
        const leg = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.03, 1.4, 5), shell);
        leg.geometry.translate(0, -0.7, 0);
        leg.position.set(s * 0.7, 0.85, (k - 1) * 0.6);
        leg.rotation.z = s * 0.9;
        body.add(leg);
        legs.push({ leg, s, k });
      }
    } else if (type === 'stinger') {
      const b = new THREE.Mesh(new THREE.OctahedronGeometry(0.9, 1), shell);
      b.scale.set(0.9, 0.7, 1.4);
      body.add(b);
      // a segmented tail curled over the back, burning at its tip
      let prev = new THREE.Vector3(0, 0.1, -1.0);
      for (let i = 0; i < 6; i++) {
        const a = (i / 5) * Math.PI * 0.95;
        const p = new THREE.Vector3(0, 0.1 + Math.sin(a) * 1.5, -1.0 - Math.sin(a * 0.5) * 0.8 + (1 - Math.cos(a)) * 0.7);
        const seg = new THREE.Mesh(new THREE.SphereGeometry(0.34 - i * 0.04, 8, 6), i === 5 ? glow : shell);
        seg.position.copy(p);
        body.add(seg);
        prev = p;
      }
      const tip = new THREE.Mesh(new THREE.ConeGeometry(0.14, 0.7, 6), glow);
      tip.position.copy(prev).add(new THREE.Vector3(0, -0.2, 0.35));
      tip.rotation.x = 2.2;
      body.add(tip);
      // flickering wings
      const wingMat = new THREE.MeshBasicMaterial({ color: col, transparent: true, opacity: 0.28, side: THREE.DoubleSide, blending: THREE.AdditiveBlending, depthWrite: false });
      for (const s of [-1, 1]) {
        const w = new THREE.Mesh(new THREE.PlaneGeometry(1.8, 0.7), wingMat);
        w.geometry.translate(0.9, 0, 0);
        w.position.set(s * 0.4, 0.45, -0.2);
        w.rotation.y = s > 0 ? 0 : Math.PI;
        body.add(w);
        legs.push({ wing: w, s });
      }
      eyes(body, glow, 2, 0.5, 0.25, 1.15, 0.12);
    } else if (type === 'brute') {
      const b = new THREE.Mesh(new THREE.DodecahedronGeometry(1.6, 0), shell);
      b.scale.set(1.25, 1.0, 1.15);
      b.position.y = 2.0;
      body.add(b);
      const head = new THREE.Mesh(new THREE.DodecahedronGeometry(0.75, 0), shell);
      head.position.set(0, 1.9, 1.7);
      body.add(head);
      const crack = new THREE.Mesh(new THREE.BoxGeometry(0.25, 1.4, 0.2), glow);
      crack.position.set(0, 2.0, 1.55);
      crack.rotation.z = 0.25;
      body.add(crack);
      for (let i = 0; i < 5; i++) {
        const sp = new THREE.Mesh(new THREE.ConeGeometry(0.28, 1.1, 5), vein);
        sp.position.set((i - 2) * 0.55, 3.4 - Math.abs(i - 2) * 0.25, -0.2);
        sp.rotation.x = -0.4;
        body.add(sp);
      }
      for (const s of [-1, 1]) {
        const arm = new THREE.Mesh(new THREE.CylinderGeometry(0.35, 0.55, 2.2, 6), shell);
        arm.geometry.translate(0, -1.1, 0);
        arm.position.set(s * 1.6, 2.6, 0.8);
        arm.rotation.x = 0.35;
        body.add(arm);
        legs.push({ arm, s });
      }
      eyes(body, glow, 2, 0.6, 2.05, 2.35, 0.13);
    } else {
      // nest: a spiked mound that breathes
      const geo = new THREE.IcosahedronGeometry(2.6, 2);
      const p = geo.attributes.position;
      for (let i = 0; i < p.count; i++) {
        const v = new THREE.Vector3().fromBufferAttribute(p, i);
        const s = 1 + Math.sin(v.x * 3.1) * Math.cos(v.z * 2.7) * 0.12;
        v.multiplyScalar(s);
        v.y = Math.max(v.y * 0.7, -0.3);
        p.setXYZ(i, v.x, v.y, v.z);
      }
      geo.computeVertexNormals();
      const mound = new THREE.Mesh(geo, vein);
      mound.position.y = 0.6;
      body.add(mound);
      for (let i = 0; i < 9; i++) {
        const a = (i / 9) * Math.PI * 2;
        const sp = new THREE.Mesh(new THREE.ConeGeometry(0.35, 2.6, 5), shell);
        sp.position.set(Math.cos(a) * 1.9, 1.6, Math.sin(a) * 1.9);
        sp.lookAt(Math.cos(a) * 6, 6, Math.sin(a) * 6);
        sp.rotateX(Math.PI / 2);
        body.add(sp);
      }
      const core = new THREE.Mesh(new THREE.IcosahedronGeometry(0.9, 0), glow);
      core.position.y = 2.2;
      body.add(core);
      legs.push({ core });
    }
    // held by Still: a violet crystal shell
    const held = new THREE.Mesh(
      new THREE.IcosahedronGeometry(type === 'brute' ? 3.4 : type === 'nest' ? 3.6 : 2.0, 0),
      new THREE.MeshBasicMaterial({ color: EL.T, wireframe: true, transparent: true, opacity: 0.8 })
    );
    held.position.y = type === 'brute' ? 2 : 1;
    held.visible = false;
    G.add(held);
    // a thin health bar that faces the camera
    const barBg = new THREE.Mesh(new THREE.PlaneGeometry(1.6, 0.14), new THREE.MeshBasicMaterial({ color: '#000000', transparent: true, opacity: 0.5, depthWrite: false }));
    const barFg = new THREE.Mesh(new THREE.PlaneGeometry(1.6, 0.14), new THREE.MeshBasicMaterial({ color: col, depthWrite: false }));
    barFg.geometry.translate(0.8, 0, 0);
    barFg.position.x = -0.8;
    barFg.position.z = 0.01;
    const bar = new THREE.Group();
    bar.add(barBg, barFg);
    bar.position.y = type === 'brute' ? 4.6 : type === 'nest' ? 4.8 : type === 'stinger' ? 3.2 : 2.3;
    bar.visible = false;
    G.add(bar);
    shadow(body);
    // a beacon above it, so a foe reads at a distance (scaled with distance in sync)
    const beacon = new THREE.Sprite(new THREE.SpriteMaterial({ map: glowTex(), color: col, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false }));
    beacon.position.y = bar.position.y - 0.2;
    G.add(beacon);

    const hover = type === 'stinger' ? 2.6 : 0;
    let phase = Math.random() * 10;
    G.kind = type;
    G.bar = bar;
    G.sync = (f, t, dt, cam) => {
      const speed = Math.hypot(f.vx, f.vz);
      phase += dt * (2 + speed * 0.9);
      G.position.set(f.x, f.y + hover + (hover ? Math.sin(t * 2.3 + f.id) * 0.35 : 0), f.z);
      G.rotation.y = f.yaw;
      held.visible = !!f.still;
      if (f.still) held.rotation.y += dt * 0.6;
      const flash = Math.max(0, 1 - (t - (f.hitView || -9)) * 6);
      shell.emissive.setRGB(flash, flash, flash);
      legs.forEach((L) => {
        if (L.leg) L.leg.rotation.x = Math.sin(phase * 2 + L.k * 2.1 + (L.s > 0 ? Math.PI : 0)) * 0.5 * Math.min(1, speed / 3);
        if (L.wing) L.wing.rotation.z = Math.sin(t * 40 + L.s) * 0.5 * L.s;
        if (L.arm) L.arm.rotation.x = 0.35 + Math.sin(phase + (L.s > 0 ? Math.PI : 0)) * 0.4 * Math.min(1, speed / 2);
        if (L.core) {
          L.core.rotation.y += dt;
          const s = 1 + Math.sin(t * 3) * 0.15;
          L.core.scale.set(s, s, s);
        }
      });
      if (type === 'biter') body.position.y = Math.abs(Math.sin(phase * 2)) * 0.12 * Math.min(1, speed / 3);
      if (cam) {
        const d = cam.position.distanceTo(G.position);
        const s = TO.clamp(d / 30, 0.6, 7);
        beacon.scale.set(s, s, s);
        beacon.material.opacity = TO.clamp((d - 25) / 40, 0, 0.9);
      }
      bar.visible = f.hp < f.maxHp;
      if (bar.visible) {
        bar.children[1].scale.x = Math.max(0.001, f.hp / f.maxHp);
        if (cam) bar.quaternion.copy(G.quaternion).invert().multiply(cam.quaternion);
      }
    };
    return G;
  }

  /* ── a signal post: an obelisk with a turning crystal; lit, it sends a beam into the sky ── */
  function post() {
    const G = new THREE.Group();
    const stone = std({ color: '#8a7fa6', metalness: 0.15, roughness: 0.6 });
    const rune = std({ color: '#1a2030', emissive: '#5ee6ff', emissiveIntensity: 1.2 });
    const crystalMat = std({ color: '#ffffff', emissive: '#5ee6ff', emissiveIntensity: 1.5, metalness: 0.1, roughness: 0.2 });
    const base = new THREE.Mesh(new THREE.CylinderGeometry(1.6, 2.2, 1.2, 6), stone);
    base.position.y = 0.6;
    G.add(base);
    const pillar = new THREE.Mesh(new THREE.CylinderGeometry(0.45, 0.9, 7, 6), stone);
    pillar.position.y = 4.6;
    G.add(pillar);
    for (let i = 0; i < 3; i++) {
      const a = (i / 3) * Math.PI * 2;
      const fin = new THREE.Mesh(new THREE.BoxGeometry(0.18, 4.5, 1.1), stone);
      fin.position.set(Math.cos(a) * 0.85, 3.2, Math.sin(a) * 0.85);
      fin.rotation.y = -a;
      G.add(fin);
    }
    // glowing runes up the pillar
    for (let i = 0; i < 4; i++) {
      const r = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.5, 0.05), rune);
      r.position.set(0, 2.2 + i * 1.3, 0.62 - i * 0.05);
      G.add(r);
    }
    const crystal = new THREE.Mesh(new THREE.OctahedronGeometry(1.0, 0), crystalMat);
    crystal.scale.set(0.8, 1.4, 0.8);
    crystal.position.y = 10;
    G.add(crystal);
    const beam = new THREE.Mesh(
      new THREE.CylinderGeometry(0.7, 1.4, 300, 12, 1, true),
      new THREE.MeshBasicMaterial({ color: '#ffd27a', transparent: true, opacity: 0.22, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide })
    );
    beam.position.y = 160;
    beam.visible = false;
    G.add(beam);
    const light = new THREE.PointLight('#5ee6ff', 30, 30, 2);
    light.position.y = 10;
    G.add(light);
    shadow(G);
    beam.castShadow = false;
    let was = false;
    let pop = 0;
    G.sync = (p, t, dt, y) => {
      G.position.set(p.x, y, p.z);
      crystal.rotation.y += dt * (p.lit ? 2.5 : 0.8);
      crystal.position.y = 10 + Math.sin(t * 1.7 + p.id) * 0.4;
      if (p.lit && !was) pop = 1;
      was = p.lit;
      pop = Math.max(0, pop - dt * 1.5);
      const c = p.lit ? '#ffc65a' : '#5ee6ff';
      crystalMat.emissive.set(c);
      rune.emissive.set(c);
      crystalMat.emissiveIntensity = p.lit ? 3 + pop * 6 : 1.5 + Math.sin(t * 3) * 0.4;
      light.color.set(c);
      light.intensity = p.lit ? 60 + pop * 200 : 25;
      beam.visible = p.lit;
      beam.material.opacity = 0.18 + pop * 0.5 + Math.sin(t * 4) * 0.03;
      const s = 1 + pop * 1.5;
      crystal.scale.set(0.8 * s, 1.4 * s, 0.8 * s);
    };
    return G;
  }

  TO.Models = { craft, foe, post, EL, FOE_GLOW };
})(typeof window !== 'undefined' ? window : globalThis);
