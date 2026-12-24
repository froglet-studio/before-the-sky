# Koto Physics (M4)

`engine/src/Koto.Physics` is Koto's own solver: rigid bodies and joints, soft and plastic links, land you dig and fill,
shallow water and splash particles, gravity and wind fields, per-body clock rate and size, and an effects API that
logs every bit of energy it adds. It references only the base library, `Koto.Math` and `Koto.Sim` (rule 1, checked by
`Koto.Physics.Tests/ArchitectureBars`). `Koto.Core/Physics` is the bridge that builds a world from a scene.

## The tick

One `PhysicsWorld.Step()` is one sim tick (120 Hz, `SimLayer.Dt`). In order:

1. **Land edits** queued with `Edit()` are applied (they are sim inputs, like player input), then everything wakes.
2. **Energy layer** leaks each body's channels toward the reservoir and applies their effects (mass, size, clock).
3. **Water forces** (buoyancy and drag on submerged bodies) and **air** (wind drag on bodies with a `DragArea`).
4. **8 substeps** (`PhysicsSettings.Substeps`), each: predict, find contacts (land first, then body pairs), then
   **4 coupled iterations** of joints and contact normals, then static friction (anchored), velocity update, and a
   velocity pass for dynamic friction, restitution (above 0.5 m/s) and motors.
5. **Links** (soft and plastic lattices): yield moves the rest length, break snaps the link.
6. Broken joints are removed and their bodies wake; **sleep** updates (islands of touching or jointed bodies).
7. **Fluid** (PBF splash particles, 2 substeps × 3 iterations) and, every 4th tick, **water** (virtual pipes, 30 Hz).
8. Forces clear, holds count down, **effects** record history for rewind; `Tick++`.

`Hash()` folds every body, joint, the land's chunk hashes, water and particles into one FNV hash, so two machines can
compare worlds each second.

## The parts

| File | What it does |
|---|---|
| `Body.cs`, `Shape.cs` | A rigid body (sphere or box), its mass, inertia, clock rate, size scale, sleep state. A particle is a sphere with locked rotation. |
| `Collide.cs` | Sphere/box contacts. Box-box is SAT with face clipping and edge-edge; land contacts sample box corners or the sphere. Each contact has a feature id so friction can be anchored across ticks. |
| `Joint.cs` | Fixed, hinge, slider (with limits), rope, motor and link. Each has a compliance and a break force or torque; force is λ/h². A fixed joint is a weld, and a rated weld can also yield: it carries no more than its limit, what it could not hold becomes its new rest angle or position, the limit rises toward the break value as it is worked, and it parts when its allowance of bend or slip is used up. |
| `Structure.cs` | Strength for built things. `Rate` gives a weld the strength of a section of material (force = stress × area, torque = stress × section modulus), `Weld` joins two bodies with it, and `Beam` makes a beam of rigid segments welded end to end. A material that yields (a metal) bends and stays bent; one that does not (glass, stone, timber) snaps at its break stress. Rated welds get extra solver sweeps (`WeldSweeps`) and add up what they carry as vectors, so a beam holds loads far above its own weight without sagging. |
| `SoftBody.cs` | Builds a block of particles joined by links (13 neighbours each), stiffness from the material. |
| `Land.cs` | A layered heightfield: up to 8 solid spans per column (so 4 voids: tunnels and overhangs), 32 m chunks, chunk hashes, an edit log. |
| `Water.cs` | Shallow water on the land's columns (virtual pipes), volume kept exact; buoyancy and drag. |
| `Fluid.cs` | Position-based fluid for splashes; a particle that lands under a wet surface or rests goes back into the water. |
| `Fields.cs` | Gravity and wind: uniform, latitude (strength runs geometrically between two values) or a grid. |
| `Effects.cs` | Teleport, hold, set velocity, impulse, track, rewind. Each costs energy and logs what it added. |
| `EnergyLayer.cs` | Channels charged into bodies; they leak to a reservoir and the ledger always balances. A held channel shows only while the body is strained: factor = exp(`ShowPerUnit` × the material's response and take × units held × strain), so stretched and squeezed are mirror images and a body at rest shows nothing. Strain comes from a clamp (`Clamp`, `Release`) or from the hand (`Grip`), which is a force (`HandGrip`), so a soft or thin body answers it and a stiff one needs a clamp. A material's `Hold` and a body's `Door` set how fast it leaks. A body's state reaches others only along a line (`Aim`): the line lends what its source shows of its own, in mass, size, clock and charge, to every responsive body along it, weakened by distance and by the target's take. An open line is a cone that fades with the square of the distance; a confined one is a narrow channel that fades slowly. Lines add in the exponent, so where two cross their factors multiply. Charged bodies push and pull each other, equal and opposite, by `ChargeForce` × q₁q₂ / (distance² + softening²), and the work goes on the layer's log. Every number is data on the layer or the material. |

## Bars (`engine/tests/Koto.Physics.Tests`)

| Spec bar | Where |
|---|---|
| P1 deterministic tick | `DeterminismBars`: same seed same hash every second; the bench world's hash after 10 s is recorded |
| P2 rigid and joints | `RigidBars`: ten-part contraption still after 60 s; joints made and broken while playing (breaks at 101% of rating, holds at 99%); hinge, slider, rope, motor; stacks |
| P3 soft and plastic | `SoftBars`: springs back below yield, dent stays past yield, snaps past break, ball dents a slab |
| P4 water and splashes | `LiquidBars`: trench fills level, volume within 0.1% while land changes, floating and sinking, splash returns with no volume lost |
| P5 field, clock, size | `OddBars`: free fall within 1% per field cell, 0.4× clock travels 0.4× as far, frozen bodies, growing bodies, wind |
| P6 land in chunks | `LandBars`: dig, fill, raise, tunnels, chunk dirtiness, log replay, 20 edits a minute with 24 foes under budget |
| P7 effects | `EffectBars`: no free energy except logged effects; unpaid effects refused; rewind; hold; energy ledger |
| Strength | `StrengthBars`: a steel beam holds below its yield and bends and stays bent above it (the onset is within 1% of stress × w·t²/4); glass holds then snaps without bending; twice the thickness carries four times the load; bending hardens the metal and bent far enough it breaks; a pulled rod stays longer; a crate bends a shelf; bending never adds energy; same hash every run |
| Lines | `FieldLineBars`, each a contraption: a line makes a far boulder light enough to shove, and the energy of its getting heavy again is logged; a line grows what it points at and nothing beside or behind it; crossed lines multiply; a confined line reaches 30 m where an open one has faded; felt takes size in full and iron a third; a ball falls down a slow line in twice the time; a spinning lamp sweeps; a rock that sinks floats where a light line and a growing line cross; a block grown between glass posts snaps them; same hash every run |
| Charge forces | `ChargeForceBars`: like charges push apart and unlike pull together with no net momentum; the push follows the inverse square and its work is logged; a charged crate floats over a floor plate of the same charge at the height its weight sets; a line that lends its charge shoves what it points at, and a plate of the other sign hauls it in; same hash every run |
| Field law | `FieldLawBars`: nothing shows at rest; the exponential law and its mirror; each material's take; half-lives by hold and door; the hand's reach by stiffness and shape; a bent bar's two faces; a body growing heavy gains only logged energy; same hash every run |
| Toy physics | `ToyPhysicsBars`: motors with real torque and servos that hold a target; panels that catch and lift air, fans and gusts, wells, mirrors; clumps stay rigid and never gain energy; a firm servo holds a 20 kg arm through a 0.2 kg pin; a block that grows fast throws what stands on it; overlapping things ease apart; a tipped raft comes back level; settling and draining a body keep the energy ledger exact |
| P8 step budget | `DeterminismBars`: the bench world (4 players, 24 foes, a contraption, land) steps under 4 ms in Release |

Scene bridge bars are in `Koto.Core.Tests/PhysicsSceneBars`. The contraptions yard (`game/scenes/yard.kscene`) plays the lines, charge forces and strength with a pad; its bars are `game/tests/BeforeTheSky.Tests/YardBars`.

## Toy physics (all off by default)

These settings exist because contraptions needed them; with them off, every recorded hash is what it was.

| Setting | What it does | What it fixed |
|---|---|---|
| `Gyroscopic` | spinning bodies keep their angular momentum | tops, big wheels |
| `PanelAir`, `AirLift` | thin faces catch the air and lift; `Gust` blows it | planes, kites, sails, parachutes, propellers |
| `Clumps` | everything fixed together moves as one rigid body (`Joint.Fused`) | light boards on a heavy hub shook apart |
| `Joint.Firm` | a motor or servo drives the clumps at its two ends, not two tiny pins | weak, sagging cranks and legs |
| `EvenGrowth` | a size change is spread over the substeps and pushes at the speed the face moves | poppers, hopping legs, pads that throw |
| `EscapeSpeed` | overlapping bodies part at a capped speed | things burst when stuck together by hand |
| `Water.MostDrag`, `Water.Rights` | capped water drag, and buoyancy that levels a hull | boats that stopped dead or lay on their side |

## The toybox

`game/scenes/toybox.kscene` is the contraption playground. A contraption is data (`Blueprint`: parts, joins, wires), so the
shelf's, the player's own copies and a dare's are the same thing. The pure part is `game/scripts/Toys/`: `ToyKit` (parts and
the bench that builds a blueprint), `ToyWorld` (runs them), the `Shelf*` files (the contraptions), `Hand` (what the player
can do), `Dares` and `Playground`. `Play/Toybox*.cs` draws it. To add a contraption, write one function on a shelf and add it to that
shelf's `All`; `ToyBars` then puts it out, runs it and wants it to do something without shaking apart.

## Known limits

- A single rigid body never deforms or breaks: a part that should bend or break is a beam, or bodies welded with `Structure.Weld`. A weld bends about any axis at the strength of its thin side, and a twist counts as a bend.
- A load put on all at once strains a beam up to twice as hard for a moment, as in life, so a beam can yield under a sudden load below its steady limit.
- Lines pass through everything but a mirror: no other material blocks, bends or carries one yet, and a line's power and shape are set by code, not yet by a circuit or by what the source is made of.
- Shapes are spheres, boxes and cylinders; capsules, convex hulls and meshes come when content needs them.
- Water runs on the CPU at 30 Hz; the spec's GPU water and 32,000 splash particles are not measured yet.
- Net sync of physics, `physics.*` MCP tools and a physics debugger wait for M5's play
  mode and M6's netcode.
- The Jolt fallback decision is due at week 16.
