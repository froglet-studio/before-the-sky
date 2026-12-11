/* Tumult: Overland — effects: sparks, dust, smoke, shock rings and lightning. All pooled.

     const fx = TO.Fx.make(scene)
     fx.glow(x, y, z, { n, speed, colour, size, life, up, spread })     additive sparks
     fx.dust(x, y, z, { ... })                                           soft earth and smoke
     fx.ring(x, y, z, { colour, r0, r1, life, width })                   a flat shock ring
     fx.bolt(a, b, colour)                                               a jagged lightning line
     fx.step(dt)                                                         age everything */
(function (g) {
  "use strict";
  const TO = g.TO;
  const THREE = g.THREE;

  const VERT = `
    attribute float aSize;
    attribute float aAlpha;
    attribute vec3 aColour;
    varying float vAlpha;
    varying vec3 vColour;
    void main() {
      vAlpha = aAlpha;
      vColour = aColour;
      vec4 mv = modelViewMatrix * vec4(position, 1.0);
      gl_PointSize = aSize * (420.0 / -mv.z);
      gl_Position = projectionMatrix * mv;
    }
  `;
  const FRAG = `
    varying float vAlpha;
    varying vec3 vColour;
    uniform float uSoft;
    void main() {
      vec2 p = gl_PointCoord - 0.5;
      float r = length(p);
      if (r > 0.5) discard;
      float a = uSoft > 0.5 ? smoothstep(0.5, 0.0, r) : smoothstep(0.5, 0.15, r);
      gl_FragColor = vec4(vColour, a * vAlpha);
    }
  `;

  function pool(scene, n, additive) {
    const pos = new Float32Array(n * 3);
    const col = new Float32Array(n * 3);
    const size = new Float32Array(n);
    const alpha = new Float32Array(n);
    const geo = new THREE.BufferGeometry();
    geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
    geo.setAttribute("aColour", new THREE.BufferAttribute(col, 3));
    geo.setAttribute("aSize", new THREE.BufferAttribute(size, 1));
    geo.setAttribute("aAlpha", new THREE.BufferAttribute(alpha, 1));
    const mat = new THREE.ShaderMaterial({
      vertexShader: VERT,
      fragmentShader: FRAG,
      uniforms: { uSoft: { value: additive ? 0 : 1 } },
      transparent: true,
      depthWrite: false,
      blending: additive ? THREE.AdditiveBlending : THREE.NormalBlending,
    });
    const pts = new THREE.Points(geo, mat);
    pts.frustumCulled = false;
    scene.add(pts);
    const P = [];
    for (let i = 0; i < n; i++)
      P.push({
        life: 0,
        max: 1,
        x: 0,
        y: 0,
        z: 0,
        vx: 0,
        vy: 0,
        vz: 0,
        s0: 1,
        s1: 1,
        a: 1,
        r: 1,
        g: 1,
        b: 1,
        grav: 0,
        drag: 0,
      });
    let next = 0;
    const c = new THREE.Color();
    return {
      emit(x, y, z, o) {
        o = o || {};
        const count = o.n || 10;
        c.set(o.colour || "#ffffff");
        for (let k = 0; k < count; k++) {
          const p = P[next];
          next = (next + 1) % n;
          const sp = (o.speed || 6) * (0.4 + Math.random() * 0.6);
          const th = Math.random() * Math.PI * 2;
          const up = o.up == null ? 0.5 : o.up;
          const ph = Math.acos(1 - Math.random() * (1 + up));
          const dir = o.dir;
          let vx = Math.sin(ph) * Math.cos(th);
          let vy = Math.cos(ph);
          let vz = Math.sin(ph) * Math.sin(th);
          if (dir) {
            const spread = o.spread == null ? 0.4 : o.spread;
            vx = dir[0] + (Math.random() - 0.5) * spread * 2;
            vy = dir[1] + (Math.random() - 0.5) * spread * 2;
            vz = dir[2] + (Math.random() - 0.5) * spread * 2;
          }
          const j = o.jitter || 0;
          p.x = x + (Math.random() - 0.5) * j;
          p.y = y + (Math.random() - 0.5) * j * 0.3;
          p.z = z + (Math.random() - 0.5) * j;
          p.vx = vx * sp + (o.vx || 0);
          p.vy = vy * sp + (o.vy || 0);
          p.vz = vz * sp + (o.vz || 0);
          p.max = p.life = (o.life || 0.8) * (0.6 + Math.random() * 0.6);
          p.s0 = (o.size || 1) * (0.6 + Math.random() * 0.8);
          p.s1 = p.s0 * (o.grow == null ? (additive ? 0.2 : 2.5) : o.grow);
          p.a = o.alpha == null ? 1 : o.alpha;
          const v = o.vary || 0.1;
          p.r = c.r * (1 - v + Math.random() * v * 2);
          p.g = c.g * (1 - v + Math.random() * v * 2);
          p.b = c.b * (1 - v + Math.random() * v * 2);
          p.grav = o.grav == null ? (additive ? 9 : -0.6) : o.grav;
          p.drag = o.drag == null ? 1.2 : o.drag;
        }
      },
      step(dt) {
        for (let i = 0; i < n; i++) {
          const p = P[i];
          if (p.life <= 0) {
            alpha[i] = 0;
            size[i] = 0;
            continue;
          }
          p.life -= dt;
          const k = Math.max(0, 1 - p.drag * dt);
          p.vx *= k;
          p.vy = p.vy * k - p.grav * dt;
          p.vz *= k;
          p.x += p.vx * dt;
          p.y += p.vy * dt;
          p.z += p.vz * dt;
          const u = 1 - Math.max(0, p.life) / p.max;
          pos[i * 3] = p.x;
          pos[i * 3 + 1] = p.y;
          pos[i * 3 + 2] = p.z;
          col[i * 3] = p.r;
          col[i * 3 + 1] = p.g;
          col[i * 3 + 2] = p.b;
          size[i] = p.s0 + (p.s1 - p.s0) * u;
          alpha[i] = p.a * (additive ? 1 - u : Math.min(1, u * 6) * (1 - u));
        }
        geo.attributes.position.needsUpdate = true;
        geo.attributes.aColour.needsUpdate = true;
        geo.attributes.aSize.needsUpdate = true;
        geo.attributes.aAlpha.needsUpdate = true;
      },
    };
  }

  function make(scene) {
    const glow = pool(scene, 2500, true);
    const dust = pool(scene, 1800, false);
    // shock rings
    const ringGeo = new THREE.RingGeometry(0.9, 1, 48);
    ringGeo.rotateX(-Math.PI / 2);
    const rings = [];
    for (let i = 0; i < 24; i++) {
      const m = new THREE.Mesh(
        ringGeo,
        new THREE.MeshBasicMaterial({
          color: "#ffffff",
          transparent: true,
          blending: THREE.AdditiveBlending,
          depthWrite: false,
          side: THREE.DoubleSide,
        }),
      );
      m.visible = false;
      scene.add(m);
      rings.push({ m, life: 0, max: 1, r0: 1, r1: 10 });
    }
    let ri = 0;
    // lightning
    const bolts = [];
    for (let i = 0; i < 8; i++) {
      const geo = new THREE.BufferGeometry();
      geo.setAttribute(
        "position",
        new THREE.BufferAttribute(new Float32Array(24 * 3), 3),
      );
      const line = new THREE.Line(
        geo,
        new THREE.LineBasicMaterial({
          color: "#ffffff",
          transparent: true,
          blending: THREE.AdditiveBlending,
          depthWrite: false,
        }),
      );
      line.visible = false;
      line.frustumCulled = false;
      scene.add(line);
      bolts.push({ line, life: 0, a: null, b: null });
    }
    let bi = 0;
    // straight beams and tracers: thin additive boxes stretched between two points
    const beamGeo = new THREE.BoxGeometry(1, 1, 1);
    beamGeo.translate(0, 0, 0.5);
    const beams = [];
    for (let i = 0; i < 40; i++) {
      const m = new THREE.Mesh(
        beamGeo,
        new THREE.MeshBasicMaterial({
          color: "#ffffff",
          transparent: true,
          blending: THREE.AdditiveBlending,
          depthWrite: false,
        }),
      );
      m.visible = false;
      m.frustumCulled = false;
      scene.add(m);
      beams.push({ m, life: 0, max: 1, w: 0.1 });
    }
    let bmi = 0;
    const tmpA = new THREE.Vector3();
    const tmpB = new THREE.Vector3();
    const jag = (B) => {
      const arr = B.line.geometry.attributes.position.array;
      const [ax, ay, az] = B.a;
      const [bx, by, bz] = B.b;
      const len = Math.hypot(bx - ax, by - ay, bz - az);
      for (let i = 0; i < 24; i++) {
        const t = i / 23;
        const off = i === 0 || i === 23 ? 0 : len * 0.06;
        arr[i * 3] = ax + (bx - ax) * t + (Math.random() - 0.5) * off;
        arr[i * 3 + 1] =
          ay +
          (by - ay) * t +
          (Math.random() - 0.5) * off +
          Math.sin(t * Math.PI) * len * 0.12;
        arr[i * 3 + 2] = az + (bz - az) * t + (Math.random() - 0.5) * off;
      }
      B.line.geometry.attributes.position.needsUpdate = true;
    };
    return {
      glow: (x, y, z, o) => glow.emit(x, y, z, o),
      dust: (x, y, z, o) => dust.emit(x, y, z, o),
      ring(x, y, z, o) {
        o = o || {};
        const R = rings[ri];
        ri = (ri + 1) % rings.length;
        R.m.position.set(x, y + 0.3, z);
        R.m.material.color.set(o.colour || "#ffffff");
        R.max = R.life = o.life || 0.6;
        R.r0 = o.r0 || 1;
        R.r1 = o.r1 || 12;
        R.m.visible = true;
      },
      bolt(a, b, colour) {
        const B = bolts[bi];
        bi = (bi + 1) % bolts.length;
        B.a = a;
        B.b = b;
        B.life = 0.35;
        B.line.material.color.set(colour || "#fff2a8");
        B.line.visible = true;
        jag(B);
      },
      /** A straight beam from a to b: a tracer (thin, quick) or a lance (wide, held a moment). */
      beam(a, b, o) {
        o = o || {};
        const B = beams[bmi];
        bmi = (bmi + 1) % beams.length;
        tmpA.set(a[0], a[1], a[2]);
        tmpB.set(b[0], b[1], b[2]);
        const len = tmpA.distanceTo(tmpB);
        B.m.position.copy(tmpA);
        B.m.lookAt(tmpB);
        B.w = o.width || 0.12;
        B.m.scale.set(B.w, B.w, len);
        B.m.material.color.set(o.colour || "#ffffff");
        B.max = B.life = o.life || 0.08;
        B.m.visible = true;
      },
      step(dt) {
        for (const B of beams) {
          if (!B.m.visible) continue;
          B.life -= dt;
          if (B.life <= 0) {
            B.m.visible = false;
            continue;
          }
          const u = B.life / B.max;
          B.m.material.opacity = u;
          B.m.scale.x = B.m.scale.y = B.w * (0.4 + 0.6 * u);
        }
        glow.step(dt);
        dust.step(dt);
        for (const R of rings) {
          if (!R.m.visible) continue;
          R.life -= dt;
          if (R.life <= 0) {
            R.m.visible = false;
            continue;
          }
          const u = 1 - R.life / R.max;
          const r = R.r0 + (R.r1 - R.r0) * (1 - (1 - u) * (1 - u));
          R.m.scale.set(r, 1, r);
          R.m.material.opacity = (1 - u) * 0.9;
        }
        for (const B of bolts) {
          if (!B.line.visible) continue;
          B.life -= dt;
          if (B.life <= 0) {
            B.line.visible = false;
            continue;
          }
          if (Math.random() < 0.5) jag(B);
          B.line.material.opacity = Math.min(1, B.life * 5);
        }
      },
    };
  }

  TO.Fx = { make };
})(typeof window !== "undefined" ? window : globalThis);
