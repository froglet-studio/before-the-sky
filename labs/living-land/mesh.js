/* Living land lab — the mesher: naive surface nets over the land's columns, in 16 m chunks. Plain arrays, no three.js,
   so the bars can time it in Node. Both representations are meshed the same way, from the columns the physics
   reads (the volume's own collision columns, decoded from its voxels), so the renderer draws the land the
   physics reads.

     const M = TO.LL.Mesh.make(land, rules)
     M.chunk(cx, cy, cz)       → { pos: Float32Array, nrm, col, idx: Uint32Array } for that chunk
     M.dirtyChunks(box)        the chunk keys a column box [i0, j0, i1, j1] touches (with a 1-cell margin) */
(function (g) {
  "use strict";
  const TO = g.TO;
  TO.LL = TO.LL || {};
  const C = 16;

  function make(land, rules, tint) {
    const N = land.n;
    const H = land.height;
    const cols = rules.materials.map((m) => {
      if (!m) return [0, 0, 0];
      const v = parseInt(m.color.slice(1), 16);
      return [((v >> 16) & 255) / 255, ((v >> 8) & 255) / 255, (v & 255) / 255];
    });
    const nx = Math.ceil(N / C);
    const ny = Math.ceil(H / C);

    function chunk(cx, cy, cz) {
      // samples over the chunk and a margin of one each side (and one more above for the edges)
      const x0 = cx * C - 1;
      const y0 = cy * C - 1;
      const z0 = cz * C - 1;
      const S = C + 3;
      const d = new Float32Array(S * S * S);
      const at = (a, b, c) => (c * S + b) * S + a; // a: x, b: y, c: z
      for (let c = 0; c < S; c++)
        for (let a = 0; a < S; a++) {
          const i = TO.clamp(x0 + a, 0, N - 1);
          const j = TO.clamp(z0 + c, 0, N - 1);
          for (let b = 0; b < S; b++) {
            const k = y0 + b;
            // a smooth field from the columns' signed vertical distance: a 1 m voxel's bare fill share would mesh
            // slopes as terraces
            d[at(a, b, c)] =
              k < 0
                ? 1
                : k >= H
                  ? 0
                  : TO.clamp(0.5 + land.vdist(i, j, k + 0.5) / 8, 0, 1);
          }
        }
      // one vertex per cube that the surface (density 0.5) crosses: the mean of its edges' crossings
      const vid = new Int32Array(S * S * S).fill(-1);
      const pos = [];
      const nrm = [];
      const col = [];
      const E = [
        [0, 1],
        [2, 3],
        [4, 5],
        [6, 7],
        [0, 2],
        [1, 3],
        [4, 6],
        [5, 7],
        [0, 4],
        [1, 5],
        [2, 6],
        [3, 7],
      ];
      const corner = new Float32Array(8);
      for (let c = 0; c < S - 1; c++)
        for (let b = 0; b < S - 1; b++)
          for (let a = 0; a < S - 1; a++) {
            let mask = 0;
            for (let q = 0; q < 8; q++) {
              const v =
                d[at(a + (q & 1), b + ((q >> 1) & 1), c + ((q >> 2) & 1))];
              corner[q] = v;
              if (v >= 0.5) mask |= 1 << q;
            }
            if (mask === 0 || mask === 255) continue;
            let sx = 0;
            let sy = 0;
            let sz = 0;
            let n = 0;
            for (const [p, q] of E) {
              const vp = corner[p];
              const vq = corner[q];
              if (vp >= 0.5 === vq >= 0.5) continue;
              const t = (0.5 - vp) / (vq - vp);
              sx += (p & 1) + ((q & 1) - (p & 1)) * t;
              sy += ((p >> 1) & 1) + (((q >> 1) & 1) - ((p >> 1) & 1)) * t;
              sz += ((p >> 2) & 1) + (((q >> 2) & 1) - ((p >> 2) & 1)) * t;
              n++;
            }
            const x = x0 + a + sx / n;
            const y = y0 + b + sy / n + 0.5; // samples sit at voxel centres
            const z = z0 + c + sz / n;
            vid[at(a, b, c)] = pos.length / 3;
            pos.push(x, y, z);
            // the normal points from solid to air: minus the density's gradient
            const gx =
              corner[1] +
              corner[3] +
              corner[5] +
              corner[7] -
              corner[0] -
              corner[2] -
              corner[4] -
              corner[6];
            const gy =
              corner[2] +
              corner[3] +
              corner[6] +
              corner[7] -
              corner[0] -
              corner[1] -
              corner[4] -
              corner[5];
            const gz =
              corner[4] +
              corner[5] +
              corner[6] +
              corner[7] -
              corner[0] -
              corner[1] -
              corner[2] -
              corner[3];
            const l = Math.hypot(gx, gy, gz) || 1;
            nrm.push(-gx / l, -gy / l, -gz / l);
            // the colour of what the land is made of just under the surface there, blended over the four
            // nearest columns so material edges are soft
            const m = land.matAt(x, y - 0.25, z);
            const fx = x - Math.floor(x);
            const fz = z - Math.floor(z);
            const mix = [0, 0, 0];
            for (const [ox, oz, wgt] of [
              [0, 0, (1 - fx) * (1 - fz)],
              [1, 0, fx * (1 - fz)],
              [0, 1, (1 - fx) * fz],
              [1, 1, fx * fz],
            ]) {
              const c3 =
                cols[
                  land.matAt(Math.floor(x) + ox, y - 0.25, Math.floor(z) + oz)
                ] || cols[2];
              mix[0] += c3[0] * wgt;
              mix[1] += c3[1] * wgt;
              mix[2] += c3[2] * wgt;
            }
            let rgb = mix;
            // steep faces show bare rock, whatever lies on top
            const ny = -gy / l;
            if (ny < 0.75 && m !== 1) {
              const k = TO.clamp((0.75 - ny) / 0.35, 0, 1);
              rgb = [0, 1, 2].map((q) => rgb[q] + (cols[1][q] - rgb[q]) * k);
            }
            const tt = tint ? tint(x, y, z) : [1, 1, 1];
            col.push(rgb[0] * tt[0], rgb[1] * tt[1], rgb[2] * tt[2]);
          }
      // a quad for each sample edge the surface crosses whose base sample is the chunk's own
      const idx = [];
      // wind each triangle so it faces the way the field's normals point (out of the solid)
      const tri = (p, q, r) => {
        const ax = pos[q * 3] - pos[p * 3];
        const ay = pos[q * 3 + 1] - pos[p * 3 + 1];
        const az = pos[q * 3 + 2] - pos[p * 3 + 2];
        const bx = pos[r * 3] - pos[p * 3];
        const by = pos[r * 3 + 1] - pos[p * 3 + 1];
        const bz = pos[r * 3 + 2] - pos[p * 3 + 2];
        const nx = ay * bz - az * by;
        const ny = az * bx - ax * bz;
        const nz = ax * by - ay * bx;
        const dot =
          nx * (nrm[p * 3] + nrm[q * 3] + nrm[r * 3]) +
          ny * (nrm[p * 3 + 1] + nrm[q * 3 + 1] + nrm[r * 3 + 1]) +
          nz * (nrm[p * 3 + 2] + nrm[q * 3 + 2] + nrm[r * 3 + 2]);
        if (dot >= 0) idx.push(p, q, r);
        else idx.push(p, r, q);
      };
      const quad = (v0, v1, v2, v3) => {
        if (v0 < 0 || v1 < 0 || v2 < 0 || v3 < 0) return;
        tri(v0, v1, v2);
        tri(v0, v2, v3);
      };
      for (let c = 1; c <= C; c++)
        for (let b = 1; b <= C; b++)
          for (let a = 1; a <= C; a++) {
            const s0 = d[at(a, b, c)] >= 0.5;
            if (a < S - 1 && s0 !== d[at(a + 1, b, c)] >= 0.5)
              quad(
                vid[at(a, b - 1, c - 1)],
                vid[at(a, b, c - 1)],
                vid[at(a, b, c)],
                vid[at(a, b - 1, c)],
              );
            if (b < S - 1 && s0 !== d[at(a, b + 1, c)] >= 0.5)
              quad(
                vid[at(a - 1, b, c - 1)],
                vid[at(a - 1, b, c)],
                vid[at(a, b, c)],
                vid[at(a, b, c - 1)],
              );
            if (c < S - 1 && s0 !== d[at(a, b, c + 1)] >= 0.5)
              quad(
                vid[at(a - 1, b - 1, c)],
                vid[at(a, b - 1, c)],
                vid[at(a, b, c)],
                vid[at(a - 1, b, c)],
              );
          }
      return {
        pos: new Float32Array(pos),
        nrm: new Float32Array(nrm),
        col: new Float32Array(col),
        idx: new Uint32Array(idx),
      };
    }

    function dirtyChunks(box) {
      const out = [];
      const i0 = Math.max(0, box[0] - 2);
      const i1 = Math.min(N - 1, box[2] + 2);
      const j0 = Math.max(0, box[1] - 2);
      const j1 = Math.min(N - 1, box[3] + 2);
      // only the chunks the box's surfaces pass through (any span boundary but the world's floor)
      let lo = Infinity;
      let hi = -Infinity;
      for (let j = j0; j <= j1; j++)
        for (let i = i0; i <= i1; i++) {
          const c = j * N + i;
          for (let q = 0; q < land.cnt[c]; q++) {
            const a = land.lo[c * land.S + q];
            const b = land.hi[c * land.S + q];
            if (a > 0 && a < lo) lo = a;
            if (b < lo) lo = b;
            if (b > hi) hi = b;
          }
        }
      const y0 = Math.max(0, Math.floor((lo / 1000 - 2) / C));
      const y1 = Math.min(ny - 1, Math.floor((hi / 1000 + 2) / C));
      for (let cz = Math.floor(j0 / C); cz <= Math.floor(j1 / C); cz++)
        for (let cx = Math.floor(i0 / C); cx <= Math.floor(i1 / C); cx++)
          for (let cy = y0; cy <= y1; cy++) out.push([cx, cy, cz]);
      return out;
    }
    return { chunk, dirtyChunks, nx, ny, C };
  }

  TO.LL.Mesh = { make };
})(typeof window !== "undefined" ? window : globalThis);
