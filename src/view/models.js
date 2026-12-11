/* Tumult: Overland — the models: the craft, the foes and the signal posts, built from simple solids.

     TO.Models.craft(el, kind)  a THREE.Group with .wheels, .flames, .sync(c, dt); kind: buggy, hauler, skimmer, strider
     TO.Models.foe(type)        a THREE.Group with .sync(f, t, dt)
     TO.Models.post()           a THREE.Group with .sync(p, t)

   The craft is drawn to the sim's own measures (body 2 × 0.9 × 4 m, wheels where the sim puts them).
   The foes are deliberately aphysical: dark carapace, burning eyes, bodies that float or scuttle. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const THREE = g.THREE;
  const EL = {
    M: "#e0533d",
    C: "#f2c14e",
    S: "#5ec8d8",
    T: "#b07cf0",
    O: "#eef3f8",
  };
  const FOE_GLOW = {
    biter: "#ff7a24",
    stinger: "#ff3ddc",
    brute: "#ff2a3a",
    nest: "#c8ff3a",
    leaper: "#7dff6a",
    shellback: "#ff9a3a",
    maw: "#ffd23a",
    crown: "#7af0ff",
    coil: "#b6ff5a",
    lancer: "#ff4a6a",
    burrower: "#c9a27a",
    marauder: "#ff3a2a",
    juggernaut: "#ffb020",
    warlord: "#ff5a1a",
  };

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

  /* ── the craft: four vehicles, each drawn to its sim measures ── */
  function craft(el, kind, coat) {
    kind = kind || "buggy";
    const spec = Object.assign(
      {},
      TO.Craft.SPEC,
      TO.Craft.VEHICLES[kind] || {},
    );
    const accent = new THREE.Color(coat || EL[el] || EL.C);
    const G = new THREE.Group();
    const body = new THREE.Group();
    G.add(body);
    // no environment map to reflect, so the metals are kept low or they read as black
    const hull = std({
      color: new THREE.Color("#566079").lerp(accent, 0.22),
      metalness: 0.22,
      roughness: 0.4,
    });
    const armour = std({ color: "#767c8c", metalness: 0.2, roughness: 0.5 });
    const paint = std({ color: accent, metalness: 0.15, roughness: 0.38 });
    const dark = std({ color: "#14161d", metalness: 0.3, roughness: 0.6 });
    const glass = std({
      color: "#0b1a24",
      metalness: 0.9,
      roughness: 0.08,
      emissive: accent,
      emissiveIntensity: 0.35,
    });
    const glow = std({
      color: "#ffffff",
      emissive: accent,
      emissiveIntensity: 2.2,
    });
    const lamp = std({
      color: "#ffffff",
      emissive: "#fff4d8",
      emissiveIntensity: 3,
    });
    const tail = std({
      color: "#ffffff",
      emissive: "#ff2a2a",
      emissiveIntensity: 2,
    });
    const add = (geo, mat, x, y, z, rx, ry, rz) => {
      const m = new THREE.Mesh(geo, mat);
      m.position.set(x || 0, y || 0, z || 0);
      m.rotation.set(rx || 0, ry || 0, rz || 0);
      body.add(m);
      return m;
    };
    const profile = (pts, width, mat, bevel) => {
      const sh = new THREE.Shape();
      sh.moveTo(pts[0][0], pts[0][1]);
      pts.slice(1).forEach((p) => sh.lineTo(p[0], p[1]));
      const ex = new THREE.ExtrudeGeometry(sh, {
        depth: width,
        bevelEnabled: true,
        bevelSize: bevel || 0.08,
        bevelThickness: bevel || 0.08,
        bevelSegments: 2,
      });
      ex.rotateY(-Math.PI / 2);
      ex.translate(width / 2, 0, 0);
      return add(ex, mat);
    };
    const bar = (x0, y0, z0, x1, y1, z1, r, mat) => {
      const a = new THREE.Vector3(x0, y0, z0);
      const b = new THREE.Vector3(x1, y1, z1);
      const m = new THREE.Mesh(
        new THREE.CylinderGeometry(r || 0.045, r || 0.045, a.distanceTo(b), 6),
        mat || dark,
      );
      m.position.copy(a).add(b).multiplyScalar(0.5);
      m.quaternion.setFromUnitVectors(
        new THREE.Vector3(0, 1, 0),
        b.clone().sub(a).normalize(),
      );
      body.add(m);
      return m;
    };
    const flames = [];
    const thruster = (x, y, z, r, len) => {
      const pod = add(
        new THREE.CylinderGeometry(r, r * 1.2, 0.6, 10),
        dark,
        x,
        y,
        z + 0.2,
        Math.PI / 2,
      );
      const ring = add(
        new THREE.CircleGeometry(r * 0.8, 12),
        glow,
        x,
        y,
        z - 0.11,
        0,
        Math.PI,
      );
      const fl = new THREE.Mesh(
        new THREE.ConeGeometry(r * 0.85, len, 10, 1, true),
        new THREE.MeshBasicMaterial({
          color: accent.clone().lerp(new THREE.Color("#ffffff"), 0.4),
          transparent: true,
          opacity: 0.85,
          blending: THREE.AdditiveBlending,
          depthWrite: false,
        }),
      );
      fl.rotation.x = -Math.PI / 2;
      fl.position.set(x, y, z - 0.1 - len / 2);
      fl.visible = false;
      body.add(fl);
      flames.push(fl);
      return [pod, ring];
    };
    const lamps = (x, y, z, w, h) => {
      for (const s of [-1, 1])
        add(
          new THREE.BoxGeometry(w || 0.32, h || 0.09, 0.05),
          lamp,
          s * x,
          y,
          z,
        );
    };
    const tails = (x, y, z) => {
      for (const s of [-1, 1])
        add(new THREE.BoxGeometry(0.35, 0.08, 0.05), tail, s * x, y, z);
    };

    if (kind === "hauler") {
      // an armoured six-wheeler with a ram plough
      profile(
        [
          [-2.55, -0.25],
          [2.2, -0.25],
          [2.55, 0.15],
          [2.2, 0.55],
          [0.9, 0.75],
          [0.4, 1.2],
          [-1.0, 1.25],
          [-1.6, 0.8],
          [-2.55, 0.75],
        ],
        2.3,
        armour,
        0.1,
      );
      add(new THREE.BoxGeometry(2.0, 0.06, 1.2), paint, 0, 1.3, -0.3);
      add(new THREE.BoxGeometry(1.4, 0.4, 0.05), glass, 0, 0.98, 0.66, -0.5);
      // the plough: an angled blade with a glowing edge
      const blade = add(
        new THREE.BoxGeometry(2.7, 0.9, 0.18),
        hull,
        0,
        0.15,
        2.75,
        -0.35,
      );
      add(new THREE.BoxGeometry(2.7, 0.08, 0.08), glow, 0, -0.27, 2.86);
      for (const s of [-1, 1])
        bar(s * 0.9, 0.0, 2.2, s * 0.9, 0.2, 2.65, 0.07, hull);
      // side skirts and rivets of light
      for (const s of [-1, 1]) {
        add(new THREE.BoxGeometry(0.1, 0.5, 3.8), armour, s * 1.33, 0.25, 0);
        for (let i = 0; i < 4; i++)
          add(
            new THREE.BoxGeometry(0.04, 0.08, 0.3),
            glow,
            s * 1.39,
            0.32,
            -1.2 + i * 0.8,
          );
      }
      add(
        new THREE.CylinderGeometry(0.03, 0.03, 1.6, 5),
        dark,
        -0.8,
        2.0,
        -1.2,
      );
      thruster(0.7, 0.4, -2.65, 0.26, 2);
      thruster(-0.7, 0.4, -2.65, 0.26, 2);
      lamps(0.75, 0.62, 2.27, 0.4, 0.12);
      tails(0.85, 0.55, -2.6);
      blade.castShadow = true;
    } else if (kind === "skimmer") {
      // a manta-shaped hover skimmer: swept wings, a long canopy, glowing pads where wheels would be
      const sh = new THREE.Shape();
      sh.moveTo(0, 2.3);
      sh.lineTo(0.55, 0.9);
      sh.lineTo(1.35, -0.6);
      sh.lineTo(1.2, -1.6);
      sh.lineTo(0.5, -1.25);
      sh.lineTo(0, -1.9);
      sh.lineTo(-0.5, -1.25);
      sh.lineTo(-1.2, -1.6);
      sh.lineTo(-1.35, -0.6);
      sh.lineTo(-0.55, 0.9);
      sh.lineTo(0, 2.3);
      const g = new THREE.ExtrudeGeometry(sh, {
        depth: 0.28,
        bevelEnabled: true,
        bevelSize: 0.1,
        bevelThickness: 0.12,
        bevelSegments: 3,
      });
      g.rotateX(Math.PI / 2);
      g.translate(0, 0.25, 0);
      add(g, hull);
      // accent stripes along the wings
      for (const s of [-1, 1])
        add(
          new THREE.BoxGeometry(0.08, 0.04, 1.8),
          glow,
          s * 0.9,
          0.29,
          -0.6,
          0,
          s * -0.55,
        );
      const can = add(
        new THREE.SphereGeometry(0.42, 12, 8, 0, Math.PI * 2, 0, Math.PI / 2),
        glass,
        0,
        0.27,
        0.35,
      );
      can.scale.set(1, 0.85, 2.3);
      // tail fins
      for (const s of [-1, 1])
        add(
          new THREE.BoxGeometry(0.05, 0.6, 0.7),
          paint,
          s * 0.45,
          0.6,
          -1.4,
          0,
          0,
          s * 0.25,
        );
      thruster(0, 0.15, -1.95, 0.22, 2.4);
      lamps(0.25, 0.2, 2.1, 0.18, 0.06);
      tails(0.95, 0.18, -1.55);
    } else if (kind === "strider") {
      // a monster truck: a high cab on long struts, a roll bar of lights, a bull bar
      const lift = 0.55;
      profile(
        [
          [-2.1, -0.2 + lift],
          [2.0, -0.2 + lift],
          [2.15, 0.2 + lift],
          [1.1, 0.45 + lift],
          [0.6, 1.05 + lift],
          [-0.6, 1.1 + lift],
          [-0.9, 0.5 + lift],
          [-2.1, 0.5 + lift],
        ],
        1.9,
        paint,
        0.09,
      );
      add(
        new THREE.BoxGeometry(1.5, 0.45, 0.05),
        glass,
        0,
        1.25 + lift - 0.25,
        0.85,
        -0.55,
      );
      add(
        new THREE.BoxGeometry(1.7, 0.45, 0.05),
        glass,
        0,
        1.25 + lift - 0.25,
        -0.1,
        0,
        0,
        0,
      );
      add(new THREE.BoxGeometry(2.2, 0.18, 4.4), dark, 0, lift - 0.3, 0);
      // roll bar and lights
      bar(-0.8, 1.1 + lift, -0.3, -0.8, 1.6 + lift, -0.3, 0.06);
      bar(0.8, 1.1 + lift, -0.3, 0.8, 1.6 + lift, -0.3, 0.06);
      bar(-0.8, 1.6 + lift, -0.3, 0.8, 1.6 + lift, -0.3, 0.06);
      for (let i = 0; i < 4; i++)
        add(
          new THREE.BoxGeometry(0.22, 0.16, 0.1),
          lamp,
          -0.45 + i * 0.3,
          1.6 + lift,
          -0.22,
        );
      // bull bar
      bar(-0.9, 0.0 + lift, 2.25, 0.9, 0.0 + lift, 2.25, 0.07);
      bar(-0.9, 0.35 + lift, 2.2, 0.9, 0.35 + lift, 2.2, 0.07);
      thruster(0.5, lift, -2.25, 0.2, 1.8);
      thruster(-0.5, lift, -2.25, 0.2, 1.8);
      lamps(0.65, 0.12 + lift, 2.17);
      tails(0.7, 0.3 + lift, -2.2);
    } else {
      // the buggy
      profile(
        [
          [-2.0, -0.2],
          [2.05, -0.2],
          [2.1, 0.05],
          [1.2, 0.32],
          [0.35, 0.42],
          [-1.6, 0.46],
          [-2.0, 0.3],
        ],
        1.7,
        hull,
      );
      add(new THREE.BoxGeometry(0.5, 0.05, 3.4), paint, 0, 0.47, -0.1, 0.03);
      const can = add(
        new THREE.SphereGeometry(0.62, 10, 6, 0, Math.PI * 2, 0, Math.PI / 2),
        glass,
        0,
        0.42,
        0.05,
      );
      can.scale.set(1.05, 0.75, 1.6);
      bar(-0.7, 0.45, -0.9, -0.55, 1.05, -0.5);
      bar(0.7, 0.45, -0.9, 0.55, 1.05, -0.5);
      bar(-0.55, 1.05, -0.5, 0.55, 1.05, -0.5);
      bar(-0.55, 1.05, -0.5, -0.65, 0.42, 0.9);
      bar(0.55, 1.05, -0.5, 0.65, 0.42, 0.9);
      add(new THREE.BoxGeometry(2.1, 0.06, 0.45), paint, 0, 1.0, -1.85);
      for (const s of [-1, 1])
        add(
          new THREE.BoxGeometry(0.06, 0.55, 0.25),
          dark,
          s * 0.75,
          0.72,
          -1.8,
        );
      thruster(0.55, 0.15, -2.25, 0.2, 1.6);
      thruster(-0.55, 0.15, -2.25, 0.2, 1.6);
      lamps(0.58, 0.12, 2.1);
      tails(0.6, 0.32, -2.06);
      if (kind === "glider") {
        // folding wings along the flanks: tucked on the ground, spread wide in a glide
        const wingGeo = new THREE.BufferGeometry();
        wingGeo.setAttribute(
          "position",
          new THREE.Float32BufferAttribute(
            [0, 0, 1.0, 0, 0, -1.4, 3.4, 0, -1.2, 0, 0, 1.0, 3.4, 0, -1.2, 0, 0, -1.4],
            3,
          ),
        );
        wingGeo.computeVertexNormals();
        const wingMat = new THREE.MeshStandardMaterial({
          color: accent,
          emissive: accent,
          emissiveIntensity: 0.6,
          side: THREE.DoubleSide,
          transparent: true,
          opacity: 0.85,
        });
        G.wings = [-1, 1].map((sd) => {
          const w = new THREE.Mesh(wingGeo, wingMat);
          w.position.set(sd * 0.75, 0.55, -0.2);
          w.scale.x = sd;
          body.add(w);
          return w;
        });
        G.wingOpen = 0;
      }
    }

    // wheels (or, on the skimmer, hover pads)
    const R = spec.radius;
    const wide = kind === "strider" ? 0.62 : kind === "hauler" ? 0.5 : 0.36;
    const tyreGeo = new THREE.CylinderGeometry(R, R, wide, 18);
    tyreGeo.rotateZ(Math.PI / 2);
    const tyreMat = std({ color: "#191a1f", roughness: 0.9 });
    const hubGeo = new THREE.CylinderGeometry(
      R * 0.52,
      R * 0.52,
      wide + 0.02,
      6,
    );
    hubGeo.rotateZ(Math.PI / 2);
    const rimGeo = new THREE.TorusGeometry(R * 0.72, 0.025 + R * 0.02, 4, 18);
    rimGeo.rotateY(Math.PI / 2);
    const knobGeo = new THREE.BoxGeometry(wide * 1.02, 0.1, 0.16);
    const wheels = [];
    const mkWheel = (wd) => {
      const steerer = new THREE.Group();
      steerer.position.set(wd[0], wd[1], wd[2]);
      const spinner = new THREE.Group();
      steerer.add(spinner);
      if (spec.hover) {
        // a hover pad: a disc and a cone of light toward the ground
        const pad = new THREE.Mesh(
          new THREE.CylinderGeometry(0.34, 0.42, 0.14, 14),
          hull,
        );
        steerer.add(pad);
        const glowDisc = new THREE.Mesh(
          new THREE.CircleGeometry(0.32, 16),
          glow,
        );
        glowDisc.rotation.x = Math.PI / 2;
        glowDisc.position.y = -0.08;
        steerer.add(glowDisc);
        const beam = new THREE.Mesh(
          new THREE.ConeGeometry(0.5, 1.0, 14, 1, true),
          new THREE.MeshBasicMaterial({
            color: accent,
            transparent: true,
            opacity: 0.25,
            blending: THREE.AdditiveBlending,
            depthWrite: false,
          }),
        );
        beam.position.y = -0.55;
        steerer.add(beam);
        steerer.userData.beam = beam;
      } else {
        spinner.add(new THREE.Mesh(tyreGeo, tyreMat));
        spinner.add(new THREE.Mesh(hubGeo, hull));
        const rim = new THREE.Mesh(rimGeo, glow);
        rim.position.x = Math.sign(wd[0]) * (wide / 2 + 0.01);
        spinner.add(rim);
        // tread knobs, so the spin reads
        const knobs = kind === "strider" ? 14 : 8;
        for (let i = 0; i < knobs; i++) {
          const k = new THREE.Mesh(knobGeo, tyreMat);
          const a = (i / knobs) * Math.PI * 2;
          k.position.set(0, Math.cos(a) * R, Math.sin(a) * R);
          k.rotation.x = -a;
          spinner.add(k);
        }
        const arm = new THREE.Mesh(
          new THREE.BoxGeometry(Math.abs(wd[0]) * 0.55, 0.07, 0.14),
          dark,
        );
        arm.position.x = -Math.sign(wd[0]) * Math.abs(wd[0]) * 0.27;
        steerer.add(arm);
      }
      G.add(steerer);
      return { steerer, spinner, wd };
    };
    spec.wheels.forEach((wd) => wheels.push(mkWheel(wd)));
    // the hauler's middle axle follows the other two
    const extra =
      kind === "hauler"
        ? [mkWheel([1.2, -0.3, 0, 0]), mkWheel([-1.2, -0.3, 0, 0])]
        : [];
    const under = new THREE.PointLight(
      accent,
      spec.hover ? 14 : 6,
      spec.hover ? 12 : 9,
      2,
    );
    under.position.set(0, -0.2, 0);
    G.add(under);
    shadow(G);
    flames.forEach((f) => (f.castShadow = false));
    wheels
      .concat(extra)
      .forEach(
        (w) =>
          w.steerer.userData.beam &&
          (w.steerer.userData.beam.castShadow = false),
      );

    const q = new THREE.Quaternion();
    let t = 0;
    G.flames = flames;
    G.wheels = wheels;
    G.squash = 0;
    G.sync = (c, dt) => {
      t += dt;
      // a landing squash that springs back
      G.squash *= Math.exp(-dt * 9);
      body.scale.set(1 + G.squash * 0.5, 1 - G.squash, 1 + G.squash * 0.5);
      if (G.wings) {
        G.wingOpen += ((c.glide > 0 ? 1 : 0) - G.wingOpen) * Math.min(1, dt * 8);
        G.wings.forEach((w) => {
          w.scale.z = 0.25 + 0.75 * G.wingOpen;
          w.scale.x = Math.sign(w.scale.x) * (0.15 + 0.85 * G.wingOpen);
          w.rotation.z = Math.sign(w.scale.x) * (1 - G.wingOpen) * 1.1;
        });
      }
      G.position.set(c.p[0], c.p[1], c.p[2]);
      q.set(c.q[0], c.q[1], c.q[2], c.q[3]);
      G.quaternion.copy(q);
      wheels.forEach((w, i) => {
        const wh = c.wheels[i];
        w.steerer.position.y = w.wd[1] - (spec.rest - (wh.comp || 0));
        w.steerer.rotation.y = w.wd[3] ? c.steer : 0;
        w.spinner.rotation.x = wh.spin || 0;
        const beam = w.steerer.userData.beam;
        if (beam) {
          beam.material.opacity = wh.contact
            ? 0.18 + Math.random() * 0.12
            : 0.06;
          w.steerer.rotation.z = Math.sin(t * 9 + i) * 0.05;
        }
      });
      extra.forEach((w, i) => {
        const a = c.wheels[i];
        const b = c.wheels[i + 2];
        w.steerer.position.y =
          w.wd[1] - (spec.rest - ((a.comp || 0) + (b.comp || 0)) / 2);
        w.spinner.rotation.x = ((a.spin || 0) + (b.spin || 0)) / 2;
      });
      const boosting = c.boost > 0;
      flames.forEach((f) => {
        f.visible = boosting;
        if (boosting) f.scale.set(1, 0.8 + Math.random() * 0.5, 1);
      });
      // a skimmer banks into its turns
      if (spec.hover) body.rotation.z = -c.steer * 0.5;
    };
    return G;
  }

  let GLOW = null;
  function glowTex() {
    if (GLOW) return GLOW;
    const c = document.createElement("canvas");
    c.width = c.height = 64;
    const x = c.getContext("2d");
    const gr = x.createRadialGradient(32, 32, 0, 32, 32, 32);
    gr.addColorStop(0, "rgba(255,255,255,1)");
    gr.addColorStop(0.25, "rgba(255,255,255,0.6)");
    gr.addColorStop(1, "rgba(255,255,255,0)");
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
  function foe(kind) {
    // a lancer is built on the leaper, a burrower on the biter; each keeps its own colour
    const type = { lancer: "leaper", burrower: "biter" }[kind] || kind;
    const G = new THREE.Group();
    const body = new THREE.Group();
    G.add(body);
    const col = new THREE.Color(FOE_GLOW[kind] || "#ff7a24");
    const shell = std({
      color: "#17121e",
      metalness: 0.35,
      roughness: 0.38,
      emissive: "#000000",
    });
    const glow = std({ color: "#ffffff", emissive: col, emissiveIntensity: 3 });
    const vein = std({
      color: "#2a1020",
      emissive: col,
      emissiveIntensity: 1.1,
      roughness: 0.5,
    });
    const legs = [];
    if (type === "biter" || type === "leaper") {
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
        const leg = new THREE.Mesh(
          new THREE.CylinderGeometry(0.05, 0.03, 1.4, 5),
          shell,
        );
        leg.geometry.translate(0, -0.7, 0);
        leg.position.set(s * 0.7, 0.85, (k - 1) * 0.6);
        leg.rotation.z = s * 0.9;
        body.add(leg);
        legs.push({ leg, s, k });
      }
    } else if (type === "stinger" || type === "crown") {
      const b = new THREE.Mesh(new THREE.OctahedronGeometry(0.9, 1), shell);
      b.scale.set(0.9, 0.7, 1.4);
      body.add(b);
      // a segmented tail curled over the back, burning at its tip
      let prev = new THREE.Vector3(0, 0.1, -1.0);
      for (let i = 0; i < 6; i++) {
        const a = (i / 5) * Math.PI * 0.95;
        const p = new THREE.Vector3(
          0,
          0.1 + Math.sin(a) * 1.5,
          -1.0 - Math.sin(a * 0.5) * 0.8 + (1 - Math.cos(a)) * 0.7,
        );
        const seg = new THREE.Mesh(
          new THREE.SphereGeometry(0.34 - i * 0.04, 8, 6),
          i === 5 ? glow : shell,
        );
        seg.position.copy(p);
        body.add(seg);
        prev = p;
      }
      const tip = new THREE.Mesh(new THREE.ConeGeometry(0.14, 0.7, 6), glow);
      tip.position.copy(prev).add(new THREE.Vector3(0, -0.2, 0.35));
      tip.rotation.x = 2.2;
      body.add(tip);
      // flickering wings
      const wingMat = new THREE.MeshBasicMaterial({
        color: col,
        transparent: true,
        opacity: 0.28,
        side: THREE.DoubleSide,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      });
      for (const s of [-1, 1]) {
        const w = new THREE.Mesh(new THREE.PlaneGeometry(1.8, 0.7), wingMat);
        w.geometry.translate(0.9, 0, 0);
        w.position.set(s * 0.4, 0.45, -0.2);
        w.rotation.y = s > 0 ? 0 : Math.PI;
        body.add(w);
        legs.push({ wing: w, s });
      }
      eyes(body, glow, 2, 0.5, 0.25, 1.15, 0.12);
      if (type === "crown") {
        // a crown of lightning-blue spikes, and a halo it flies under
        for (let i = 0; i < 6; i++) {
          const a = (i / 6) * Math.PI * 2;
          const sp = new THREE.Mesh(new THREE.ConeGeometry(0.12, 0.9, 5), glow);
          sp.position.set(Math.cos(a) * 0.55, 0.95, 0.3 + Math.sin(a) * 0.45);
          body.add(sp);
        }
        const halo = new THREE.Mesh(
          new THREE.TorusGeometry(1.6, 0.05, 6, 40),
          glow,
        );
        halo.rotation.x = Math.PI / 2;
        halo.position.y = 0.2;
        body.add(halo);
        body.scale.setScalar(3.2);
      }
    } else if (type === "brute" || type === "shellback" || type === "maw") {
      const b = new THREE.Mesh(new THREE.DodecahedronGeometry(1.6, 0), shell);
      b.scale.set(1.25, 1.0, 1.15);
      b.position.y = 2.0;
      body.add(b);
      const head = new THREE.Mesh(
        new THREE.DodecahedronGeometry(0.75, 0),
        shell,
      );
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
        const arm = new THREE.Mesh(
          new THREE.CylinderGeometry(0.35, 0.55, 2.2, 6),
          shell,
        );
        arm.geometry.translate(0, -1.1, 0);
        arm.position.set(s * 1.6, 2.6, 0.8);
        arm.rotation.x = 0.35;
        body.add(arm);
        legs.push({ arm, s });
      }
      eyes(body, glow, 2, 0.6, 2.05, 2.35, 0.13);
      if (type === "shellback") {
        // a low, ribbed dome of armour over the back
        const dome = new THREE.Mesh(
          new THREE.SphereGeometry(2.3, 14, 8, 0, Math.PI * 2, 0, Math.PI / 2),
          std({ color: "#3a2b22", metalness: 0.6, roughness: 0.3 }),
        );
        dome.scale.set(1.05, 0.75, 1.2);
        dome.position.y = 1.7;
        body.add(dome);
        for (let i = 0; i < 4; i++) {
          const rib = new THREE.Mesh(
            new THREE.TorusGeometry(2.0 - i * 0.35, 0.07, 6, 24, Math.PI),
            glow,
          );
          rib.position.y = 1.75;
          rib.rotation.y = Math.PI / 2;
          rib.scale.set(1, 0.75 + i * 0.05, 1.2);
          body.add(rib);
        }
      }
      if (type === "maw") {
        // the boss: a brute grown huge, with a burning crown and a jaw that glows from within
        for (let i = 0; i < 7; i++) {
          const a = (i / 7) * Math.PI * 2;
          const sp = new THREE.Mesh(new THREE.ConeGeometry(0.3, 2.2, 5), glow);
          sp.position.set(Math.cos(a) * 1.2, 3.9, Math.sin(a) * 1.0);
          sp.rotation.set(Math.sin(a) * 0.5, 0, -Math.cos(a) * 0.5);
          body.add(sp);
        }
        // an open maw: a burning ring of teeth about a dark throat
        const jaw = new THREE.Mesh(
          new THREE.TorusGeometry(0.55, 0.12, 8, 20),
          glow,
        );
        jaw.position.set(0, 1.45, 2.35);
        body.add(jaw);
        const throat = new THREE.Mesh(
          new THREE.CircleGeometry(0.5, 16),
          new THREE.MeshBasicMaterial({ color: "#120008" }),
        );
        throat.position.set(0, 1.45, 2.34);
        body.add(throat);
        for (let i = 0; i < 8; i++) {
          const a = (i / 8) * Math.PI * 2;
          const tooth = new THREE.Mesh(
            new THREE.ConeGeometry(0.08, 0.32, 4),
            glow,
          );
          tooth.position.set(
            Math.cos(a) * 0.45,
            1.45 + Math.sin(a) * 0.45,
            2.4,
          );
          tooth.rotation.z = a + Math.PI / 2;
          body.add(tooth);
        }
        body.scale.setScalar(2.6);
      }
    } else if (type === "coil") {
      // the Coil: a horned head, and a long body of plated rings that follows the road the head took
      const head = new THREE.Mesh(new THREE.IcosahedronGeometry(1.6, 1), shell);
      head.scale.set(1.0, 0.7, 1.6);
      head.position.y = 1.6;
      body.add(head);
      for (const sd of [-1, 1]) {
        const horn = new THREE.Mesh(new THREE.ConeGeometry(0.28, 2.2, 5), glow);
        horn.position.set(sd * 0.8, 2.6, -0.6);
        horn.rotation.set(-0.9, 0, sd * 0.4);
        body.add(horn);
        const jaw = new THREE.Mesh(new THREE.ConeGeometry(0.22, 1.4, 5), shell);
        jaw.rotation.x = Math.PI / 2;
        jaw.rotation.z = sd * 0.3;
        jaw.position.set(sd * 0.55, 1.2, 2.5);
        body.add(jaw);
      }
      eyes(body, glow, 4, 0.9, 2.0, 1.9, 0.16);
      const segGeo = new THREE.IcosahedronGeometry(1.3, 1);
      const finGeo = new THREE.ConeGeometry(0.25, 1.1, 4);
      G.segs = [];
      for (let i = 0; i < 12; i++) {
        const sg = new THREE.Group();
        const k = 1 - i / 14;
        const ball = new THREE.Mesh(segGeo, i % 2 ? shell : vein);
        ball.scale.set(k, k * 0.8, k);
        ball.position.y = 1.3 * k;
        sg.add(ball);
        const fin = new THREE.Mesh(finGeo, glow);
        fin.position.y = 2.3 * k;
        fin.scale.setScalar(k);
        sg.add(fin);
        G.add(sg);
        G.segs.push(sg);
      }
      G.trail = [];
      body.scale.setScalar(1.8);
      G.segs.forEach((sg) => sg.scale.setScalar(1.8));
    } else if (type !== "marauder" && type !== "juggernaut" && type !== "warlord") {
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
    // a Marauder: a low spiked rig on four big wheels, a gun on the roof and red lamps
    if (type === "marauder") {
      const chassis = new THREE.Mesh(new THREE.BoxGeometry(2.2, 0.7, 3.8), shell);
      chassis.position.y = 1.0;
      body.add(chassis);
      const cab = new THREE.Mesh(new THREE.BoxGeometry(1.6, 0.6, 1.5), shell);
      cab.position.set(0, 1.6, -0.3);
      body.add(cab);
      const slit = new THREE.Mesh(new THREE.BoxGeometry(1.4, 0.12, 0.05), glow);
      slit.position.set(0, 1.7, 0.46);
      body.add(slit);
      const ram = new THREE.Mesh(new THREE.BoxGeometry(2.6, 0.5, 0.3), vein);
      ram.position.set(0, 0.8, 2.0);
      body.add(ram);
      for (const x of [-0.9, -0.3, 0.3, 0.9]) {
        const spike = new THREE.Mesh(new THREE.ConeGeometry(0.12, 0.7, 4), shell);
        spike.rotation.x = Math.PI / 2;
        spike.position.set(x, 0.8, 2.45);
        body.add(spike);
      }
      for (const s of [-1, 1]) {
        const lamp = new THREE.Mesh(new THREE.SphereGeometry(0.16, 6, 4), glow);
        lamp.position.set(s * 0.8, 1.15, 1.92);
        body.add(lamp);
        const fin = new THREE.Mesh(new THREE.BoxGeometry(0.08, 0.8, 1.2), vein);
        fin.position.set(s * 0.7, 2.2, -1.3);
        fin.rotation.x = -0.4;
        body.add(fin);
      }
      const gunM = new THREE.Group();
      const barrel = new THREE.Mesh(new THREE.CylinderGeometry(0.1, 0.1, 1.6, 6), vein);
      barrel.rotation.x = Math.PI / 2;
      barrel.position.z = 0.6;
      gunM.add(barrel, new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.35, 0.6), shell));
      gunM.position.set(0, 2.05, 0.1);
      body.add(gunM);
      const tyre = std({ color: "#0c0b10", roughness: 0.9 });
      for (const sx of [-1, 1])
        for (const sz of [-1, 1]) {
          const w = new THREE.Mesh(new THREE.CylinderGeometry(0.6, 0.6, 0.5, 10), tyre);
          w.rotation.z = Math.PI / 2;
          w.position.set(sx * 1.25, 0.6, sz * 1.3);
          body.add(w);
          legs.push({ wheel: w });
        }
    }
    // a Juggernaut: a wide, tall armoured rig on six wheels behind a great plough blade (the Warlord is one
    // twice the size, with a gun tower and banners)
    if (type === "juggernaut" || type === "warlord") {
      // big flat plates catch the sky as grey under a metal finish: soot-dark iron instead
      shell.metalness = 0.12;
      shell.roughness = 0.75;
      shell.color.set("#0f0b11");
      const hull = new THREE.Mesh(new THREE.BoxGeometry(3.4, 1.6, 5.2), shell);
      for (const s of [-1, 1]) {
        const strip = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.14, 4.6), vein);
        strip.position.set(s * 1.72, 2.1, 0);
        body.add(strip);
      }
      hull.position.y = 1.7;
      body.add(hull);
      const cab = new THREE.Mesh(new THREE.BoxGeometry(2.4, 1.1, 1.8), shell);
      cab.position.set(0, 3.0, 0.6);
      body.add(cab);
      const slit = new THREE.Mesh(new THREE.BoxGeometry(2.0, 0.14, 0.05), glow);
      slit.position.set(0, 3.1, 1.52);
      body.add(slit);
      // the plough: angled plates in a wedge, edged with light
      for (const s of [-1, 1]) {
        const plate = new THREE.Mesh(new THREE.BoxGeometry(2.4, 1.8, 0.25), shell);
        plate.position.set(s * 1.0, 1.3, 3.2);
        plate.rotation.y = -s * 0.5;
        plate.rotation.x = -0.25;
        body.add(plate);
        const edge = new THREE.Mesh(new THREE.BoxGeometry(2.4, 0.12, 0.3), vein);
        edge.position.set(s * 1.0, 0.45, 3.35);
        edge.rotation.y = -s * 0.5;
        body.add(edge);
        const stack = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.25, 1.6, 6), shell);
        stack.position.set(s * 1.2, 3.3, -1.8);
        body.add(stack);
        const ember = new THREE.Mesh(new THREE.SphereGeometry(0.18, 6, 4), glow);
        ember.position.set(s * 1.2, 4.15, -1.8);
        body.add(ember);
      }
      const tyre = std({ color: "#0c0b10", roughness: 0.9 });
      for (const sx of [-1, 1])
        for (const sz of [-1.7, 0, 1.7]) {
          const w = new THREE.Mesh(new THREE.CylinderGeometry(0.85, 0.85, 0.7, 12), tyre);
          w.rotation.z = Math.PI / 2;
          w.position.set(sx * 1.9, 0.85, sz);
          body.add(w);
          legs.push({ wheel: w });
        }
      if (type === "warlord") {
        const tower = new THREE.Mesh(new THREE.CylinderGeometry(0.9, 1.1, 1.4, 8), shell);
        tower.position.set(0, 4.2, -0.8);
        body.add(tower);
        for (const s of [-1, 1]) {
          const gun = new THREE.Mesh(new THREE.CylinderGeometry(0.16, 0.2, 2.6, 6), vein);
          gun.rotation.x = Math.PI / 2;
          gun.position.set(s * 0.45, 4.4, 0.6);
          body.add(gun);
          const pole = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, 3, 4), shell);
          pole.position.set(s * 1.5, 4.6, -2.4);
          body.add(pole);
          const flag = new THREE.Mesh(
            new THREE.PlaneGeometry(1.2, 0.8),
            std({ color: "#3a0c08", emissive: col, emissiveIntensity: 0.9, side: THREE.DoubleSide }),
          );
          flag.position.set(s * 1.5 + 0.6 * s, 5.6, -2.4);
          flag.rotation.y = Math.PI / 2;
          body.add(flag);
        }
        for (let k = 0; k < 6; k++) {
          const spike = new THREE.Mesh(new THREE.ConeGeometry(0.15, 0.9, 4), shell);
          spike.rotation.z = Math.PI / 2;
          spike.position.set(k % 2 ? 1.75 : -1.75, 2.2, -1.8 + Math.floor(k / 2) * 1.6);
          if (k % 2 === 0) spike.rotation.z = -Math.PI / 2;
          body.add(spike);
        }
        body.scale.setScalar(1.9);
      }
    }
    // the Lancer: a long glowing lance horn and swept fins, read at a glance
    if (kind === "lancer") {
      const lance = new THREE.Mesh(new THREE.ConeGeometry(0.14, 2.6, 6), glow);
      lance.rotation.x = Math.PI / 2;
      lance.position.set(0, 0.95, 2.6);
      body.add(lance);
      for (const s of [-1, 1]) {
        const fin = new THREE.Mesh(new THREE.ConeGeometry(0.22, 1.5, 3), vein);
        fin.rotation.set(-1.1, 0, s * 0.9);
        fin.position.set(s * 0.75, 1.15, -0.5);
        body.add(fin);
      }
    }
    // the Burrower: a ringed drill snout and wide digging claws
    if (kind === "burrower") {
      const drill = new THREE.Mesh(new THREE.ConeGeometry(0.55, 1.4, 8), vein);
      drill.rotation.x = Math.PI / 2;
      drill.position.set(0, 0.75, 2.0);
      body.add(drill);
      for (let i = 0; i < 3; i++) {
        const ring = new THREE.Mesh(new THREE.TorusGeometry(0.42 - i * 0.12, 0.05, 5, 12), glow);
        ring.position.set(0, 0.75, 1.6 + i * 0.4);
        body.add(ring);
      }
      for (const s of [-1, 1]) {
        const claw = new THREE.Mesh(new THREE.BoxGeometry(0.7, 0.12, 0.5), shell);
        claw.position.set(s * 1.05, 0.45, 1.0);
        claw.rotation.y = s * 0.5;
        body.add(claw);
      }
    }
    // held by Still: a violet crystal shell
    const held = new THREE.Mesh(
      new THREE.IcosahedronGeometry(
        type === "maw" || type === "crown" || type === "coil" || type === "warlord"
          ? 9
          : type === "brute" || type === "shellback"
            ? 3.4
            : type === "nest"
              ? 3.6
              : 2.0,
        0,
      ),
      new THREE.MeshBasicMaterial({
        color: EL.T,
        wireframe: true,
        transparent: true,
        opacity: 0.8,
      }),
    );
    held.position.y =
      type === "maw"
        ? 5
        : type === "crown"
          ? 1
          : type === "brute" || type === "shellback"
            ? 2
            : 1;
    held.visible = false;
    G.add(held);
    // a thin health bar that faces the camera
    const barBg = new THREE.Mesh(
      new THREE.PlaneGeometry(1.6, 0.14),
      new THREE.MeshBasicMaterial({
        color: "#000000",
        transparent: true,
        opacity: 0.5,
        depthWrite: false,
      }),
    );
    const barFg = new THREE.Mesh(
      new THREE.PlaneGeometry(1.6, 0.14),
      new THREE.MeshBasicMaterial({ color: col, depthWrite: false }),
    );
    barFg.geometry.translate(0.8, 0, 0);
    barFg.position.x = -0.8;
    barFg.position.z = 0.01;
    const bar = new THREE.Group();
    bar.add(barBg, barFg);
    bar.position.y =
      type === "warlord"
        ? 11
        : type === "juggernaut" || type === "marauder"
        ? (type === "juggernaut" ? 5.5 : 3.6)
        : type === "coil"
        ? 5
        : type === "maw"
        ? 11.5
        : type === "crown"
          ? 7
          : type === "brute" || type === "shellback"
            ? 4.6
            : type === "nest"
              ? 4.8
              : type === "stinger"
                ? 3.2
                : 2.3;
    if (type === "maw" || type === "crown" || type === "coil" || type === "warlord") bar.scale.set(4, 2, 1);
    bar.visible = false;
    G.add(bar);
    shadow(body);
    // a beacon above it, so a foe reads at a distance (scaled with distance in sync)
    const beacon = new THREE.Sprite(
      new THREE.SpriteMaterial({
        map: glowTex(),
        color: col,
        transparent: true,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      }),
    );
    beacon.position.y = bar.position.y - 0.2;
    G.add(beacon);

    const hover = type === "stinger" ? 2.6 : type === "crown" ? 0.6 : 0;
    let phase = Math.random() * 10;
    G.kind = type;
    G.bar = bar;
    G.sync = (f, t, dt, cam) => {
      const speed = Math.hypot(f.vx, f.vz);
      phase += dt * (2 + speed * 0.9);
      G.position.set(
        f.x,
        f.y + hover + (hover ? Math.sin(t * 2.3 + f.id) * 0.35 : 0),
        f.z,
      );
      G.rotation.y = f.yaw;
      if (G.segs) {
        // remember where the head has been; each ring sits a fixed distance back along that road
        const tr = G.trail;
        const last = tr[tr.length - 1];
        if (!last || Math.hypot(f.x - last[0], f.z - last[1]) > 0.6)
          tr.push([f.x, f.z, G.position.y]);
        if (tr.length > 120) tr.shift();
        const cy = Math.cos(-f.yaw);
        const sy = Math.sin(-f.yaw);
        let idx = tr.length - 1;
        let acc = 0;
        let px = f.x;
        let pz = f.z;
        G.segs.forEach((sg, i) => {
          const want = 4 * (i + 1);
          while (idx > 0 && acc < want) {
            const q = tr[idx - 1];
            acc += Math.hypot(q[0] - px, q[1] - pz);
            px = q[0];
            pz = q[1];
            idx--;
          }
          const wx = px - f.x;
          const wz = pz - f.z;
          // into the head's frame: undo its yaw
          sg.position.set(wx * cy + wz * sy, (tr[idx] ? tr[idx][2] : G.position.y) - G.position.y + Math.sin(t * 4 - i * 0.7) * 0.25, -wx * sy + wz * cy);
          if (acc < want) sg.position.set(0, -0.3 * i, -4 * (i + 1));
        });
      }
      // thrown: it tumbles end over end until it lands
      if (f.lob > 0) {
        G.tumble = (G.tumble || 0) + dt * 9;
        G.rotation.x = G.tumble;
      } else if (G.tumble) {
        G.tumble = 0;
        G.rotation.x = 0;
      }
      held.visible = !!f.still;
      if (f.still) held.rotation.y += dt * 0.6;
      const flash =
        Math.max(0, 1 - (t - (f.hitView || -9)) * 6) *
        (type === "maw" || type === "crown" || type === "coil" || type === "warlord" ? 0.18 : 0.6);
      if (f.rage) shell.emissive.setRGB(flash + 0.1 + 0.06 * Math.sin(t * 8), flash * 0.5, flash * 0.4);
      else shell.emissive.setRGB(flash, flash, flash);
      legs.forEach((L) => {
        if (L.leg)
          L.leg.rotation.x =
            Math.sin(phase * 2 + L.k * 2.1 + (L.s > 0 ? Math.PI : 0)) *
            0.5 *
            Math.min(1, speed / 3);
        if (L.wheel) L.wheel.rotation.x += speed * dt * 1.6;
        if (L.wing) L.wing.rotation.z = Math.sin(t * 40 + L.s) * 0.5 * L.s;
        if (L.arm)
          L.arm.rotation.x =
            0.35 +
            Math.sin(phase + (L.s > 0 ? Math.PI : 0)) *
              0.4 *
              Math.min(1, speed / 2);
        if (L.core) {
          L.core.rotation.y += dt;
          const s = 1 + Math.sin(t * 3) * 0.15;
          L.core.scale.set(s, s, s);
        }
      });
      if (type === "leaper") body.scale.set(0.8, 0.8, 1.1);
      if (type === "biter" || type === "leaper")
        body.position.y =
          Math.abs(Math.sin(phase * 2)) * 0.12 * Math.min(1, speed / 3);
      if (cam) {
        const d = cam.position.distanceTo(G.position);
        const s = TO.clamp(d / 30, 0.6, 7);
        beacon.scale.set(s, s, s);
        beacon.material.opacity = TO.clamp((d - 25) / 40, 0, 0.9);
      }
      bar.visible = f.hp < f.maxHp;
      if (bar.visible) {
        bar.children[1].scale.x = Math.max(0.001, f.hp / f.maxHp);
        if (cam)
          bar.quaternion.copy(G.quaternion).invert().multiply(cam.quaternion);
      }
    };
    return G;
  }

  /* ── a signal post: an obelisk with a turning crystal; lit, it sends a beam into the sky ── */
  function post() {
    const G = new THREE.Group();
    const stone = std({ color: "#8a7fa6", metalness: 0.15, roughness: 0.6 });
    const rune = std({
      color: "#1a2030",
      emissive: "#5ee6ff",
      emissiveIntensity: 1.2,
    });
    const crystalMat = std({
      color: "#ffffff",
      emissive: "#5ee6ff",
      emissiveIntensity: 1.5,
      metalness: 0.1,
      roughness: 0.2,
    });
    const base = new THREE.Mesh(
      new THREE.CylinderGeometry(1.6, 2.2, 1.2, 6),
      stone,
    );
    base.position.y = 0.6;
    G.add(base);
    const pillar = new THREE.Mesh(
      new THREE.CylinderGeometry(0.45, 0.9, 7, 6),
      stone,
    );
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
    const crystal = new THREE.Mesh(
      new THREE.OctahedronGeometry(1.0, 0),
      crystalMat,
    );
    crystal.scale.set(0.8, 1.4, 0.8);
    crystal.position.y = 10;
    G.add(crystal);
    const beam = new THREE.Mesh(
      new THREE.CylinderGeometry(0.7, 1.4, 300, 12, 1, true),
      new THREE.MeshBasicMaterial({
        color: "#ffd27a",
        transparent: true,
        opacity: 0.22,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
        side: THREE.DoubleSide,
      }),
    );
    beam.position.y = 160;
    beam.visible = false;
    G.add(beam);
    const light = new THREE.PointLight("#5ee6ff", 30, 30, 2);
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
      const c = p.lit ? "#ffc65a" : "#5ee6ff";
      crystalMat.emissive.set(c);
      rune.emissive.set(c);
      crystalMat.emissiveIntensity = p.lit
        ? 3 + pop * 6
        : 1.5 + Math.sin(t * 3) * 0.4;
      light.color.set(c);
      light.intensity = p.lit ? 60 + pop * 200 : 25;
      beam.visible = p.lit;
      beam.material.opacity = 0.18 + pop * 0.5 + Math.sin(t * 4) * 0.03;
      const s = 1 + pop * 1.5;
      crystal.scale.set(0.8 * s, 1.4 * s, 0.8 * s);
    };
    return G;
  }

  /** A cache of salvage: a crate under a turning ring of light; gone once taken. */
  function cache() {
    const G = new THREE.Group();
    const crate = new THREE.Mesh(
      new THREE.BoxGeometry(1.6, 1.2, 1.6),
      std({ color: "#6b5a44", metalness: 0.5, roughness: 0.45 }),
    );
    crate.position.y = 0.8;
    crate.castShadow = true;
    G.add(crate);
    const band = new THREE.Mesh(
      new THREE.BoxGeometry(1.7, 0.18, 1.7),
      std({ color: "#ffffff", emissive: "#ffc65a", emissiveIntensity: 2.5 }),
    );
    band.position.y = 0.9;
    G.add(band);
    const ring = new THREE.Mesh(
      new THREE.TorusGeometry(1.8, 0.06, 6, 32),
      new THREE.MeshBasicMaterial({
        color: "#ffd27a",
        transparent: true,
        opacity: 0.9,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      }),
    );
    ring.rotation.x = Math.PI / 2;
    ring.position.y = 2.4;
    G.add(ring);
    const beacon = new THREE.Sprite(
      new THREE.SpriteMaterial({
        map: glowTex(),
        color: "#ffc65a",
        transparent: true,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      }),
    );
    beacon.position.y = 3;
    G.add(beacon);
    G.sync = (p, t, dt, y) => {
      G.visible = !p.lit;
      G.position.set(p.x, y, p.z);
      crate.rotation.y += dt * 0.8;
      band.rotation.y = crate.rotation.y;
      ring.position.y = 2.4 + Math.sin(t * 2 + p.id) * 0.4;
      ring.rotation.z += dt * 1.5;
      beacon.scale.setScalar(5 + Math.sin(t * 3 + p.id) * 0.8);
    };
    return G;
  }

  /** A Fold rift: three rings of light turning on different axes about a dark heart. */
  function rift() {
    const g = new THREE.Group();
    const add = (r, w, col, tilt) => {
      const m = new THREE.Mesh(
        new THREE.TorusGeometry(r, w, 8, 48),
        new THREE.MeshBasicMaterial({
          color: col,
          transparent: true,
          opacity: 0.85,
          blending: THREE.AdditiveBlending,
          depthWrite: false,
        }),
      );
      m.rotation.x = tilt;
      g.add(m);
      return m;
    };
    const rings = [
      add(2.2, 0.08, EL.S, Math.PI / 2),
      add(1.6, 0.06, "#ffffff", 0.6),
      add(2.8, 0.05, EL.S, -0.9),
    ];
    const heart = new THREE.Mesh(
      new THREE.SphereGeometry(0.9, 16, 12),
      new THREE.MeshBasicMaterial({ color: "#05121a" }),
    );
    g.add(heart);
    const halo = new THREE.Sprite(
      new THREE.SpriteMaterial({
        map: glowTex(),
        color: EL.S,
        transparent: true,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      }),
    );
    halo.scale.setScalar(9);
    g.add(halo);
    g.spin = (dt, t) => {
      rings[0].rotation.z += dt * 2.4;
      rings[1].rotation.y += dt * 3.1;
      rings[2].rotation.y -= dt * 1.7;
      const s = 1 + Math.sin(t * 6) * 0.08;
      g.scale.setScalar(s);
    };
    return g;
  }
  /** A mortar shell: a bright bead with a halo. */
  function shell() {
    const g = new THREE.Group();
    g.add(
      new THREE.Mesh(
        new THREE.SphereGeometry(0.35, 10, 8),
        new THREE.MeshBasicMaterial({ color: "#f4ecff" }),
      ),
    );
    const halo = new THREE.Sprite(
      new THREE.SpriteMaterial({
        map: glowTex(),
        color: EL.T,
        transparent: true,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      }),
    );
    halo.scale.setScalar(3);
    g.add(halo);
    return g;
  }

  /** A weapon crate: a dark armoured box on a glowing ring, with the weapon's colour in its core. */
  const RELIC_COL = { rail: "#7fe8ff", swarm: "#9dff7a", quake: "#ffb04a" };
  function relic(kind) {
    const g = new THREE.Group();
    const box = new THREE.Group();
    const shellM = std({ color: "#1d1a24", metalness: 0.6, roughness: 0.35 });
    const core = std({ color: "#ffffff", emissive: RELIC_COL[kind], emissiveIntensity: 2.6 });
    box.add(new THREE.Mesh(new THREE.BoxGeometry(1.6, 1.6, 1.6), shellM));
    for (const a of [0, 1, 2]) {
      const band = new THREE.Mesh(new THREE.BoxGeometry(1.7, 0.22, 1.7), core);
      if (a === 1) band.rotation.x = Math.PI / 2;
      if (a === 2) band.rotation.z = Math.PI / 2;
      box.add(band);
    }
    box.position.y = 2;
    g.add(box);
    const ring = new THREE.Mesh(
      new THREE.TorusGeometry(2.2, 0.08, 6, 32),
      new THREE.MeshBasicMaterial({ color: RELIC_COL[kind] }),
    );
    ring.rotation.x = Math.PI / 2;
    ring.position.y = 0.15;
    g.add(ring);
    const halo = new THREE.Sprite(
      new THREE.SpriteMaterial({
        map: glowTex(),
        color: RELIC_COL[kind],
        transparent: true,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
      }),
    );
    halo.scale.setScalar(7);
    halo.position.y = 2.6;
    g.add(halo);
    // a tall pillar of light, so a crate reads from across the valley
    const pillar = new THREE.Mesh(
      new THREE.CylinderGeometry(0.35, 0.6, 40, 8, 1, true),
      new THREE.MeshBasicMaterial({
        color: RELIC_COL[kind],
        transparent: true,
        opacity: 0.28,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
        side: THREE.DoubleSide,
      }),
    );
    pillar.position.y = 20;
    g.add(pillar);
    box.scale.setScalar(1.4);
    g.kind = kind;
    g.tick = (t) => {
      box.rotation.y = t * 1.3;
      box.rotation.x = Math.sin(t * 0.9) * 0.3;
      box.position.y = 2.6 + Math.sin(t * 2) * 0.3;
      pillar.material.opacity = 0.22 + 0.08 * Math.sin(t * 2.5);
      halo.material.opacity = 0.6 + 0.3 * Math.sin(t * 3);
    };
    return g;
  }

  /** An ember pod: a cluster of swollen orange crystals that throbs, ready to burst. */
  function pod() {
    const g = new THREE.Group();
    const hot = std({ color: "#ffd0a0", emissive: "#ff5a10", emissiveIntensity: 1.6, roughness: 0.3, flatShading: true });
    const rock = std({ color: "#2a1a14", roughness: 0.9, flatShading: true });
    const base = new THREE.Mesh(new THREE.DodecahedronGeometry(1.3, 0), rock);
    base.scale.y = 0.5;
    base.position.y = 0.3;
    g.add(base);
    const parts = [];
    for (let k = 0; k < 5; k++) {
      const a = (k / 5) * Math.PI * 2;
      const c = new THREE.Mesh(new THREE.OctahedronGeometry(0.55 + (k % 2) * 0.25, 0), hot);
      c.position.set(Math.cos(a) * 0.6, 0.9 + (k % 3) * 0.25, Math.sin(a) * 0.6);
      c.rotation.set(k, k * 2, 0);
      g.add(c);
      parts.push(c);
    }
    const core = new THREE.Mesh(new THREE.IcosahedronGeometry(0.75, 0), hot);
    core.position.y = 1.3;
    g.add(core);
    g.tick = (t) => {
      const s = 1 + 0.12 * Math.max(0, Math.sin(t * 4));
      core.scale.setScalar(s);
      hot.emissiveIntensity = 1.3 + 0.8 * Math.max(0, Math.sin(t * 4));
    };
    return g;
  }

  /** A sky ring: a hoop of light hung in the air past a ramp. */
  function ring() {
    const g = new THREE.Group();
    const mat = new THREE.MeshBasicMaterial({ color: "#ffe36a", transparent: true, opacity: 0.9 });
    const hoop = new THREE.Mesh(new THREE.TorusGeometry(3.8, 0.22, 8, 40), mat);
    g.add(hoop);
    const inner = new THREE.Mesh(
      new THREE.TorusGeometry(3.3, 0.06, 6, 40),
      new THREE.MeshBasicMaterial({ color: "#ffffff", transparent: true, opacity: 0.6 }),
    );
    g.add(inner);
    const halo = new THREE.Sprite(
      new THREE.SpriteMaterial({ map: glowTex(), color: "#ffd84a", transparent: true, opacity: 0.35, blending: THREE.AdditiveBlending, depthWrite: false }),
    );
    halo.scale.setScalar(11);
    g.add(halo);
    g.tick = (t, spent) => {
      inner.rotation.z = t * 1.5;
      mat.opacity = spent ? 0.18 : 0.75 + 0.2 * Math.sin(t * 5);
      halo.material.opacity = spent ? 0.05 : 0.35;
      const s = 1 + (spent ? 0 : 0.04 * Math.sin(t * 5));
      hoop.scale.setScalar(s);
    };
    return g;
  }

  TO.Models = { craft, foe, post, cache, rift, shell, relic, pod, ring, RELIC_COL, EL, FOE_GLOW };
})(typeof window !== "undefined" ? window : globalThis);
