/* Contraptions lab — round 2: every worked device the Atlas names (its etherion primitives and its
   device table), each built from parts and joints over the same sim, with the inputs a player has: the
   crank (d-pad, nearest tensioner or winch), join and cut, grab, sing (RB), use (LB: light a lamp, open a chest).
   Each scene sets W.parts for its bars and W.note for the page. Mechanics only; no names from the setting. */
(function (g) {
  "use strict";
  const LAB = g.LAB;
  const P = LAB.PARTS;
  const add = (W, spec, x, y, a = 0, o = {}) => LAB.addBody(W, spec, x, y, a, o);
  const fixed = (W, spec, x, y, a = 0, o = {}) => LAB.addBody(W, spec, x, y, a, { ...o, fixed: true, kind: o.kind || "frame" });
  const box = (mat, hw, hh, depth = 0.4, extra = {}) => ({ shape: "box", hw, hh, depth, mat, ...extra });
  function stage(o = {}, vx = -12) {
    const W = LAB.makeWorld({ g: o.g ?? 1, seed: o.seed || 21, wind: o.wind || 0, tempC: o.tempC ?? 15, land: { height: o.height || (() => 0), paved: o.height ? null : [-24, -9, 26, 12] } });
    W.vessel = LAB.makeVessel(W, vx, LAB.landH(W.land, vx) + 1.2);
    W.focus = () => [o.fx ?? 0.5, o.fy ?? 3]; // where the page looks: the device, until you drive off
    return W;
  }
  const wire = (W, A, fa, B, fb) => {
    // a wire from face fa of A to face fb of B (0 the + face, 1 the − face)
    const pt = (b, f) => {
      const n = LAB.faceNormal(b);
      const e = b.hw >= b.hh ? b.hh : b.hw;
      const s = f === 0 ? 1 : -1;
      return [b.x + n[0] * e * s * 0.9, b.y + n[1] * e * s * 0.9, b.z + n[2] * e * s * 0.9];
    };
    const pa = pt(A, fa),
      pb = pt(B, fb);
    return LAB.addJoint(W, "wire", A, B, 0, 0, { ax: pa[0], ay: pa[1], az: pa[2], bx: pb[0], by: pb[1], bz: pb[2] });
  };
  // a prop: two posts and a crossbar for a device's fixed parts to hang from. Looks only: it stands clear in depth,
  // and field lines pass it by (tag "prop")
  function trestle(W, x, top, half = 1.3, hwBar = 0.12, mat = "oak") {
    for (const z of [-half, half]) fixed(W, box(mat, 0.1, top / 2, 0.2), x, top / 2, 0, { z, tag: "prop" });
    fixed(W, box(mat, hwBar, 0.09, half * 2 + 0.2), x, top + 0.09, 0, { tag: "prop" });
  }
  const view = (W, eye, look) => (W.view = { eye, look });
  LAB.wireFaces = wire;

  const S = [];

  /* ── Mass ── */
  S.push({
    id: "strain-hammer",
    name: "Strain hammer",
    tags: "Mass · stretch · Ledger",
    note: "A Mass-infused iron head on a plain yoke. Crank the treadle (d-pad up) at the top: the stretched head grows heavy, and the lift of that weight is paid out of the treadle's work. Cut the trip rope (B) and it lands at eight times its weight. Ease the treadle (d-pad down) at the bottom to get the work back.",
    build(o = {}) {
      const W = stage(o);
      fixed(W, box("stone", 0.25, 2.5, 0.5), -0.3, 2.5);
      const arm = add(W, box("timber", 1.6, 0.08, 0.2), 1.6, 5.0, 0, { tag: "arm" });
      LAB.addJoint(W, "hinge", arm, null, 0, 5.0, { land: false, unbreakable: true });
      const head = add(W, box("metal", 0.15, 0.15, 0.2, { K: 200000 }), 3.2, 4.77, 0, { tag: "head" });
      head.e.M = o.infuse ?? 70; // infused earlier by a crystal
      const yoke = LAB.addJoint(W, "tension", head, arm, 3.2, 4.92, { unbreakable: true });
      const trip = LAB.addJoint(W, "rope", arm, null, 3.0, 5.0, { bx: 3.0, by: 6.5, land: false, rating: 5 });
      fixed(W, box("stone", 0.5, 1.1, 0.6), 2.35, 1.1, 0, { tag: "anvil" });
      W.parts = { arm, head, yoke, trip };
      view(W, [7.5, 4.6, 8], [1.4, 3, 0]);
      return W;
    },
  });
  S.push({
    id: "airship",
    name: "Tensegrity airship",
    tags: "Mass · squeeze · Ledger",
    note: "Four Mass-infused spruce struts on a silk hull, held by plain cables. Crank the windlasses to squeeze the struts (d-pad down): they lose their weight and the hull floats with its gondola. Ease one end (d-pad up near it) and the ship tilts; ease all and it sinks.",
    build(o = {}) {
      const W = stage(o, -16);
      const hull = add(W, box("silk", 4, 1.5, 4), 0, 2.2, 0, { tag: "hull", group: 9 });
      const struts = [];
      const winds = [];
      // fore and aft, above and below, on alternate sides: the four balance in pitch and in roll
      for (const [sx, sy, sz] of [
        [-2, 1.45, 1.1],
        [2, 1.45, -1.1],
        [-2, -1.45, -1.1],
        [2, -1.45, 1.1],
      ]) {
        const s = add(W, box("spruce", 1.9, 0.06, 0.12, { K: 20000 }), sx, 2.2 + sy, 0, { tag: "strut", group: 9, z: sz });
        s.e.M = 100;
        struts.push(s);
        winds.push(LAB.addJoint(W, "tension", s, hull, sx, 2.2 + sy, { unbreakable: true, z: sz }));
      }
      // two cradles hold the hull clear of the ground (and of its gondola) until it floats
      for (const x of [-3, 3]) fixed(W, box("stone", 0.3, 0.35, 1.2), x, 0.35, 0, { tag: "prop" });
      const gondola = add(W, box("timber", 0.5, 0.25, 0.6), 0, 0.25, 0, { tag: "gondola", mass: 30 });
      LAB.addJoint(W, "rope", gondola, hull, 0, 0.5, { bx: 0, by: 0.7, length: 1.2 }); // slack until the hull lifts
      W.parts = { hull, struts, winds, gondola };
      W.focus = () => [hull.x, hull.y];
      view(W, [-8, 5.5, 11], [0, 2.6, 0]);
      return W;
    },
  });
  S.push({
    id: "weight-lamp",
    name: "Weight lamp",
    tags: "Mass · lines",
    note: "A Mass-infused lead bob stretched in a cage, with a bent Charge bar wired across it. The voltage projects the bob's extra weight down its field: the block below grows heavy and is pinned, and the lamp is pushed back just as hard (it is bolted down). The right-hand lamp wears a lodestone collar: a narrow beam that carries far.",
    build(o = {}) {
      const W = stage(o);
      const lamp = (x, collar) => {
        trestle(W, x + 0.65, 6.4, 1.5, 1.9);
        const cage = fixed(W, box("steel", 0.4, 0.06, 0.4), x, 6.3, 0, { tag: "cage" });
        const bob = fixed(W, P.bob, x, 6.0, 0, { tag: "bob" });
        bob.e.M = 40; // lead takes Mass at 1.25: 40 units show as 50 would in iron
        const strain = LAB.addJoint(W, "tension", bob, cage, x, 6.2, { set: 1, unbreakable: true });
        const pile = fixed(W, { ...P.bar, hw: 0.5 }, x + 1.3, 6.0, 0, { tag: "pile" });
        pile.e.C = 200;
        const bendJ = LAB.addJoint(W, "bend", pile, null, x + 1.3, 6.0, { set: 1, land: false, unbreakable: true });
        wire(W, pile, 0, bob, 0);
        wire(W, pile, 1, bob, 1);
        let col = null;
        if (collar) {
          col = fixed(W, P.lodestone, x, 5.6, 0, { tag: "collar" });
          LAB.addJoint(W, "weld", col, bob, x, 5.8);
        }
        const target = add(W, P.block, x, 0.4, 0, { tag: "target" });
        return { cage, bob, strain, pile, bendJ, target, collar: col };
      };
      W.parts = { open: lamp(0, false), collar: lamp(6, true) };
      W.focus = () => [3.5, 3.5];
      view(W, [11, 5.2, 11.5], [3, 3.1, 0]);
      return W;
    },
  });
  S.push({
    id: "heavy-coat",
    name: "Heavy-coat",
    tags: "Mass · squeeze · Ledger",
    note: "Two Mass-infused lead plates strapped to the vessel by winding harnesses. Wind them at the foot of the hill (d-pad down): squeezed, they lose most of their weight, and the climb costs the motor far less. At the top, easing them (d-pad up) brings their weight back, paid out of the winding.",
    build(o = {}) {
      const slope = (x) => (x < 0 ? 0 : x < 20.25 ? x * 0.4 : 8.1); // 22°: four driven wheels take a bare vessel up it with ease
      const W = stage({ ...o, height: slope }, -6);
      const v = W.vessel;
      const plates = [],
        straps = [];
      for (const dx of [-0.5, 0.5]) {
        // 600 kg of lead each: more than the motors can take up the hill
        const p = add(W, box("lead", 0.4, 0.05, 0.66, { K: 200000 }), v.chassis.x + dx, v.chassis.y + 0.34, 0, { group: 1, tag: "plate" });
        p.e.M = 80; // lead takes Mass at 1.25
        plates.push(p);
        straps.push(LAB.addJoint(W, "tension", p, v.chassis, v.chassis.x + dx, v.chassis.y + 0.29, { unbreakable: true }));
      }
      W.parts = { plates, straps };
      W.focus = null;
      W.drive = true; // the page starts this one at the wheel
      view(W, [-12, 3.2, 7], [-5, 1, 0]);
      return W;
    },
  });

  /* ── Charge ── */
  S.push({
    id: "tension-pile",
    name: "Tension pile",
    tags: "Charge · stretch · Ledger",
    note: "Charge-infused copper strings on a windlass. Crank (d-pad up): the strings stretch and go positive, and the windlass frame, squeezed by the same force, goes negative. One crank charges both terminals; the lamp between them lights. Release the windlass (d-pad down) and the charge comes back as current: the lamp lights again.",
    build(o = {}) {
      const W = stage(o);
      const strings = fixed(W, P.bar, 0, 3.0, 0, { tag: "strings" });
      const frame = fixed(W, P.bar, 0, 1.6, 0, { tag: "frame" });
      strings.e.C = 200;
      frame.e.C = 200;
      const windlass = LAB.addJoint(W, "tension", strings, frame, 0, 2.3, { unbreakable: true });
      fixed(W, box("stone", 0.1, 1.2, 0.3), -1, 1.2);
      fixed(W, box("stone", 0.1, 1.2, 0.3), 3, 1.2);
      const lamp = fixed(W, P.lamp, 3, 2.6, 0, { tag: "lamp" });
      wire(W, strings, 0, lamp, 0);
      wire(W, lamp, 1, frame, 0);
      W.parts = { strings, frame, windlass, lamp };
      view(W, [5, 3.4, 6.5], [0.8, 2.1, 0]);
      return W;
    },
  });
  S.push({
    id: "strain-battery",
    name: "Strain battery",
    tags: "Charge · bend",
    note: "A Charge-infused copper bar in a bending clamp. Crank the clamp (d-pad up): the stretched face goes positive, the squeezed face negative. Clamped, it holds the charge. Join a wire (X, wire joint) from the lamp's free face to the bar's other face and the lamp lights from what the bend stored.",
    build(o = {}) {
      const W = stage(o);
      fixed(W, box("stone", 0.3, 0.9, 0.5), 0, 0.9);
      const bar = fixed(W, P.bar, 0, 2.0, 0, { tag: "bar" });
      bar.e.C = 200;
      bar.open = -1; // glazed with base: it holds its charge (and its infusion)
      W.washWear = 0;
      const clamp = LAB.addJoint(W, "bend", bar, null, 0, 2.0, { land: false, unbreakable: true });
      const lamp = fixed(W, P.lamp, 2.6, 2.0, 0, { tag: "lamp" });
      wire(W, bar, 0, lamp, 0);
      W.parts = { bar, clamp, lamp };
      view(W, [4.8, 3.1, 5.5], [1.2, 1.8, 0]);
      return W;
    },
  });
  S.push({
    id: "rail",
    name: "Lodestone rail",
    tags: "Mass · lines · magnet",
    note: "A weight lamp shining down onto a rail of lodestones. The rail confines the field and carries it round the corner and 16 m along to the far block, which is pinned as hard as if the lamp were overhead. The middle block is the same distance away in the open: it feels nothing.",
    build(o = {}) {
      const W = stage(o, -16);
      trestle(W, 0.65, 6.4, 1.5, 1.9);
      const cage = fixed(W, box("steel", 0.4, 0.06, 0.4), 0, 6.3);
      const bob = fixed(W, P.bob, 0, 6.0, 0, { tag: "bob" });
      bob.e.M = 40;
      LAB.addJoint(W, "tension", bob, cage, 0, 6.2, { set: 1, unbreakable: true });
      const pile = fixed(W, { ...P.bar, hw: 0.5 }, 1.3, 6.0);
      pile.e.C = 200;
      LAB.addJoint(W, "bend", pile, null, 1.3, 6.0, { set: 1, land: false, unbreakable: true });
      wire(W, pile, 0, bob, 0);
      wire(W, pile, 1, bob, 1);
      const stones = [];
      // down from the lamp, along the ground, then round a corner into the depth: the field follows the stones
      const pts = [
        [0, 4.5, 0],
        [0, 3.2, 0],
        [0, 1.9, 0],
      ];
      for (let i = 1; i <= 6; i++) pts.push([i * 1.3, 1.9, 0]);
      for (let i = 1; i <= 6; i++) pts.push([7.8, 1.9, i * 1.3]);
      for (const [x, y, z] of pts) {
        stones.push(fixed(W, P.lodestone, x, y, 0, { tag: "rail", z }));
        if (y < 2) fixed(W, box("stone", 0.08, (y - 0.2) / 2, 0.16), x, (y - 0.2) / 2, 0, { z, tag: "prop" });
      }
      for (let i = 1; i < stones.length; i++)
        LAB.addJoint(W, "weld", stones[i], stones[i - 1], (stones[i].x + stones[i - 1].x) / 2, (stones[i].y + stones[i - 1].y) / 2, { z: (stones[i].z + stones[i - 1].z) / 2 });
      const last = stones[stones.length - 1];
      const far = add(W, P.block, last.x, 1.9, 0, { tag: "far", z: last.z + 3 });
      fixed(W, box("stone", 0.5, 0.75, 1), far.x, 0.75, 0, { z: far.z });
      const path = 4.5 - 1.9 + 7.8 + 7.8 + 3;
      const open = add(W, P.block, -path / 1.5, 0.4, 0, { tag: "open" });
      W.parts = { bob, stones, far, open, path };
      W.focus = () => [4, 3];
      view(W, [-5.5, 7.5, 13.5], [4.5, 2.4, 3.5]);
      return W;
    },
  });

  /* ── Space ── */
  S.push({
    id: "roomy-chest",
    name: "Roomy chest",
    tags: "Space · stretch · doors · heat",
    note: "Space-infused cedar held in tension by three iron hoops: the inside is three times the outside. Drop parts onto it to put them in (release over it), LB to take one out. Contents keep their weight. Cut hoops (B): one is enough to hold it, but cut the last and the room shrinks round what is inside.",
    build(o = {}) {
      const W = stage(o);
      const chest = add(W, { ...P.chest, K: 20000 }, 0, 0.46, 0, { tag: "chest", group: 5 });
      chest.e.S = 31;
      chest.strain = 1; // built with its hoops on
      const hoops = [];
      for (const dy of [-0.3, 0, 0.3]) {
        const h = add(W, P.hoop, 0, 0.46 + dy, 0, { tag: "hoop", group: 5 }); // a band round the staves: it never fights them
        hoops.push(LAB.addJoint(W, "tension", chest, h, 0, 0.46 + dy, { set: 1 }));
      }
      // what it holds: ten stones (six would fill it without the infusion; a container's room is a volume)
      const stone = box("rock", 0.24, 0.24, 0.48);
      for (let i = 0; i < 10; i++) chest.contents.push(LAB.addBody(W, stone, 0, -50 - i));
      W.bodies = W.bodies.filter((b) => !chest.contents.includes(b));
      chest.room = Math.pow(Math.exp(LAB.ETHER.k.S * 31), 3);
      LAB.massProps(chest);
      for (let i = 0; i < 3; i++) add(W, stone, 2 + i * 0.7, 0.25);
      W.parts = { chest, hoops };
      view(W, [3.4, 2.3, 4.2], [0.7, 0.5, 0]);
      return W;
    },
  });
  S.push({
    id: "skip-bow",
    name: "Skip bow",
    tags: "Space · bend · downhill",
    note: "A courier with a Space-infused ash bow at a ravine. Draw it (d-pad up): the back swells, the belly shrinks, and the courier slides forward without pushing the ground, across the gap. The slide drains the draw; when it is spent, it stops.",
    build(o = {}) {
      const ravine = (x) => (x < 2 ? 0 : x < 8 ? -6 : -1.5);
      const W = stage({ ...o, height: ravine });
      const courier = add(W, P.porter, 0, 0.86, 0, { tag: "courier" });
      const bow = add(W, { ...P.bow, K: 6000 }, 0.4, 1.2, Math.PI / 2 + 0.1, { tag: "bow" }); // aimed a little up
      bow.e.S = 30;
      const draw = LAB.addJoint(W, "bend", bow, courier, 0.3, 1.2, { unbreakable: true });
      W.parts = { courier, bow, draw };
      W.focus = () => [courier.x + 2, 1.5];
      view(W, [-5.5, 3.6, 8.5], [3, 0.2, 0]);
      return W;
    },
  });
  S.push({
    id: "windbreak",
    name: "Bent-frame windbreak",
    tags: "Space · bend · downhill",
    note: "A gale (25 m/s). Three lattices: plain on the left lets the wind through; the middle one is Space-infused and bent with its windward face squeezed, so the air slides over the top and the flag behind it hangs still; bend it the other way (d-pad down near it) and it funnels the wind.",
    build(o = {}) {
      const W = stage({ ...o, wind: o.wind ?? 25 }, -30);
      const flags = [];
      const lattice = (x, infuse, set) => {
        const l = add(W, P.lattice, x, 2, 0, { tag: "lattice" });
        LAB.addJoint(W, "weld", l, null, x, 0, { unbreakable: true });
        let j = null;
        if (infuse) {
          l.e.S = 40;
          j = LAB.addJoint(W, "bend", l, null, x, 0.05, { set, unbreakable: true });
        }
        const f = { x: x + 4, y: 1.5 };
        flags.push(f);
        return { l, j, flag: f };
      };
      W.parts = { plain: lattice(-12, false), bent: lattice(0, true, 1), flags };
      W.focus = () => [-4, 3];
      view(W, [-6, 6.5, 17], [-4, 1.8, 0]);
      return W;
    },
  });
  S.push({
    id: "hum-pump",
    name: "Hum pump",
    tags: "Space · rhythm",
    note: "A Space-infused bladder in a pipe, with check valves either side, and a reed tuned to its 5 Hz ring. Sing (hold RB) and each swell pushes water up into the high tank. The 11 Hz reed on the right pump is off its bladder's note: sing at it and almost nothing moves.",
    build(o = {}) {
      const W = stage(o, -16);
      W.tanks = [];
      W.pumps = [];
      const pump = (x, reedSpec) => {
        const lo = { x: x - 2, w: 1.4, floor: 0, level: 1, area: 2 };
        const hi = { x: x + 2, w: 1.4, floor: 2, level: 0.1, area: 2 };
        W.tanks.push(lo, hi);
        const bl = fixed(W, P.bladder, x, 0.9, 0, { tag: "bladder" });
        bl.e.S = 40;
        const reed = fixed(W, reedSpec, x, 1.4, 0, { tag: "reed" });
        LAB.addJoint(W, "weld", reed, bl, x, 1.25);
        const p = { bladder: bl, from: lo, to: hi, reed };
        W.pumps.push(p);
        return p;
      };
      W.parts = { tuned: pump(0, P.reed), off: pump(9, P.reedHigh) };
      W.focus = () => [4.5, 2];
      view(W, [4.5, 5, 12.5], [4.5, 1.4, 0]);
      return W;
    },
  });
  S.push({
    id: "heat-rod",
    name: "Heat rod",
    tags: "Space · doors · lines",
    note: "A forge at 900 °C and three Space-infused copper rods to three plates. Top: washed in acid and threaded through lodestones, it pipes the heat across with nothing lost to the sides. Middle: acid-washed, bare, it loses heat to the air along its length. Bottom: sealed with base, it is an insulator. Touch the acid or base pot to a rod to wash it.",
    build(o = {}) {
      const W = stage(o, -16);
      const forge = fixed(W, { ...P.forge, hh: 1.6 }, -1.6, 1.6, 0, { tag: "forge" });
      const rods = [];
      const lane = (y, open, stones) => {
        const rod = fixed(W, { ...P.rod, hw: 2 }, 1, y, 0, { tag: "rod" });
        rod.e.S = 200;
        rod.open = open;
        LAB.addJoint(W, "weld", rod, forge, -1, y);
        const plate = fixed(W, box("copper", 0.15, 0.15, 0.15), 3.15, y, 0, { tag: "plate" });
        LAB.addJoint(W, "weld", plate, rod, 3, y);
        if (stones) for (const x of [0, 1, 2]) LAB.addJoint(W, "weld", fixed(W, { ...P.lodestone, hw: 0.12, hh: 0.12 }, x, y + 0.2), rod, x, y + 0.06);
        rods.push({ rod, plate });
      };
      lane(2.8, 1, true);
      lane(1.6, 1, false);
      lane(0.4, -1, false);
      W.washWear = 0;
      add(W, P.acidPot, 6, 0.18);
      add(W, P.basePot, 7, 0.18);
      W.parts = { forge, rods };
      W.focus = () => [2, 2];
      view(W, [6.5, 3.8, 7.5], [1.6, 1.5, 0]);
      return W;
    },
  });

  /* ── Time ── */
  S.push({
    id: "press-cellar",
    name: "Press-cellar and quick-cask",
    tags: "Time · stretch · Ledger · doors",
    note: "A screw press squeezes a Time-infused terracotta jar: what is inside ages at a tenth of the pace. The press frame is Time-infused oak, stretched by the same squeeze, so the cask in it ages ten times faster. One crank (d-pad down), two products: watch the two clocks.",
    build(o = {}) {
      const W = stage({ tempC: 5, ...o });
      fixed(W, box("stone", 1.2, 0.2, 0.6), 0, 0.2);
      fixed(W, box("stone", 0.12, 1.1, 0.4), -1.0, 1.5);
      fixed(W, box("stone", 0.12, 1.1, 0.4), 1.0, 1.5);
      // the frame's section matches the jar's (0.25 × 0.4 oak bears what 0.5 × 0.5 terracotta does), so the same
      // squeeze shows as the same strain, mirrored
      const frame = fixed(W, box("oak", 1.0, 0.125, 0.4), 0, 2.725, 0, { tag: "cask" });
      frame.e.T = 192;
      frame.open = -1; // glazed with base, and the cellar is cold: the infusions hold
      W.washWear = 0;
      const jar = fixed(W, { ...P.jar, K: 20000 }, 0, 0.7, 0, { tag: "jar" });
      jar.e.T = 192;
      jar.open = -1;
      const screw = LAB.addJoint(W, "tension", jar, frame, 0, 1.0, { unbreakable: true });
      W.parts = { jar, frame, screw };
      view(W, [3.6, 2.7, 5], [0, 1.4, 0]);
      return W;
    },
  });
  S.push({
    id: "memory-lantern",
    name: "Memory lantern",
    tags: "Time · rhythm · squeeze",
    note: "A Time-infused glass pane in a compression clamp, facing a signal lamp. Clamped hard, light that falls on it comes out twenty times later. Blink the lamp (LB near it), then loosen the clamp (d-pad up) to replay what it saw, fast.",
    build(o = {}) {
      const W = stage(o);
      trestle(W, 0, 3.27, 0.9, 0.12);
      const clamp = fixed(W, box("steel", 0.6, 0.06, 0.5), 0, 3.2);
      const pane = fixed(W, { ...P.pane, K: 20000 }, 0, 3.0, 0, { tag: "pane" });
      pane.e.T = 250;
      const vice = LAB.addJoint(W, "tension", pane, clamp, 0, 3.1, { set: -1, unbreakable: true });
      const lamp = fixed(W, P.oilLamp, 0, 1.0, 0, { tag: "signal" });
      fixed(W, box("stone", 0.2, 0.42), 0, 0.42);
      W.parts = { pane, vice, lamp };
      view(W, [3.8, 3, 5.5], [0, 2, 0]);
      return W;
    },
  });
  S.push({
    id: "slow-clock",
    name: "Slow-glass clock",
    tags: "Time · squeeze",
    note: "Two pendulums. The right bob is Time-infused glass in a clamp: squeezed (d-pad down), it swings slow at a rate you can read off the infusion and the clamp, a steady reference for hour-long days.",
    build(o = {}) {
      const W = stage(o);
      fixed(W, box("stone", 2.4, 0.2, 0.5), 0, 6.45);
      for (const x of [-2.2, 2.2]) fixed(W, box("stone", 0.14, 3.125, 0.5), x, 3.125, 0, { tag: "prop" });
      const rod = box("reed", 1.2, 0.03, 0.02);
      const mk = (x, tag) => {
        const r = add(W, rod, x + 1.2 * Math.sin(0.25), 6 - 1.2 * Math.cos(0.25), -Math.PI / 2 + 0.25);
        LAB.addJoint(W, "hinge", r, null, x, 6, { land: false, unbreakable: true });
        const tip = [x + 2.4 * Math.sin(0.25), 6 - 2.4 * Math.cos(0.25)];
        const bob = add(W, { ...box("glass", 0.15, 0.15, 0.3), K: 20000 }, tip[0] + 0.15 * Math.sin(0.25), tip[1] - 0.15 * Math.cos(0.25), 0.25, { tag });
        const j = LAB.addJoint(W, "tension", bob, r, tip[0], tip[1], { unbreakable: true });
        return { rod: r, bob, j };
      };
      const plain = mk(-1, "plain"),
        slow = mk(1, "slow");
      slow.bob.e.T = 120;
      W.parts = { plain, slow };
      view(W, [4.5, 5.2, 9.5], [0, 4, 0]);
      return W;
    },
  });

  /* ── Doors ── */
  S.push({
    id: "acid-sluice",
    name: "Acid sluice",
    tags: "Charge · Space · doors",
    note: "A valve of Charge- and Space-infused copper sits in two lines: heat from the forge to a plate, and current from a bent battery to a lamp. Dose it with acid (touch the acid pot to it): both flow. Dose it with base: both stop.",
    build(o = {}) {
      const W = stage(o, -16);
      const forge = fixed(W, P.forge, -2.6, 0.5, 0, { tag: "forge" });
      const valve = fixed(W, box("copper", 0.4, 0.3, 0.3, { conductor: true }), -1.4, 0.8, 0, { tag: "valve" });
      valve.e.C = 60;
      valve.e.S = 60;
      valve.open = o.open ?? 1;
      LAB.addJoint(W, "weld", valve, forge, -2.0, 0.8);
      const plate = fixed(W, box("metal", 0.3, 0.3, 0.3), -0.7, 0.8, 0, { tag: "plate" });
      LAB.addJoint(W, "weld", plate, valve, -1.0, 0.8);
      fixed(W, box("stone", 0.3, 0.25, 0.4), -0.7, 0.25);
      fixed(W, box("stone", 0.3, 0.25, 0.4), -1.4, 0.25);
      const bat = fixed(W, P.bar, 2, 2.5, 0, { tag: "battery" });
      bat.e.C = 200;
      LAB.addJoint(W, "bend", bat, null, 2, 2.5, { set: 1, land: false, unbreakable: true });
      const lamp = fixed(W, P.lamp, 0.6, 2.5, 0, { tag: "lamp" });
      wire(W, bat, 0, valve, 0);
      wire(W, valve, 1, lamp, 0);
      wire(W, lamp, 1, bat, 1);
      W.washWear = 0;
      add(W, P.acidPot, 4, 0.18);
      add(W, P.basePot, 5, 0.18);
      W.parts = { forge, valve, plate, bat, lamp };
      W.focus = () => [0.5, 2];
      view(W, [4, 3.4, 7], [0.2, 1.4, 0]);
      return W;
    },
  });

  // the device scenes go after the Toybox and before the old round-1 scenes
  const at = LAB.SCENES.findIndex((s) => s.id === "toybox") + 1;
  LAB.SCENES.splice(at, 0, ...S);
  LAB.DEVICES = S.map((s) => s.id);
})(typeof window !== "undefined" ? window : globalThis);
