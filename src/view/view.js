/* Tumult: Overland — the view: renderer, lights, camera, and everything the sim's state and events turn into.

     const view = TO.View.make(canvas)
     view.setMission(m)                 build the land, the craft, the posts for a new mission
     view.frame(m, events, dt, mode)    draw one frame; mode 'chase' (play) or 'orbit' (the title's flyover)
     view.project(x, y, z)              world → screen pixels, or null behind the camera

   The view reads the sim and never writes to it. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const THREE = g.THREE;

  function make(canvas, opts) {
    opts = opts || {};
    const renderer = new THREE.WebGLRenderer({
      canvas,
      antialias: true,
      powerPreference: "high-performance",
    });
    renderer.setPixelRatio(
      Math.min(window.devicePixelRatio || 1, opts.lowPower ? 1 : 1.75),
    );
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.05;
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;

    const scene = new THREE.Scene();
    const fogColour = new THREE.Color("#d7977f");
    scene.fog = new THREE.Fog(fogColour, 160, 900);
    const camera = new THREE.PerspectiveCamera(62, 1, 0.3, 5000);

    const sunDir = new THREE.Vector3(0.55, 0.42, 0.72).normalize();
    const sun = new THREE.DirectionalLight("#ffd9b0", 2.6);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    const sc = sun.shadow.camera;
    sc.left = -70;
    sc.right = 70;
    sc.top = 70;
    sc.bottom = -70;
    sc.near = 1;
    sc.far = 400;
    sun.shadow.bias = -0.0006;
    sun.shadow.normalBias = 0.04;
    scene.add(sun, sun.target);
    const hemi = new THREE.HemisphereLight("#b9a6ff", "#6b4a3a", 0.9);
    scene.add(hemi);
    const fill = new THREE.DirectionalLight("#8fb7ff", 0.35);
    fill.position.set(-0.6, 0.5, -0.6);
    scene.add(fill);
    // a soft light from the camera, so the craft's back is never a black shape
    const camFill = new THREE.DirectionalLight("#ffe6d0", 0.9);
    scene.add(camFill, camFill.target);

    // headlights, for the night legs
    const head = new THREE.SpotLight("#fff1d8", 0, 90, 0.55, 0.5, 1.2);
    scene.add(head, head.target);
    let baseExposure = 1.05;

    /* Each leg of an expedition has its own sky: dusk, a hazy noon, a green dawn, night, and a burning storm. */
    const MOODS = [
      {
        zen: "#1a1238",
        mid: "#6a4b8c",
        hor: "#f2a37c",
        fog: "#d7977f",
        near: 160,
        far: 900,
        sun: "#ffd9b0",
        sunI: 2.6,
        sky: "#b9a6ff",
        gnd: "#6b4a3a",
        hemiI: 0.9,
        head: 0,
        exp: 1.05,
      },
      {
        zen: "#2b4f8a",
        mid: "#7fa4c9",
        hor: "#ecd9b8",
        fog: "#cdbfa6",
        near: 170,
        far: 950,
        sun: "#fff1d6",
        sunI: 3.0,
        sky: "#c8d8ff",
        gnd: "#7a6a50",
        hemiI: 1.0,
        head: 0,
        exp: 1.0,
      },
      {
        zen: "#10241f",
        mid: "#3f6a52",
        hor: "#d8e29a",
        fog: "#a9b98a",
        near: 140,
        far: 820,
        sun: "#f4ffd0",
        sunI: 2.4,
        sky: "#b8e6c2",
        gnd: "#4a5a3a",
        hemiI: 0.95,
        head: 0,
        exp: 1.05,
      },
      {
        zen: "#03040b",
        mid: "#0e1636",
        hor: "#2c3d6e",
        fog: "#1a2240",
        near: 110,
        far: 620,
        sun: "#9fb4ff",
        sunI: 0.9,
        sky: "#6070b0",
        gnd: "#20202c",
        hemiI: 0.6,
        head: 60,
        exp: 1.25,
      },
      {
        zen: "#1a0508",
        mid: "#5a1420",
        hor: "#ff6a3a",
        fog: "#7a2a28",
        near: 130,
        far: 760,
        sun: "#ffb08a",
        sunI: 2.1,
        sky: "#ff9a8a",
        gnd: "#3a1a1a",
        hemiI: 0.85,
        head: 18,
        exp: 1.1,
      },
    ];
    function mood(i) {
      const M = MOODS[i] || MOODS[0];
      scene.fog.color.set(M.fog);
      scene.fog.near = M.near;
      scene.fog.far = M.far;
      sun.color.set(M.sun);
      sun.intensity = M.sunI;
      hemi.color.set(M.sky);
      hemi.groundColor.set(M.gnd);
      hemi.intensity = M.hemiI;
      head.intensity = M.head;
      baseExposure = M.exp;
      if (L) {
        const u = L.sky.material.uniforms;
        u.uZen.value.set(M.zen);
        u.uMid.value.set(M.mid);
        u.uHor.value.set(M.hor);
      }
    }

    const fx = TO.Fx.make(scene);
    let land = null;
    let L = null;
    let craftM = null;
    let foesM = new Map();
    let postsM = [];
    let padsM = [];
    let spiresM = null; // one instanced mesh of every crystal spire
    let relicsM = []; // the weapon crates, one group each
    let podsM = []; // the ember pods
    let ringsM = []; // the sky rings
    let convoyM = null;
    let allyM = null;
    let mission = null;
    let t = 0;
    let shake = 0;
    const camPos = new THREE.Vector3(256, 80, 256);
    const camLook = new THREE.Vector3(256, 20, 256);
    let orbitA = 0;
    let fov = 62;
    let camRoll = 0;
    let fovKick = 0; // a punch of field of view on a pad, a turbo or a dash, easing back
    let lastP = null;
    let dustAcc = 0;
    // tyre marks: a ring of dark dashes laid where a sliding wheel touches dry ground
    const SKIDS = 700;
    const skidM = new THREE.InstancedMesh(
      new THREE.PlaneGeometry(0.34, 0.9).rotateX(-Math.PI / 2),
      new THREE.MeshBasicMaterial({
        color: 0x1a1210,
        transparent: true,
        opacity: 0.42,
        depthWrite: false,
        polygonOffset: true,
        polygonOffsetFactor: -2,
      }),
      SKIDS,
    );
    skidM.frustumCulled = false;
    skidM.renderOrder = 1;
    const skidO = new THREE.Object3D();
    skidO.scale.set(0, 0, 0);
    skidO.updateMatrix();
    for (let i = 0; i < SKIDS; i++) skidM.setMatrixAt(i, skidO.matrix);
    scene.add(skidM);
    let skidN = 0;
    const skidLast = [null, null, null, null, null, null];
    function skids(c) {
      const speed = Math.hypot(c.v[0], c.v[2]);
      let dirty = false;
      c.wheels.forEach((w, i) => {
        const wd = c.spec.wheels[i];
        if (!wd || !w.contact || c.spec.hover || speed < 4 || w.slip < 2.5) {
          skidLast[i] = null;
          return;
        }
        const wp = TO.Q.rot(c.q, [wd[0], wd[1] - c.spec.rest, wd[2]]);
        const x = c.p[0] + wp[0];
        const z = c.p[2] + wp[2];
        const y = groundY(x, z);
        if (y < land.water + 0.2) {
          skidLast[i] = null;
          return;
        }
        const l = skidLast[i];
        if (l && Math.hypot(x - l[0], z - l[1]) < 0.8) return;
        skidLast[i] = [x, z];
        const n = land.normal(x, z);
        skidO.position.set(x, y + 0.04, z);
        skidO.quaternion.setFromUnitVectors(
          new THREE.Vector3(0, 1, 0),
          new THREE.Vector3(n[0], n[1], n[2]),
        );
        skidO.rotateY(Math.atan2(c.v[0], c.v[2]));
        skidO.scale.set(1, 1, 1);
        skidO.updateMatrix();
        skidM.setMatrixAt(skidN, skidO.matrix);
        skidN = (skidN + 1) % SKIDS;
        dirty = true;
      });
      if (dirty) skidM.instanceMatrix.needsUpdate = true;
    }
    function clearSkids() {
      skidO.scale.set(0, 0, 0);
      skidO.updateMatrix();
      for (let i = 0; i < SKIDS; i++) skidM.setMatrixAt(i, skidO.matrix);
      skidM.instanceMatrix.needsUpdate = true;
      skidLast.fill(null);
    }
    let shotSide = 1;
    let stillFlash = 0;
    let riftsM = new Map();
    let shellsM = new Map();

    function resize() {
      const w = canvas.clientWidth || window.innerWidth;
      const h = canvas.clientHeight || window.innerHeight;
      renderer.setSize(w, h, false);
      camera.aspect = w / h;
      camera.updateProjectionMatrix();
    }
    window.addEventListener("resize", resize);
    resize();

    function clear() {
      if (L) {
        scene.remove(L.ground, L.skirt, L.water, L.sky);
        [L.ground, L.skirt, L.water].forEach((o) => {
          o.geometry.dispose();
          o.material.dispose();
        });
      }
      if (craftM) scene.remove(craftM);
      foesM.forEach((o) => scene.remove(o));
      postsM.forEach((o) => scene.remove(o));
      foesM = new Map();
      postsM = [];
      padsM.forEach((o) => scene.remove(o));
      padsM = [];
      if (spiresM) {
        scene.remove(spiresM);
        spiresM.geometry.dispose();
        spiresM = null;
      }
      relicsM.forEach((o) => scene.remove(o));
      relicsM = [];
      podsM.forEach((o) => scene.remove(o));
      podsM = [];
      ringsM.forEach((o) => scene.remove(o));
      ringsM = [];
      if (convoyM) scene.remove(convoyM);
      convoyM = null;
      if (allyM) scene.remove(allyM);
      allyM = null;
      riftsM.forEach((o) => scene.remove(o));
      shellsM.forEach((o) => scene.remove(o));
      riftsM = new Map();
      shellsM = new Map();
    }

    function setMission(m, look) {
      clearSkids();
      clear();
      mission = m;
      land = m.land;
      L = TO.LandView.make(scene, land, sunDir);
      mood(
        m.weather === "storm"
          ? 4
          : m.leg != null
            ? m.leg
            : { 1: 0, 2: 1, 3: 4 }[m.tier] || 0,
      );
      craftM = TO.Models.craft(
        TO.Mission.PILOTS[m.pilot].el,
        m.vehicle,
        look && look.paint,
      );
      scene.add(craftM);
      // the borrowed weapon from a crate, mounted on the roof while it lasts
      craftM.relicMount = new THREE.Group();
      craftM.relicMount.position.set(0, 1.45, -0.3);
      craftM.add(craftM.relicMount);
      craftM.relicKind = null;
      m.posts.forEach((goal, gi) => {
        const p =
          goal.kind === "gate"
            ? gateModel(m, gi)
            : goal.kind === "post" || goal.kind === "way"
            ? TO.Models.post()
            : goal.kind === "cache"
              ? TO.Models.cache()
              : Object.assign(new THREE.Group(), { sync() {} });
        scene.add(p);
        postsM.push(p);
      });
      // the convoy: a hauler barge with a lantern mast, so it can be found across the country
      if (m.convoy) {
        convoyM = new THREE.Group();
        const body = TO.Models.craft("O", "hauler");
        body.scale.setScalar(1.5);
        convoyM.add(body);
        const mast = new THREE.Mesh(
          new THREE.CylinderGeometry(0.12, 0.12, 5, 6),
          new THREE.MeshStandardMaterial({ color: 0x3a3440 }),
        );
        mast.position.y = 4;
        convoyM.add(mast);
        const lamp = new THREE.Mesh(
          new THREE.SphereGeometry(0.55, 12, 8),
          new THREE.MeshBasicMaterial({ color: 0xb6ff8a }),
        );
        lamp.position.y = 6.7;
        convoyM.add(lamp);
        convoyM.lamp = lamp;
        scene.add(convoyM);
      }
      // a squadmate: their own vehicle, small, hovering on a glow of their element
      if (m.ally) {
        const P = TO.Mission.PILOTS[m.ally.pilot];
        allyM = new THREE.Group();
        const body = TO.Models.craft(P.el, P.vehicle);
        body.scale.setScalar(0.55);
        allyM.add(body);
        const halo = new THREE.Mesh(
          new THREE.TorusGeometry(1.4, 0.08, 6, 24),
          new THREE.MeshBasicMaterial({
            color: TO.Models.EL[P.el],
            transparent: true,
            opacity: 0.8,
          }),
        );
        halo.rotation.x = Math.PI / 2;
        halo.position.y = -0.4;
        allyM.add(halo);
        scene.add(allyM);
      }
      // boost pads: three glowing chevrons laid on the ground along the pad's arrow
      const chevGeo = (() => {
        const sh = new THREE.Shape();
        sh.moveTo(-1.6, -0.6);
        sh.lineTo(0, 0.6);
        sh.lineTo(1.6, -0.6);
        sh.lineTo(1.6, 0.1);
        sh.lineTo(0, 1.3);
        sh.lineTo(-1.6, 0.1);
        sh.closePath();
        const g = new THREE.ShapeGeometry(sh);
        g.rotateX(-Math.PI / 2);
        g.rotateY(Math.PI); // the point leads along +z
        return g;
      })();
      (m.pads || []).forEach((pd) => {
        const grp = new THREE.Group();
        const mats = [];
        for (let k = 0; k < 3; k++) {
          const mat = new THREE.MeshBasicMaterial({
            color: 0x5fe8ff,
            transparent: true,
            opacity: 0.8,
            depthWrite: false,
          });
          const ch = new THREE.Mesh(chevGeo, mat);
          ch.position.z = (k - 1) * 1.8;
          ch.renderOrder = 2;
          grp.add(ch);
          mats.push(mat);
        }
        const y = groundY(pd.x, pd.z) + 0.15;
        grp.position.set(pd.x, y, pd.z);
        const n = land.normal(pd.x, pd.z);
        grp.quaternion.setFromUnitVectors(
          new THREE.Vector3(0, 1, 0),
          new THREE.Vector3(n[0], n[1], n[2]),
        );
        grp.rotateY(pd.yaw);
        grp.mats = mats;
        grp.flash = 0;
        scene.add(grp);
        padsM.push(grp);
      });
      // crystal spires: tall six-sided shards, a little tilted, glowing from inside
      if ((m.spires || []).length) {
        const g = new THREE.CylinderGeometry(0, 0.9, 4.2, 6, 1);
        g.translate(0, 2.1, 0);
        const base = new THREE.CylinderGeometry(0.9, 0.6, 0.8, 6, 1);
        base.translate(0, -0.2, 0);
        const mat = new THREE.MeshStandardMaterial({
          color: 0x8a6cff,
          emissive: 0x5a3cff,
          emissiveIntensity: 0.9,
          roughness: 0.25,
          metalness: 0.1,
          flatShading: true,
        });
        spiresM = new THREE.InstancedMesh(g, mat, m.spires.length);
        const o = new THREE.Object3D();
        m.spires.forEach((p, i) => {
          const h = 0.8 + ((p.id * 0.6180339) % 1) * 0.7;
          o.position.set(p.x, groundY(p.x, p.z) - 0.2, p.z);
          o.rotation.set(
            (((p.id * 0.37) % 1) - 0.5) * 0.4,
            p.id * 1.7,
            (((p.id * 0.53) % 1) - 0.5) * 0.4,
          );
          o.scale.set(1, h, 1);
          o.updateMatrix();
          spiresM.setMatrixAt(i, o.matrix);
        });
        spiresM.castShadow = true;
        spiresM.shown = m.spires.map(() => true);
        scene.add(spiresM);
      }
      ringsM = (m.rings || []).map((r) => {
        const o = TO.Models.ring();
        o.position.set(r.x, r.y, r.z);
        o.rotation.y = r.yaw;
        scene.add(o);
        return o;
      });
      podsM = (m.pods || []).map((p) => {
        const o = TO.Models.pod();
        o.position.set(p.x, groundY(p.x, p.z), p.z);
        o.rotation.y = p.id * 1.3;
        o.scale.setScalar(1.6);
        scene.add(o);
        return o;
      });
      const c = m.craft;
      const fwd = TO.Q.rot(c.q, [0, 0, 1]);
      camPos.set(c.p[0] - fwd[0] * 14, c.p[1] + 6, c.p[2] - fwd[2] * 14);
      camLook.set(c.p[0], c.p[1], c.p[2]);
      lastP = null;
    }

    const groundY = (x, z) => (land ? land.h(x, z) : 0);

    /* a rally gate: a great hoop of light between two pylons, facing the next gate; the next one blazes */
    function gateModel(m, i) {
      const g = new THREE.Group();
      const a = m.posts[i];
      const b = m.posts[i + 1] || m.posts[i - 1] || a;
      const yaw = Math.atan2(b.x - a.x, b.z - a.z);
      const hoop = TO.Models.ring();
      hoop.scale.setScalar(2.1);
      hoop.position.y = 8.5;
      g.add(hoop);
      const stone = new THREE.MeshStandardMaterial({ color: "#2a2632", metalness: 0.4, roughness: 0.5 });
      for (const s of [-1, 1]) {
        const py = new THREE.Mesh(new THREE.CylinderGeometry(0.5, 0.8, 9, 6), stone);
        py.position.set(s * 8.4, 4.5, 0);
        g.add(py);
      }
      const num = document.createElement("canvas");
      num.width = num.height = 128;
      const x = num.getContext("2d");
      x.fillStyle = "#ffe36a";
      x.font = "bold 84px sans-serif";
      x.textAlign = "center";
      x.textBaseline = "middle";
      x.fillText(String(i + 1), 64, 68);
      const tag = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(num), transparent: true, depthWrite: false }));
      tag.scale.setScalar(4);
      tag.position.y = 19;
      g.add(tag);
      g.rotation.y = yaw;
      g.sync = (p, t, dt, y) => {
        g.position.set(p.x, y, p.z);
        const next = m.rally && m.rally.next === i;
        hoop.tick(t + i, p.lit || !next);
        hoop.scale.setScalar(next ? 2.1 + 0.06 * Math.sin(t * 6) : 2.1);
        tag.visible = !p.lit;
        tag.material.opacity = next ? 1 : 0.45;
      };
      return g;
    }

    /* ── what the sim's events look like ── */
    function onEvents(m, events) {
      const c = m.craft;
      for (const e of events) {
        switch (e.t) {
          case "aircast": {
            const col = TO.Models.EL[e.el] || "#ffffff";
            fx.ring(e.x, e.y - 0.5, e.z, { colour: col, r0: 0.5, r1: 7, life: 0.45 });
            fx.glow(e.x, e.y, e.z, { n: 30, speed: 9, colour: col, size: 0.6, life: 0.5 });
            fovKick += 2;
            break;
          }
          case "glance":
            fx.glow(e.x, e.y + 1.5, e.z, { n: 18, speed: 10, colour: "#ffe0a0", size: 0.35, life: 0.3 });
            break;
          case "focus":
            fx.glow(e.x, e.y + 1.5, e.z, { n: 24, speed: 6, colour: "#d6b8ff", size: 0.5, life: 0.4 });
            break;
          case "draft":
            fx.glow(e.x, groundY(e.x, e.z) + 1.2, e.z, { n: 40, speed: 16, colour: "#9ff6ff", size: 0.45, life: 0.45 });
            break;
          case "ring":
            fx.glow(e.x, e.y, e.z, { n: 50, speed: 12, colour: "#ffe36a", size: 0.6, life: 0.6 });
            fx.glow(e.x, e.y, e.z, { n: 20, speed: 4, colour: "#ffffff", size: 0.9, life: 0.4 });
            break;
          case "pod": {
            const y = groundY(e.x, e.z);
            fx.glow(e.x, y + 1.5, e.z, { n: 80, speed: 18, colour: "#ff7a2a", size: 0.9, life: 0.7, up: 0.6 });
            fx.glow(e.x, y + 1, e.z, { n: 30, speed: 8, colour: "#ffe0a0", size: 1.2, life: 0.4 });
            fx.ring(e.x, y + 0.2, e.z, { colour: "#ff9a4a", r0: 1, r1: e.r * 1.3, life: 0.5 });
            const dd = Math.hypot(c.p[0] - e.x, c.p[2] - e.z);
            shake = Math.min(1.2, shake + Math.max(0.1, 0.6 - dd / 80));
            break;
          }
          case "charge": {
            // a Marauder tears down its lane with its gun hammering; a Lancer leaves a streak
            const rig = e.kind === "marauder";
            const ya = groundY(e.from[0], e.from[1]) + 1.2;
            const yb = groundY(e.to[0], e.to[1]) + 1.2;
            fx.beam([e.from[0], ya, e.from[1]], [e.to[0], yb, e.to[1]], {
              colour: rig ? "#ff6a3a" : "#ff8aa0",
              width: rig ? 1.4 : 0.6,
              life: 0.35,
            });
            if (rig)
              for (let k = 1; k <= 6; k++) {
                const u = k / 6;
                const x = e.from[0] + (e.to[0] - e.from[0]) * u;
                const z = e.from[1] + (e.to[1] - e.from[1]) * u;
                fx.glow(x, groundY(x, z) + 0.6, z, { n: 10, speed: 6, colour: "#ffb070", size: 0.5, life: 0.4 });
              }
            break;
          }
          case "downbeat":
            L.downbeat();
            break;
          case "hurt": {
            shake = Math.min(1.2, shake + 0.25 + e.n * 0.08);
            fx.glow(c.p[0], c.p[1] + 0.5, c.p[2], {
              n: 30,
              speed: 10,
              colour: "#ff5a3a",
              size: 0.5,
              life: 0.6,
            });
            break;
          }
          case "ram": {
            if (e.shatter) {
              fx.glow(e.x, e.y + 1, e.z, {
                n: 70,
                speed: 14,
                colour: "#efe4ff",
                size: 0.6,
                life: 0.6,
              });
              fx.ring(e.x, groundY(e.x, e.z), e.z, {
                colour: TO.Models.EL.T,
                r0: 1,
                r1: 9,
                life: 0.4,
              });
            }
            shake = Math.min(1.2, shake + 0.15 + e.n * 0.05);
            fx.glow(e.x, e.y, e.z, {
              n: 20 + e.n * 6,
              speed: 9 + e.n,
              colour: "#ffd27a",
              size: 0.45,
              life: 0.5,
            });
            fx.dust(e.x, e.y, e.z, {
              n: 8,
              speed: 3,
              colour: "#5a4a46",
              size: 2.2,
              life: 1.2,
            });
            break;
          }
          case "hit": {
            const fm = foesM.get(e.id);
            if (fm) fm.hitAt = t;
            const f = m.foes.find((x) => x.id === e.id);
            if (f) f.hitView = t;
            fx.glow(e.x, e.y + 1, e.z, {
              n: 10 + e.n * 2,
              speed: 6,
              colour: TO.Models.FOE_GLOW[f ? f.type : "biter"],
              size: 0.4,
              life: 0.4,
            });
            break;
          }
          case "die": {
            const col = TO.Models.FOE_GLOW[e.kind] || "#ff7a24";
            const big =
              e.kind === "brute" ||
              e.kind === "nest" ||
              e.kind === "shellback" ||
              TO.Mission.FOES[e.kind].boss;
            if (TO.Mission.FOES[e.kind].boss) {
              fx.ring(e.x, e.y, e.z, {
                colour: "#ffd23a",
                r0: 2,
                r1: 70,
                life: 1.4,
              });
              fx.glow(e.x, e.y + 8, e.z, {
                n: 300,
                speed: 30,
                colour: "#ffe27a",
                size: 1.2,
                life: 1.6,
                up: 1,
              });
              shake = 1.4;
            }
            fx.glow(e.x, e.y + 1, e.z, {
              n: big ? 140 : 70,
              speed: big ? 18 : 12,
              colour: col,
              size: big ? 0.9 : 0.6,
              life: 0.9,
              up: 0.9,
            });
            fx.glow(e.x, e.y + 1, e.z, {
              n: 30,
              speed: 6,
              colour: "#ffffff",
              size: 1.4,
              life: 0.25,
            });
            fx.dust(e.x, e.y + 0.5, e.z, {
              n: big ? 40 : 18,
              speed: big ? 7 : 4,
              colour: "#5a4a5e",
              size: big ? 4.5 : 3,
              life: 1.8,
              up: 0.8,
            });
            fx.ring(e.x, e.y, e.z, {
              colour: col,
              r0: 1,
              r1: big ? 22 : 12,
              life: 0.6,
            });
            shake = Math.min(1.2, shake + (big ? 0.5 : 0.2));
            break;
          }
          case "rage": {
            shake = 1.4;
            fovKick += 8;
            fx.ring(e.x, groundY(e.x, e.z) + 0.5, e.z, {
              colour: "#ff3a2a",
              r0: 2,
              r1: 40,
              life: 0.8,
            });
            fx.glow(e.x, e.y + 4, e.z, {
              n: 60,
              speed: 14,
              colour: "#ff5a3a",
              size: 0.8,
              life: 0.9,
            });
            const fm = foesM.get(e.id);
            if (fm) fm.rage = true;
            break;
          }
          case "glide": {
            fx.glow(e.x, e.y, e.z, {
              n: 18,
              speed: 5,
              colour: "#d8fff0",
              size: 0.4,
              life: 0.5,
            });
            break;
          }
          case "juggle": {
            fx.ring(e.x, e.y + 1, e.z, {
              colour: "#ffd34d",
              r0: 0.5,
              r1: 4,
              life: 0.3,
            });
            break;
          }
          case "thud": {
            fx.dust(e.x, e.y + 0.3, e.z, { n: 8, speed: 4, life: 0.7 });
            break;
          }
          case "smash": {
            fovKick += 3;
            shake = Math.min(1.2, shake + 0.12);
            fx.glow(e.x, e.y + 2, e.z, {
              n: 26,
              speed: 9,
              colour: "#a68cff",
              size: 0.55,
              life: 0.7,
            });
            fx.glow(e.x, e.y + 1, e.z, {
              n: 10,
              speed: 4,
              colour: "#ffffff",
              size: 0.35,
              life: 0.35,
            });
            fx.dust(e.x, e.y + 0.4, e.z, { n: 6, speed: 3, life: 0.8 });
            break;
          }
          case "pad": {
            fovKick += 10;
            const pm = padsM[e.id];
            if (pm) pm.flash = 1;
            fx.ring(e.x, groundY(e.x, e.z) + 0.3, e.z, {
              colour: "#5fe8ff",
              r0: 1,
              r1: 7,
              life: 0.35,
            });
            break;
          }
          case "post": {
            const p =
              m.posts.find((x) => x.id === e.id) || m.posts.find((x) => x.lit);
            if (p && e.kind === "cache") {
              const y = groundY(p.x, p.z);
              fx.ring(p.x, y, p.z, {
                colour: "#ffc65a",
                r0: 1,
                r1: 12,
                life: 0.5,
              });
              fx.glow(p.x, y + 1.5, p.z, {
                n: 60,
                speed: 9,
                colour: "#ffd27a",
                size: 0.6,
                life: 0.6,
                up: 1,
              });
            } else if (p && (e.kind === "boss" || e.kind === "nest")) {
              /* the fall is drawn by its 'die' */
            } else if (p) {
              const y = groundY(p.x, p.z);
              fx.ring(p.x, y, p.z, {
                colour: "#ffc65a",
                r0: 2,
                r1: 40,
                life: 1.2,
              });
              fx.glow(p.x, y + 10, p.z, {
                n: 160,
                speed: 16,
                colour: "#ffd27a",
                size: 0.8,
                life: 1.3,
                up: 1,
              });
            }
            break;
          }
          case "mark":
            break;
          case "allyShot": {
            fx.beam(e.from, e.to, {
              colour: TO.Models.EL[e.el],
              width: 0.12,
              life: 0.08,
            });
            break;
          }
          case "rewind": {
            // a thread of light back along the way you came
            fx.beam(e.from, e.to, { colour: "#c9a2ff", width: 0.5, life: 0.6 });
            fx.glow(e.from[0], e.from[1], e.from[2], {
              n: 40,
              speed: 5,
              colour: "#c9a2ff",
              size: 0.6,
              life: 0.5,
            });
            fx.glow(e.to[0], e.to[1], e.to[2], {
              n: 40,
              speed: 3,
              colour: "#ffffff",
              size: 0.6,
              life: 0.6,
            });
            fovKick += 8;
            break;
          }
          case "dash": {
            fovKick += 6;
            // a streak of afterimages along the dash
            for (let k = 0; k < 4; k++)
              fx.glow(
                c.p[0] - c.v[0] * k * 0.03,
                c.p[1],
                c.p[2] - c.v[2] * k * 0.03,
                {
                  n: 10,
                  speed: 2,
                  colour: "#7fe8ff",
                  size: 0.6,
                  life: 0.35,
                },
              );
            shake = Math.min(1.2, shake + 0.15);
            break;
          }
          case "stomp": {
            fx.glow(c.p[0], c.p[1] + 1, c.p[2], {
              n: 30,
              speed: 6,
              colour: "#ff9a5a",
              size: 0.7,
              life: 0.4,
            });
            break;
          }
          case "hop": {
            const y = groundY(c.p[0], c.p[2]);
            fx.ring(c.p[0], y, c.p[2], {
              colour: "#b8ff7a",
              r0: 1,
              r1: 7,
              life: 0.35,
            });
            fx.dust(c.p[0], y + 0.3, c.p[2], {
              n: 14,
              speed: 4,
              colour: "#c7a77c",
              size: 2,
              life: 0.9,
              up: 0.1,
            });
            break;
          }
          case "trick": {
            fx.glow(c.p[0], c.p[1] + 1, c.p[2], {
              n: 60 + e.score * 20,
              speed: 12,
              colour: "#b8ff7a",
              size: 0.7,
              life: 0.8,
              up: 1,
            });
            fx.ring(c.p[0], groundY(c.p[0], c.p[2]), c.p[2], {
              colour: "#fff3cc",
              r0: 2,
              r1: 16,
              life: 0.6,
            });
            break;
          }
          case "mint":
            fx.glow(c.p[0], c.p[1] + 1.5, c.p[2], {
              n: 24,
              speed: 4,
              colour: TO.Icons ? TO.Icons.COLOUR[e.d] : "#ffffff",
              size: 0.5,
              life: 0.9,
              up: 1,
              grav: -2,
            });
            break;
          case "righted":
            fx.glow(c.p[0], c.p[1], c.p[2], {
              n: 30,
              speed: 5,
              colour: "#ffffff",
              size: 0.5,
              life: 0.5,
            });
            break;
          case "plant": {
            for (const z of m.zones)
              fx.ring(z.x, groundY(z.x, z.z), z.z, {
                colour: TO.Models.FOE_GLOW[z.kind],
                r0: z.r * 1.6,
                r1: z.r,
                life: 0.35,
              });
            break;
          }
          case "land": {
            // a mark lands: a burst in the foe's colour across its whole circle
            const col =
              {
                bolt: "#bfe8ff",
                fault: "#d8a060",
                lance: TO.Models.FOE_GLOW.lancer,
              }[e.kind] ||
              TO.Models.FOE_GLOW[e.kind] ||
              "#ff7a24";
            const y = groundY(e.x, e.z);
            if (e.kind === "bolt") {
              // lightning from the cloud to the ground
              fx.beam([e.x, y + 60, e.z], [e.x, y, e.z], {
                colour: "#e8f6ff",
                width: 0.6,
                life: 0.18,
              });
              shake = Math.min(1.2, shake + 0.12);
            }
            fx.ring(e.x, y, e.z, {
              colour: col,
              r0: e.r * 0.3,
              r1: e.r * 1.25,
              life: 0.45,
            });
            fx.glow(e.x, y + 0.5, e.z, {
              n: 40,
              speed: 9,
              colour: col,
              size: 0.6,
              life: 0.55,
              up: 0.6,
              jitter: e.r,
            });
            fx.dust(e.x, y + 0.5, e.z, {
              n: 10,
              speed: 4,
              colour: "#4a3a3a",
              size: 3,
              life: 1.2,
              jitter: e.r * 0.8,
            });
            const d = Math.hypot(e.x - c.p[0], e.z - c.p[2]);
            if (d < 40) shake = Math.min(1.2, shake + 0.12 * (1 - d / 40));
            break;
          }
          case "dodge":
            fx.glow(c.p[0], c.p[1], c.p[2], {
              n: 40,
              speed: 8,
              colour: "#ffffff",
              size: 0.5,
              life: 0.5,
            });
            break;
          case "boost": {
            const fwd = TO.Q.rot(c.q, [0, 0, -1]);
            fx.glow(c.p[0] + fwd[0] * 2.4, c.p[1], c.p[2] + fwd[2] * 2.4, {
              n: 40,
              speed: 8,
              colour: TO.Models.EL[TO.Mission.PILOTS[m.pilot].el],
              size: 0.7,
              life: 0.5,
              dir: fwd,
              spread: 0.5,
            });
            fx.ring(c.p[0], c.p[1] - 0.8, c.p[2], {
              colour: "#ffffff",
              r0: 1,
              r1: 8,
              life: 0.4,
            });
            break;
          }
          case "cast": {
            const col = TO.Models.EL[e.el];
            fx.ring(c.p[0], groundY(c.p[0], c.p[2]), c.p[2], {
              colour: col,
              r0: 1,
              r1: e.el === "T" ? 40 : 14,
              life: e.el === "T" ? 0.9 : 0.5,
            });
            fx.glow(c.p[0], c.p[1] + 1, c.p[2], {
              n: 50,
              speed: 7,
              colour: col,
              size: 0.6,
              life: 0.7,
              up: 1,
            });
            if (e.el === "M") shake = Math.min(1.2, shake + 0.3);
            break;
          }
          case "arc": {
            const from = e.from ? m.foes.find((f) => f.id === e.from) : null;
            const a =
              e.fromXYZ ||
              (from
                ? [from.x, from.y + 1.5, from.z]
                : [c.p[0], c.p[1] + 1, c.p[2]]);
            fx.bolt(a, [e.x, e.y + 1.2, e.z], "#fff0a0");
            fx.bolt(a, [e.x, e.y + 1.2, e.z], "#f2c14e");
            fx.glow(e.x, e.y + 1.2, e.z, {
              n: 30,
              speed: 8,
              colour: "#fff2a8",
              size: 0.5,
              life: 0.4,
            });
            break;
          }
          case "fold": {
            const col = TO.Models.EL.S;
            fx.glow(e.from[0], e.from[1], e.from[2], {
              n: 80,
              speed: 10,
              colour: col,
              size: 0.7,
              life: 0.6,
            });
            fx.glow(e.to[0], e.to[1], e.to[2], {
              n: 80,
              speed: 6,
              colour: "#ffffff",
              size: 0.7,
              life: 0.5,
            });
            fx.ring(e.to[0], groundY(e.to[0], e.to[2]), e.to[2], {
              colour: col,
              r0: 10,
              r1: 2,
              life: 0.4,
            });
            lastP = null;
            break;
          }
          case "still":
            fx.glow(e.x, groundY(e.x, e.z) + 2, e.z, {
              n: 200,
              speed: 30,
              colour: TO.Models.EL.T,
              size: 0.7,
              life: 0.9,
              up: 0.2,
              grav: 0,
              drag: 2.5,
            });
            fx.ring(e.x, groundY(e.x, e.z), e.z, {
              colour: "#e6d4ff",
              r0: 2,
              r1: e.r || 40,
              life: 0.7,
            });
            fx.ring(e.x, groundY(e.x, e.z), e.z, {
              colour: TO.Models.EL.T,
              r0: e.r || 40,
              r1: (e.r || 40) * 0.9,
              life: 1.4,
            });
            stillFlash = 0.5;
            break;
          case "relic": {
            const col = TO.Models.RELIC_COL[e.kind];
            const y = groundY(e.x, e.z);
            fx.glow(e.x, y + 2, e.z, { n: 60, speed: 14, colour: col, size: 0.7, life: 0.8 });
            fx.ring(e.x, y, e.z, { colour: col, r0: 1, r1: 14, life: 0.6 });
            shake = Math.min(1.2, shake + 0.3);
            break;
          }
          case "shot": {
            const G = TO.Mission.GUNS[m.vehicle];
            const to = [e.x, e.y + 1.1, e.z];
            const col = TO.Models.EL[TO.Mission.PILOTS[m.pilot].el];
            if (e.kind === "bolt") {
              const side = (shotSide = -shotSide) * 0.55;
              const rt = TO.Q.rot(c.q, [side, 0.5, 1.4]);
              fx.beam([c.p[0] + rt[0], c.p[1] + rt[1], c.p[2] + rt[2]], to, {
                colour: "#fff0b0",
                width: 0.11,
                life: 0.07,
              });
              fx.glow(e.x, e.y + 1.1, e.z, {
                n: 4,
                speed: 5,
                colour: "#ffe08a",
                size: 0.35,
                life: 0.25,
              });
            } else if (e.kind === "scatter") {
              const nose = TO.Q.rot(c.q, [0, 0.8, 2.4]);
              const a = [c.p[0] + nose[0], c.p[1] + nose[1], c.p[2] + nose[2]];
              for (let i = 0; i < 5; i++)
                fx.beam(
                  a,
                  [
                    to[0] + (Math.random() - 0.5) * 4,
                    to[1] + (Math.random() - 0.5) * 2,
                    to[2] + (Math.random() - 0.5) * 4,
                  ],
                  { colour: "#ffb27a", width: 0.14, life: 0.1 },
                );
              fx.glow(a[0], a[1], a[2], {
                n: 24,
                speed: 9,
                colour: "#ffd0a0",
                size: 0.6,
                life: 0.25,
                dir: TO.Q.rot(c.q, [0, 0, 1]),
                spread: 0.35,
              });
              fx.glow(e.x, e.y + 1.1, e.z, {
                n: 20,
                speed: 7,
                colour: col,
                size: 0.5,
                life: 0.4,
              });
              shake = Math.min(1.2, shake + 0.12);
            } else if (e.kind === "lance") {
              const big = m.relic ? 2.2 : 1;
              fx.beam(e.from, [e.x, e.y + 1, e.z], {
                colour: "#bff8ff",
                width: 0.32 * big,
                life: 0.16 * big,
              });
              fx.beam(e.from, [e.x, e.y + 1, e.z], {
                colour: m.relic ? "#7fe8ff" : col,
                width: 0.8 * big,
                life: 0.12 * big,
              });
              if (m.relic) shake = Math.min(1.2, shake + 0.15);
            } else if (e.kind === "seeker") {
              // a dart that leaves upward and curves down onto its foe
              const a = e.from;
              const mid = [
                (a[0] + to[0]) / 2 + (Math.random() - 0.5) * 6,
                Math.max(a[1], to[1]) + 4 + Math.random() * 3,
                (a[2] + to[2]) / 2 + (Math.random() - 0.5) * 6,
              ];
              const q1 = [(a[0] + mid[0]) / 2, (a[1] + mid[1]) / 2 + 1, (a[2] + mid[2]) / 2];
              const q2 = [(mid[0] + to[0]) / 2, (mid[1] + to[1]) / 2 + 1, (mid[2] + to[2]) / 2];
              [[a, q1], [q1, mid], [mid, q2], [q2, to]].forEach(([p0, p1], i) =>
                fx.beam(p0, p1, { colour: i < 2 ? "#d8fff0" : col, width: 0.09, life: 0.12 }),
              );
              fx.glow(e.x, e.y + 1.1, e.z, {
                n: 6,
                speed: 5,
                colour: col,
                size: 0.35,
                life: 0.3,
              });
            } else if (e.kind === "mortar") {
              fx.glow(e.from[0], e.from[1] + 1, e.from[2], {
                n: 16,
                speed: 4,
                colour: "#d9c2ff",
                size: 0.6,
                life: 0.4,
                up: 1,
              });
            }
            void G;
            break;
          }
          case "shell":
            fx.ring(e.x, groundY(e.x, e.z), e.z, {
              colour: TO.Models.EL.T,
              r0: 1,
              r1: e.r * 1.4,
              life: 0.45,
            });
            fx.glow(e.x, groundY(e.x, e.z) + 1, e.z, {
              n: 50,
              speed: 10,
              colour: "#e6d4ff",
              size: 0.6,
              life: 0.5,
              up: 1,
            });
            fx.dust(e.x, groundY(e.x, e.z) + 0.5, e.z, {
              n: 14,
              speed: 5,
              colour: "#9c8668",
              size: 2.4,
              life: 1.2,
              up: 0.6,
            });
            shake = Math.min(1.2, shake + 0.1);
            break;
          case "slam": {
            const y = groundY(e.x, e.z);
            const col = e.armed ? TO.Models.EL.M : "#ffe7c8";
            fx.ring(e.x, y, e.z, {
              colour: col,
              r0: 1,
              r1: e.r * 1.25,
              life: 0.55,
            });
            fx.ring(e.x, y, e.z, {
              colour: "#ffffff",
              r0: 1,
              r1: e.r * 0.8,
              life: 0.35,
            });
            fx.dust(e.x, y + 0.5, e.z, {
              n: e.armed ? 60 : 26,
              speed: e.armed ? 12 : 7,
              colour: "#b89a74",
              size: 3,
              life: 1.6,
              up: 0.35,
            });
            if (e.armed)
              fx.glow(e.x, y + 0.6, e.z, {
                n: 90,
                speed: 16,
                colour: col,
                size: 0.7,
                life: 0.7,
                up: 0.6,
              });
            shake = Math.min(1.4, shake + (e.armed ? 0.8 : 0.35));
            break;
          }
          case "od": {
            const col = TO.Models.EL[e.el];
            const y = groundY(e.x, e.z);
            fx.ring(e.x, y, e.z, {
              colour: "#ffffff",
              r0: 2,
              r1: e.el === "T" ? 90 : 40,
              life: 0.8,
            });
            fx.ring(e.x, y, e.z, {
              colour: col,
              r0: 2,
              r1: e.el === "T" ? 90 : 32,
              life: 1.2,
            });
            fx.glow(e.x, y + 2, e.z, {
              n: 320,
              speed: 26,
              colour: col,
              size: 0.9,
              life: 1.2,
              up: 0.5,
            });
            if (e.el === "M")
              fx.dust(e.x, y + 0.5, e.z, {
                n: 80,
                speed: 16,
                colour: "#b89a74",
                size: 4,
                life: 2,
                up: 0.4,
              });
            shake = 1.4;
            stillFlash = e.el === "T" ? 0.9 : 0.5;
            break;
          }
          case "strike": {
            const top = [
              e.x + (Math.random() - 0.5) * 6,
              e.y + 40,
              e.z + (Math.random() - 0.5) * 6,
            ];
            fx.bolt(top, [e.x, e.y + 1, e.z], "#ffffff");
            fx.bolt(top, [e.x, e.y + 1, e.z], TO.Models.EL.C);
            fx.beam(top, [e.x, e.y + 1, e.z], {
              colour: "#fff6c0",
              width: 0.5,
              life: 0.12,
            });
            fx.glow(e.x, e.y + 1, e.z, {
              n: 40,
              speed: 10,
              colour: "#fff2a8",
              size: 0.6,
              life: 0.4,
            });
            fx.ring(e.x, groundY(e.x, e.z), e.z, {
              colour: TO.Models.EL.C,
              r0: 1,
              r1: 7,
              life: 0.3,
            });
            shake = Math.min(1.2, shake + 0.15);
            stillFlash = Math.max(stillFlash, 0.25);
            break;
          }
          case "turbo": {
            fovKick += 4 + 3 * (e.tier || 1);
            const col = ["#ffffff", "#5ee6ff", "#ff8a3d", "#d07cff"][e.tier];
            const back = TO.Q.rot(c.q, [0, 0.2, -2.4]);
            fx.glow(c.p[0] + back[0], c.p[1] + back[1], c.p[2] + back[2], {
              n: 30 * e.tier,
              speed: 9,
              colour: col,
              size: 0.7,
              life: 0.5,
              dir: TO.Q.rot(c.q, [0, 0, -1]),
              spread: 0.6,
            });
            fx.ring(c.p[0], groundY(c.p[0], c.p[2]), c.p[2], {
              colour: col,
              r0: 1,
              r1: 6 + e.tier * 3,
              life: 0.4,
            });
            break;
          }
          case "close":
            fx.glow(c.p[0], c.p[1] + 1, c.p[2], {
              n: 30,
              speed: 6,
              colour: "#ffffff",
              size: 0.5,
              life: 0.5,
              up: 1,
            });
            break;
          case "burst":
            fx.ring(e.x, groundY(e.x, e.z), e.z, {
              colour: TO.Models.EL.S,
              r0: 14,
              r1: 1,
              life: 0.3,
            });
            fx.ring(e.x, groundY(e.x, e.z), e.z, {
              colour: "#ffffff",
              r0: 1,
              r1: e.r * 1.6,
              life: 0.6,
            });
            fx.glow(e.x, groundY(e.x, e.z) + 2, e.z, {
              n: 110,
              speed: 18,
              colour: TO.Models.EL.S,
              size: 0.8,
              life: 0.7,
            });
            break;
          case "overheat":
            fx.dust(c.p[0], c.p[1] + 1, c.p[2], {
              n: 20,
              speed: 2,
              colour: "#6d6d72",
              size: 2,
              life: 1.6,
              up: 1,
            });
            break;
          case "vent":
            fx.glow(c.p[0], c.p[1] + 0.8, c.p[2], {
              n: 50,
              speed: 8,
              colour: "#bff8ff",
              size: 0.5,
              life: 0.5,
              up: 1,
            });
            break;
          case "spawn":
            fx.glow(e.x, groundY(e.x, e.z) + 2, e.z, {
              n: 40,
              speed: 6,
              colour: TO.Models.FOE_GLOW.nest,
              size: 0.6,
              life: 0.8,
              up: 1,
            });
            break;
          default:
            break;
        }
      }
      // landing thump, and the body squashes down onto its springs
      if (c.landed > 4 && craftM) craftM.squash = Math.min(0.22, (c.landed - 3) * 0.02);
      if (c.landed > 6) {
        shake = Math.min(1.2, shake + (c.landed - 6) * 0.06);
        fx.dust(c.p[0], c.p[1] - 0.6, c.p[2], {
          n: 24,
          speed: 5,
          colour: "#b89a74",
          size: 2.5,
          life: 1.4,
          up: 0.2,
        });
      }
    }

    /* ── per-frame sync ── */
    function syncWorld(m, dt) {
      // Fold rifts: a turning eye of space that drags motes inward
      const rseen = new Set();
      for (const r of m.rifts) {
        rseen.add(r.id);
        let rm = riftsM.get(r.id);
        if (!rm) {
          rm = TO.Models.rift();
          scene.add(rm);
          riftsM.set(r.id, rm);
        }
        rm.position.set(r.x, groundY(r.x, r.z) + 2.2, r.z);
        rm.spin(dt, t);
        if (Math.random() < dt * 40) {
          const a = Math.random() * Math.PI * 2;
          const R = 12 + Math.random() * 4;
          fx.glow(
            r.x + Math.cos(a) * R,
            rm.position.y + (Math.random() - 0.3) * 3,
            r.z + Math.sin(a) * R,
            {
              n: 1,
              speed: 0,
              colour: TO.Models.EL.S,
              size: 0.5,
              life: 0.8,
              vx: -Math.cos(a) * R * 1.2,
              vy: 0,
              vz: -Math.sin(a) * R * 1.2,
              grav: 0,
            },
          );
        }
      }
      riftsM.forEach((rm, id) => {
        if (!rseen.has(id)) {
          scene.remove(rm);
          riftsM.delete(id);
        }
      });
      // mortar shells: a glowing lob from the craft to where it falls
      const sseen = new Set();
      for (const s of m.shells) {
        sseen.add(s.id);
        let sm = shellsM.get(s.id);
        if (!sm) {
          sm = TO.Models.shell();
          scene.add(sm);
          shellsM.set(s.id, sm);
        }
        const u = Math.min(1, s.t / s.at);
        const ty = groundY(s.x, s.z) + 0.5;
        sm.position.set(
          s.fx + (s.x - s.fx) * u,
          s.fy + (ty - s.fy) * u + Math.sin(u * Math.PI) * 14,
          s.fz + (s.z - s.fz) * u,
        );
        fx.glow(sm.position.x, sm.position.y, sm.position.z, {
          n: 1,
          speed: 0.5,
          colour: TO.Models.EL.T,
          size: 0.5,
          life: 0.35,
          grav: 0,
        });
      }
      shellsM.forEach((sm, id) => {
        if (!sseen.has(id)) {
          scene.remove(sm);
          shellsM.delete(id);
        }
      });
      // the Arc's charge crackles about the craft
      if (m.charged > 0 && Math.random() < dt * 14) {
        const cc = m.craft;
        const a = [
          cc.p[0] + (Math.random() - 0.5) * 3,
          cc.p[1] + Math.random() * 1.5,
          cc.p[2] + (Math.random() - 0.5) * 3,
        ];
        const b = [
          cc.p[0] + (Math.random() - 0.5) * 4,
          cc.p[1] + Math.random() * 2,
          cc.p[2] + (Math.random() - 0.5) * 4,
        ];
        fx.bolt(a, b, "#fff2a8");
        fx.glow(a[0], a[1], a[2], {
          n: 3,
          speed: 3,
          colour: TO.Models.EL.C,
          size: 0.4,
          life: 0.3,
        });
      }
      // an elite wears a turning ring in its affix's colour and a label with the affix's name
      function eliteDress(fm, affix) {
        const col =
          {
            swift: 0x7fffb0,
            mending: 0x9dff5a,
            splitting: 0xff9a3a,
            warded: 0xb48cff,
          }[affix] || 0xffd23a;
        const ring = new THREE.Mesh(
          new THREE.TorusGeometry(2.1, 0.12, 6, 28),
          new THREE.MeshBasicMaterial({
            color: col,
            transparent: true,
            opacity: 0.85,
          }),
        );
        ring.rotation.x = Math.PI / 2;
        ring.position.y = 0.3;
        fm.add(ring);
        fm.eliteRing = ring;
        const cv = document.createElement("canvas");
        cv.width = 256;
        cv.height = 64;
        const g = cv.getContext("2d");
        g.font = "bold 34px Cinzel, serif";
        g.textAlign = "center";
        g.lineWidth = 6;
        g.strokeStyle = "rgba(0,0,0,0.75)";
        const name = TO.Mission.AFFIXES[affix].name.toUpperCase();
        g.strokeText(name, 128, 44);
        g.fillStyle = "#" + col.toString(16).padStart(6, "0");
        g.fillText(name, 128, 44);
        const sp = new THREE.Sprite(
          new THREE.SpriteMaterial({
            map: new THREE.CanvasTexture(cv),
            depthTest: false,
            transparent: true,
          }),
        );
        sp.scale.set(4, 1, 1);
        sp.position.y = 4.2;
        sp.renderOrder = 5;
        fm.add(sp);
      }
      // foes: make models for new ones, drop the dead
      const seen = new Set();
      for (const f of m.foes) {
        if (!f.alive) continue;
        seen.add(f.id);
        let fm = foesM.get(f.id);
        if (!fm) {
          fm = TO.Models.foe(f.type);
          fm.born = t;
          if (f.elite) eliteDress(fm, f.elite);
          scene.add(fm);
          foesM.set(f.id, fm);
        }
        fm.sync(f, t, dt, camera);
        if (f.under) {
          // a burrower travels below: only its back shows, and it throws up dirt; the Coil goes deep
          fm.position.y -= f.type === "coil" ? 4.5 : 1.5;
          if (Math.random() < dt * 14)
            fx.dust(f.x, groundY(f.x, f.z) + 0.2, f.z, {
              n: 2,
              speed: 2,
              colour: "#9c7c5a",
              size: 1.6,
              life: 0.7,
              up: 0.3,
            });
        }
        const grow = Math.min(1, (t - fm.born) * 2.5);
        fm.scale.setScalar((0.2 + grow * 0.8) * (f.elite ? 1.3 : 1));
        if (fm.eliteRing) fm.eliteRing.rotation.z = t * 1.5;
      }
      foesM.forEach((fm, id) => {
        if (!seen.has(id)) {
          scene.remove(fm);
          foesM.delete(id);
        }
      });
      m.posts.forEach(
        (p, i) => postsM[i] && postsM[i].sync(p, t, dt, groundY(p.x, p.z)),
      );
      if (allyM && m.ally) {
        const A = m.ally;
        allyM.position.set(A.x, A.y + Math.sin(t * 3) * 0.3, A.z);
        allyM.rotation.y = TO.Craft.yawOf ? TO.Craft.yawOf(m.craft) : 0;
      }
      if (convoyM && m.convoy) {
        const v = m.convoy;
        convoyM.position.set(v.x, v.y + 0.9 + Math.sin(t * 2) * 0.15, v.z);
        convoyM.rotation.y = v.yaw;
        const hurt = Math.max(0, 1 - (m.t - v.hit) * 2);
        convoyM.lamp.material.color.setRGB(
          0.71 + hurt * 0.29,
          1 - hurt * 0.6,
          0.54 - hurt * 0.3,
        );
        convoyM.lamp.scale.setScalar(1 + 0.25 * Math.sin(t * 4) + hurt);
      }
      (m.rings || []).forEach((r, i) => ringsM[i] && ringsM[i].tick(t + i, r.cd > m.t));
      (m.pods || []).forEach((p, i) => {
        const o = podsM[i];
        if (!o) return;
        o.visible = p.up;
        if (p.up) o.tick(t + i * 0.7);
      });
      // weapon crates: shown while full, rebuilt when they refill with the next weapon
      (m.relics || []).forEach((p, i) => {
        let o = relicsM[i];
        if (!o || o.kind !== p.kind) {
          if (o) scene.remove(o);
          o = relicsM[i] = TO.Models.relic(p.kind);
          o.position.set(p.x, groundY(p.x, p.z), p.z);
          scene.add(o);
        }
        o.visible = p.back <= m.t;
        if (o.visible) o.tick(t + i);
      });
      // a smashed spire vanishes from the grove
      if (spiresM) {
        let dirty = false;
        const zero = new THREE.Matrix4().makeScale(0, 0, 0);
        m.spires.forEach((p, i) => {
          if (!p.up && spiresM.shown[i]) {
            spiresM.shown[i] = false;
            spiresM.setMatrixAt(i, zero);
            dirty = true;
          }
        });
        if (dirty) spiresM.instanceMatrix.needsUpdate = true;
        spiresM.material.emissiveIntensity = 0.75 + 0.25 * Math.sin(t * 2.2);
      }
      // the pads run a wave along their chevrons, and flare white when ridden
      padsM.forEach((pm) => {
        pm.flash = Math.max(0, pm.flash - dt * 2);
        pm.mats.forEach((mat, k) => {
          const w = 0.45 + 0.45 * Math.max(0, Math.sin(t * 6 - k * 1.2));
          mat.opacity = Math.min(1, w + pm.flash);
          mat.color.setRGB(0.37 + pm.flash * 0.63, 0.91 + pm.flash * 0.09, 1);
        });
      });
      const c = m.craft;
      craftM.sync(c, dt);
      const rk = m.relic ? m.relic.kind : null;
      if (rk !== craftM.relicKind) {
        craftM.relicKind = rk;
        const g = craftM.relicMount;
        while (g.children.length) g.remove(g.children[0]);
        if (rk) {
          const col = TO.Models.RELIC_COL[rk];
          const dark = new THREE.MeshStandardMaterial({ color: "#1d1a24", metalness: 0.6, roughness: 0.35 });
          const hot = new THREE.MeshStandardMaterial({ color: "#ffffff", emissive: col, emissiveIntensity: 2.5 });
          g.add(new THREE.Mesh(new THREE.BoxGeometry(0.9, 0.5, 0.9), dark));
          if (rk === "rail") {
            for (const s of [-1, 1]) {
              const b = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.18, 2.6), hot);
              b.position.set(s * 0.22, 0.2, 1.2);
              g.add(b);
            }
          } else if (rk === "swarm") {
            for (let i = 0; i < 6; i++) {
              const t = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.11, 0.5, 6), hot);
              t.rotation.x = Math.PI / 2;
              t.position.set(((i % 3) - 1) * 0.26, 0.15 + Math.floor(i / 3) * 0.26, 0.6);
              g.add(t);
            }
          } else {
            const b = new THREE.Mesh(new THREE.CylinderGeometry(0.28, 0.34, 1.4, 8), dark);
            b.rotation.x = -0.9;
            b.position.set(0, 0.55, 0.35);
            g.add(b);
            const ring = new THREE.Mesh(new THREE.TorusGeometry(0.3, 0.06, 6, 12), hot);
            ring.rotation.x = -0.9 + Math.PI / 2;
            ring.position.set(0, 1.0, 0.85);
            g.add(ring);
          }
        }
      }
      skids(c);
      // dust from the wheels: on dry ground, more when sliding or fast
      const speed = Math.hypot(c.v[0], c.v[2]);
      dustAcc +=
        dt *
        (speed * 0.8 +
          c.wheels.reduce((a, w) => a + (w.contact ? w.slip : 0), 0) * 6);
      while (dustAcc > 1) {
        dustAcc -= 1;
        const w = c.wheels[Math.floor(Math.random() * 4)];
        if (!w.contact) continue;
        const wi = c.wheels.indexOf(w);
        const wd = c.spec.wheels[wi];
        const wp = TO.Q.rot(c.q, [wd[0], wd[1] - 0.6, wd[2]]);
        const x = c.p[0] + wp[0];
        const z = c.p[2] + wp[2];
        const y = groundY(x, z);
        if (c.inWater || y < land.water + 0.3)
          fx.glow(x, land.water + 0.2, z, {
            n: 1,
            speed: 3,
            colour: "#d8fbff",
            size: 0.6,
            life: 0.6,
            up: 1,
            grav: 6,
          });
        else
          fx.dust(x, y + 0.3, z, {
            n: 1,
            speed: 1.5,
            colour: "#c7a77c",
            size: 1.4 + speed * 0.04,
            life: 1.0 + speed * 0.02,
            vx: -c.v[0] * 0.1,
            vz: -c.v[2] * 0.1,
          });
      }
      if (m.drift > 0.25) {
        const tier =
          m.drift >= 2.6 ? 3 : m.drift >= 1.6 ? 2 : m.drift >= 0.8 ? 1 : 0;
        const col = ["#c8c8c8", "#5ee6ff", "#ff8a3d", "#d07cff"][tier];
        for (const wi of [2, 3]) {
          const wd = c.spec.wheels[wi] || [0, 0, -1.4];
          const wp = TO.Q.rot(c.q, [wd[0], wd[1] - 0.5, wd[2]]);
          fx.glow(c.p[0] + wp[0], c.p[1] + wp[1], c.p[2] + wp[2], {
            n: tier ? 2 : 1,
            speed: 4,
            colour: col,
            size: 0.35 + tier * 0.08,
            life: 0.3,
            up: 0.6,
          });
        }
      }
      if (m.draft > 0.1) {
        // in a rig's wake: pale wind threads streaming past the craft
        for (const s of [-1, 1]) {
          const at = TO.Q.rot(c.q, [s * 1.4, 0.9, 2.5]);
          fx.glow(c.p[0] + at[0], c.p[1] + at[1], c.p[2] + at[2], {
            n: 1, speed: 0.5, colour: "#c8fbff", size: 0.22, life: 0.3,
            vx: -c.v[0] * 0.6, vy: 0, vz: -c.v[2] * 0.6, grav: 0,
          });
        }
      }
      if (c.boost > 0) {
        const back = TO.Q.rot(c.q, [0, 0.15, -2.6]);
        fx.glow(c.p[0] + back[0], c.p[1] + back[1], c.p[2] + back[2], {
          n: 3,
          speed: 2,
          colour: TO.Models.EL[TO.Mission.PILOTS[m.pilot].el],
          size: 0.6,
          life: 0.35,
          vx: c.v[0] * 0.7,
          vy: 0,
          vz: c.v[2] * 0.7,
          grav: 0,
        });
      }
    }

    let lookYaw = 0;
    let lookPitch = 0;
    let lookIn = [0, 0];
    function cameraChase(m, dt) {
      const c = m.craft;
      // the right stick: swing the camera round (up to behind-the-front) and up or down, easing back when let go
      lookYaw += (lookIn[0] * Math.PI * 0.95 - lookYaw) * (1 - Math.exp(-dt * 8));
      lookPitch += (lookIn[1] - lookPitch) * (1 - Math.exp(-dt * 8));
      const speed = Math.hypot(c.v[0], c.v[2]);
      const fwd = TO.Q.rot(c.q, [0, 0, 1]);
      // aim along the motion when moving fast, along the nose when slow
      let hx = fwd[0];
      let hz = fwd[2];
      if (speed > 6) {
        const k = TO.clamp((speed - 6) / 12, 0, 0.6);
        hx = hx * (1 - k) + (c.v[0] / speed) * k;
        hz = hz * (1 - k) + (c.v[2] / speed) * k;
      }
      const hl = Math.hypot(hx, hz) || 1;
      hx /= hl;
      hz /= hl;
      if (Math.abs(lookYaw) > 0.001) {
        const cy = Math.cos(lookYaw);
        const sy = Math.sin(lookYaw);
        const nx = hx * cy + hz * sy;
        const nz = -hx * sy + hz * cy;
        hx = nx;
        hz = nz;
      }
      const dist = 7.5 + c.spec.half[2] + speed * 0.09;
      const height =
        2.8 + c.spec.half[2] * 0.4 + c.spec.rest * 0.8 + speed * 0.03 + lookPitch * 4;
      const want = new THREE.Vector3(
        c.p[0] - hx * dist,
        c.p[1] + height,
        c.p[2] - hz * dist,
      );
      const floor = groundY(want.x, want.z) + 1.6;
      if (want.y < floor) want.y = floor;
      if (c.flipped || c.air > 0.5) want.y = Math.max(want.y, c.p[1] + 3);
      const k = 1 - Math.exp(-dt * 5);
      camPos.lerp(want, k);
      const look = new THREE.Vector3(
        c.p[0] + hx * 5,
        c.p[1] + 1.1,
        c.p[2] + hz * 5,
      );
      camLook.lerp(look, 1 - Math.exp(-dt * 10));
      const wantFov =
        60 + TO.clamp(speed / 40, 0, 1) * 12 + (c.boost > 0 ? 8 : 0);
      fov += (wantFov - fov) * (1 - Math.exp(-dt * 3));
      fovKick *= Math.exp(-dt * 4);
      fov = Math.min(95, fov + fovKick * dt * 8);
    }
    function cameraOrbit(m, dt) {
      // the title's flyover: a slow circle about the craft, high and wide
      const c = m.craft;
      orbitA += dt * 0.07;
      const r = 60;
      const want = new THREE.Vector3(
        c.p[0] + Math.cos(orbitA) * r,
        c.p[1] + 28,
        c.p[2] + Math.sin(orbitA) * r,
      );
      want.y = Math.max(want.y, groundY(want.x, want.z) + 16);
      camPos.lerp(want, 1 - Math.exp(-dt * 1.5));
      camLook.lerp(
        new THREE.Vector3(c.p[0], c.p[1] + 2, c.p[2]),
        1 - Math.exp(-dt * 2),
      );
      fov += (55 - fov) * (1 - Math.exp(-dt * 2));
    }

    function frame(m, events, dt, mode) {
      t += dt;
      if (!m || !L) {
        renderer.render(scene, camera);
        return;
      }
      if (events && events.length) onEvents(m, events);
      syncWorld(m, dt);
      if (mode === "orbit") cameraOrbit(m, dt);
      else cameraChase(m, dt);
      shake = Math.max(0, shake - dt * 2.2);
      stillFlash = Math.max(0, stillFlash - dt);
      renderer.toneMappingExposure = baseExposure + stillFlash * 0.8;
      const s = shake * shake;
      camera.position.set(
        camPos.x + (Math.random() - 0.5) * s * 0.9,
        camPos.y + (Math.random() - 0.5) * s * 0.9,
        camPos.z + (Math.random() - 0.5) * s * 0.9,
      );
      camera.lookAt(camLook);
      // lean into the turn a touch, more the faster the craft carves
      if (mode !== "orbit" && m.craft) {
        const sp = Math.hypot(m.craft.v[0], m.craft.v[2]);
        const want =
          m.craft.air > 0.2 ? 0 : -(m.steer || 0) * TO.clamp(sp / 35, 0, 1) * 0.05;
        camRoll += (want - camRoll) * (1 - Math.exp(-dt * 4));
        camera.rotateZ(camRoll);
      }
      camera.fov = fov;
      camera.updateProjectionMatrix();
      // the sun's shadow box follows the craft
      const c = m.craft;
      sun.position.set(
        c.p[0] + sunDir.x * 200,
        c.p[1] + sunDir.y * 200,
        c.p[2] + sunDir.z * 200,
      );
      sun.target.position.set(c.p[0], c.p[1], c.p[2]);
      if (head.intensity) {
        const hf = TO.Q.rot(c.q, [0, 0.6, 2.2]);
        const ht = TO.Q.rot(c.q, [0, -2, 30]);
        head.position.set(c.p[0] + hf[0], c.p[1] + hf[1], c.p[2] + hf[2]);
        head.target.position.set(
          c.p[0] + ht[0],
          c.p[1] + ht[1],
          c.p[2] + ht[2],
        );
      }
      camFill.position.copy(camera.position);
      camFill.target.position.set(c.p[0], c.p[1], c.p[2]);
      L.update(m, t, dt);
      fx.step(dt);
      renderer.render(scene, camera);
    }

    const v3 = new THREE.Vector3();
    function project(x, y, z) {
      v3.set(x, y, z).project(camera);
      if (v3.z > 1) return null;
      const w = canvas.clientWidth;
      const h = canvas.clientHeight;
      return {
        x: (v3.x * 0.5 + 0.5) * w,
        y: (-v3.y * 0.5 + 0.5) * h,
        behind: false,
      };
    }
    /** The screen direction toward a world point, for edge arrows, even when it is behind the camera. */
    function bearing(x, z) {
      const fwd = new THREE.Vector3();
      camera.getWorldDirection(fwd);
      const a =
        Math.atan2(x - camera.position.x, z - camera.position.z) -
        Math.atan2(fwd.x, fwd.z);
      return Math.atan2(Math.sin(a), Math.cos(a));
    }

    return {
      renderer,
      scene,
      camera,
      setMission,
      frame,
      project,
      bearing,
      resize,
      fx,
      shakeBy: (n) => (shake = Math.min(1.2, shake + n)),
      look: (x, y) => (lookIn = [x || 0, y || 0]),
    };
  }

  TO.View = { make };
})(typeof window !== "undefined" ? window : globalThis);
