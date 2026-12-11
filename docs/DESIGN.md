# Tumult: Overland — design and bars

Tumult as a vehicular action game. You pilot a rugged land-craft across living country that you and your
foes reshape. The tabletop's rules set the rhythm: a shared **beat**, **dice** rolled each beat, the four
**elements**, foes that **telegraph and plant** before the **downbeat** resolves everything at once.

## Pillars

1. **Driving feels great.** A real suspension on every wheel, weight that shifts, drifts you can hold,
   air you can land. Physics is the rigorous half of the game (calibrated, below); everything else is
   allowed to be bold.
2. **The land is alive.** Every element cast reshapes the terrain you are driving on: raise a ramp ahead
   of you, cut a trench behind you, blast a crater under a foe. Foes reshape it too.
3. **The tabletop sets the tempo.** One beat is 6 seconds. Each beat rolls 4 of your 15 dice: hollow faces
   are AP (boost, ram), symbols are etherions of Mass, Charge, Space or Time (casts). Foes show what they
   will do; at the plant point (65% of the beat) their marks stop moving; at the downbeat they all land.
   Be elsewhere by then, or be fast enough to hit them first.
4. **Not every problem is a fight.** Missions are about getting somewhere, holding something or carrying
   something across country; fighting is one way through, never the objective.
5. **Pilots are people.** Each pilot is one of Tumult's painted pilots, with their own element dice and a
   signature ability.

## The controls

| Key | |
|---|---|
| W / S | throttle / brake and reverse |
| A / D | steer |
| Space | handbrake (drift) |
| Shift | boost (1 AP, a burst of speed; ramming at speed is your attack) |
| 1 2 3 4 | the four element casts: Mass, Charge, Space, Time |
| Q | Focus: the world slows while held, for reading and aiming |
| R | right yourself if flipped |
| Esc | pause |

## Bars (set before building; reported pass/fail by `node checks/all.js`)

| Bar | Floor (must pass) | Stretch |
|---|---|---|
| Free fall | drop distance within 1% of g t^2 / 2 after 1 s | 0.1% |
| Rest sag | a parked craft settles within 3% of the sag the springs predict | 1% |
| Top speed | flat-ground top speed within 5% of the engine/drag equilibrium | 2% |
| Brake hold | parked with the brake on a 15 degree slope, slides under 0.25 m in 10 s | 0.05 m |
| No free energy | with the engine off, total energy never rises by more than 1% over 20 s of bouncing | 0.1% |
| Determinism | the same seed and inputs give the same state hash after 60 s | |
| Sim cost | one sim step with 24 foes under 0.5 ms in Node | 0.2 ms |
| Winnable | the autopilot wins tier 1 on at least 80% of 20 seeds | 95% |
| Not trivial | the autopilot wins tier 3 on 30% to 85% of 20 seeds | 50 to 70% |
| Clean page | no console or page error in a headless browser through title, mission, win or loss | |

## Fidelity, on purpose

Rigorous: suspension, tyres, rigid-body motion, collisions with the land, determinism.
Bold and stylised: the look of the land and the creatures, the size of explosions, the colour of the sky.
Never almost-real.

## What died and why (kept up to date)

- **The old prototype's ray-marched land** (TumultTTG `prototypes/landfall`): beautiful, but every frame
  costs a full-screen march, physics had to query a signed-distance field, and vehicles were an
  afterthought. Replaced by a heightfield mesh (three.js) that the physics reads directly.
- **Turn-based movement on a graph**: kept only as the beat. Movement is continuous.
