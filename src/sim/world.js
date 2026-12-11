/* Tumult: Overland — a mission: the beat, the dice, the foes, the posts, and the craft among them.

     const m = TO.Mission.make({ seed, tier, pilot })
     TO.Mission.step(m, input, dt)        input: craft input plus { act: 'boost'|'M'|'C'|'S'|'T'|'right' }
     m.events                             what happened this step, for the view and the sound (cleared each step)
     m.over, m.won, m.why

   The tabletop's rhythm, on wheels:
   - A beat is BEAT seconds. At its start four dice are rolled from the pool: three plain d20s and one element
     die of the pilot's element (a d8: four of its own, one each of the others and Omni). A hollow face is an
     AP; a symbol is an etherion. Unspent dice stay held; spent dice go back to the pool (pool + held = 15).
   - Foes choose what they will do and show it on the ground. At PLANT (65% of the beat) their marks stop
     moving. At the downbeat every planted mark lands at once. A craft in the air above a mark is not hit.
   - A signal post is lit by being beside it at a downbeat. Light them all before the clock runs out. */
(function (g) {
  'use strict';
  const TO = g.TO;
  const { V, clamp, draw } = TO;

  const BEAT = 6;
  const PLANT = 0.65;
  const HZ = 120;
  const POST_R = 13;
  const PLAIN = ['A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'A', 'M', 'C', 'S', 'T', 'O'];
  const ELS = ['M', 'C', 'S', 'T'];
  const elDie = (el) => [el, el, el, el].concat(ELS.filter((e) => e !== el), ['O']);

  const TIERS = {
    1: { posts: 4, clock: 26, guards: 1, nests: 2, cap: 6, every: 3, kinds: ['biter', 'biter', 'stinger'] },
    2: { posts: 5, clock: 26, guards: 2, nests: 3, cap: 9, every: 2, kinds: ['biter', 'stinger', 'stinger', 'brute'] },
    3: { posts: 6, clock: 27, guards: 2, nests: 4, cap: 12, every: 2, kinds: ['biter', 'biter', 'stinger', 'stinger', 'brute'] },
  };

  const FOES = {
    biter: { hp: 6, speed: 15, r: 1.4, reach: 26, zone: 5, dmg: 3, name: 'Biter' },
    stinger: { hp: 6, speed: 11, r: 1.3, reach: 70, zone: 7, dmg: 4, name: 'Stinger', keep: 42 },
    brute: { hp: 16, speed: 8, r: 2.4, reach: 30, zone: 12, dmg: 5, name: 'Brute' },
    nest: { hp: 18, speed: 0, r: 3.2, reach: 0, zone: 0, dmg: 0, name: 'Nest' },
  };

  /* The four casts. Each costs one etherion of its element; Omni pays for any. */
  const CASTS = {
    M: { name: 'Upheaval', text: 'Raise a ramp ahead of you. Hit it fast and fly: a craft in the air is not hit at the downbeat.' },
    C: { name: 'Arc', text: 'Lightning leaps to up to three foes within 50 m, 5 damage each, the ones ahead first.' },
    S: { name: 'Fold', text: 'Fold space: jump 30 m ahead, keeping your speed. Foes where you land are thrown aside.' },
    T: { name: 'Still', text: 'Foes within 40 m are held until the next downbeat: they cannot move, and their marks fade.' },
  };

  const PILOTS = {
    rosh: { name: 'Rosh', title: 'the Brawler-in-the-Cloud', el: 'C', hull: 26, art: 'BANDIT', vehicle: 'buggy', line: 'Rams first and asks the lightning later.' },
    nedira: { name: 'Nedira', title: 'the Bulwark', el: 'M', hull: 34, art: 'CITADEL', vehicle: 'hauler', line: 'Heaviest hull, and the land rises when she asks.' },
    echo: { name: 'Echo', title: 'the Nightwing', el: 'S', hull: 20, art: 'ECHO', vehicle: 'skimmer', line: 'Folds through space; lighter and quicker than anyone.' },
    ekora: { name: 'Ekora', title: 'the Tidewarden', el: 'T', hull: 28, art: 'FLUME', vehicle: 'strider', line: 'Holds the swarm still, and flies off every hill.' },
  };

  /* ── setup ── */
  function make(o) {
    o = o || {};
    const seed = o.seed || 1;
    const tier = TIERS[o.tier] ? o.tier : 1;
    const pilot = PILOTS[o.pilot] ? o.pilot : 'rosh';
    const P = PILOTS[pilot];
    const land = TO.Land.make(seed);
    const m = {
      seed,
      tier,
      pilot,
      t: 0,
      tick: 0,
      rngs: { place: seed * 31 + 7, dice: seed * 17 + 3, foes: seed * 13 + 11 },
      land,
      beat: { n: 0, t: 0, planted: false },
      clock: TIERS[tier].clock,
      hull: P.hull,
      maxHull: P.hull,
      pool: 15,
      held: [],
      foes: [],
      posts: [],
      zones: [],
      uid: 0,
      events: [],
      over: false,
      won: false,
      why: '',
      stats: { rams: 0, kills: 0, taken: 0, casts: 0, dodged: 0, air: 0, tricks: 0, hops: 0 },
      mint: [], // minted dice: { d, until } — temporary, never part of the 15, gone after beat `until`
      hops: 1, // hops left this beat
      trick: null, // rotation gathered in the air
      flipT: 0,
      focus: false,
    };
    placePosts(m);
    const start = startPoint(m);
    const yaw = Math.atan2(m.posts[0].x - start[0], m.posts[0].z - start[1]);
    m.craft = TO.Craft.make(TO.Craft.VEHICLES[P.vehicle] || {}, [start[0], land.h(start[0], start[1]) + 1.6, start[1]], yaw);
    placeFoes(m);
    beatBegin(m);
    return m;
  }

  const rand = (m, k) => draw(m, k || 'place');
  const dry = (m, x, z) => m.land.h(x, z) > m.land.water + 1.2;

  function placePosts(m) {
    const T = TIERS[m.tier];
    let tries = 0;
    while (m.posts.length < T.posts && tries++ < 4000) {
      const x = 70 + rand(m) * 372;
      const z = 70 + rand(m) * 372;
      if (!dry(m, x, z)) continue;
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 110)) continue;
      // a post stands on fairly level ground
      const n = m.land.normal(x, z);
      if (n[1] < 0.9) continue;
      m.posts.push({ id: m.posts.length, x, z, lit: false });
    }
  }
  /** The start: the dry, level spot farthest from the middle of the posts, so the run crosses the country. */
  function startPoint(m) {
    const cx = m.posts.reduce((a, p) => a + p.x, 0) / m.posts.length;
    const cz = m.posts.reduce((a, p) => a + p.z, 0) / m.posts.length;
    let best = [256, 256];
    let bestD = -1;
    for (let k = 0; k < 400; k++) {
      const x = 60 + rand(m) * 392;
      const z = 60 + rand(m) * 392;
      if (!dry(m, x, z) || m.land.normal(x, z)[1] < 0.93) continue;
      const d = Math.hypot(x - cx, z - cz);
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 70)) continue;
      if (d > bestD) {
        bestD = d;
        best = [x, z];
      }
    }
    return best;
  }
  function addFoe(m, type, x, z) {
    const d = FOES[type];
    const f = { id: ++m.uid, type, x, z, y: m.land.h(x, z), vx: 0, vz: 0, yaw: 0, hp: d.hp, maxHp: d.hp, alive: true, still: 0, hit: 0, plan: null, spawn: 0 };
    m.foes.push(f);
    return f;
  }
  function placeFoes(m) {
    const T = TIERS[m.tier];
    // guards at each post, and nests between them
    m.posts.forEach((p, i) => {
      for (let k = 0; k < T.guards; k++) {
        const a = rand(m, 'foes') * Math.PI * 2;
        addFoe(m, T.kinds[(i + k) % T.kinds.length], p.x + Math.cos(a) * 22, p.z + Math.sin(a) * 22);
      }
    });
    let tries = 0;
    let nests = 0;
    while (nests < T.nests && tries++ < 500) {
      const x = 60 + rand(m, 'foes') * 392;
      const z = 60 + rand(m, 'foes') * 392;
      if (!dry(m, x, z)) continue;
      if (Math.hypot(x - m.craft.p[0], z - m.craft.p[2]) < 120) continue;
      if (m.posts.some((p) => Math.hypot(p.x - x, p.z - z) < 40)) continue;
      addFoe(m, 'nest', x, z).spawn = nests % T.every;
      nests++;
    }
  }

  /* ── events ── */
  const emit = (m, e) => m.events.push(e);

  /* ── the dice ── */
  function roll(m) {
    const take = Math.min(4, m.pool);
    const got = [];
    for (let i = 0; i < take; i++) {
      const faces = i === 3 ? elDie(PILOTS[m.pilot].el) : PLAIN;
      got.push(faces[Math.floor(draw(m, 'dice') * faces.length)]);
    }
    m.pool -= take;
    m.held = m.held.concat(got);
    emit(m, { t: 'roll', dice: got });
  }
  /** Spend one die: an AP ('A'), or an etherion of el (Omni pays when there is none of el). */
  function spend(m, el) {
    // a minted die is spent first: it was never in the pool, so it does not go back
    let k = m.mint.findIndex((x) => x.d === el);
    if (k < 0 && el !== 'A') k = m.mint.findIndex((x) => x.d === 'O');
    if (k >= 0) {
      m.mint.splice(k, 1);
      return true;
    }
    let i = m.held.indexOf(el);
    if (i < 0 && el !== 'A') i = m.held.indexOf('O');
    if (i < 0) return false;
    m.held.splice(i, 1);
    m.pool++;
    return true;
  }
  const has = (m, el) => m.held.includes(el) || m.mint.some((x) => x.d === el);
  const can = (m, el) => has(m, el) || (el !== 'A' && has(m, 'O'));
  /** Mint a temporary die (a reward): it lasts until it is spent or the next beat but one ends. */
  function mint(m, d, why) {
    m.mint.push({ d, until: m.beat.n + 1 });
    emit(m, { t: 'mint', d, why });
  }

  /* ── the beat ── */
  function beatBegin(m) {
    m.beat.n++;
    m.beat.t = 0;
    m.beat.planted = false;
    emit(m, { t: 'beat', n: m.beat.n });
    m.hops = m.hopsPerBeat || 1;
    m.mint = m.mint.filter((x) => x.until >= m.beat.n);
    roll(m);
    // nests breed
    const T = TIERS[m.tier];
    const alive = m.foes.filter((f) => f.alive && f.type !== 'nest').length;
    m.foes.forEach((n) => {
      if (!n.alive || n.type !== 'nest') return;
      n.spawn = (n.spawn + 1) % T.every;
      if (n.spawn || alive >= T.cap) return;
      const kind = T.kinds[Math.floor(draw(m, 'foes') * T.kinds.length)];
      const a = draw(m, 'foes') * Math.PI * 2;
      addFoe(m, kind, n.x + Math.cos(a) * 6, n.z + Math.sin(a) * 6);
      emit(m, { t: 'spawn', x: n.x, z: n.z });
    });
  }

  function plan(m, f) {
    // a foe that can reach the craft shows where it will strike
    const d = FOES[f.type];
    const c = m.craft;
    const dist = Math.hypot(c.p[0] - f.x, c.p[2] - f.z);
    if (f.still || !d.zone || dist > d.reach) return;
    if (f.type === 'brute') return addZone(m, f, f.x, f.z, true);
    const lead = f.type === 'stinger' ? 1.2 : 0.6;
    addZone(m, f, c.p[0] + c.v[0] * lead, c.p[2] + c.v[2] * lead, false);
  }
  function addZone(m, f, x, z, follows) {
    const d = FOES[f.type];
    const zn = { id: ++m.uid, by: f.id, kind: f.type, x, z, r: d.zone, dmg: d.dmg, follows: !!follows, planted: false };
    m.zones.push(zn);
    f.plan = zn.id;
    emit(m, { t: 'mark', id: zn.id, kind: f.type });
  }

  function downbeat(m) {
    const c = m.craft;
    const above = c.p[1] - m.land.h(c.p[0], c.p[2]);
    const airborne = c.air > 0.15 && above > 2.0;
    emit(m, { t: 'downbeat', n: m.beat.n });
    for (const zn of m.zones) {
      const f = m.foes.find((x) => x.id === zn.by);
      if (!f || !f.alive || f.still) continue;
      const inside = Math.hypot(c.p[0] - zn.x, c.p[2] - zn.z) < zn.r + 1.2;
      if (zn.kind === 'biter') {
        // it lunges into its mark
        f.x = zn.x - (zn.x - f.x) * 0.15;
        f.z = zn.z - (zn.z - f.z) * 0.15;
      }
      if (zn.kind === 'stinger') {
        TO.Land.cast(m.land, { kind: 'crater', x: zn.x, z: zn.z, r: 4.5, h: 1.6, dur: 0.25 });
      }
      if (zn.kind === 'brute') {
        TO.Land.cast(m.land, { kind: 'bump', x: zn.x, z: zn.z, r: 5, h: 1.8, dur: 0.3 });
        if (inside && !airborne) {
          const dx = c.p[0] - zn.x;
          const dz = c.p[2] - zn.z;
          const l = Math.hypot(dx, dz) || 1;
          c.v[0] += (dx / l) * 9;
          c.v[2] += (dz / l) * 9;
          c.v[1] += 7;
        }
      }
      emit(m, { t: 'land', kind: zn.kind, x: zn.x, z: zn.z, r: zn.r });
      if (!inside) continue;
      if (airborne) {
        m.stats.dodged++;
        emit(m, { t: 'dodge', x: c.p[0], z: c.p[2] });
        continue;
      }
      hurtCraft(m, zn.dmg, zn.kind);
    }
    m.zones = [];
    m.foes.forEach((f) => {
      f.plan = null;
      if (f.still) f.still = 0;
    });
    // posts: lit by a craft beside them now
    for (const p of m.posts) {
      if (p.lit) continue;
      if (Math.hypot(c.p[0] - p.x, c.p[2] - p.z) < POST_R) {
        p.lit = true;
        m.hull = Math.min(m.maxHull, m.hull + 4);
        emit(m, { t: 'post', id: p.id, x: p.x, z: p.z });
      }
    }
    if (m.posts.every((p) => p.lit)) return end(m, true, 'Every signal post is lit. The way across is open.');
    m.clock--;
    if (m.clock <= 0) end(m, false, 'Night fell before the posts were lit.');
  }

  function hurtCraft(m, n, by) {
    if (m.over) return;
    m.hull = Math.max(0, m.hull - n);
    m.stats.taken += n;
    emit(m, { t: 'hurt', n, by, x: m.craft.p[0], y: m.craft.p[1], z: m.craft.p[2] });
    if (m.hull <= 0) end(m, false, 'The craft is wrecked.');
  }
  function hurtFoe(m, f, n, how) {
    if (!f.alive) return;
    f.hp -= n;
    f.hit = m.t;
    emit(m, { t: 'hit', id: f.id, n, how, x: f.x, y: f.y, z: f.z });
    if (f.hp <= 0) {
      f.alive = false;
      m.stats.kills++;
      m.zones = m.zones.filter((z) => z.by !== f.id);
      emit(m, { t: 'die', id: f.id, kind: f.type, x: f.x, y: f.y, z: f.z });
    }
  }
  function end(m, won, why) {
    if (m.over) return;
    m.over = true;
    m.won = won;
    m.why = why;
    emit(m, { t: won ? 'win' : 'lose', why });
  }

  /* ── the casts and the boost ── */
  function act(m, a) {
    const c = m.craft;
    const fwd = TO.Q.rot(c.q, [0, 0, 1]);
    const yaw = Math.atan2(fwd[0], fwd[2]);
    const no = (why) => (emit(m, { t: 'no', why }), false);
    if (a === 'right') {
      if (!c.flipped) return no('Not flipped.');
      TO.Craft.right(c, m.land);
      return true;
    }
    if (a === 'hop') {
      const touch = c.wheels.filter((w) => w.contact).length;
      if (touch < 2 && !c.inWater) return no('');
      if (m.hops <= 0) return no('One hop a beat.');
      m.hops--;
      m.stats.hops++;
      const up = TO.Q.rot(c.q, [0, 1, 0]);
      const k = (c.spec.hop || 8.6) * (c.inWater ? 0.75 : 1);
      c.v[0] += up[0] * k;
      c.v[1] += up[1] * k;
      c.v[2] += up[2] * k;
      emit(m, { t: 'hop', x: c.p[0], y: c.p[1], z: c.p[2] });
      return true;
    }
    if (a === 'boost') {
      if (c.boost > 0) return no('Already boosting.');
      if (!spend(m, 'A')) return no('Boost needs 1 AP.');
      c.boost = 2.5;
      emit(m, { t: 'boost' });
      return true;
    }
    if (!CASTS[a]) return false;
    if (!can(m, a)) return no(`${CASTS[a].name} needs 1 ${{ M: 'Mass', C: 'Charge', S: 'Space', T: 'Time' }[a]} or Omni.`);
    if (a === 'M') {
      const sp = Math.max(8, V.len(c.v));
      const ahead = clamp(sp * 0.45, 7, 18);
      TO.Land.cast(m.land, { kind: 'ramp', x: c.p[0] + Math.sin(yaw) * ahead, z: c.p[2] + Math.cos(yaw) * ahead, yaw, r: 3.8, h: 3.6, len: 11, dur: 0.35 });
    }
    if (a === 'C') {
      const targets = m.foes
        .filter((f) => f.alive && Math.hypot(f.x - c.p[0], f.z - c.p[2]) < 50)
        .map((f) => {
          const dx = f.x - c.p[0];
          const dz = f.z - c.p[2];
          const d = Math.hypot(dx, dz);
          const ahead = (dx * fwd[0] + dz * fwd[2]) / (d || 1);
          return { f, s: d - ahead * 25 };
        })
        .sort((x, y) => x.s - y.s)
        .slice(0, 3);
      if (!targets.length) return no('No foe within 50 m for the Arc.');
      targets.forEach(({ f }, i) => {
        emit(m, { t: 'arc', from: i ? targets[i - 1].f.id : 0, id: f.id, x: f.x, y: f.y, z: f.z });
        hurtFoe(m, f, 5, 'arc');
      });
    }
    if (a === 'S') {
      let d = 30;
      // fold short of the rim
      while (d > 5) {
        const x = c.p[0] + Math.sin(yaw) * d;
        const z = c.p[2] + Math.cos(yaw) * d;
        if (x > 30 && x < 482 && z > 30 && z < 482) break;
        d -= 5;
      }
      const from = c.p.slice();
      c.p[0] += Math.sin(yaw) * d;
      c.p[2] += Math.cos(yaw) * d;
      c.p[1] = Math.max(c.p[1], m.land.h(c.p[0], c.p[2]) + 1.2);
      m.foes.forEach((f) => {
        if (!f.alive || f.type === 'nest') return;
        const dx = f.x - c.p[0];
        const dz = f.z - c.p[2];
        const dd = Math.hypot(dx, dz);
        if (dd < 8) {
          f.x += (dx / (dd || 1)) * 10;
          f.z += (dz / (dd || 1)) * 10;
          hurtFoe(m, f, 2, 'fold');
        }
      });
      emit(m, { t: 'fold', from, to: c.p.slice() });
    }
    if (a === 'T') {
      let n = 0;
      m.foes.forEach((f) => {
        if (!f.alive || f.type === 'nest' || Math.hypot(f.x - c.p[0], f.z - c.p[2]) > 40) return;
        f.still = 1;
        n++;
        m.zones = m.zones.filter((z) => z.by !== f.id);
      });
      if (!n) return no('No foe within 40 m to hold.');
      emit(m, { t: 'still', n, x: c.p[0], z: c.p[2] });
    }
    spend(m, a);
    m.stats.casts++;
    emit(m, { t: 'cast', el: a, name: CASTS[a].name, x: c.p[0], y: c.p[1], z: c.p[2] });
    return true;
  }

  /* ── foes ── */
  function stepFoes(m, dt) {
    const c = m.craft;
    for (const f of m.foes) {
      if (!f.alive) continue;
      const d = FOES[f.type];
      f.y = m.land.h(f.x, f.z);
      if (!d.speed || f.still) {
        f.vx *= 0.8;
        f.vz *= 0.8;
        continue;
      }
      const dx = c.p[0] - f.x;
      const dz = c.p[2] - f.z;
      const dist = Math.hypot(dx, dz) || 1;
      let tx = dx / dist;
      let tz = dz / dist;
      let want = d.speed;
      if (d.keep) {
        // a stinger keeps its range: closer than it likes, it backs off
        if (dist < d.keep - 6) {
          tx = -tx;
          tz = -tz;
        } else if (dist < d.keep + 6) want = 2;
      }
      if (dist > 150) want *= 0.35; // far from the craft a foe idles near its post
      // keep apart from each other
      for (const o of m.foes) {
        if (o === f || !o.alive) continue;
        const ox = f.x - o.x;
        const oz = f.z - o.z;
        const od = Math.hypot(ox, oz);
        if (od > 0 && od < 5) {
          tx += (ox / od) * (5 - od) * 0.4;
          tz += (oz / od) * (5 - od) * 0.4;
        }
      }
      const tl = Math.hypot(tx, tz) || 1;
      const water = m.land.h(f.x, f.z) < m.land.water ? 0.45 : 1;
      const ax = (tx / tl) * want * water - f.vx;
      const az = (tz / tl) * want * water - f.vz;
      const k = Math.min(1, dt * 3);
      f.vx += ax * k;
      f.vz += az * k;
      f.x = clamp(f.x + f.vx * dt, 35, 477);
      f.z = clamp(f.z + f.vz * dt, 35, 477);
      if (Math.hypot(f.vx, f.vz) > 0.5) f.yaw = Math.atan2(f.vx, f.vz);
    }
  }

  /* ── the craft against the foes: a ram ── */
  function collide(m) {
    const c = m.craft;
    for (const f of m.foes) {
      if (!f.alive) continue;
      const d = FOES[f.type];
      const dx = f.x - c.p[0];
      const dz = f.z - c.p[2];
      const dy = f.y + d.r * 0.6 - c.p[1];
      const dist = Math.hypot(dx, dz);
      if (dist > d.r + 1.8 || Math.abs(dy) > d.r + 1.5) continue;
      const nx = dx / (dist || 1);
      const nz = dz / (dist || 1);
      const closing = (c.v[0] - f.vx) * nx + (c.v[2] - f.vz) * nz;
      const own = c.v[0] * nx + c.v[2] * nz; // a ram is the craft driving in, not a foe walking into it
      if (closing <= 1 || own < 4) {
        // resting against it: just push apart
        f.x = c.p[0] + nx * (d.r + 1.8);
        f.z = c.p[2] + nz * (d.r + 1.8);
        continue;
      }
      // damage grows with the closing speed; a boost hits harder
      const n = Math.max(1, Math.round((Math.floor((closing - 4) / 3.2) + (c.boost > 0 ? 2 : 0)) * (c.spec.ram || 1)));
      m.stats.rams++;
      emit(m, { t: 'ram', id: f.id, n, x: f.x, y: f.y + d.r * 0.5, z: f.z, speed: closing });
      hurtFoe(m, f, n, 'ram');
      // the craft loses some speed into the foe; a heavy one stops it harder
      const heavy = f.type === 'brute' || f.type === 'nest';
      const keep = f.alive ? (heavy ? 0.25 : 0.6) : heavy ? 0.5 : 0.85;
      c.v[0] -= nx * closing * (1 - keep);
      c.v[2] -= nz * closing * (1 - keep);
      if (f.alive && f.type !== 'nest') {
        f.vx += nx * closing * 0.8;
        f.vz += nz * closing * 0.8;
        f.x += nx * 2;
        f.z += nz * 2;
      }
      if (heavy && f.alive && (c.spec.ram || 1) < 1.5) hurtCraft(m, 1, 'ram');
    }
  }

  /* ── one step ── */
  /* ── tricks: rotation gathered in the air, paid in minted dice on a clean landing ── */
  function tricks(m, wasAir, dt) {
    const c = m.craft;
    if (c.air > 0.15) {
      if (!m.trick) m.trick = { yaw: 0, pitch: 0, roll: 0, t: 0 };
      const wb = TO.Q.inv(c.q, c.w);
      m.trick.pitch += wb[0] * dt;
      m.trick.yaw += wb[1] * dt;
      m.trick.roll += wb[2] * dt;
      m.trick.t = c.air;
    } else if (m.trick && c.air === 0) {
      const t = m.trick;
      m.trick = null;
      if (c.flipped || t.t < 0.6) return;
      const turns = (x) => Math.floor(Math.abs(x) / (Math.PI * 2) + 0.3);
      const names = [];
      const spin = turns(t.yaw);
      const flip = turns(t.pitch);
      const barrel = turns(t.roll);
      if (spin) names.push(spin > 1 ? `${spin * 360} spin` : '360 spin');
      if (flip) names.push(flip > 1 ? `${flip}× ${t.pitch > 0 ? 'front' : 'back'}flip` : t.pitch > 0 ? 'frontflip' : 'backflip');
      if (barrel) names.push(barrel > 1 ? `${barrel}× barrel roll` : 'barrel roll');
      const big = t.t >= 1.6;
      if (!names.length && !big) return;
      m.stats.tricks++;
      const score = spin + flip * 2 + barrel * 2 + (big ? 1 : 0);
      emit(m, { t: 'trick', names, air: t.t, score });
      // the reward: AP for air, Omni for a rotation, a second Omni for a combo
      if (big || names.length) mint(m, 'A', 'air');
      if (names.length) mint(m, 'O', names.join(' + '));
      if (score >= 4) mint(m, 'O', 'combo');
    }
  }

  function step(m, input, dt) {
    m.events = [];
    if (m.over) return m;
    input = input || {};
    if (input.act) act(m, input.act);
    m.t += dt;
    m.tick++;
    const wasAir = m.craft.air;
    TO.Craft.step(m.craft, m.land, input, dt);
    tricks(m, wasAir, dt);
    TO.Land.step(m.land, dt);
    if (m.craft.air > 0) m.stats.air += dt;
    // a craft left on its roof rights itself after a moment
    const cs = m.craft;
    m.flipT = cs.flipped && Math.hypot(cs.v[0], cs.v[2]) < 4 ? m.flipT + dt : 0;
    if (m.flipT > 1.2) {
      TO.Craft.right(cs, m.land);
      m.flipT = 0;
      emit(m, { t: 'righted' });
    }
    stepFoes(m, dt);
    collide(m);
    // the beat
    const b = m.beat;
    const before = b.t / BEAT;
    b.t += dt;
    const now = b.t / BEAT;
    if (before < 0.3 && now >= 0.3) for (const f of m.foes) if (f.alive && !f.plan) plan(m, f);
    // a mark that follows the craft does so until the plant
    if (!b.planted)
      for (const zn of m.zones) {
        if (!zn.follows || zn.kind === 'brute') continue;
        const c = m.craft;
        zn.x += (c.p[0] + c.v[0] * 1.2 - zn.x) * Math.min(1, dt * 1.6);
        zn.z += (c.p[2] + c.v[2] * 1.2 - zn.z) * Math.min(1, dt * 1.6);
      }
    for (const zn of m.zones) {
      if (zn.kind !== 'brute') continue;
      const f = m.foes.find((x) => x.id === zn.by);
      if (f && !b.planted) {
        zn.x = f.x;
        zn.z = f.z;
      }
    }
    if (before < PLANT && now >= PLANT) {
      b.planted = true;
      m.zones.forEach((z) => (z.planted = true));
      emit(m, { t: 'plant' });
    }
    if (b.t >= BEAT) {
      downbeat(m);
      if (!m.over) beatBegin(m);
    }
    // the craft fell into deep water or off the world
    if (m.craft.p[1] < m.land.water - 6) end(m, false, 'The craft sank.');
    return m;
  }

  TO.Mission = { make, step, act, can, spend, mint, addFoe, BEAT, PLANT, HZ, POST_R, FOES, CASTS, PILOTS, TIERS, ELS };
})(typeof window !== 'undefined' ? window : globalThis);
