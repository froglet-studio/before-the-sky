/* Tumult: Overland — the land as you see it: the heightfield mesh drawn as a game board (a faint hex grid and
   contour lines over painted country), the marks and posts drawn into the ground itself, the mountains around
   the bowl, the water and the sky.

     const L = TO.LandView.make(scene, land)
     L.update(m, t)            rebuild what the land's reshaping touched; feed the marks and posts to the shader

   The view may use Math.random: nothing it does reaches the sim. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const THREE = g.THREE;
  const MAX_ZONES = 32;
  const MAX_POSTS = 10;

  // a little deterministic noise for the view's own variety
  const hash = (x, y) => {
    const s = Math.sin(x * 127.1 + y * 311.7) * 43758.5453;
    return s - Math.floor(s);
  };
  const vnoise = (x, y) => {
    const i = Math.floor(x);
    const j = Math.floor(y);
    const fx = x - i;
    const fy = y - j;
    const u = fx * fx * (3 - 2 * fx);
    const v = fy * fy * (3 - 2 * fy);
    const a = hash(i, j);
    const b = hash(i + 1, j);
    const c = hash(i, j + 1);
    const d = hash(i + 1, j + 1);
    return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
  };

  const C = (s) => new THREE.Color(s);
  const PAL = {
    wet: C("#7d6440"),
    sand: C("#e2bf7a"),
    grassLo: C("#93ad57"),
    grassHi: C("#6d9447"),
    dry: C("#c7a868"),
    bloom: C("#a68ad6"),
    rock: C("#a45a3a"),
    rockDeep: C("#6b3528"),
    top: C("#d8c9e6"),
    rim: C("#5d4b72"),
    scar: C("#3a2a2e"),
    fresh: C("#b97a4a"),
  };
  const tmp = new THREE.Color();

  function colourAt(land, i, j, out) {
    const N = land.n;
    const k = j * N + i;
    const h = land.hts[k];
    const base = land.base[k];
    const x = i * land.cell;
    const z = j * land.cell;
    const n = normalAt(land, i, j);
    const slope = 1 - n[1];
    const w = land.water;
    const vary = vnoise(x / 23, z / 23);
    const vary2 = vnoise(x / 7 + 40, z / 7 - 10);
    if (h < w + 0.4) out.copy(PAL.wet);
    else if (h < w + 2.2) out.copy(PAL.sand);
    else {
      out.copy(PAL.grassLo).lerp(PAL.grassHi, TO.clamp((h - 10) / 14, 0, 1));
      out.lerp(PAL.dry, TO.clamp(vary * 1.6 - 0.6, 0, 1) * 0.8);
      // mesa tops: pale stone
      if (base > 26) out.lerp(PAL.top, TO.clamp((base - 26) / 6, 0, 0.9));
    }
    // steep ground is bare rock
    if (slope > 0.12) out.lerp(PAL.rock, TO.clamp((slope - 0.12) * 6, 0, 1));
    if (slope > 0.3) out.lerp(PAL.rockDeep, TO.clamp((slope - 0.3) * 4, 0, 1));
    // the rim fades into the mountains' colour
    const e = Math.min(x, z, land.size - x, land.size - z);
    if (e < 40) out.lerp(PAL.rim, ((40 - e) / 40) * 0.7);
    // scars: dug ground is scorched, raised ground is fresh earth
    const dh = h - base;
    if (dh < -0.25) out.lerp(PAL.scar, TO.clamp(-dh / 1.6, 0, 0.85));
    else if (dh > 0.25) out.lerp(PAL.fresh, TO.clamp(dh / 2.5, 0, 0.8));
    // a touch of grain
    const gr = 0.94 + hash(i, j) * 0.1;
    out.r *= gr;
    out.g *= gr;
    out.b *= gr;
    return out;
  }
  function normalAt(land, i, j) {
    const N = land.n;
    const H = land.hts;
    const at = (a, b) =>
      H[Math.min(N - 1, Math.max(0, b)) * N + Math.min(N - 1, Math.max(0, a))];
    const dx = (at(i + 1, j) - at(i - 1, j)) / (2 * land.cell);
    const dz = (at(i, j + 1) - at(i, j - 1)) / (2 * land.cell);
    const l = Math.hypot(dx, 1, dz);
    return [-dx / l, 1 / l, -dz / l];
  }

  const GROUND_VERT = `
    varying vec3 vWorld;
  `;
  const GROUND_FRAG = `
    varying vec3 vWorld;
    uniform vec4 uZones[${MAX_ZONES}];
    uniform int uZoneN;
    uniform vec4 uPosts[${MAX_POSTS}];
    uniform int uPostN;
    uniform float uFill;
    uniform float uTime;
    uniform float uFlash;
    uniform vec3 uCraft;
    float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
    float vn(vec2 p) {
      vec2 i = floor(p);
      vec2 f = fract(p);
      vec2 u = f * f * (3.0 - 2.0 * f);
      return mix(mix(h21(i), h21(i + vec2(1.0, 0.0)), u.x), mix(h21(i + vec2(0.0, 1.0)), h21(i + vec2(1.0, 1.0)), u.x), u.y);
    }
    float hexEdge(vec2 uv) {
      vec2 r = vec2(1.0, 1.7320508);
      vec2 h = r * 0.5;
      vec2 a = mod(uv, r) - h;
      vec2 b = mod(uv - h, r) - h;
      vec2 gv = dot(a, a) < dot(b, b) ? a : b;
      vec2 p = abs(gv);
      return 0.5 - max(dot(p, normalize(r)), p.x);
    }
    vec3 kindColour(float k) {
      if (k < 1.5) return vec3(1.0, 0.45, 0.12);   // biter: ember
      if (k < 2.5) return vec3(1.0, 0.18, 0.85);   // stinger: magenta
      return vec3(1.0, 0.12, 0.16);                // brute: crimson
    }
  `;
  const GROUND_COLOUR = `
    vec3 zEm = vec3(0.0);
    {
      // grain and blossom, drawn per pixel so they stay crisp up close (and give the eye speed to read)
      float grass = smoothstep(0.02, 0.12, diffuseColor.g - diffuseColor.r);
      float n1 = vn(vWorld.xz * 0.8);
      float n2 = vn(vWorld.xz * 3.1 + 17.0);
      float n3 = vn(vWorld.xz * 11.0 - 5.0);
      diffuseColor.rgb *= 0.86 + 0.14 * n1 + 0.1 * n2 * grass + 0.06 * n3;
      float bloom = smoothstep(0.66, 0.69, vn(vWorld.xz / 9.0 + 40.0)) * smoothstep(0.35, 0.55, n2);
      diffuseColor.rgb = mix(diffuseColor.rgb, mix(vec3(0.55, 0.42, 0.85), vec3(0.95, 0.6, 0.85), n3), bloom * grass * 0.85);
      // the board: a faint hex grid (8 m) and contour lines every 2 m, fading with distance
      float dist = length(vWorld - cameraPosition);
      float fade = 1.0 - smoothstep(60.0, 220.0, dist);
      float he = hexEdge(vWorld.xz / 8.0);
      float hw = fwidth(vWorld.x / 8.0) * 1.2;
      float hex = 1.0 - smoothstep(0.0, hw + 0.012, he);
      float hc = vWorld.y / 2.0;
      float cl = abs(fract(hc - 0.5) - 0.5) / max(fwidth(hc), 1e-4);
      float contour = 1.0 - min(cl, 1.0);
      diffuseColor.rgb *= 1.0 - (hex * 0.16 + contour * 0.12) * fade;

      // signal posts: a ring you must be inside at the downbeat
      for (int i = 0; i < ${MAX_POSTS}; i++) {
        if (i >= uPostN) break;
        vec4 p = uPosts[i];
        float d = distance(vWorld.xz, p.xy);
        float ring = 1.0 - smoothstep(0.0, 0.45, abs(d - p.z));
        float ang = atan(vWorld.z - p.y, vWorld.x - p.x);
        if (p.w > 0.5) {
          zEm += vec3(1.0, 0.62, 0.15) * ring * 0.9;
          diffuseColor.rgb = mix(diffuseColor.rgb, vec3(1.0, 0.85, 0.5), step(d, p.z) * 0.12);
        } else {
          float dash = step(0.5, fract(ang * 6.0 + uTime * 0.25));
          zEm += vec3(0.05, 0.55, 0.75) * ring * dash * 0.9;
          diffuseColor.rgb = mix(diffuseColor.rgb, vec3(0.1, 0.6, 0.75), ring * dash * 0.8);
          float inside = step(d, p.z);
          zEm += vec3(0.02, 0.25, 0.32) * inside * (0.05 + 0.12 * uFill);
        }
      }

      // the foes' marks
      for (int i = 0; i < ${MAX_ZONES}; i++) {
        if (i >= uZoneN) break;
        vec4 z = uZones[i];
        float planted = step(10.0, z.w);
        float kind = z.w - planted * 10.0;
        vec3 kc = kindColour(kind);
        float d = distance(vWorld.xz, z.xy);
        float r = z.z;
        float ring = 1.0 - smoothstep(0.0, 0.5, abs(d - r));
        float inside = step(d, r);
        float ang = atan(vWorld.z - z.y, vWorld.x - z.x);
        if (planted < 0.5) {
          ring = 1.0 - smoothstep(0.2, 0.75, abs(d - r));
          diffuseColor.rgb = mix(diffuseColor.rgb, kc, ring * step(0.45, fract(ang * 5.0 / 3.14159 + uTime * 0.6)) * 0.7);
          // aimed but not set: a dashed, turning outline
          float dash = step(0.45, fract(ang * 5.0 / 3.14159 + uTime * 0.6));
          zEm += kc * ring * dash * 0.9;
          diffuseColor.rgb = mix(diffuseColor.rgb, kc * 0.5, inside * 0.08);
        } else {
          // set: a solid ring, and hatching that fills toward the downbeat
          float hatch = step(0.5, fract((vWorld.x + vWorld.z) * 0.35 - uTime * 1.5));
          float filled = step(d, r * uFill);
          zEm += kc * ring * (1.6 + uFlash * 3.0);
          zEm += kc * inside * (0.18 + filled * hatch * 0.55 + uFlash * 1.5);
          diffuseColor.rgb = mix(diffuseColor.rgb, kc * 0.35, inside * 0.35);
        }
      }
    }
  `;

  function groundMaterial(uniforms) {
    const mat = new THREE.MeshStandardMaterial({
      vertexColors: true,
      roughness: 0.92,
      metalness: 0.0,
    });
    mat.onBeforeCompile = (sh) => {
      Object.assign(sh.uniforms, uniforms);
      sh.vertexShader =
        GROUND_VERT +
        sh.vertexShader.replace(
          "#include <project_vertex>",
          "#include <project_vertex>\n  vWorld = (modelMatrix * vec4(transformed, 1.0)).xyz;",
        );
      sh.fragmentShader =
        GROUND_FRAG +
        sh.fragmentShader
          .replace(
            "#include <color_fragment>",
            "#include <color_fragment>\n" + GROUND_COLOUR,
          )
          .replace(
            "#include <emissivemap_fragment>",
            "#include <emissivemap_fragment>\n  totalEmissiveRadiance += zEm;",
          );
    };
    return mat;
  }

  /* ── the land mesh ── */
  function buildGround(land, mat) {
    const N = land.n;
    const geo = new THREE.BufferGeometry();
    const pos = new Float32Array(N * N * 3);
    const nor = new Float32Array(N * N * 3);
    const col = new Float32Array(N * N * 3);
    const idx = new Uint32Array((N - 1) * (N - 1) * 6);
    let q = 0;
    for (let j = 0; j < N - 1; j++)
      for (let i = 0; i < N - 1; i++) {
        const a = j * N + i;
        const b = a + 1;
        const c = a + N;
        const d = c + 1;
        idx[q++] = a;
        idx[q++] = c;
        idx[q++] = b;
        idx[q++] = b;
        idx[q++] = c;
        idx[q++] = d;
      }
    geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
    geo.setAttribute("normal", new THREE.BufferAttribute(nor, 3));
    geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
    geo.setIndex(new THREE.BufferAttribute(idx, 1));
    const mesh = new THREE.Mesh(geo, mat);
    mesh.receiveShadow = true;
    mesh.frustumCulled = false;
    fillRegion(land, geo, 0, 0, N - 1, N - 1);
    geo.computeBoundingSphere();
    return mesh;
  }
  function fillRegion(land, geo, i0, j0, i1, j1) {
    const N = land.n;
    const pos = geo.attributes.position.array;
    const nor = geo.attributes.normal.array;
    const col = geo.attributes.color.array;
    i0 = Math.max(0, i0 - 1);
    j0 = Math.max(0, j0 - 1);
    i1 = Math.min(N - 1, i1 + 1);
    j1 = Math.min(N - 1, j1 + 1);
    for (let j = j0; j <= j1; j++)
      for (let i = i0; i <= i1; i++) {
        const k = j * N + i;
        pos[k * 3] = i * land.cell;
        pos[k * 3 + 1] = land.hts[k];
        pos[k * 3 + 2] = j * land.cell;
        const n = normalAt(land, i, j);
        nor[k * 3] = n[0];
        nor[k * 3 + 1] = n[1];
        nor[k * 3 + 2] = n[2];
        colourAt(land, i, j, tmp);
        col[k * 3] = tmp.r;
        col[k * 3 + 1] = tmp.g;
        col[k * 3 + 2] = tmp.b;
      }
    for (const name of ["position", "normal", "color"]) {
      const at = geo.attributes[name];
      at.updateRange.offset = j0 * N * 3;
      at.updateRange.count = (j1 - j0 + 1) * N * 3;
      at.needsUpdate = true;
    }
  }

  /* ── the mountains around the bowl: a skirt that starts at the land's own edge and climbs away ── */
  function buildSkirt(land) {
    const N = land.n;
    const S = land.size;
    const ring = [];
    // the land's boundary, walked once around, with each point's outward direction
    for (let i = 0; i < N - 1; i++) ring.push([i, 0, 0, -1]);
    for (let j = 0; j < N - 1; j++) ring.push([N - 1, j, 1, 0]);
    for (let i = N - 1; i > 0; i--) ring.push([i, N - 1, 0, 1]);
    for (let j = N - 1; j > 0; j--) ring.push([0, j, -1, 0]);
    const D = [0, 6, 16, 32, 56, 90, 140, 210, 300, 420, 580, 800, 1100];
    const R = ring.length;
    const K = D.length;
    const pos = new Float32Array(R * K * 3);
    const col = new Float32Array(R * K * 3);
    const near = C("#5d4b72");
    const far = C("#8b6f9c");
    const snow = C("#f1e4f0");
    const c = new THREE.Color();
    ring.forEach(([i, j, ox, oz], r) => {
      const x0 = i * land.cell;
      const z0 = j * land.cell;
      const h0 = land.hts[j * N + i];
      // corners bend outward smoothly: blend toward the radial direction from the middle
      const rx = x0 - S / 2;
      const rz = z0 - S / 2;
      const rl = Math.hypot(rx, rz) || 1;
      for (let k = 0; k < K; k++) {
        const d = D[k];
        const blend = TO.clamp(d / 200, 0, 1);
        let dx = ox * (1 - blend) + (rx / rl) * blend;
        let dz = oz * (1 - blend) + (rz / rl) * blend;
        const dl = Math.hypot(dx, dz) || 1;
        dx /= dl;
        dz /= dl;
        const x = x0 + dx * d;
        const z = z0 + dz * d;
        const a = Math.atan2(rz, rx);
        const ridge =
          vnoise(a * 9 + 3, d / 160) * 0.65 + vnoise(a * 31, d / 60) * 0.35;
        const climb = Math.pow(TO.clamp(d / 700, 0, 1), 0.7);
        const h =
          h0 + climb * (40 + ridge * 230) + (k ? (hash(r, k) - 0.5) * 6 : 0);
        const q = (r * K + k) * 3;
        pos[q] = x;
        pos[q + 1] = h;
        pos[q + 2] = z;
        c.copy(near).lerp(far, TO.clamp(d / 600, 0, 1));
        if (h > 190 + ridge * 40)
          c.lerp(snow, TO.clamp((h - 190 - ridge * 40) / 40, 0, 1));
        col[q] = c.r;
        col[q + 1] = c.g;
        col[q + 2] = c.b;
      }
    });
    const idx = [];
    for (let r = 0; r < R; r++) {
      const r2 = (r + 1) % R;
      for (let k = 0; k < K - 1; k++) {
        const a = r * K + k;
        const b = r2 * K + k;
        idx.push(a, a + 1, b, b, a + 1, b + 1);
      }
    }
    let geo = new THREE.BufferGeometry();
    geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
    geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
    geo.setIndex(idx);
    geo = geo.toNonIndexed(); // faceted: the mountains are deliberately low-poly
    geo.computeVertexNormals();
    const mesh = new THREE.Mesh(
      geo,
      new THREE.MeshStandardMaterial({
        vertexColors: true,
        flatShading: true,
        roughness: 1,
        side: THREE.DoubleSide,
      }),
    );
    mesh.receiveShadow = false;
    return mesh;
  }

  /* ── water ── */
  function buildWater(land, uniforms) {
    const geo = new THREE.PlaneGeometry(2400, 2400, 1, 1);
    geo.rotateX(-Math.PI / 2);
    const mat = new THREE.MeshStandardMaterial({
      color: "#1c7f8c",
      roughness: 0.12,
      metalness: 0.15,
      transparent: true,
      opacity: 0.72,
    });
    mat.onBeforeCompile = (sh) => {
      sh.uniforms.uTime = uniforms.uTime;
      sh.vertexShader =
        "varying vec3 vWorld;\n" +
        sh.vertexShader.replace(
          "#include <project_vertex>",
          "#include <project_vertex>\n  vWorld = (modelMatrix * vec4(transformed, 1.0)).xyz;",
        );
      sh.fragmentShader =
        "varying vec3 vWorld;\nuniform float uTime;\n" +
        sh.fragmentShader
          .replace(
            "#include <normal_fragment_maps>",
            `#include <normal_fragment_maps>
            {
              vec2 p = vWorld.xz;
              float a = sin(p.x * 0.35 + uTime * 1.3) + sin(p.y * 0.42 - uTime * 1.1) + sin((p.x + p.y) * 0.9 + uTime * 2.1) * 0.4;
              float b = cos(p.x * 0.31 - uTime * 0.9) + cos(p.y * 0.38 + uTime * 1.4) + cos((p.x - p.y) * 1.1 - uTime * 1.7) * 0.4;
              normal = normalize(normal + (viewMatrix * vec4(a * 0.06, 0.0, b * 0.06, 0.0)).xyz);
            }`,
          )
          .replace(
            "#include <emissivemap_fragment>",
            `#include <emissivemap_fragment>
            {
              float glint = pow(max(0.0, sin(vWorld.x * 2.1 + uTime * 2.0) * sin(vWorld.z * 1.9 - uTime * 1.6)), 30.0);
              totalEmissiveRadiance += vec3(0.5, 0.85, 0.95) * glint * 0.08;
            }`,
          );
    };
    const mesh = new THREE.Mesh(geo, mat);
    mesh.position.set(land.size / 2, land.water, land.size / 2);
    return mesh;
  }

  /* ── the sky: a dusk gradient, a sun, a ringed giant and stars ── */
  const SKY_VERT = `
    varying vec3 vDir;
    void main() {
      vDir = position;
      vec4 p = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      gl_Position = p.xyww;
    }
  `;
  const SKY_FRAG = `
    varying vec3 vDir;
    uniform vec3 uSun;
    uniform vec3 uPlanet;
    uniform float uTime;
    uniform vec3 uZen;
    uniform vec3 uMid;
    uniform vec3 uHor;
    float h21(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5453); }
    void main() {
      vec3 d = normalize(vDir);
      float h = d.y;
      vec3 col = mix(uHor, uMid, smoothstep(0.0, 0.22, h));
      col = mix(col, uZen, smoothstep(0.22, 0.85, h));
      col = mix(col, uHor * 0.8, smoothstep(0.0, -0.2, h));
      // stars, high up
      vec2 sp = vec2(atan(d.z, d.x) * 180.0, h * 220.0);
      float st = step(0.9965, h21(floor(sp)));
      col += vec3(0.9, 0.85, 1.0) * st * smoothstep(0.35, 0.8, h) * (0.6 + 0.4 * sin(uTime * 3.0 + h21(floor(sp) + 3.0) * 30.0));
      // the ringed giant
      vec3 P = normalize(uPlanet);
      vec3 ax = normalize(cross(P, vec3(0.0, 1.0, 0.0)));
      vec3 ay = cross(ax, P);
      float pd = dot(d, P);
      vec2 q = vec2(dot(d, ax), dot(d, ay)) / max(pd, 0.01);
      float R = 0.2;
      if (pd > 0.0) {
        float r = length(q);
        // rings: a tilted ellipse band, hidden behind the planet's upper half
        vec2 rq = vec2(q.x * cos(0.35) - q.y * sin(0.35), q.x * sin(0.35) + q.y * cos(0.35));
        float re = length(vec2(rq.x, rq.y * 4.2));
        float band = smoothstep(0.30, 0.31, re) * (1.0 - smoothstep(0.43, 0.44, re)) * (0.55 + 0.45 * sin(re * 160.0));
        float behind = step(r, R) * step(0.0, rq.y);
        if (r < R) {
          float lat = q.y / R;
          vec3 pc = mix(vec3(0.95, 0.55, 0.45), vec3(0.55, 0.35, 0.65), 0.5 + 0.5 * sin(lat * 18.0 + sin(q.x * 20.0) * 0.6));
          float lit = clamp(0.35 + 0.9 * dot(normalize(vec3(q, sqrt(max(0.0, R * R - r * r)))), normalize(vec3(0.6, 0.4, 0.7))), 0.0, 1.0);
          col = mix(col, pc * lit, smoothstep(R, R - 0.004, r) * 0.95);
        }
        col = mix(col, vec3(1.0, 0.86, 0.72), band * (1.0 - behind) * 0.75);
        col += vec3(0.6, 0.35, 0.6) * smoothstep(R + 0.12, R, r) * 0.15;
      }
      // the sun
      float s = max(dot(d, normalize(uSun)), 0.0);
      col += vec3(1.0, 0.85, 0.6) * pow(s, 900.0) * 6.0 + vec3(1.0, 0.55, 0.3) * pow(s, 10.0) * 0.4;
      gl_FragColor = vec4(col, 1.0);
      #include <tonemapping_fragment>
      #include <colorspace_fragment>
    }
  `;
  function buildSky(sun) {
    const lin = (s) => new THREE.Color(s);
    const uniforms = {
      uSun: { value: sun.clone() },
      uPlanet: { value: new THREE.Vector3(-0.55, 0.32, -0.75) },
      uTime: { value: 0 },
      uZen: { value: lin("#1a1238") },
      uMid: { value: lin("#6a4b8c") },
      uHor: { value: lin("#f2a37c") },
    };
    const mat = new THREE.ShaderMaterial({
      vertexShader: SKY_VERT,
      fragmentShader: SKY_FRAG,
      uniforms,
      side: THREE.BackSide,
      depthWrite: false,
      fog: false,
    });
    const mesh = new THREE.Mesh(new THREE.SphereGeometry(3000, 48, 24), mat);
    mesh.frustumCulled = false;
    mesh.renderOrder = -1;
    return mesh;
  }

  function make(scene, land, sun) {
    const uniforms = {
      uZones: {
        value: Array.from({ length: MAX_ZONES }, () => new THREE.Vector4()),
      },
      uZoneN: { value: 0 },
      uPosts: {
        value: Array.from({ length: MAX_POSTS }, () => new THREE.Vector4()),
      },
      uPostN: { value: 0 },
      uFill: { value: 0 },
      uTime: { value: 0 },
      uFlash: { value: 0 },
      uCraft: { value: new THREE.Vector3() },
    };
    const ground = buildGround(land, groundMaterial(uniforms));
    const skirt = buildSkirt(land);
    const water = buildWater(land, uniforms);
    const sky = buildSky(sun);
    scene.add(ground, skirt, water, sky);
    land.dirty = null;
    const KIND = {
      broadside: 2,
      biter: 1,
      leaper: 1,
      stinger: 2,
      furrow: 2,
      cage: 2,
      brute: 3,
      shellback: 3,
      maw: 3,
      dive: 3,
      lance: 2,
      lancer: 2,
      burrower: 1,
      bolt: 2,
      fault: 3,
      wake: 2,
      rise: 3,
    };
    let flash = 0;
    return {
      ground,
      skirt,
      water,
      sky,
      uniforms,
      downbeat() {
        flash = 1;
      },
      update(m, t, dt) {
        if (land.dirty) {
          const [i0, j0, i1, j1] = land.dirty;
          fillRegion(land, ground.geometry, i0, j0, i1, j1);
          land.dirty = null;
        }
        uniforms.uTime.value = t;
        sky.material.uniforms.uTime.value = t;
        flash = Math.max(0, flash - dt * 3);
        uniforms.uFlash.value = flash;
        if (!m) {
          uniforms.uZoneN.value = 0;
          uniforms.uPostN.value = 0;
          return;
        }
        const zs = m.zones;
        let n = 0;
        for (const z of zs) {
          if (n >= MAX_ZONES) break;
          uniforms.uZones.value[n++].set(
            z.x,
            z.z,
            z.r,
            (KIND[z.kind] || 1) + (z.planted ? 10 : 0),
          );
        }
        uniforms.uZoneN.value = n;
        const beat = m.beat.t / TO.Mission.BEAT;
        uniforms.uFill.value = m.beat.planted
          ? TO.clamp((beat - TO.Mission.PLANT) / (1 - TO.Mission.PLANT), 0, 1)
          : 0;
        let pn = 0;
        for (const p of m.posts) {
          if (
            pn >= MAX_POSTS ||
            (p.kind !== "post" && p.kind !== "cache") ||
            (p.kind === "cache" && p.lit)
          )
            continue;
          uniforms.uPosts.value[pn++].set(
            p.x,
            p.z,
            p.kind === "cache" ? 6 : TO.Mission.POST_R + m.build.reach,
            p.lit ? 1 : 0,
          );
        }
        uniforms.uPostN.value = pn;
      },
    };
  }

  TO.LandView = { make };
})(typeof window !== "undefined" ? window : globalThis);
