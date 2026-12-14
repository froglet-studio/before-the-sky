/* Contraptions lab — the view (round 3): the world in three dimensions, drawn with three.js (vendor/three.min.js).
   It only reads the sim. Its job is to make the physics easy to see: a strained part stretches, squeezes or bows; an
   infusion glows in its element's colour and brightens with what it shows; each face of a bent part shows which way
   it went; clamps are turnbuckles and bowstrings that move as you crank; field lines are beams; heat glows; current
   runs along wires; water stands in tanks; breaks spark. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const THREE = g.THREE;
  const COL = LAB.COLORS;
  const X = LAB.ETHER;
  const ELS = LAB.ELEMENTS;
  const hex = (c) => new THREE.Color(c);

  /* ── procedural textures: one small canvas per kind of surface ── */
  const texCache = {};
  function surface(kind) {
    if (texCache[kind]) return texCache[kind];
    const c = document.createElement("canvas");
    c.width = c.height = 128;
    const x = c.getContext("2d");
    const r = LAB.rng(kind.length * 977 + kind.charCodeAt(0));
    x.fillStyle = "#fff";
    x.fillRect(0, 0, 128, 128);
    const speck = (n, a, s) => {
      for (let i = 0; i < n; i++) {
        const v = Math.floor(r() * 255);
        x.fillStyle = `rgba(${v},${v},${v},${a})`;
        x.fillRect(r() * 128, r() * 128, s * (0.5 + r()), s * (0.5 + r()));
      }
    };
    if (kind === "wood") {
      for (let i = 0; i < 70; i++) {
        x.strokeStyle = `rgba(60,30,10,${0.05 + r() * 0.16})`;
        x.lineWidth = 0.5 + r() * 1.5;
        const y = r() * 128;
        x.beginPath();
        x.moveTo(0, y);
        x.bezierCurveTo(40, y + r() * 6 - 3, 90, y + r() * 6 - 3, 128, y + r() * 4 - 2);
        x.stroke();
      }
    } else if (kind === "stone") {
      speck(900, 0.12, 5);
      speck(60, 0.25, 2);
    } else if (kind === "metal") {
      for (let i = 0; i < 220; i++) {
        x.strokeStyle = `rgba(${r() > 0.5 ? 255 : 0},${r() > 0.5 ? 255 : 0},${r() > 0.5 ? 255 : 0},${0.03 + r() * 0.06})`;
        const y = r() * 128;
        x.beginPath();
        x.moveTo(0, y);
        x.lineTo(128, y);
        x.stroke();
      }
    } else if (kind === "cloth") {
      x.strokeStyle = "rgba(0,0,0,0.10)";
      for (let i = 0; i < 128; i += 4) {
        x.beginPath();
        x.moveTo(i, 0);
        x.lineTo(i, 128);
        x.moveTo(0, i);
        x.lineTo(128, i);
        x.stroke();
      }
      speck(200, 0.06, 3);
    } else if (kind === "lattice") {
      x.clearRect(0, 0, 128, 128);
      x.fillStyle = "#fff";
      for (let i = 0; i < 128; i += 16) {
        x.fillRect(i, 0, 5, 128);
        x.fillRect(0, i, 128, 5);
      }
    } else if (kind === "tyre") {
      // a wheel: a dark tread round the middle (chevrons, so its turning shows), a timber hub with spokes at each side
      x.fillStyle = "#2c2a2a";
      x.fillRect(0, 0, 128, 128);
      x.strokeStyle = "#4b4846";
      x.lineWidth = 3;
      for (let i = -16; i < 144; i += 16) {
        x.beginPath();
        x.moveTo(i, 40);
        x.lineTo(i + 10, 64);
        x.lineTo(i, 88);
        x.stroke();
      }
      for (const y0 of [0, 94]) {
        x.fillStyle = "#9a7748";
        x.fillRect(0, y0, 128, 34);
        x.fillStyle = "#5d4526";
        for (let i = 0; i < 128; i += 16) x.fillRect(i, y0, 4, 34);
      }
      x.fillStyle = "#d9b25a";
      x.fillRect(0, 33, 128, 3);
      x.fillRect(0, 92, 128, 3);
    } else if (kind === "leather") {
      // a stitched ball: three seams from pole to pole and one round the middle
      speck(260, 0.07, 4);
      x.strokeStyle = "rgba(40,20,8,0.55)";
      x.lineWidth = 2;
      for (const u of [0, 43, 86]) {
        x.beginPath();
        x.moveTo(u + 1, 0);
        x.lineTo(u + 1, 128);
        x.stroke();
      }
      x.beginPath();
      x.moveTo(0, 64);
      x.lineTo(128, 64);
      x.stroke();
      x.fillStyle = "rgba(255,240,210,0.7)";
      for (const u of [0, 43, 86]) for (let y = 4; y < 128; y += 8) x.fillRect(u - 3, y, 8, 1.5);
      for (let i = 2; i < 128; i += 8) x.fillRect(i, 60, 1.5, 8);
    } else speck(300, 0.05, 4);
    const t = new THREE.CanvasTexture(c);
    t.wrapS = t.wrapT = THREE.RepeatWrapping;
    t.colorSpace = THREE.SRGBColorSpace;
    t.anisotropy = 4;
    return (texCache[kind] = t);
  }
  // how each material looks: [surface, roughness, metalness, opacity]
  const LOOK = {
    timber: ["wood", 0.8, 0], oak: ["wood", 0.75, 0], ash: ["wood", 0.7, 0], cedar: ["wood", 0.8, 0], spruce: ["wood", 0.8, 0], reed: ["wood", 0.9, 0],
    rock: ["stone", 0.95, 0], stone: ["stone", 1, 0], soil: ["stone", 1, 0], terracotta: ["stone", 0.85, 0], lodestone: ["stone", 0.5, 0.6],
    metal: ["metal", 0.42, 0.85], steel: ["metal", 0.3, 0.9], copper: ["metal", 0.35, 0.9], lead: ["metal", 0.6, 0.7],
    felt: ["cloth", 1, 0], hide: ["cloth", 0.9, 0], silk: ["cloth", 0.6, 0], glass: ["plain", 0.08, 0, 0.42], crystal: ["plain", 0.1, 0, 0.8],
    acid: ["stone", 0.6, 0], base: ["stone", 0.6, 0],
  };
  function material(matName, o = {}) {
    const L = LOOK[matName] || ["plain", 0.8, 0];
    const m = new THREE.MeshStandardMaterial({
      color: hex(o.color || LAB.MATERIALS[matName].color),
      map: surface(o.surface || L[0]),
      roughness: L[1],
      metalness: L[2],
      transparent: (L[3] ?? 1) < 1 || !!o.alphaTest,
      opacity: L[3] ?? 1,
      alphaTest: o.alphaTest || 0,
      side: o.alphaTest ? THREE.DoubleSide : THREE.FrontSide,
    });
    m.emissive = new THREE.Color(0);
    return m;
  }
  let glowTex = null;
  function glow() {
    if (glowTex) return glowTex;
    const c = document.createElement("canvas");
    c.width = c.height = 128;
    const x = c.getContext("2d");
    const gr = x.createRadialGradient(64, 64, 0, 64, 64, 64);
    gr.addColorStop(0, "rgba(255,255,255,1)");
    gr.addColorStop(0.25, "rgba(255,255,255,0.55)");
    gr.addColorStop(0.6, "rgba(255,255,255,0.12)");
    gr.addColorStop(1, "rgba(255,255,255,0)");
    x.fillStyle = gr;
    x.fillRect(0, 0, 128, 128);
    return (glowTex = new THREE.CanvasTexture(c));
  }
  const sprite = (color, opacity = 1) =>
    new THREE.Sprite(new THREE.SpriteMaterial({ map: glow(), color: hex(color), transparent: true, opacity, blending: THREE.AdditiveBlending, depthWrite: false }));

  LAB.View = function (canvas) {
    const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: "high-performance" });
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 0.95;
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    const scene = new THREE.Scene();
    const camera = new THREE.PerspectiveCamera(52, 16 / 9, 0.1, 600);
    scene.fog = new THREE.Fog(0xd9c7b4, 70, 300);

    /* sky: a clear late afternoon. Bright enough to read every material, with a low warm sun for long shadows that show
       height and shape; glows are additive and still read against it */
    const sky = new THREE.Mesh(
      new THREE.SphereGeometry(400, 32, 16),
      new THREE.ShaderMaterial({
        side: THREE.BackSide,
        depthWrite: false,
        fog: false,
        uniforms: { sun: { value: new THREE.Vector3(-0.55, 0.42, 0.45).normalize() } },
        vertexShader: "varying vec3 d; void main(){ d = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }",
        fragmentShader: `varying vec3 d; uniform vec3 sun;
          void main(){
            float h = clamp(d.y, -0.2, 1.0);
            vec3 top = vec3(0.13,0.30,0.62), mid = vec3(0.42,0.60,0.86), hor = vec3(0.98,0.84,0.70);
            vec3 c = mix(hor, mid, smoothstep(0.0, 0.28, h));
            c = mix(c, top, smoothstep(0.2, 0.9, h));
            float s = max(dot(normalize(d), sun), 0.0);
            c += vec3(1.0,0.78,0.5) * (pow(s, 8.0) * 0.4 + pow(s, 500.0) * 4.0);
            c = mix(c, vec3(0.80,0.74,0.68), smoothstep(0.0, -0.12, d.y));
            float cl = sin(d.x * 9.0 + sin(d.z * 5.0) * 1.7) * sin(d.z * 7.0 + d.x * 3.0);
            c = mix(c, vec3(1.0,0.95,0.9), smoothstep(0.55, 0.95, cl) * smoothstep(0.02, 0.2, h) * (1.0 - smoothstep(0.3, 0.6, h)) * 0.5);
            gl_FragColor = vec4(c, 1.0);
          }`,
      }),
    );
    scene.add(sky);
    scene.add(new THREE.HemisphereLight(0xcfe0ff, 0x8a7458, 1.25));
    const sun = new THREE.DirectionalLight(0xffe9c8, 2.7);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    sun.shadow.camera.near = 1;
    sun.shadow.camera.far = 160;
    const SH = 34;
    Object.assign(sun.shadow.camera, { left: -SH, right: SH, top: SH, bottom: -SH });
    sun.shadow.bias = -0.0006;
    sun.shadow.normalBias = 0.03;
    scene.add(sun, sun.target);
    const fill = new THREE.DirectionalLight(0x9fb8f0, 0.55);
    fill.position.set(30, 25, -40);
    scene.add(fill);

    let W = null;
    let landMesh = null,
      landVersion = -1;
    const bodies = new Map(); // body → its drawing
    const jointsV = new Map(); // joint → its drawing
    const root = new THREE.Group(); // everything that belongs to the current world
    scene.add(root);
    const lampLights = [0, 1, 2, 3].map(() => {
      const l = new THREE.PointLight(0xffe2a8, 0, 14, 1.6);
      scene.add(l);
      return l;
    });
    let time = 0;

    /* ── the land ── */
    function buildLand() {
      const L = W.land;
      if (landMesh) {
        root.remove(landMesh);
        landMesh.geometry.dispose();
      }
      const geo = new THREE.BufferGeometry();
      const n = L.nx * L.nz;
      const pos = new Float32Array(n * 3),
        col = new Float32Array(n * 3),
        uv = new Float32Array(n * 2);
      const idx = new Uint32Array((L.nx - 1) * (L.nz - 1) * 6);
      let q = 0;
      for (let i = 0; i < L.nx - 1; i++)
        for (let k = 0; k < L.nz - 1; k++) {
          const a = i * L.nz + k,
            b = a + 1,
            c = a + L.nz,
            d = c + 1;
          idx[q++] = a;
          idx[q++] = b;
          idx[q++] = c;
          idx[q++] = b;
          idx[q++] = d;
          idx[q++] = c;
        }
      geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
      geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
      geo.setAttribute("uv", new THREE.BufferAttribute(uv, 2));
      geo.setIndex(new THREE.BufferAttribute(idx, 1));
      // a faint 1 m grid in the ground texture: a lab floor you can judge distances on
      const c = document.createElement("canvas");
      c.width = c.height = 256;
      const x = c.getContext("2d");
      x.fillStyle = "#fff";
      x.fillRect(0, 0, 256, 256);
      const r = LAB.rng(91);
      for (let i = 0; i < 2600; i++) {
        const v = 150 + Math.floor(r() * 105);
        x.fillStyle = `rgba(${v},${v},${v},0.25)`;
        x.fillRect(r() * 256, r() * 256, 1 + r() * 3, 1 + r() * 3);
      }
      x.strokeStyle = "rgba(0,0,0,0.16)";
      x.lineWidth = 2;
      x.strokeRect(0, 0, 256, 256);
      const t = new THREE.CanvasTexture(c);
      t.wrapS = t.wrapT = THREE.RepeatWrapping;
      t.colorSpace = THREE.SRGBColorSpace;
      t.anisotropy = 8;
      landMesh = new THREE.Mesh(geo, new THREE.MeshStandardMaterial({ vertexColors: true, map: t, roughness: 1, metalness: 0 }));
      landMesh.receiveShadow = true;
      root.add(landMesh);
      landVersion = -1;
    }
    function updateLand() {
      const L = W.land;
      if (landVersion === L.version) return;
      landVersion = L.version;
      const pos = landMesh.geometry.attributes.position.array,
        col = landMesh.geometry.attributes.color.array,
        uv = landMesh.geometry.attributes.uv.array;
      const grass = hex("#7f9a4e"),
        dry = hex("#a79a58"),
        rock = hex("#8f8676"),
        low = hex("#56683f"),
        paved = hex("#c9c0ae"),
        kerb = hex("#8d8577");
      const pv = L.paved; // a paved lab floor (looks only): [x0, z0, x1, z1]
      const c = new THREE.Color();
      for (let i = 0; i < L.nx; i++)
        for (let k = 0; k < L.nz; k++) {
          const a = i * L.nz + k;
          const h = L.h[a];
          pos[a * 3] = L.x0 + i * L.dx;
          pos[a * 3 + 1] = h;
          pos[a * 3 + 2] = L.z0 + k * L.dx;
          uv[a * 2] = (L.x0 + i * L.dx) / 1;
          uv[a * 2 + 1] = (L.z0 + k * L.dx) / 1;
          const hx = L.h[Math.min(L.nx - 1, i + 1) * L.nz + k] - L.h[Math.max(0, i - 1) * L.nz + k],
            hz = L.h[i * L.nz + Math.min(L.nz - 1, k + 1)] - L.h[i * L.nz + Math.max(0, k - 1)];
          const slope = Math.min(1, Math.hypot(hx, hz) / (2 * L.dx) / 1.2);
          const patch = 0.5 + 0.5 * Math.sin(i * 0.37 + Math.sin(k * 0.21) * 2) * Math.cos(k * 0.29);
          c.copy(grass).lerp(dry, patch * 0.5).lerp(rock, slope).lerp(low, Math.max(0, Math.min(1, -h / 6)));
          if (L.mat[a] === "stone") c.lerp(rock, 0.8);
          if (pv) {
            const X0 = L.x0 + i * L.dx,
              Z0 = L.z0 + k * L.dx;
            const d = Math.max(pv[0] - X0, X0 - pv[2], pv[1] - Z0, Z0 - pv[3]);
            if (d < 0.5) c.lerp(paved, Math.min(1, (0.5 - d) / 0.5) * (1 - slope));
            if (d > -0.8 && d < 0.3) c.lerp(kerb, 0.55); // a kerb of darker stone round the yard
          }
          col[a * 3] = c.r;
          col[a * 3 + 1] = c.g;
          col[a * 3 + 2] = c.b;
        }
      landMesh.geometry.attributes.position.needsUpdate = true;
      landMesh.geometry.attributes.color.needsUpdate = true;
      landMesh.geometry.attributes.uv.needsUpdate = true;
      landMesh.geometry.computeVertexNormals();
      landMesh.geometry.computeBoundingSphere();
      placeScenery();
    }
    /* trees along the edges of the land, tufts of grass and stones everywhere off the yard: looks only (nothing here is
       in the sim), there for scale and for the ground to slide past when you move */
    let scenery = null;
    function placeScenery() {
      const L = W.land;
      if (!scenery) {
        const mk = (geo, color, n, o = {}) => {
          const m = new THREE.InstancedMesh(geo, new THREE.MeshStandardMaterial({ color: hex(color), roughness: 1, flatShading: true, ...o }), n);
          m.castShadow = !o.noShadow;
          m.receiveShadow = true;
          m.frustumCulled = false;
          root.add(m);
          return m;
        };
        const trunk = new THREE.CylinderGeometry(0.16, 0.26, 1, 6);
        trunk.translate(0, 0.5, 0);
        const crown = new THREE.IcosahedronGeometry(1, 0);
        const tuft = new THREE.ConeGeometry(0.16, 0.42, 4);
        tuft.translate(0, 0.2, 0);
        const stone = new THREE.DodecahedronGeometry(0.3, 0);
        scenery = { trunk: mk(trunk, "#6b4a2c", 110), crownA: mk(crown, "#5f8a45", 110), crownB: mk(crown, "#7fa552", 110), tuft: mk(tuft, "#8fae58", 900, { noShadow: true }), stone: mk(stone, "#9a9284", 160) };
      }
      const r = LAB.rng(4242);
      const pv = L.paved;
      const xa = L.x0 + 3,
        xb = L.x0 + (L.nx - 1) * L.dx - 3,
        za = L.z0 + 2,
        zb = L.z0 + (L.nz - 1) * L.dx - 2;
      const M = new THREE.Matrix4(),
        Q = new THREE.Quaternion(),
        Pp = new THREE.Vector3(),
        Sc = new THREE.Vector3(),
        up = new THREE.Vector3(0, 1, 0);
      const set = (mesh, i, x, y, z, sx, sy, sz, yaw) => {
        Q.setFromAxisAngle(up, yaw);
        mesh.setMatrixAt(i, M.compose(Pp.set(x, y, z), Q, Sc.set(sx, sy, sz)));
      };
      // trees: only along the far edges, where nobody builds or drives
      for (let i = 0; i < 110; i++) {
        const edge = r() < 0.5;
        const x = xa + r() * (xb - xa);
        const z = edge ? za + r() * 7 : zb - r() * 7;
        const h = LAB.landH(L, x, z);
        const t = 2.2 + r() * 2.6,
          w = 1.3 + r() * 1.1,
          yaw = r() * 6.28;
        set(scenery.trunk, i, x, h - 0.1, z, 1 + r() * 0.5, t, 1 + r() * 0.5, yaw);
        set(scenery.crownA, i, x, h + t + w * 0.45, z, w, w * 1.05, w, yaw);
        set(scenery.crownB, i, x + (r() - 0.5) * w, h + t + w * 1.1, z + (r() - 0.5) * w, w * 0.66, w * 0.7, w * 0.66, yaw * 2);
      }
      const off = (x, z) => !pv || x < pv[0] - 0.6 || x > pv[2] + 0.6 || z < pv[1] - 0.6 || z > pv[3] + 0.6;
      for (let i = 0; i < 900; i++) {
        // most tufts near the middle of the land, where the eye is
        const x = i < 600 ? (r() + r() - 1) * 55 : xa + r() * (xb - xa),
          z = za + r() * (zb - za);
        const ok = off(x, z) && x > xa && x < xb;
        const k = 0.4 + r() * 0.7;
        set(scenery.tuft, i, x, ok ? LAB.landH(L, x, z) - 0.02 : -999, z, k, k * (0.7 + r()), k, r() * 6.28);
      }
      for (let i = 0; i < 160; i++) {
        // pebbles where you build and drive, boulders only out among the trees
        const far = i >= 100;
        const x = far ? xa + r() * (xb - xa) : (r() + r() - 1) * 60,
          z = far ? (r() < 0.5 ? za + r() * 7 : zb - r() * 7) : za + r() * (zb - za);
        const ok = off(x, z) && x > xa && x < xb;
        const k = far ? 1 + r() * 2.2 : 0.2 + r() * 0.3;
        set(scenery.stone, i, x, ok ? LAB.landH(L, x, z) - 0.08 * k : -999, z, k, k * (0.5 + r() * 0.4), k * (0.7 + r() * 0.6), r() * 6.28);
      }
      for (const m of Object.values(scenery)) m.instanceMatrix.needsUpdate = true;
    }

    /* ── bodies ── */
    function crystalGeo(b) {
      const geo = new THREE.OctahedronGeometry(1, 0);
      geo.scale(b.hw * 1.25, b.hh * 1.15, b.hd * 1.25);
      return geo;
    }
    function makeBody(b) {
      const sp = b.spec;
      const grp = new THREE.Group();
      const v = { b, grp, parts: {}, lastBend: 99 };
      let geo, mat;
      const long = Math.max(b.hw, b.hh);
      const bendable = b.shape === "box" && long / Math.min(b.hw, b.hh) >= 3 && !sp.container;
      if (b.crystal) {
        geo = crystalGeo(b);
        mat = new THREE.MeshStandardMaterial({ color: hex(COL[b.crystal.el]), roughness: 0.15, metalness: 0, transparent: true, opacity: 0.86, flatShading: true });
        mat.emissive = hex(COL[b.crystal.el]);
      } else if (b.shape === "circle") {
        geo = new THREE.SphereGeometry(b.r, 28, 18);
        const wheel = b.kind === "wheel" || (sp.depth && b.mat === "hide");
        if (wheel) geo.rotateX(Math.PI / 2); // the hubs on the axle's line
        mat = material(b.mat, wheel ? { surface: "tyre", color: "#ffffff" } : b.mat === "hide" ? { surface: "leather", color: "#b98a5a" } : {});
      } else if (b.mat === "silk") {
        // a gas envelope: drawn as the cushion its box holds
        geo = new THREE.SphereGeometry(1, 32, 20);
        geo.scale(b.hw * 1.12, b.hh * 1.12, b.hd * 1.12);
        mat = material("silk");
      } else if (sp.bladder || sp.f0) {
        geo = new THREE.SphereGeometry(1, 24, 16);
        geo.scale(b.hw * 1.1, b.hh * 1.1, b.hd * 1.1);
        mat = material("felt", { color: "#c58aa6" });
      } else {
        const sx = bendable && b.hw >= b.hh ? 14 : 1,
          sy = bendable && b.hh > b.hw ? 14 : 1;
        geo = new THREE.BoxGeometry(2 * b.hw, 2 * b.hh, 2 * b.hd, sx, sy, 1);
        if (sp.porous) mat = material(b.mat, { surface: "lattice", alphaTest: 0.5 });
        else mat = material(b.mat);
        if (sp.lamp || sp.glowW) {
          mat = material("glass", { color: "#fff3d6" });
          mat.depthWrite = false; // so the glow inside shows through the glass
        }
        if (sp.heat !== undefined) mat = material("stone", { color: "#4a3f3a" });
        if (b.kind === "vessel") mat = material("metal", { color: "#5c86c8" });
        // texture scale by size, so grain does not stretch
        const m2 = mat.map.clone();
        m2.needsUpdate = true;
        m2.repeat.set(Math.max(1, Math.round(long * 1.2)), 1);
        if (sp.porous) m2.repeat.set(Math.max(2, Math.round(b.hd * 2.2)), Math.max(2, Math.round(b.hh * 2.2)));
        mat.map = m2;
      }
      const mesh = new THREE.Mesh(geo, mat);
      mesh.castShadow = b.mat !== "glass";
      mesh.receiveShadow = true;
      grp.add(mesh);
      v.mesh = mesh;
      v.mat = mat;
      v.baseColor = mat.color.clone();
      v.bendable = bendable;
      if (bendable) v.base = geo.attributes.position.array.slice();
      // outline edges give every part a crisp shape
      if (b.shape === "box" && !sp.porous && b.mat !== "silk" && !sp.f0 && !b.crystal) {
        // (a bendable part's long edges are cut into as many pieces as its mesh, and bow with it)
        const e = new THREE.LineSegments(new THREE.EdgesGeometry(bendable ? geo : new THREE.BoxGeometry(2 * b.hw, 2 * b.hh, 2 * b.hd)), new THREE.LineBasicMaterial({ color: 0x0b1020, transparent: true, opacity: b.mat === "glass" ? 0.5 : 0.3 }));
        v.mesh.add(e);
        if (bendable) {
          v.edge = e;
          v.edgeBase = e.geometry.attributes.position.array.slice();
        }
      }
      // the aura: its element's colour, as bright as what it shows
      v.aura = sprite("#ffffff", 0);
      const ext = Math.max(b.hw || b.r, b.hh || b.r, b.hd || b.r);
      v.auraSize = ext * 2.6 + 0.5;
      grp.add(v.aura);
      // the two faces (the part's + and − sides): thin plates that light with each face's strain
      if (b.shape === "box" && !b.crystal && !sp.lamp && !sp.glowW && b.mat !== "silk" && b.kind !== "vessel" && !sp.wash && sp.heat === undefined) {
        const tall = b.hh > b.hw;
        v.faces = [1, -1].map((sg) => {
          const pg = tall ? new THREE.PlaneGeometry(2 * b.hd * 0.94, 2 * b.hh * 0.94) : new THREE.PlaneGeometry(2 * b.hw * 0.94, 2 * b.hd * 0.94);
          const pm = new THREE.MeshBasicMaterial({ color: 0xffffff, transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide });
          const p = new THREE.Mesh(pg, pm);
          if (tall) {
            p.rotation.y = (sg * Math.PI) / 2;
            p.position.x = sg * (b.hw + 0.004);
          } else {
            p.rotation.x = (-sg * Math.PI) / 2;
            p.position.y = sg * (b.hh + 0.004);
          }
          grp.add(p);
          return p;
        });
      }
      // the things some parts are
      if (b.crystal) {
        const core = sprite(COL[b.crystal.el], 0.9);
        core.scale.setScalar(0.9);
        grp.add(core);
        v.parts.core = core;
      }
      if (sp.lamp || sp.glowW) {
        // the halo is laid over the scene, not added to it: an added glow vanishes against pale ground in daylight
        const bulb = sprite("#ffab2e", 0);
        bulb.material.blending = THREE.NormalBlending;
        bulb.renderOrder = 3;
        grp.add(bulb);
        v.parts.bulb = bulb;
        // the core is drawn after the glass and the halo and writes no depth, so neither hides the other
        const fil = new THREE.Mesh(new THREE.SphereGeometry(Math.min(b.hw, b.hh) * 0.45, 12, 8), new THREE.MeshBasicMaterial({ color: 0x3a2a12, transparent: true, depthWrite: false, toneMapped: false }));
        fil.renderOrder = 4;
        grp.add(fil);
        v.parts.fil = fil;
      }
      if (sp.switch) {
        const cu = new THREE.MeshStandardMaterial({ color: 0xd08a5a, metalness: 0.8, roughness: 0.35 });
        for (const sx of [-1, 1]) {
          const post = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.07, 0.05), cu);
          post.position.set(sx * b.hw * 0.75, b.hh + 0.035, 0);
          grp.add(post);
        }
        const pivot = new THREE.Group();
        pivot.position.set(-b.hw * 0.75, b.hh + 0.06, 0);
        const blade = new THREE.Mesh(new THREE.BoxGeometry(b.hw * 1.7, 0.016, 0.03), cu);
        blade.position.set(b.hw * 0.85, 0, 0);
        const knob = new THREE.Mesh(new THREE.SphereGeometry(0.03, 10, 8), new THREE.MeshStandardMaterial({ color: 0x2a2320, roughness: 0.6 }));
        knob.position.set(b.hw * 1.7, 0.03, 0);
        pivot.add(blade, knob);
        grp.add(pivot);
        v.parts.blade = pivot;
        v.parts.bladeAt = 1;
      }
      if (sp.pane) {
        const gl = sprite("#fff1c2", 0);
        grp.add(gl);
        v.parts.paneGlow = gl;
      }
      if (sp.heat !== undefined) {
        const mouth = new THREE.Mesh(new THREE.BoxGeometry(b.hw * 1.2, b.hh * 0.7, 2 * b.hd + 0.02), new THREE.MeshBasicMaterial({ color: 0xff7a1c }));
        mouth.position.y = -b.hh * 0.25;
        grp.add(mouth);
        const fire = sprite("#ff8a2a", 0.85);
        fire.scale.setScalar(3.2);
        grp.add(fire);
        v.parts.fire = fire;
      }
      if (sp.wash) {
        const top = new THREE.Mesh(new THREE.BoxGeometry(2 * b.hw * 0.8, 0.02, 2 * b.hd * 0.8), new THREE.MeshBasicMaterial({ color: hex(LAB.MATERIALS[b.mat].color) }));
        top.position.y = b.hh + 0.011;
        grp.add(top);
        mat.color.set("#6a5a4a");
        v.baseColor = mat.color.clone();
        const gl = sprite(LAB.MATERIALS[b.mat].color, 0.5);
        gl.scale.setScalar(0.8);
        gl.position.y = b.hh + 0.1;
        grp.add(gl);
      }
      if (sp.lodestone) {
        const ring = new THREE.Mesh(new THREE.TorusGeometry(Math.max(b.hw, b.hh) * 1.25, 0.012, 6, 28), new THREE.MeshBasicMaterial({ color: 0x7fb6ff, transparent: true, opacity: 0.55 }));
        ring.rotation.x = Math.PI / 2;
        grp.add(ring);
        v.parts.ring = ring;
      }
      if (sp.container) {
        const lid = new THREE.LineSegments(new THREE.EdgesGeometry(new THREE.BoxGeometry(2 * b.hw * 1.01, 0.08, 2 * b.hd * 1.01)), new THREE.LineBasicMaterial({ color: 0x2a1a0c }));
        lid.position.y = b.hh * 0.55;
        grp.add(lid);
        // the room inside, drawn as a ghost the size it really is
        const room = new THREE.Mesh(new THREE.BoxGeometry(2 * b.hw, 2 * b.hh, 2 * b.hd), new THREE.MeshBasicMaterial({ color: hex(COL.S), transparent: true, opacity: 0.0, depthWrite: false, blending: THREE.AdditiveBlending }));
        const roomE = new THREE.LineSegments(new THREE.EdgesGeometry(new THREE.BoxGeometry(2 * b.hw, 2 * b.hh, 2 * b.hd)), new THREE.LineBasicMaterial({ color: hex(COL.S), transparent: true, opacity: 0.0 }));
        room.add(roomE);
        grp.add(room);
        v.parts.room = room;
        v.parts.roomE = roomE;
      }
      if (b.kind === "vessel") {
        const cab = new THREE.Mesh(new THREE.BoxGeometry(b.hw * 0.9, 0.42, b.hd * 1.5), material("glass", { color: "#bfe6ff" }));
        cab.position.set(-0.1, b.hh + 0.21, 0);
        grp.add(cab);
        const nose = new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.2, b.hd * 1.7), material("metal", { color: "#f2c14e" }));
        nose.position.set(b.hw - 0.1, 0.08, 0);
        nose.castShadow = true;
        grp.add(nose);
        const lampL = sprite("#fff2c0", 0.9);
        lampL.scale.setScalar(0.7);
        lampL.position.set(b.hw + 0.16, 0.08, b.hd * 0.6);
        const lampR = lampL.clone();
        lampR.position.z = -b.hd * 0.6;
        grp.add(lampL, lampR);
      }
      if (sp.mass === 70 && b.mat === "hide") {
        // the courier: a head, so it reads as a person
        const head = new THREE.Mesh(new THREE.SphereGeometry(0.2, 16, 12), material("hide", { color: "#e2b48c" }));
        head.position.y = b.hh + 0.16;
        head.castShadow = true;
        grp.add(head);
        mat.color.set("#7a5a8c");
        v.baseColor = mat.color.clone();
      }
      // a clock face on anything Time has touched: its hand turns at the part's own rate
      const dial = new THREE.Group();
      const ringM = new THREE.Mesh(new THREE.RingGeometry(0.11, 0.135, 28), new THREE.MeshBasicMaterial({ color: hex(COL.T), transparent: true, opacity: 0.95, side: THREE.DoubleSide, depthTest: false }));
      const handM = new THREE.Mesh(new THREE.PlaneGeometry(0.022, 0.11), new THREE.MeshBasicMaterial({ color: 0xffffff, side: THREE.DoubleSide, depthTest: false }));
      handM.geometry.translate(0, 0.055, 0);
      dial.add(ringM, handM);
      dial.visible = false;
      dial.renderOrder = 5;
      v.dial = dial;
      v.dialHand = handM;
      scene.add(dial);
      root.add(grp);
      return v;
    }
    function dropBody(v) {
      root.remove(v.grp);
      scene.remove(v.dial);
      v.grp.traverse((o) => {
        if (o.geometry) o.geometry.dispose();
      });
    }
    const tmpC = new THREE.Color();
    function drawBody(v, held, hot) {
      const b = v.b;
      const g = v.grp;
      g.position.set(b.x, b.y, b.z);
      g.quaternion.set(b.o[0], b.o[1], b.o[2], b.o[3]);
      // strain you can see: a stretched part is longer and thinner, a squeezed one shorter and fatter
      const st = Math.max(-1, Math.min(1, b.strain || 0));
      const tall = b.hh > b.hw;
      const lk = 1 + 0.1 * st,
        ck = 1 - 0.05 * st;
      if (b.shape === "box" && !b.crystal) v.mesh.scale.set(b.s * (tall ? ck : lk), b.s * (tall ? lk : ck), b.s * ck);
      else v.mesh.scale.setScalar(b.s);
      // a bow you can see: bent, the + face bulges out when it is the stretched one
      if (v.bendable) {
        const bd = Math.max(-1.2, Math.min(1.2, b.bend || 0));
        if (Math.abs(bd - v.lastBend) > 0.004) {
          v.lastBend = bd;
          const p = v.mesh.geometry.attributes.position.array;
          const L = Math.max(b.hw, b.hh);
          const amp = Math.min(0.2 * L, 0.06 + 0.1 * L) * bd;
          for (let i = 0; i < p.length; i += 3) {
            const u = (tall ? v.base[i + 1] : v.base[i]) / L;
            const off = amp * (1 - u * u);
            if (tall) p[i] = v.base[i] + off;
            else p[i + 1] = v.base[i + 1] + off;
          }
          v.mesh.geometry.attributes.position.needsUpdate = true;
          v.mesh.geometry.computeVertexNormals();
          if (v.edge) {
            const q = v.edge.geometry.attributes.position.array;
            for (let i = 0; i < q.length; i += 3) {
              const u = (tall ? v.edgeBase[i + 1] : v.edgeBase[i]) / L;
              const off = amp * (1 - u * u);
              if (tall) q[i] = v.edgeBase[i] + off;
              else q[i + 1] = v.edgeBase[i + 1] + off;
            }
            v.edge.geometry.attributes.position.needsUpdate = true;
          }
        }
      }
      // what it shows, by element
      const f = b.faces;
      const show = { M: Math.abs(Math.log(b.fM)) / 2.2, S: Math.abs(Math.log(b.s)) / 0.9, T: Math.abs(Math.log(b.rate)) / 2.3, C: f ? Math.min(1, (Math.abs(b.qb[0]) + Math.abs(b.qb[1])) / 3e-4) : 0 };
      if (b.spec.container) show.S = Math.abs(Math.log(b.room)) / 3.3;
      let dom = null,
        amt = 0,
        held0 = 0,
        hc = null;
      for (const el of ELS) {
        if (show[el] > amt) {
          amt = show[el];
          dom = el;
        }
        if (b.e[el] > held0) {
          held0 = b.e[el];
          hc = el;
        }
      }
      amt = Math.min(1, amt);
      const em = v.mat.emissive;
      em.setRGB(0, 0, 0);
      if (b.crystal) {
        const fill = b.crystal.store / Math.max(1, b.spec.store || 600);
        const pulse = Math.abs(b.strain) > X.shedThreshold ? 0.5 + 0.5 * Math.sin(time * 18) : 0;
        em.set(COL[b.crystal.el]).multiplyScalar(0.25 + 0.75 * fill + pulse * 0.6);
        v.mat.opacity = 0.5 + 0.4 * fill;
        v.parts.core.material.opacity = 0.25 + 0.75 * fill + pulse * 0.5;
        v.parts.core.scale.setScalar(0.5 + 0.8 * fill + pulse * 0.5);
      } else if (hc) {
        // infused: a tint of its element (held, it shows little; strained, it burns)
        const base = Math.min(0.18, 0.05 + held0 / 2500);
        em.set(COL[dom || hc]).multiplyScalar(base + amt * 0.85);
      }
      // heat
      if (b.temp > 60 && b.spec.heat === undefined) {
        const h = Math.min(1, (b.temp - 60) / 700);
        tmpC.setRGB(1, 0.32 + 0.4 * h, 0.05 + 0.3 * h * h);
        em.lerp(tmpC, Math.min(1, h * 1.4)).multiplyScalar(1 + h);
      }
      if (held) em.addScalar(0.1);
      if (hot && !held) em.addScalar(0.045);
      // doors: acid shows as a green sheen, base as a pale blue glaze
      v.mat.color.copy(v.baseColor);
      if (b.open > 0.02) v.mat.color.lerp(tmpC.set("#b6f04a"), 0.45 * Math.min(1, b.open));
      else if (b.open < -0.02) v.mat.color.lerp(tmpC.set("#bfeaff"), 0.5 * Math.min(1, -b.open));
      // aura
      const a = v.aura;
      const op = hc || b.crystal ? Math.min(0.75, amt * 0.7 + (b.lineF ? 0.25 * b.lineF : 0)) : b.lineF ? 0.3 * b.lineF : 0;
      a.visible = op > 0.01;
      if (a.visible) {
        a.material.opacity = op * (0.85 + 0.15 * Math.sin(time * 5 + b.id));
        a.material.color.set(COL[dom || hc || "M"]);
        a.scale.setScalar(v.auraSize * b.s * (0.8 + 0.5 * amt));
      }
      // faces: which side went which way. Stretched lights warm-white over the element; squeezed stays dark
      if (v.faces) {
        const el = dom || hc;
        for (let i = 0; i < 2; i++) {
          const p = v.faces[i];
          let o = 0;
          if (el && f) {
            const sg = i === 0 ? f.sp : f.sm; // this face's strain
            if (el === "C") o = Math.min(0.9, Math.abs(b.qb[i] + b.qf[i]) / 1.5e-4);
            else o = Math.min(0.85, Math.max(0, sg) * 0.6 * Math.min(1, b.e[el] / 40));
            if (el === "C") p.material.color.set(b.qb[i] + b.qf[i] >= 0 ? "#ffe9a0" : "#7fb0ff");
            else p.material.color.set(COL[el]);
          }
          p.material.opacity = o;
          p.visible = o > 0.02;
        }
      }
      // lamps, panes, forges, rings, rooms
      if (v.parts.blade) {
        v.parts.bladeAt += ((b.on ? 0 : 1) - v.parts.bladeAt) * 0.35; // the blade swings over
        v.parts.blade.rotation.z = v.parts.bladeAt * 1.1;
      }
      if (v.parts.bulb) {
        // a glow lamp on a bent bar gives a tenth of a watt to a few watts: 0.1 W is a plain glow, 1.5 W is full
        const P = b.lightP || 0;
        const k = Math.min(1, Math.pow(P / 1.5, 0.45));
        const hot = Math.sqrt(k);
        v.parts.bulb.material.opacity = k > 0.02 ? Math.min(1, 0.3 + 0.9 * k) : 0;
        v.parts.bulb.scale.setScalar(0.9 + 3.2 * k);
        v.parts.fil.material.color.setRGB(0.23 + 0.77 * hot, 0.16 + 0.8 * hot, 0.07 + 0.7 * hot);
        v.parts.fil.scale.setScalar(1 + 0.6 * k);
        // lit, the glass itself goes amber, so the lamp reads as on from any side and against any ground
        em.setRGB(k, k * 0.55, k * 0.08);
        v.mat.color.setRGB(1, 0.953 - 0.42 * k, 0.839 - 0.7 * k); // from clear cream to amber
        v.mat.opacity = 0.42 + 0.2 * k;
      }
      if (v.parts.paneGlow) {
        const k = Math.min(1, Math.sqrt((b.glow || 0) / 6));
        v.parts.paneGlow.material.opacity = k * 0.9;
        v.parts.paneGlow.scale.setScalar(0.6 + 2 * k);
        if (k > 0.02) em.setRGB(k, k * 0.9, k * 0.6);
        // light held inside shows as a slow shimmer
        const kept = b.store ? Math.min(1, b.store.length / 200) : 0;
        if (kept > 0 && k < 0.05) em.set(COL.T).multiplyScalar(0.25 + 0.45 * kept * (0.6 + 0.4 * Math.sin(time * 2)));
      }
      if (v.parts.fire) v.parts.fire.material.opacity = 0.6 + 0.25 * Math.sin(time * 9 + b.id);
      if (v.parts.ring) v.parts.ring.material.opacity = 0.3 + (b.lineF ? 0.6 : 0.15 * Math.sin(time * 2 + b.id));
      if (v.parts.room) {
        const r = Math.cbrt(Math.max(1e-3, b.room));
        v.parts.room.scale.setScalar(r);
        const o = Math.abs(r - 1) > 0.03 ? 0.5 : 0;
        v.parts.roomE.material.opacity = o;
        v.parts.room.material.opacity = o * 0.12;
      }
      // rhythm: a part that is being sung to shakes
      if (b.osc && b.osc.A > 0.01) {
        const k = 1 + 0.12 * b.osc.A * Math.sin(time * b.osc.f * 2 * Math.PI);
        v.mesh.scale.multiplyScalar(k);
      }
      if (b.spec.pitch && b.soundP > 0) g.position.y += 0.012 * Math.sin(time * 90);
      // the clock face
      const dial = v.dial;
      const showDial = b.e.T > 0 || Math.abs(Math.log(b.rate)) > 0.02;
      dial.visible = showDial && !b.crystal;
      if (dial.visible) {
        const up = Math.max(b.hw || b.r, b.hh || b.r, b.hd || b.r) * b.s;
        dial.position.set(b.x, b.y + Math.min(up, (b.hh || b.r) * b.s + 0.25) + 0.12, b.z);
        dial.quaternion.copy(camera.quaternion);
        v.dialHand.rotation.z = -b.age * Math.PI;
      }
    }

    /* ── joints ── */
    const steel = new THREE.MeshStandardMaterial({ color: 0x8e9aa8, roughness: 0.35, metalness: 0.9 });
    const dark = new THREE.MeshStandardMaterial({ color: 0x2b2f3a, roughness: 0.6, metalness: 0.5 });
    const ropeMat = new THREE.MeshStandardMaterial({ color: 0xcdb98a, roughness: 1 });
    const cyl = new THREE.CylinderGeometry(1, 1, 1, 8, 1);
    cyl.rotateX(Math.PI / 2); // along z, so lookAt lays it between two points
    const vA = new THREE.Vector3(),
      vB = new THREE.Vector3(),
      vC = new THREE.Vector3();
    function seg(mesh, a, b, r) {
      vA.set(a[0], a[1], a[2]);
      vB.set(b[0], b[1], b[2]);
      const l = vA.distanceTo(vB);
      mesh.position.copy(vA).add(vB).multiplyScalar(0.5);
      mesh.scale.set(r, r, Math.max(l, 1e-4));
      if (l > 1e-6) mesh.lookAt(vB);
    }
    function makeJoint(j) {
      const grp = new THREE.Group();
      const v = { j, grp, segs: [] };
      if (j.mech === "rope" || j.kind === "wire") {
        const wire = j.kind === "wire";
        v.mat = wire ? new THREE.MeshStandardMaterial({ color: 0xd08a5a, roughness: 0.4, metalness: 0.8, emissive: 0x000000 }) : ropeMat;
        for (let i = 0; i < 10; i++) {
          const m = new THREE.Mesh(cyl, v.mat);
          m.castShadow = !wire;
          grp.add(m);
          v.segs.push(m);
        }
        if (wire) {
          v.spark = sprite("#ffe9a0", 0);
          v.spark.scale.setScalar(0.35);
          grp.add(v.spark);
        }
        if (j.winch) {
          v.drum = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.11, 0.2, 12), steel);
          v.drum.rotation.x = Math.PI / 2;
          grp.add(v.drum);
        }
      } else if (j.kind === "hinge") {
        v.pin = new THREE.Mesh(cyl, steel);
        grp.add(v.pin);
      } else if (j.kind === "weld") {
        v.bolt = new THREE.Mesh(new THREE.BoxGeometry(0.13, 0.13, 0.13), dark);
        grp.add(v.bolt);
      } else if (j.kind === "tension") {
        // a turnbuckle: a threaded bar through a collar, with a tommy bar that turns as it is wound
        v.bar = new THREE.Mesh(cyl, steel);
        v.collar = new THREE.Mesh(new THREE.BoxGeometry(0.2, 0.2, 0.2), dark);
        v.tommy = new THREE.Mesh(new THREE.CylinderGeometry(0.022, 0.022, 0.46, 6), steel);
        v.gauge = sprite("#ffffff", 0.8);
        v.gauge.scale.setScalar(0.45);
        v.collar.add(v.tommy);
        grp.add(v.bar, v.collar, v.gauge);
      } else if (j.kind === "bend") {
        // a bowstring across the hollow side, and a windlass at its middle
        v.string = [0, 1].map(() => {
          const m = new THREE.Mesh(cyl, ropeMat);
          grp.add(m);
          return m;
        });
        v.collar = new THREE.Mesh(new THREE.BoxGeometry(0.16, 0.16, 0.16), dark);
        v.tommy = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.4, 6), steel);
        v.collar.add(v.tommy);
        v.gauge = sprite("#ffffff", 0.8);
        v.gauge.scale.setScalar(0.45);
        grp.add(v.collar, v.gauge);
      }
      root.add(grp);
      return v;
    }
    function drawJoint(v, target) {
      const j = v.j;
      const [pa, pb] = LAB.jointPoints(j);
      if (v.segs.length) {
        // a rope hangs slack below its length and pulls straight at it; a wire always sags a little
        const l = Math.hypot(pa[0] - pb[0], pa[1] - pb[1], pa[2] - pb[2]);
        const slack = Math.max(0, j.L - l);
        const sag = j.kind === "wire" ? Math.min(0.5, 0.12 + 0.25 * Math.sqrt(slack)) : Math.min(2, 0.6 * Math.sqrt(slack * Math.max(l, 0.3)));
        const n = v.segs.length;
        let prev = pa;
        for (let i = 1; i <= n; i++) {
          const t = i / n;
          const p = [pa[0] + (pb[0] - pa[0]) * t, pa[1] + (pb[1] - pa[1]) * t - sag * 4 * t * (1 - t), pa[2] + (pb[2] - pa[2]) * t];
          const floor = LAB.landH(W.land, p[0], p[2]) + 0.02;
          if (p[1] < floor && i < n) p[1] = floor;
          seg(v.segs[i - 1], prev, p, j.kind === "wire" ? 0.012 : 0.028);
          prev = p;
        }
        if (j.kind === "wire") {
          const I = Math.abs(j.I || 0);
          const k = Math.min(1, Math.sqrt(I / 0.02));
          v.mat.emissive.setRGB(k, k * 0.75, k * 0.25);
          v.spark.material.opacity = k;
          const t = (time * (1 + 3 * k)) % 1;
          const tt = (j.I || 0) >= 0 ? t : 1 - t;
          v.spark.position.set(pa[0] + (pb[0] - pa[0]) * tt, pa[1] + (pb[1] - pa[1]) * tt - sag * 4 * tt * (1 - tt), pa[2] + (pb[2] - pa[2]) * tt);
        }
        if (v.drum) {
          v.drum.position.set(pb[0], pb[1], pb[2]);
          v.drum.rotation.z = -j.L * 6;
          v.drum.material = target ? hi : steel;
        }
        return;
      }
      if (v.pin) {
        const a = LAB.vec.qrot(j.A.o, j.axA[0], j.axA[1], j.axA[2]);
        const e = j.A.kind === "vessel" ? 0.3 : 0.24;
        seg(v.pin, [pa[0] - a[0] * e, pa[1] - a[1] * e, pa[2] - a[2] * e], [pa[0] + a[0] * e, pa[1] + a[1] * e, pa[2] + a[2] * e], 0.045);
        return;
      }
      if (v.bolt) {
        v.bolt.position.set(pa[0], pa[1], pa[2]);
        v.bolt.quaternion.set(j.A.o[0], j.A.o[1], j.A.o[2], j.A.o[3]);
        return;
      }
      const A = j.A;
      const set = j.set || 0;
      const gc = set >= 0 ? tmpC.set("#ffb36b") : tmpC.set("#7fc4ff");
      if (v.bar) {
        // from the part's middle out through the joint: the line it is pulled or pushed along
        const d = [pa[0] - A.x, pa[1] - A.y, pa[2] - A.z];
        const l = Math.hypot(d[0], d[1], d[2]) || 1;
        const u = [d[0] / l, d[1] / l, d[2] / l];
        const out = 0.34 + 0.12 * set;
        seg(v.bar, [pa[0] - u[0] * 0.12, pa[1] - u[1] * 0.12, pa[2] - u[2] * 0.12], [pa[0] + u[0] * out, pa[1] + u[1] * out, pa[2] + u[2] * out], 0.03);
        v.collar.position.set(pa[0] + u[0] * 0.1, pa[1] + u[1] * 0.1, pa[2] + u[2] * 0.1);
        v.collar.lookAt(pa[0] + u[0], pa[1] + u[1], pa[2] + u[2]);
        v.tommy.rotation.z = set * 9;
        v.gauge.position.set(pa[0] + u[0] * (out + 0.1), pa[1] + u[1] * (out + 0.1), pa[2] + u[2] * (out + 0.1));
      } else if (v.string) {
        // ends of the part along its long axis, and the string pulled off its hollow face
        const tall = A.hh > A.hw;
        const L = Math.max(A.hw, A.hh) * A.s;
        const e0 = LAB.toWorld(A, tall ? 0 : -L, tall ? -L : 0, 0),
          e1 = LAB.toWorld(A, tall ? 0 : L, tall ? L : 0, 0);
        const n = LAB.faceNormal(A);
        const off = -(0.1 + 0.34 * Math.abs(set)) * Math.sign(set || 1) * Math.min(1.5, L);
        const mid = [(e0[0] + e1[0]) / 2 + n[0] * off, (e0[1] + e1[1]) / 2 + n[1] * off, (e0[2] + e1[2]) / 2 + n[2] * off];
        seg(v.string[0], e0, mid, 0.014);
        seg(v.string[1], mid, e1, 0.014);
        v.collar.position.set(mid[0], mid[1], mid[2]);
        v.collar.quaternion.set(A.o[0], A.o[1], A.o[2], A.o[3]);
        v.tommy.rotation.x = set * 9;
        v.gauge.position.set(mid[0] + n[0] * Math.sign(off) * 0.2, mid[1] + n[1] * Math.sign(off) * 0.2, mid[2] + n[2] * Math.sign(off) * 0.2);
      }
      if (v.gauge) {
        v.gauge.material.color.copy(gc);
        v.gauge.material.opacity = 0.15 + 0.85 * Math.abs(set);
        v.gauge.scale.setScalar(0.25 + 0.5 * Math.abs(set) + (target ? 0.25 + 0.1 * Math.sin(time * 8) : 0));
        v.collar.material = target ? hi : dark;
      }
    }
    const hi = new THREE.MeshStandardMaterial({ color: 0xfff0b0, roughness: 0.4, metalness: 0.3, emissive: 0x9a6a10 });

    /* ── field lines ── */
    const beamPool = [];
    const beamGroup = new THREE.Group();
    scene.add(beamGroup);
    const coneGeo = new THREE.ConeGeometry(1, 1, 28, 1, true);
    coneGeo.translate(0, -0.5, 0); // apex at the origin, opening down −y
    coneGeo.rotateX(-Math.PI / 2); // …now opening along +z, for lookAt
    const beamTex = (() => {
      const c = document.createElement("canvas");
      c.width = 8;
      c.height = 128;
      const x = c.getContext("2d");
      for (let i = 0; i < 128; i++) {
        const a = 0.25 + 0.75 * Math.pow(0.5 + 0.5 * Math.sin((i / 128) * Math.PI * 8), 3);
        x.fillStyle = `rgba(255,255,255,${a})`;
        x.fillRect(0, i, 8, 1);
      }
      const t = new THREE.CanvasTexture(c);
      t.wrapS = t.wrapT = THREE.RepeatWrapping;
      return t;
    })();
    function beam(i) {
      while (beamPool.length <= i) {
        const tex = beamTex.clone();
        tex.needsUpdate = true;
        const m = new THREE.Mesh(coneGeo, new THREE.MeshBasicMaterial({ map: tex, transparent: true, opacity: 0.3, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide }));
        const core = new THREE.Mesh(cyl, new THREE.MeshBasicMaterial({ transparent: true, opacity: 0.8, blending: THREE.AdditiveBlending, depthWrite: false }));
        beamGroup.add(m, core);
        beamPool.push({ m, core, tex });
      }
      return beamPool[i];
    }
    function drawBeams() {
      const bs = (W && W.beams) || [];
      for (let i = 0; i < Math.max(bs.length, beamPool.length); i++) {
        const B = bs[i];
        if (!B) {
          if (beamPool[i]) beamPool[i].m.visible = beamPool[i].core.visible = false;
          continue;
        }
        const v = beam(i);
        const c = COL[B.el] || "#ffffff";
        const l = Math.hypot(B.p1[0] - B.p0[0], B.p1[1] - B.p0[1], B.p1[2] - B.p0[2]);
        v.m.visible = !B.channel;
        v.core.visible = true;
        v.core.material.color.set(c);
        v.core.material.opacity = (B.channel ? 0.9 : 0.35) * (0.4 + 0.6 * B.a);
        seg(v.core, B.p0, B.p1, B.channel ? (B.rail ? 0.07 : 0.11) : 0.03);
        if (!B.channel) {
          v.m.position.set(B.p0[0], B.p0[1], B.p0[2]);
          v.m.lookAt(B.p1[0], B.p1[1], B.p1[2]);
          const r = Math.tan(X.lineCone) * l;
          v.m.scale.set(r, r, l);
          v.m.material.color.set(c);
          v.m.material.opacity = 0.1 + 0.3 * B.a;
          v.tex.repeat.set(1, Math.max(1, l / 2));
          v.tex.offset.y = -time * 0.9;
        }
      }
    }

    /* ── tanks, pipes, flags (scene furniture the sim keeps as numbers) ── */
    let furniture = null;
    function buildFurniture() {
      if (furniture) scene.remove(furniture.grp);
      furniture = { grp: new THREE.Group(), tanks: [], flags: [], pipes: [] };
      scene.add(furniture.grp);
      const glass = new THREE.MeshStandardMaterial({ color: 0xbfe6f0, transparent: true, opacity: 0.18, roughness: 0.05, depthWrite: false });
      for (const t of W.tanks || []) {
        const d = t.area / t.w;
        const z = t.z || 0;
        const shell = new THREE.Mesh(new THREE.BoxGeometry(t.w, 1.6, d), glass);
        shell.position.set(t.x, t.floor + 0.8, z);
        const edge = new THREE.LineSegments(new THREE.EdgesGeometry(new THREE.BoxGeometry(t.w, 1.6, d)), new THREE.LineBasicMaterial({ color: 0xd8f4ff, transparent: true, opacity: 0.6 }));
        edge.position.copy(shell.position);
        const water = new THREE.Mesh(new THREE.BoxGeometry(t.w * 0.97, 1, d * 0.97), new THREE.MeshStandardMaterial({ color: 0x3f8fd8, transparent: true, opacity: 0.72, roughness: 0.1, metalness: 0.1 }));
        const stand = new THREE.Mesh(new THREE.BoxGeometry(t.w * 0.9, Math.max(0.02, t.floor), d * 0.9), material("stone"));
        stand.position.set(t.x, t.floor / 2, z);
        stand.castShadow = true;
        furniture.grp.add(shell, edge, water, stand);
        furniture.tanks.push({ t, water, z });
      }
      for (const p of W.pumps || []) {
        const m = new THREE.MeshStandardMaterial({ color: 0x9aa7b4, roughness: 0.4, metalness: 0.8 });
        const a = new THREE.Mesh(cyl, m),
          b = new THREE.Mesh(cyl, m);
        furniture.grp.add(a, b);
        const drops = [0, 1, 2, 3, 4].map(() => {
          const s = sprite("#7fc8ff", 0);
          s.scale.setScalar(0.3);
          furniture.grp.add(s);
          return s;
        });
        furniture.pipes.push({ p, a, b, drops });
      }
      for (const f of (W.parts && W.parts.flags) || []) {
        const pole = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.03, f.y + 0.6, 6), steel);
        pole.position.set(f.x, (f.y + 0.6) / 2, f.z || 0);
        const cloth = new THREE.Mesh(new THREE.PlaneGeometry(1.1, 0.5, 10, 1), new THREE.MeshStandardMaterial({ color: 0xf2c14e, side: THREE.DoubleSide, roughness: 0.9 }));
        cloth.geometry.translate(0.55, 0, 0);
        cloth.position.set(f.x, f.y + 0.3, f.z || 0);
        cloth.castShadow = true;
        furniture.grp.add(pole, cloth);
        furniture.flags.push({ f, cloth, base: cloth.geometry.attributes.position.array.slice() });
      }
    }
    function drawFurniture() {
      for (const { t, water, z } of furniture.tanks) {
        const h = Math.max(0.005, t.level);
        water.scale.y = h;
        water.position.set(t.x, t.floor + h / 2, z);
      }
      for (const { p, a, b, drops } of furniture.pipes) {
        const bl = p.bladder;
        const z0 = p.from.z || 0,
          z1 = p.to.z || 0;
        const from = [p.from.x, p.from.floor + 0.15, z0],
          to = [p.to.x, p.to.floor + 1.5, z1];
        seg(a, from, [bl.x, bl.y, bl.z], 0.06);
        seg(b, [bl.x, bl.y, bl.z], to, 0.06);
        const k = Math.min(1, (p.flow || 0) / 0.004);
        drops.forEach((s, i) => {
          const u = (time * 0.8 + i / drops.length) % 1;
          const P = u < 0.5 ? [from[0] + (bl.x - from[0]) * u * 2, from[1] + (bl.y - from[1]) * u * 2, from[2] + (bl.z - from[2]) * u * 2] : [bl.x + (to[0] - bl.x) * (u - 0.5) * 2, bl.y + (to[1] - bl.y) * (u - 0.5) * 2, bl.z + (to[2] - bl.z) * (u - 0.5) * 2];
          s.position.set(P[0], P[1], P[2]);
          s.material.opacity = k;
        });
      }
      for (const { f, cloth, base } of furniture.flags) {
        const u = LAB.windAt(W, f.x, f.y, f.z || 0);
        f.shown = u;
        const k = Math.min(1, Math.abs(u) / 25);
        const p = cloth.geometry.attributes.position.array;
        for (let i = 0; i < p.length; i += 3) {
          const x = base[i];
          // limp in still air (it hangs), flat out and fluttering in a gale
          p[i] = x * (0.25 + 0.75 * k);
          p[i + 1] = base[i + 1] - x * (1 - k) * 0.8;
          p[i + 2] = Math.sin(x * 7 - time * (4 + 16 * k)) * 0.08 * x * k;
        }
        cloth.geometry.attributes.position.needsUpdate = true;
        cloth.rotation.y = u >= 0 ? 0 : Math.PI;
      }
    }

    /* ── particles: sparks, dust, motes, wind streaks ── */
    const NP = 900;
    const pGeo = new THREE.BufferGeometry();
    const pPos = new Float32Array(NP * 3),
      pCol = new Float32Array(NP * 3);
    pGeo.setAttribute("position", new THREE.BufferAttribute(pPos, 3));
    pGeo.setAttribute("color", new THREE.BufferAttribute(pCol, 3));
    const pts = new THREE.Points(pGeo, new THREE.PointsMaterial({ size: 0.16, map: glow(), vertexColors: true, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false, sizeAttenuation: true }));
    pts.frustumCulled = false;
    scene.add(pts);
    const P = Array.from({ length: NP }, () => ({ life: 0, max: 1, p: [0, -99, 0], v: [0, 0, 0], c: [1, 1, 1], g: 0, drag: 0 }));
    let pNext = 0;
    const prng = LAB.rng(1234); // looks only: never the sim's stream
    function emit(p, v, c, life, grav = 0, drag = 0) {
      const q = P[pNext];
      pNext = (pNext + 1) % NP;
      q.p = [p[0], p[1], p[2]];
      q.v = [v[0], v[1], v[2]];
      q.c = c;
      q.life = q.max = life;
      q.g = grav;
      q.drag = drag;
    }
    const rgb = (h) => {
      const c = hex(h);
      return [c.r, c.g, c.b];
    };
    function burst(p, color, n, speed, life = 0.6, grav = 6) {
      const c = rgb(color);
      for (let i = 0; i < n; i++) {
        const a = prng() * Math.PI * 2,
          e = prng() * 2 - 1,
          s = speed * (0.3 + 0.7 * prng());
        const r = Math.sqrt(1 - e * e);
        emit(p, [Math.cos(a) * r * s, Math.abs(e) * s + 0.5, Math.sin(a) * r * s], c, life * (0.5 + prng()), grav, 1.5);
      }
    }
    function stepParticles(dt) {
      for (let i = 0; i < NP; i++) {
        const q = P[i];
        if (q.life <= 0) {
          pPos[i * 3 + 1] = -999;
          continue;
        }
        q.life -= dt;
        q.v[1] -= q.g * dt;
        const k = Math.max(0, 1 - q.drag * dt);
        q.v[0] *= k;
        q.v[1] *= k;
        q.v[2] *= k;
        q.p[0] += q.v[0] * dt;
        q.p[1] += q.v[1] * dt;
        q.p[2] += q.v[2] * dt;
        const f = Math.max(0, q.life / q.max);
        pPos[i * 3] = q.p[0];
        pPos[i * 3 + 1] = q.p[1];
        pPos[i * 3 + 2] = q.p[2];
        pCol[i * 3] = q.c[0] * f;
        pCol[i * 3 + 1] = q.c[1] * f;
        pCol[i * 3 + 2] = q.c[2] * f;
      }
      pGeo.attributes.position.needsUpdate = true;
      pGeo.attributes.color.needsUpdate = true;
    }
    let lastEvent = 0;
    function ambientParticles(dt, focus) {
      // events: breaks, conversions, crushes
      for (; lastEvent < W.events.length; lastEvent++) {
        const e = W.events[lastEvent];
        if (e.type === "break" && e.p) burst(e.p, "#ffe2a0", 26, 5);
        if (e.type === "convert") {
          const b = W.bodies.find((o) => o.id === e.body);
          if (b) burst([b.x, b.y, b.z], COL[e.to], 14, 2.5, 0.8, 0);
        }
      }
      for (const h of W.hits || []) if (h.v > 2.5) burst(h.p, "#d8c8a8", Math.min(18, 3 + h.v * 2), Math.min(5, h.v * 0.6), 0.5, 5);
      for (const b of W.bodies) {
        const ext = Math.max(b.hw || b.r, b.hh || b.r) * b.s;
        // fading, seen: each unit that leaks out of a part leaves it as one slow mote
        if (b.faded && b.faded !== b.fadeSeen) {
          burst([b.x, b.y + ext * 0.5, b.z], COL[b.fadeEl], Math.min(6, b.faded - (b.fadeSeen || 0)), 0.5, 1.8, -0.6);
          b.fadeSeen = b.faded;
        }
        // the bill, seen: units a part spends on its own rise leave it as motes that drift up and away
        if (b.billed && b.billed !== b.billSeen) {
          burst([b.x, b.y + ext * 0.6, b.z], COL[b.billEl], Math.min(12, 2 + (b.billed - (b.billSeen || 0))), 1.6, 1.1, -1.5);
          b.billSeen = b.billed;
        }
        // a crystal shedding or drawing: motes between it and what it feeds
        if (b.crystal && Math.abs(b.strain) > X.shedThreshold && prng() < 0.5) {
          const nb = LAB.neighbours(W, b);
          if (nb.length) {
            const o = nb[Math.floor(prng() * nb.length)];
            const from = b.strain > 0 ? b : o,
              to = b.strain > 0 ? o : b;
            const d = [to.x - from.x, to.y - from.y, to.z - from.z];
            emit([from.x + (prng() - 0.5) * 0.2, from.y + (prng() - 0.5) * 0.3, from.z + (prng() - 0.5) * 0.2], [d[0] * 2, d[1] * 2, d[2] * 2], rgb(COL[b.crystal.el === "O" ? ELS[Math.floor(prng() * 4)] : b.crystal.el]), 0.5, 0, 0);
          }
        }
        if (b.crystal) continue;
        // Mass shown: heavy things shed embers that fall; light ones, motes that rise
        const lm = Math.log(b.fM);
        if (Math.abs(lm) > 0.25 && prng() < Math.min(0.6, Math.abs(lm) * 0.2)) {
          emit([b.x + (prng() - 0.5) * 2 * ext, b.y + (prng() - 0.5) * 0.3, b.z + (prng() - 0.5) * 2 * (b.hd || b.r)], [0, lm > 0 ? -1.8 : 1.2, 0], rgb(COL.M), 0.9, lm > 0 ? 3 : -0.6, 0.5);
        }
        // a slide: streaks behind
        if (b.sliding && prng() < 0.8) {
          const d = b.slideDir || [1, 0, 0];
          emit([b.x - d[0] * 0.3, b.y + (prng() - 0.5) * ext, b.z - d[2] * 0.3], [-d[0] * 3, -d[1] * 3, -d[2] * 3], rgb(COL.S), 0.5, 0, 1);
          b.sliding = 0;
        }
        // heat shimmer and sparks off hot things
        if (b.temp > 250 && prng() < 0.12) emit([b.x + (prng() - 0.5) * 2 * (b.hw || b.r), b.y + (b.hh || b.r), b.z + (prng() - 0.5) * 2 * (b.hd || b.r)], [(prng() - 0.5) * 0.4, 1.2 + prng(), (prng() - 0.5) * 0.4], [1, 0.5, 0.15], 0.9, -0.5, 0.3);
        // charge on a face crackles
        if (b.faces && Math.abs(b.qb[0] + b.qf[0]) > 6e-5 && prng() < 0.25) {
          const n = LAB.faceNormal(b);
          const e = Math.min(b.hw, b.hh) * b.s;
          const s = prng() < 0.5 ? 1 : -1;
          emit([b.x + n[0] * e * s + (prng() - 0.5) * ext, b.y + n[1] * e * s, b.z + n[2] * e * s + (prng() - 0.5) * (b.hd || 0.1)], [n[0] * s * 0.8, n[1] * s * 0.8 + 0.3, n[2] * s * 0.8], s * (b.qb[0] + b.qf[0]) > 0 ? [1, 0.9, 0.5] : [0.45, 0.65, 1], 0.35, 0, 0);
        }
        // a wash dripping
        if (Math.abs(b.open) > 0.3 && prng() < 0.04) emit([b.x + (prng() - 0.5) * ext, b.y - (b.hh || b.r) * 0.5, b.z], [0, -0.4, 0], b.open > 0 ? [0.7, 0.95, 0.3] : [0.5, 0.85, 1], 0.7, 3, 0);
        // sound: rings of motes off a singing reed
        if (b.spec.pitch && b.soundP > 0 && prng() < 0.5) {
          const a = prng() * Math.PI * 2;
          emit([b.x, b.y, b.z], [Math.cos(a) * 2.2, Math.sin(a) * 2.2, (prng() - 0.5) * 2], [0.9, 0.95, 1], 0.5, 0, 0.5);
        }
      }
      // field lines: motes run down every beam
      for (const B of W.beams || []) {
        if (prng() > 0.7 * B.a + 0.1) continue;
        const d = [B.p1[0] - B.p0[0], B.p1[1] - B.p0[1], B.p1[2] - B.p0[2]];
        const l = Math.hypot(d[0], d[1], d[2]) || 1;
        const sp = B.channel ? 0.05 : 0.25;
        emit([B.p0[0], B.p0[1], B.p0[2]], [(d[0] / l) * 7 + (prng() - 0.5) * 7 * sp, (d[1] / l) * 7 + (prng() - 0.5) * 7 * sp, (d[2] / l) * 7 + (prng() - 0.5) * 7 * sp], rgb(COL[B.el] || "#fff"), Math.min(1.6, l / 7), 0, 0);
      }
      // the wind, where there is one: streaks that slow in a lee, so shelter is something you see
      if (W.wind) {
        for (let i = 0; i < 5; i++) {
          const p = [focus[0] - Math.sign(W.wind) * (10 + prng() * 16), 0.3 + prng() * 5.5, focus[2] + (prng() - 0.5) * 22];
          p[1] += LAB.landH(W.land, p[0], p[2]);
          const q = P[pNext];
          emit(p, [W.wind, 0, 0], [0.75, 0.82, 0.95], 2.2, 0, 0);
          q.wind = true;
        }
        for (const q of P) if (q.life > 0 && q.wind) q.v[0] = LAB.windAt(W, q.p[0], q.p[1], q.p[2]);
      }
    }

    /* ── the hand's marks ── */
    const reticle = new THREE.Mesh(new THREE.RingGeometry(0.1, 0.14, 28), new THREE.MeshBasicMaterial({ color: 0xffffff, transparent: true, opacity: 0.9, side: THREE.DoubleSide, depthTest: false }));
    reticle.renderOrder = 9;
    scene.add(reticle);
    const planLine = new THREE.Mesh(cyl, new THREE.MeshBasicMaterial({ color: 0xfff0b0, transparent: true, opacity: 0.9, depthTest: false }));
    planLine.renderOrder = 9;
    const planDot = sprite("#fff0b0", 0.95);
    planDot.material.depthTest = false;
    planDot.renderOrder = 9;
    scene.add(planLine, planDot);
    const cutMark = sprite("#ff6b5a", 0.95);
    cutMark.material.depthTest = false;
    scene.add(cutMark);
    const zUp = new THREE.Vector3(0, 0, 1);

    function setWorld(w) {
      W = w;
      for (const v of bodies.values()) dropBody(v);
      bodies.clear();
      for (const v of jointsV.values()) root.remove(v.grp);
      jointsV.clear();
      for (const q of P) q.life = 0;
      lastEvent = W.events.length;
      buildLand();
      buildFurniture();
    }

    /** draw one frame. cam: { pos, target }. hand: the tools' hand, plus { plan, cut, held, hot } */
    function render(dt, cam, hand) {
      time += dt;
      if (!W) return;
      updateLand();
      // bodies
      const seen = new Set();
      for (const b of W.bodies) {
        let v = bodies.get(b);
        if (!v) bodies.set(b, (v = makeBody(b)));
        seen.add(b);
        drawBody(v, W.grab && W.grab.b === b, hand && hand.hit && hand.hit.b === b);
      }
      for (const [b, v] of bodies)
        if (!seen.has(b)) {
          dropBody(v);
          bodies.delete(b);
        }
      const seenJ = new Set();
      for (const j of W.joints) {
        let v = jointsV.get(j);
        if (!v) jointsV.set(j, (v = makeJoint(j)));
        seenJ.add(j);
        drawJoint(v, hand && hand.crank === j);
      }
      for (const [j, v] of jointsV)
        if (!seenJ.has(j)) {
          root.remove(v.grp);
          jointsV.delete(j);
        }
      drawBeams();
      drawFurniture();
      // lamps that are lit cast real light (the four brightest)
      const lit = W.bodies.filter((b) => (b.lightP || 0) > 0.03 || (b.glow || 0) > 0.5 || b.spec.heat !== undefined).sort((a, c) => (c.lightP || c.glow || 20) - (a.lightP || a.glow || 20));
      lampLights.forEach((l, i) => {
        const b = lit[i];
        if (!b) {
          l.intensity = 0;
          return;
        }
        l.position.set(b.x, b.y + 0.1, b.z);
        const Pw = b.spec.heat !== undefined ? 30 : (b.spec.lamp ? 8 : 1) * (b.lightP || 0) || b.glow || 0; // a glow lamp is bright for its watts
        l.intensity = Math.min(60, 6 * Math.sqrt(Pw)) * (b.spec.heat !== undefined ? 0.8 + 0.2 * Math.sin(time * 11) : 1);
        l.color.set(b.spec.heat !== undefined ? 0xff7a2a : 0xffe2a8);
      });
      // camera, sun and shadows follow the eye
      camera.position.set(cam.pos[0], cam.pos[1], cam.pos[2]);
      camera.lookAt(cam.target[0], cam.target[1], cam.target[2]);
      sky.position.copy(camera.position);
      sun.target.position.set(cam.target[0], cam.target[1], cam.target[2]);
      sun.position.set(cam.target[0] - 44, cam.target[1] + 36, cam.target[2] + 36);
      ambientParticles(dt, cam.target);
      stepParticles(dt);
      // the hand
      const hit = hand && hand.hit;
      reticle.visible = !!hit && !(W.grab && true);
      if (reticle.visible) {
        reticle.position.set(hit.p[0] + hit.n[0] * 0.02, hit.p[1] + hit.n[1] * 0.02, hit.p[2] + hit.n[2] * 0.02);
        reticle.quaternion.setFromUnitVectors(zUp, vC.set(hit.n[0], hit.n[1], hit.n[2]));
        reticle.material.color.set(hit.b && !hit.b.fixed ? 0xffffff : 0x9fb0c8);
      }
      const plan = hand && hand.plan;
      planLine.visible = planDot.visible = !!plan;
      if (plan) {
        const a = plan.pa || (plan.A ? [plan.A.x, plan.A.y, plan.A.z] : plan.p);
        seg(planLine, a, plan.p, 0.018);
        planDot.position.set(plan.p[0], plan.p[1], plan.p[2]);
        planDot.scale.setScalar(0.35 + 0.08 * Math.sin(time * 9));
        const c = plan.kind === "wire" ? "#d08a5a" : plan.kind === "tension" || plan.kind === "bend" ? "#ffb36b" : "#fff0b0";
        planLine.material.color.set(c);
        planDot.material.color.set(c);
      }
      const cut = hand && hand.cut;
      cutMark.visible = !!cut;
      if (cut) {
        const [pa, pb] = LAB.jointPoints(cut);
        cutMark.position.set((pa[0] + pb[0]) / 2, (pa[1] + pb[1]) / 2, (pa[2] + pb[2]) / 2);
        cutMark.scale.setScalar(0.3 + 0.06 * Math.sin(time * 10));
      }
      renderer.render(scene, camera);
    }
    function resize(w, h, dpr) {
      renderer.setPixelRatio(dpr);
      renderer.setSize(w, h, false);
      camera.aspect = w / h;
      camera.updateProjectionMatrix();
    }
    /** the ray through a point of the screen (−1 … 1 each way): [origin, direction] */
    function ray(nx, ny) {
      vA.set(nx, ny, 0.5).unproject(camera);
      vB.copy(vA).sub(camera.position).normalize();
      return [[camera.position.x, camera.position.y, camera.position.z], [vB.x, vB.y, vB.z]];
    }
    /** where a world point lands on the screen: [x, y] in 0 … 1, or null if behind the eye */
    function project(p) {
      vA.set(p[0], p[1], p[2]).project(camera);
      if (vA.z > 1 || vA.z < -1) return null;
      return [(vA.x + 1) / 2, (1 - vA.y) / 2];
    }
    return { setWorld, render, resize, ray, project, burst, camera, renderer };
  };
})(typeof window !== "undefined" ? window : globalThis);
