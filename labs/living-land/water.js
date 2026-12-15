/* Living land lab — liquids: a shallow-water layer on the land's top surface (a staggered-grid flux model: one
   signed flow per face between cells, the family games call "virtual pipes").

     const w = TO.LL.Water.make(land, field, rules)
     TO.LL.Water.pour(w, x, z, r, vol)    lay vol m3 in a disc (Mass lays liquid)
     TO.LL.Water.step(w, dt)              flow: each face's flow grows with the local g times the depth times the
                                          difference in surface height; nothing is made or lost but by pour
     w.level(x, z)                        the water's surface there, or -Infinity where dry
     w.volume()                           m3 of water, which the bar compares with what was poured

   Each cell is 1 m square, at a column of the land. Water lies on the column's top surface, so tunnels stay dry
   (a finding: water in a tunnel needs the volume to carry it). Raising land under water lifts the water with it,
   and digging under it lets it drain in: the depth is kept, so volume is conserved through every edit. */
(function (g) {
  "use strict";
  const TO = g.TO;
  TO.LL = TO.LL || {};

  function make(land, field, rules) {
    const N = land.n;
    const w = {
      n: N,
      land,
      d: new Float64Array(N * N), // depth, m
      qx: new Float64Array(N * N), // flow across the face to i+1 (m3/s, signed)
      qz: new Float64Array(N * N), // and to j+1
      kk: new Float64Array(N * N), // scratch: each cell's outflow scale
      b: new Float64Array(N * N), // the land's top, refreshed where the land changed
      gc: new Float64Array(N * N), // g at each cell
      poured: 0,
      damp: rules.water.damp,
      wet: rules.water.wet,
      box: null, // [i0, j0, i1, j1]: the cells that may hold or receive water
    };
    for (let j = 0; j < N; j++)
      for (let i = 0; i < N; i++) {
        w.b[j * N + i] = land.top(i, j);
        w.gc[j * N + i] = field.g(i, j);
      }
    w.level = (x, z) => {
      const i = Math.round(TO.clamp(x, 0, N - 1));
      const j = Math.round(TO.clamp(z, 0, N - 1));
      const c = j * N + i;
      return w.d[c] > w.wet ? w.b[c] + w.d[c] : -Infinity;
    };
    w.volume = () => {
      let s = 0;
      for (let c = 0; c < N * N; c++) s += w.d[c];
      return s;
    };
    return w;
  }

  const grow = (w, i0, j0, i1, j1) => {
    const N = w.n;
    const b = w.box;
    w.box = [
      Math.max(1, Math.min(b ? b[0] : N, i0)),
      Math.max(1, Math.min(b ? b[1] : N, j0)),
      Math.min(N - 2, Math.max(b ? b[2] : -1, i1)),
      Math.min(N - 2, Math.max(b ? b[3] : -1, j1)),
    ];
  };

  function pour(w, x, z, r, vol) {
    const N = w.n;
    const cells = [];
    for (let j = Math.floor(z - r); j <= Math.ceil(z + r); j++)
      for (let i = Math.floor(x - r); i <= Math.ceil(x + r); i++)
        if (
          i > 0 &&
          j > 0 &&
          i < N - 1 &&
          j < N - 1 &&
          (i - x) ** 2 + (j - z) ** 2 <= r * r
        )
          cells.push(j * N + i);
    if (!cells.length) return 0;
    const each = vol / cells.length;
    for (const c of cells) w.d[c] += each;
    w.poured += each * cells.length;
    grow(
      w,
      Math.floor(x - r),
      Math.floor(z - r),
      Math.ceil(x + r),
      Math.ceil(z + r),
    );
    return vol;
  }

  /** The land changed under [i0..i1] x [j0..j1]: read its top again (the depth rides along). */
  function landChanged(w, box) {
    const N = w.n;
    for (let j = box[1]; j <= box[3]; j++)
      for (let i = box[0]; i <= box[2]; i++) w.b[j * N + i] = w.land.top(i, j);
  }

  function step(w, dt) {
    if (!w.box) return;
    const N = w.n;
    const { d, b, qx, qz, gc, kk } = w;
    const [i0, j0, i1, j1] = w.box;
    const keep = Math.max(0, 1 - w.damp * dt);
    // the faces the box and a ring one cell wider can use (the arena's outermost cells take no water)
    const a0 = Math.max(1, i0 - 1);
    const a1 = Math.min(N - 2, i1 + 1);
    const c0 = Math.max(1, j0 - 1);
    const c1 = Math.min(N - 2, j1 + 1);
    // 1. each face's flow (m3/s, + toward +i or +j) accelerates by g times the head across it times its
    //    cross-section, the mean depth across it (times its 1 m width): so a wave runs at sqrt(g h)
    for (let j = c0; j <= c1; j++)
      for (let i = a0; i <= a1; i++) {
        const c = j * N + i;
        const h = b[c] + d[c];
        const gg = gc[c] * dt;
        if (i < a1) {
          const n = c + 1;
          const hf = 0.5 * (d[c] + d[n]);
          qx[c] = hf > 0 ? qx[c] * keep + gg * hf * (h - b[n] - d[n]) : 0;
        } else qx[c] = 0;
        if (j < c1) {
          const n = c + N;
          const hf = 0.5 * (d[c] + d[n]);
          qz[c] = hf > 0 ? qz[c] * keep + gg * hf * (h - b[n] - d[n]) : 0;
        } else qz[c] = 0;
      }
    // 2. no cell sends more than it holds: scale its outflows down to fit
    for (let j = c0; j <= c1; j++)
      for (let i = a0; i <= a1; i++) {
        const c = j * N + i;
        const out =
          (Math.max(0, qx[c]) +
            Math.max(0, -qx[c - 1]) +
            Math.max(0, qz[c]) +
            Math.max(0, -qz[c - N])) *
          dt;
        kk[c] = out > d[c] ? d[c] / out : 1;
      }
    for (let j = c0; j <= c1; j++)
      for (let i = a0; i <= a1; i++) {
        const c = j * N + i;
        qx[c] *= qx[c] > 0 ? kk[c] : kk[c + 1];
        qz[c] *= qz[c] > 0 ? kk[c] : kk[c + N];
      }
    // 3. depths: each face's water leaves one cell and enters the other, so the total changes only by rounding
    let grew = false;
    for (let j = c0; j <= c1; j++)
      for (let i = a0; i <= a1; i++) {
        const c = j * N + i;
        const net = qx[c - 1] - qx[c] + qz[c - N] - qz[c];
        if (!net) continue;
        d[c] += net * dt;
        if (d[c] < 0) d[c] = 0;
        if (i < i0 || i > i1 || j < j0 || j > j1) grew = true;
      }
    // the box only grows (faces outside the ring never carry water, so nothing is ever stranded)
    if (grew) w.box = [a0, c0, a1, c1];
  }

  TO.LL.Water = { make, pour, step, landChanged };
})(typeof window !== "undefined" ? window : globalThis);
