/* Vessel kits lab — etherion in the land. Each cell of the land holds four fields (Charge, Mass, Space, Time),
   0 to KITS.ether.cap. A cast pours its element into the cells it touches; fields fade; fields act on what stands
   in them; and an element poured onto ground holding another reacts (KITS.ether.reactions). Plain data, seeded,
   no Math.random. PROVISIONAL rules: game numbers in kits.js; which elements convert, and at what rate, comes from
   the rules both labs share (labs/shared/etherion.js, ETHERION.convert).

     const E = TO.Ether.make(land)
     TO.Ether.pour(L, el, cells, amount)   cells: array of cell indices. Returns the reactions it set off.
     TO.Ether.at(L, el, x, z)              field strength under a point
     TO.Ether.step(L, dt)                  fade, and act on rigs and the vessel */
(function (g) {
  "use strict";
  const TO = g.TO;
  const ELS = ["C", "M", "S", "T"];
  const X = () => TO.KITS.ether;

  function make(land) {
    const n = land.n * land.n;
    return {
      f: { C: new Float32Array(n), M: new Float32Array(n), S: new Float32Array(n), T: new Float32Array(n) },
      live: new Uint8Array(n),
      list: [], // the cells holding any field
      tick: 0,
      spring: 0, // s until the vessel can be sprung again
      seen: {}, // reaction key → the time it was last announced (a held effect pours often; announce once a second)
      version: 0, // bumped on any change, for the view
    };
  }

  const cellOf = (land, x, z) =>
    Math.round(TO.clamp(z / land.cell, 0, land.n - 1)) * land.n + Math.round(TO.clamp(x / land.cell, 0, land.n - 1));
  const at = (L, el, x, z) => L.ether.f[el][cellOf(L.land, x, z)];

  /** Every cell within r of (x, z). */
  function disc(land, x, z, r) {
    const out = [];
    const CELL = land.cell;
    const N = land.n;
    const i0 = Math.max(0, Math.floor((x - r) / CELL));
    const i1 = Math.min(N - 1, Math.ceil((x + r) / CELL));
    const j0 = Math.max(0, Math.floor((z - r) / CELL));
    const j1 = Math.min(N - 1, Math.ceil((z + r) / CELL));
    for (let j = j0; j <= j1; j++)
      for (let i = i0; i <= i1; i++) if ((i * CELL - x) ** 2 + (j * CELL - z) ** 2 <= r * r) out.push(j * N + i);
    return out;
  }

  /** Pour `amount` of element `el` into `cells`. Reactions with what is already there go off once per pour. */
  function pour(L, el, cells, amount) {
    const E = L.ether;
    const R = X();
    const N = L.land.n;
    const found = {};
    for (const k of cells) {
      for (const o of ELS) {
        if (o === el || E.f[o][k] < R.react) continue;
        const key = `${el}>${o}`;
        if (!R.reactions[key]) continue;
        const s = (found[key] = found[key] || { n: 0, x: 0, z: 0, amt: 0, cells: [] });
        s.n++;
        s.x += (k % N) * L.land.cell;
        s.z += ((k / N) | 0) * L.land.cell;
        s.amt += E.f[o][k];
        s.cells.push(k);
      }
      E.f[el][k] = Math.min(R.cap, E.f[el][k] + amount);
      if (!E.live[k]) {
        E.live[k] = 1;
        E.list.push(k);
      }
    }
    const fired = [];
    for (const [key, s] of Object.entries(found)) {
      const rx = R.reactions[key];
      const x = s.x / s.n;
      const z = s.z / s.n;
      const cv = g.ETHERION ? g.ETHERION.react(el, key.split(">")[1]).convert : null;
      if (cv) {
        const { from, to } = cv;
        // conserved, one unit for one (Garrett 2026-12-13: effects convert; the Ledger still balances): what the
        // cell has no room for stays as it was
        for (const k of s.cells) {
          const moved = Math.min(E.f[from][k] * Math.min(1, cv.rate), R.cap - E.f[to][k]);
          E.f[to][k] += moved;
          E.f[from][k] -= moved;
        }
      }
      if (rx.spend) for (const k of s.cells) E.f[rx.spend][k] = 0;
      if (rx.burst) {
        const b = rx.burst;
        for (const r of L.rigs) {
          if (!r.alive) continue;
          const dx = r.x - x;
          const dz = r.z - z;
          const d = Math.hypot(dx, dz);
          if (d > b.r) continue;
          TO.Lab.hurt(L, r, b.dmg);
          r.vx += (dx / (d || 1)) * b.shove;
          r.vz += (dz / (d || 1)) * b.shove;
        }
      }
      if (rx.lens) {
        // every rig standing on thinned space within reach of the pour takes the charge
        for (const r of L.rigs) {
          if (!r.alive) continue;
          if (Math.hypot(r.x - x, r.z - z) > 60) continue;
          const k = cellOf(L.land, r.x, r.z);
          let near = E.f.S[k] >= R.react;
          if (!near)
            for (const k2 of disc(L.land, r.x, r.z, rx.lens.pad))
              if (E.f.S[k2] >= R.react) {
                near = true;
                break;
              }
          if (near) TO.Lab.hurt(L, r, rx.lens.dmg);
        }
      }
      L.ledger.reactions[key] = (L.ledger.reactions[key] || 0) + 1;
      const name = rx.name || (cv && cv.name) || key;
      const text = rx.text || (cv && cv.text) || "";
      const out = { t: "react", key, name, text, x, z, n: s.n, burst: rx.burst && rx.burst.r };
      fired.push(out);
      if (!(L.t - (E.seen[key] ?? -9) < 1)) {
        E.seen[key] = L.t;
        L.events.push(out);
      }
    }
    E.version++;
    return fired;
  }

  function step(L, dt) {
    const E = L.ether;
    const R = X();
    // fade, a tick at a time
    E.tick += dt;
    if (E.tick >= R.tick && E.list.length) {
      const t = E.tick;
      E.tick = 0;
      const keep = [];
      const fade = {};
      for (const el of ELS) fade[el] = Math.exp(-t / R.life[el]);
      for (const k of E.list) {
        const held = Math.min(1, E.f.T[k]) * R.effect.T.hold;
        let any = false;
        for (const el of ELS) {
          let v = E.f[el][k];
          if (!v) continue;
          v *= el === "T" ? fade.T : 1 - (1 - fade[el]) * (1 - held);
          if (v < R.floor) v = 0;
          E.f[el][k] = v;
          if (v) any = true;
        }
        if (any) keep.push(k);
        else E.live[k] = 0;
      }
      E.list = keep;
      E.version++;
    } else if (!E.list.length) E.tick = 0;

    // on rigs: Mass and Time drag at them, Charge shocks them
    for (const r of L.rigs) {
      if (!r.alive) continue;
      const k = cellOf(L.land, r.x, r.z);
      const m = Math.min(1, E.f.M[k]);
      const tm = Math.min(1, E.f.T[k]);
      r.rate = (1 - R.effect.M.slow * m) * (1 - R.effect.T.slow * tm);
      const c = Math.min(1, E.f.C[k]);
      if (c > 0) {
        r.shock += R.effect.C.dps * c * dt;
        if (r.shock >= 1) {
          TO.Lab.hurt(L, r, Math.floor(r.shock));
          r.shock -= Math.floor(r.shock);
        }
      }
    }

    // on the vessel: thinned space lifts it; Mass and Space together spring it up
    const c = L.craft;
    const k = cellOf(L.land, c.p[0], c.p[2]);
    const s = Math.min(1, E.f.S[k]);
    const nearGround = c.p[1] - L.land.h(c.p[0], c.p[2]) < 4;
    if (s > 0 && nearGround) c.v[1] += TO.G * R.effect.S.lift * s * dt;
    E.spring = Math.max(0, E.spring - dt);
    const sp = R.spring;
    if (!E.spring && E.f.M[k] >= sp.need && E.f.S[k] >= sp.need && c.wheels.some((w) => w.contact)) {
      c.v[1] = Math.max(c.v[1], 0) + sp.kick;
      E.spring = sp.gap;
      L.ledger.springs++;
      L.events.push({ t: "spring", x: c.p[0], y: c.p[1], z: c.p[2] });
    }
  }

  /** The sum of each field over the land (for the bars). */
  function total(L) {
    const out = {};
    for (const el of ELS) {
      let s = 0;
      for (const k of L.ether.list) s += L.ether.f[el][k];
      out[el] = s;
    }
    return out;
  }

  TO.Ether = { make, pour, step, at, disc, cellOf, total };
})(typeof window !== "undefined" ? window : globalThis);
