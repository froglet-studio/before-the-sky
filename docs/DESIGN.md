# Before the Sky — design and bars

> This is the record of the browser prototype (December 2026). Where the game is going now is in
> [`VISION.md`](VISION.md); where it departs from what is below, VISION wins.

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
- **Stinger marks that follow the craft until the plant** (2026-12-11): the mark always led the
  craft by 1.2 s, so it sat on the road ahead whatever you did. Reading a telegraph stopped being a
  skill; 172 of the autopilot's damage over 20 tier 2 missions came from it. Marks now stay where they
  were aimed when they appear, and the game is weaving between them. Tier 2 wins went from 8/20 to 15/20.
- **Cliff-sided mesas**: 9% of the land was steeper than 30°, posts sat on tops a craft could not
  climb, and 0 of 10 tier 1 missions finished. Mesa sides now rise over about 18 m; under 1.2% is
  steeper than 30°.
- **Unlimited craters**: stinger craters stacked into pits nothing could drive out of. Scars now stop
  2.2 m below and 8 m above the land as it began.
- **A foe walking into a parked craft counting as a ram**: brutes wrecked craft waiting at posts. A ram
  now needs the craft itself driving in at over 4 m/s.

## Deliberate departures from the rigid body

- **Roll arm** (`rollArm` 0.6): tyre forces act 60% of the way up toward the centre of mass, as if
  the craft sat lower. Without it, hard cornering on a slope rolled the craft every few seconds. The
  physics bars still pass with it.

## Round 3 (Dec 11): guns and spell combos

- Every vehicle has its own gun that fires by itself at the best foe in its cone, so hands stay on driving and casting: Twin Bolters (buggy), Scattercannon (hauler), Needle Lance (skimmer, pierces), Tide Mortar (strider, lobbed splash). Guns heat; at full heat they lock for 2 s. A clean trick landing vents the heat, so tricks feed the gun as well as the dice.
- Each cast now sets up a second beat of play: Upheaval arms a Slam on the next landing; Arc leaves the craft charged (rams +3 and spark onward); Fold leaves a rift that drags foes in and bursts at the downbeat; Still makes held foes shatter (×2 from rams, guns and slams). Every cast has a rank 1–3 for the expedition.
- Any landing after 1.2 s of air is a small Slam.
- The extra player power made tier 3 trivial (90–100%), so tier 3's clock went 27 → 22 beats with 3 guards a post and up to 16 foes; tier 2's clock 26 → 24.
- What died: a fire button. With throttle, steer, hop, boost and four casts already on the pad, a manual trigger made the controller worse; auto-fire with heat keeps the decision (when to spend heat, when to vent with a trick) without a button.

## Round 4 (Dec 11): the expedition

- Five legs across rising country (tiers 1, 2, 2, 3, 3; the last is the boss leg). Hull carries over; the haven between legs mends half of the damage and offers three cards, one to take. The run is plain data in `src/sim/run.js`, saved to localStorage after every choice so an expedition can be continued.
- Cards are general improvements, in Tumult's spirit: cast ranks (I–III), Awaken (a plain d20 in the roll becomes another element d8) and Omni Core (a plain d20 becomes an ethereal d12, two of every symbol), gun damage and cooling, plating, ram spikes, two hops a beat, afterburner, scrap magnet, beacon tuning. Cards of the pilot's own element are three times likelier.
- Autopilot taking the first card each time (8 seeds): expedition won 50–100% depending on pilot, before the boss leg existed.

## Round 5 (Dec 11): mission kinds, new foes, the Maw

- Every mission keeps one list of goals (`m.posts`), each with a kind: `post` (lit at a downbeat), `cache` (taken by driving through), `nest` and `boss` (done when the foe falls). The expedition's legs now run posts → salvage → nest hunt → posts → the Maw.
- Leaper: marks two seconds down the road ahead, so driving straight on is what it punishes. Shellback: armoured against guns (×0.35), so it wants a ram, a slam or a cast. Neither names a counter; several verbs beat each.
- The Maw: 80 hp, leashed to its ground, stomps (a 13 m mark) and every third beat furrows a line of eight marks; calls two of its brood every third beat. Three anchor posts shield it: damage is divided by one plus the unlit anchors.
- Bars: a fresh tier 3 build beats the Maw 25–50% of the time; the expedition bar (autopilot, first card every haven) is 20–85% won, and stands at 40–70%.
- What died: a Maw that chased the craft across the map (it blocked the anchors and made the fight a chase: 0–12% won); a Maw at 150 hp (1 in 8); ramming the Maw costing hull (the bot ground itself down against it).

## Round 6 (Dec 11): game feel

- Floating damage numbers (gathered per foe while hits keep coming), a score, and a combo chain: kills, tricks, posts, caches and dodges within 3.5 s of each other link up; the score multiplier grows by half every five links, and every eighth link mints an Omni.
- A first-time hint for each mechanic as it first happens (gun, overheat, slam, charge, rift, shatter, tricks, combo, salvage), one at a time.
- Craft paint: without an environment map, metallic materials rendered almost black from the chase camera; metalness dropped to about 0.2 and the hull tinted toward the pilot's element.
- Cost: combo mints at every fifth link pushed Rosh's expedition to 90% won; every eighth with a 3.5 s window brought it back. The Scattercannon dropped from 4 to 3 (Nedira's expedition 90% → 80%) and Nedira's hull from 34 to 30.

## Round 7 (Dec 11): drift turbo, close calls, Overdrive

- Drift turbo: hold a drift (LT while steering, or Ctrl) and the sparks at the rear wheels go white, blue (0.8 s), orange (1.6 s), violet (2.6 s); let go for a free boost of 0.7, 1.3 or 2 s. It costs no AP, so the AP economy stays for the boost button, and driving well is its own reward.
- Close call: being outside a set mark but within 4.5 m of its edge at the downbeat is a feat (150, once a downbeat).
- Overdrive: feats fill a meter (score / 4000); full, R3 or F unleashes the pilot's element: Cataclysm (M, a 28 m ring of 8 and a shove), Tempest (C, 5 s of strikes, 3 each), Sunder (S, three rifts down the road, 10 each at the downbeat), Stasis (T, every foe within 90 m held). R3 was the focus button; focus keeps the left stick click.
- Cost: Rosh's Tempest at 6 s × 4 damage took his expedition to 90%; 5 s × 3 brings it to 80%. Tier 3's clock went 22 → 21 and the Maw 80 → 95 hp to hold tier 3 inside its bar.

## Round 8 (Dec 11): synergy cards, any vehicle, a sky for each leg

- Six synergy cards that tie two systems together: Turbo Rams (boosting rams +3), Static Tyres (an orange or violet drift release arcs to the nearest foes), Overcharger (Overdrive fills 50% faster), Hang Time (any landing after a second of air is a full Slam), Afterimage (Fold rifts at both ends), Deep Still (Still holds through two downbeats).
- Any pilot can take any vehicle: the pilot brings element, hull and Overdrive; the vehicle brings handling and gun. Each pilot starts in their own.
- Each leg has its own light: dusk, a hazy noon, a green dawn, night with headlights, and a burning storm for the Maw.
- Balance after the cards (16 seeds an expedition): Rosh 81%, Echo 75%, Nedira 69%, Ekora 44%. Rosh's hull 26 → 24, Echo's 20 → 22, the Needle Lance 1 → 1.5, the Tide Mortar fires every 0.95 s (was 1.1), the Tidestrider's power 130 → 145 kW (top speed still within 2% of its target), and salvage gets one beat less than the tier's clock instead of three.

## Round 9 (Dec 11): the controller feels the game

- Rumble through the Gamepad API's dual-rumble: a short low thump on every downbeat (the drum in the hands), heavy on a hit taken, a ram, a slam, an Overdrive, a big foe falling; a rising hum while a drift charges; a flick for each shot. Off in Sound if unwanted. tools/pad-check.js counts the rumbles from a pretend pad.
- Speed lines at the screen's edge from 30 m/s and whenever boosting.

## Round 10: the Stormcrown

A second boss, so the last leg is not always the same fight. The expedition picks by seed (odd: the Maw, even: the Stormcrown); a single boss run does the same.

- **The Stormcrown** flies 6 m up, out of ram reach. Every third beat it marks a wide circle and dives onto it at the drum, then sits grounded for two beats: that is the window to ram it. On other beats it cages you: a ring of marks with one gap and one in the centre, so you have to read the gap and drive through it.
- It shares the Maw's rules: anchors shield it, it calls brood, it is leashed to its home.
- Tier 3 boss, 8 seeds per pilot: Stormcrown Rosh 8/8, Nedira 4/8, Echo 6/8, Ekora 5/8 (the Maw: 8, 3, 5, 6).
- The boss bar moved to the bottom of the screen; at the top it sat on the beat clock. The shield now reads "shielded by 2 anchors" instead of a divisor.

What died: a flyer that never lands. Guns could still hit it but rams and Upheaval could not, so the vehicle fantasy went away in the one fight that should be loudest.

## Round 11: shards, the road and the shop

The haven was one choice of three cards. Now each haven has three decisions, and what you did in the leg pays into them.

- **Shards** drop from felled foes (1 small, 3 big or a nest), caches (3) and lit posts (2). They show under the score and float up where they drop.
- **The shop:** Mend 8 hull (10), Redraw the cards (8, then 12, 16…), Second card from this haven (40).
- **The road:** one happening per haven, drawn from five: a wreck, a humming shrine, fresh tracks, a storm front, a trader. Each has two sides, both with a price or a gift; none is a trap. Two of them change the next leg (start with Overdrive full, or two more beats).
- The haven now mends a third of the damage, not half, since shards can buy more.
- Bar added: shards at a haven average 10–60 (enough to buy something, not everything). It reads 49 with the autopilot, which spends only on mending under 60% hull and on second cards.
- Expedition with the autopilot buying: Rosh 81%, Nedira 81%, Echo 75%, Ekora 69% (all inside the floor).

What died: second card at 14 and then 30 shards. The autopilot bought one at every haven and Rosh won 88%, over the floor's top.

## Round 12: elites and heat

The expedition needed a reason to go again after a win, and fights needed foes worth singling out.

- **Elites:** a foe with an affix, 2.5× hp and 30% bigger, in a turning ring of its affix's colour with its name over it. It scores double and drops 5 shards. Affixes are general verbs: **Swift** (half again as fast), **Mending** (heals when left alone for 2 s), **Splitting** (bursts into two biters), **Warded** (takes 40% less from spells, so guns and rams matter). Tier 2 has one, tier 3 two. A first-time hint names the affix when one comes into sight; the brief lists them.
- **Heat 0–5:** winning an expedition unlocks the next heat, picked on the pilot screen. Each heat makes every foe 10% tougher and adds an elite to each leg (half as many on the boss leg); every two heats take a beat of daylight.
- Bar added: heat 3 must win 10% or more, and at least 15 points under heat 0. Autopilot: heat 3 34% vs heat 0 56%.
- Echo's hull 22 → 20: the new elites drew the foe stream differently and Echo's expedition rose to 88%; at 20 it is 75%.

What died: a Volatile affix that left a mark where the elite fell. Marks belong to a living foe in the sim (a dead foe's marks are cleared), and a mark that outlives its foe would have been a special case.

## Round 13: launch lanes

The vehicles are best in the air, and the land only made ramps when you cast Upheaval. Now every country has places to play.

- **Six launch lanes:** a boost pad, then a permanent ramp 16 m on, laid along a dry, fairly level run of 30 m. **Six loose pads** elsewhere. They sit 30 m or more from any goal and 40 m from each other.
- **A pad** gives 1.1 s of boost and a 6 m/s shove along its arrow, scores 100 and counts as a combo link, then rests 1.5 s. Three cyan chevrons run a wave along it and flare white when ridden; it has its own sound and rumble.
- They are placed on their own random stream, so a country's posts and foes stay the same as before.
- Tier 3 clock 21 → 20: the lanes let Ekora's single tier 3 win 90%, over the floor. At 20 every pilot's tier 3 is 60–75%.

What died: pads on goal rings. A pad that flung you through a post ring made lighting it harder, not more fun.

## Round 14: the convoy

A mission about someone else: not every problem is a fight you win for yourself.

- **The convoy** is a hauler barge with a lantern mast. It rolls toward the next waystone at 9 m/s while the craft is within 60 m, and waits when you leave it. It skims water. Waystones are met in order; each mends the craft 3 and pays a post's score and shards.
- **Foes read its road.** A foe nearer the convoy than the craft, or one in three of the rest, marks where the convoy will be at the downbeat, exactly. You save it by felling or holding that foe before the drum, which clears its mark. A first-time hint says so when the convoy is first hit.
- HUD: the boss bar becomes the convoy's hull in green, with its waystone count and "waiting for you"; the minimap shows it and a dashed line to its next waystone; the edge arrow points at it when you are out of reach.
- Convoy hull 24 / 28 / 40 by tier; its clock has 6 more beats. The expedition's leg 4 (The Long Dark) is now a tier 3 convoy.
- Single runs now pick any mission kind: signal posts, salvage, nest hunt, convoy or boss.
- The autopilot rides ahead of the convoy and goes first for a foe whose mark is on the convoy's road.
- Bar added: convoy tier 2, 40–95%. Rebalance: Rosh hull 24 → 22 and Twin Bolters range 55 → 48; Nedira's Scattercannon range 34 → 40. Expedition: Rosh 75%, Nedira 56%, Echo 38%, Ekora 50%; heat 3 22% vs 55%.

What died: a convoy hit by marks aimed at its current spot with the craft's short lead. At 9 m/s it was 38 m away by the drum and almost never hit, so it was a sightseeing tour. Also the convoy as leg 3 at tier 2: with leg 4 as a tier 3 hunt, Rosh won 88%.

## Round 15: a move for every vehicle

The four vehicles drove differently but every one hopped the same. The hop button is now each vehicle's own move, so no new button is needed.

- **Buggy: Hop**, as before.
- **Hauler: Stomp.** A low hop on the ground (0.8×). In the air, more than 2 m up, it halves your speed and drives you straight down, and the landing is a full Slam, as if Upheaval had armed it.
- **Skimmer: Dash.** 15 m/s to the side you steer, or straight ahead with the stick centred. It steps you out of a mark, but it does not lift you over one.
- **Strider: Bound.** A hop 1.45× as high.
- Still one move a beat (two with Spring Coils). The HUD's hop button and the pilot screen name the move; each has its own effect, sound and rumble.
- A check confirms that a dash with the stick right goes the way a right turn turns.
- The autopilot no longer presses the button in the air, so the hauler does not stomp itself into a mark.

What died: a dash with a moment of immunity. The sim settles marks by position at the drum, so immunity would be a hidden exception to "be out of the mark".

## Round 16: weight

These changes are view only; the sim is untouched, so the bars cannot move.

- **Hit-stop:** a brute, shellback or nest falling holds the world for 70 ms, a boss for 250 ms; a slam that catches three or more for 60 ms; an Overdrive for 100 ms. The sim does not step during it, so it is the same game, paused for a breath.
- **Field-of-view punch:** a pad kicks the camera's field of view out by 10°, a turbo by 7–13° by tier, a dash by 6°, then it eases back.
- **Low hull:** under a quarter, the screen's red edges beat twice a beat with the drum.

## Round 17: second spells

"Fun spells": each element now has a second spell, and a haven card swaps it in for the first. The rank cards raise whichever spell is in.

- **Quake (Mass):** strike the ground where you are: 2+2r to every foe within 10+2r m, and they are thrown. Upheaval's damage needs a jump; Quake needs nothing but a crowd.
- **Overload (Charge):** for 3+r s the gun fires twice as fast, hits 25% harder and gathers no heat. Arc picks targets for you; Overload is about where you point.
- **Blink Strike (Space):** blink to the nearest foe within 40 m (one ahead is favoured), facing it at speed, and ram it for 6+2r; a rift stays where you were. Fold is for escaping; Blink is for going in.
- **Rewind (Time):** go back to where you were 1+r s ago, with the hull you had then if it was more. The sim keeps where the craft was every 0.25 s for 4 s, as plain data, so saves and copies still work.
- HUD buttons, the brief, the haven's build line and the OVERLOAD buff all show whichever spell is in. Rewind draws a violet thread back along your path.
- Bar added: each second spell, cast beside a foe, does what its card says.

What died: a Rewind that also rewound foes and marks. It would need a copy of the whole mission every quarter second, and making the craft go back while the world goes on reads more clearly.

## Round 18: music that swells, the daily, and a pilot screen that fits

- **Music:** it runs through a low-pass filter. It is muffled at the haven, in menus and on quiet roads, and opens fully when four or more foes are within 50 m, near a boss, in the last five beats, or during an Overdrive. It opens fast and closes slowly.
- **Daily expedition:** one seed per UTC day, the same for everyone, at heat 0. The end screen keeps today's best score.
- **Pilot screen:** on screens up to 860 px tall it drops the flavour lines and shrinks the portraits. The start buttons stick to the bottom, so they are always in reach. Before this, at 1280×720 the start buttons were off the bottom of the screen.

## Round 19: pilot mastery

A reason to keep flying the same pilot. Mastery is kept per pilot across expeditions: 1,000 points of expedition score is one, and a won expedition counts half again. Each level gives that pilot a small head start on every new expedition:

| Level | Mastery | Head start |
|---|---|---|
| 2 | 10 | Set out with 12 shards. |
| 3 | 30 | Four more hull for the whole expedition. |
| 4 | 60 | Your own cast starts at rank II. |
| 5 | 100 | Your first haven offers a second card for free. |

The pilot screen shows each pilot's level with a bar toward the next; hovering it names the next level's head start. The end screen shows the mastery gained and any new level. Every bar is still measured at level 1, so mastery only makes a run easier than the numbers say.

## Round 20: the Lancer and the Burrower

Two foes whose marks have new shapes, so reading the ground stays fresh.

- **Lancer** (tier 2 and 3; hp 6): it marks a lane of 3.5 m marks every 7 m from where it stands, through where the craft is going and 14 m past it. At the drum it charges to the end of the lane. To dodge it, cross the lane, not run along it.
- **Burrower** (tier 3; hp 8): it tunnels after the craft with its mark following the craft until the marks set. At the drum it surfaces in its mark and stays up through the next beat, still and open to a ram. While it is under, guns cannot find it and everything else does half damage. Its back and a dirt trail show where it is.
- Each has a first-time hint, its own colour (a red-pink lancer, a sandy burrower), score (160 and 200) and shards (1 and 2).
- Every bar is unchanged in range; convoy tier 3 with them: Rosh 4/4, others 3/4.

## Round 21: storms and quakes

Tumult's land is alive, so now it attacks too, and it does not take sides.

- **Storm:** from beat 2, two bolts a beat: one where the craft will be in a second, one within 8–30 m. They land at the drum like any mark (3 to the craft) and strike every foe inside for 4, so a storm rewards dragging foes under it. A beam of lightning falls with each bolt, and a storm sets the sky to the storm mood.
- **Quake:** from beat 4, every fourth beat a fault line of nine marks, 8 m apart, crosses the craft's path 14 m ahead. At the drum it heaves the ground (2 to the craft, 4 to foes). Hop it, or go round an end.
- Land marks are not tied to a foe, so Still and felling cannot clear them; they are the one thing you only drive around.
- On the expedition, the Scrapfields have quakes and the Heart of the Tumult a storm. A single tier 3 run gets a storm or a quake on two countries in three.
- Tier 3 clock 20 → 21: with weather and the new foes, Ekora's tier 3 fell to 35%, near the floor. At 21 every pilot is 45–80%, and the expeditions are 50–81%.

What died: bolts that also charged the craft (as Arc does) if it was struck. A hit should not also reward you.

## Round 22: squadmates

A second pilot can now fly beside you. In the expedition a haven can offer an "X joins" card (X is another pilot, and the card's element is theirs); in a single run the pilot screen has a Squadmate row. The squadmate hovers behind and to your right, fires a light bolt at the nearest foe in 40 m every half second, and every third drum casts its element: Mass a quake (radius 12, 4 damage), Charge an arc through three foes, Space a rift on the nearest foe, Time a two-second hold. It cannot be hurt, so it never becomes a second thing to protect: the convoy already is that.

Bars after the change: every game bar passes (tier 3 45–80%, expedition 56–75% per pilot, heat 3 44% vs 66%, convoy tier 2 88%, shards 57 at a haven).

What died: a squadmate with its own hull. It doubled the work of watching the screen, and when it fell the run felt punished for something the player could not control.

## Round 23: field guide

The title screen has a Field guide with four tabs: Foes (each foe's hull, hit and pace read from the sim, and how to beat it, plus both bosses), Elites (every affix), The land (marks, pads, ramps, storm, quake, caches) and Missions (each kind's goal). Every entry is a focusable button so a gamepad can scroll through it. The controls table now calls A "Hop / vehicle move".

What died: unlocking entries only after meeting a foe. With eight foes in five legs most players would see a mostly empty book on their first visits, which is when they need it most.

## Round 24: speed you can feel

Streaks now rush past the screen's edges once the craft passes about 70 km/h, thicker on a boost, and the chase camera leans about 3 degrees into a fast carve on the ground (none in the air, so tricks read cleanly). Both live in the view and HUD only; the sim and every bar are unchanged.

What died: a radial blur pass. It cost a full-screen render on low-end machines and smeared the marks on the ground, which are the thing a player must read at speed.

## Round 25: crystal spires

Seven groves of four to six violet spires stand on dry ground in every country, laid in a loose line so one good pass can take a whole grove. Driving through one above 7 m/s smashes it: a 60-point feat that feeds the combo and Overdrive, a shard every third spire, and 7% of your speed, which a boost or being in the air saves. It is something to aim the craft at between fights, and a reason to chain a pad, a grove and a jump. The spires use their own random stream, so placing them changes nothing else about a country.

Bars after the change: every physics and game bar passes. The autopilot smashes about one spire a run, so balance is unchanged; a person aiming at them gains a few shards and a faster Overdrive.

What died: spires that block the craft until rammed hard. Stopping dead on a misjudged crystal is the opposite of the flow the rest of the drive rewards.

## Round 26: juggling

A slam, a Quake, a Blink Strike or an Overdrive now throws the foes it hits about 5 m into the air for half a second to a second. A thrown foe tumbles, cannot steer, and takes a quarter more from every gun, Arc, rift or ram until it lands; the first hit in the air is an 80-point Juggle feat. A ram has to meet it in the air, so a jump into a thrown pack is the move. Fliers and burrowers underground cannot be thrown.

Bars: every bar passes (tier 3 50–80%, expedition 50–81%, heat 3 44% vs 61%). Throwing alone lifted Nedira's tier 3 from 75% to 85% (thrown foes are out of the fight for a moment, and her hauler slams most), and with a half-again bonus her expedition reached 88%, over the bar. Kept: a quarter bonus, and the hauler's slam throws for 0.6 s instead of 0.8. Lowering her hull did nothing, since her losses are to the clock.

What died: the half-again juggle bonus (over the bar for Nedira), and thrown foes that drop their marks (it made slams a hard counter to every mark, against the pillar that no single answer settles a problem).

## Round 27: the Coil, a third boss

Boss legs now pick among three bosses by seed: the Stormcrown, the Maw and the Coil. The Coil is a horned serpent whose plated body follows the road its head took. It strikes the craft's own wake: every beat it marks five spots on the road you drove one to three seconds ago, and one where you will be in a little over a second. Every fourth beat it dives and bursts up under where you are heading, with a great mark, then lies open for a beat. Below ground it takes half damage and guns cannot find it, as with the Burrower. The lesson it teaches is the one the drive already rewards: keep moving forward, change speed, never double back.

Autopilot, tier 3 boss, 12 seeds as Echo: Maw 6 wins (13 hull taken), Stormcrown 4 (11), Coil 4 (10). All bars pass.

What died: a Coil whose body hurts on touch. Every graze of a 50 m body was a hit the player could not read from the marks, which breaks the rule that the marks tell you everything.

## Round 28: the Kitewing, a fifth vehicle

The Kitewing is a light racer with folding wings, open to any pilot. On the ground A hops; in the air A spreads the wings for up to 2.6 s of glide: most of gravity held off, the fall capped at 3.2 m/s, and any tumble damped so the craft steadies while the stick still turns it. One glide a jump, and it costs no move. Its gun, Seeker Darts, curves onto a foe almost anywhere ahead (a wide 1.1 rad cone, 55 m, 0.8 a dart), so it keeps working while the craft is pointed at the sky.

A new bar checks that every vehicle is a fair pick: Rosh at tier 3 in each, 16 seeds, must win 25–85%. It caught the Bulwark at 88% on its first run, so the hauler's ram went from 1.7 to 1.5 and the Scattercannon's splash from 2 to 1.5 (it still shrugs off brutes). After: Stormrunner 44%, Bulwark 75%, Nightwing 44%, Tidestrider 50%, Kitewing 50%. Getting the Kitewing there took two cuts: at first it won 69% (more power than the buggy on less mass, and darts of 1.3), so its power fell to 98 kW and its darts to 0.8.

What died: a glide that also pushes the craft forward. It turned every jump into a free boost and made the Kitewing the fastest way across any country.

## Round 29: goals and paints

Thirteen goals give a player something to chase beyond the score: a ×10 combo, 12 spires smashed, 6 juggles, a 6-second glide, 30 s in the air, 25 foes felled, a convoy home, a tier 3 win losing 3 hull or less, each of the three bosses, an expedition, and an expedition at heat 3. Each is met once and kept, announced on the end, haven or expedition screen, and listed under Goals on the title screen. Every few goals open a paint for the craft (Ember, Glacier, Verdant, Orchid, Pearl), picked on the pilot screen; a paint only recolours the craft's accent, so it changes nothing in play.

The mission keeps four new counts for this (juggles, spires smashed, glide time, pads ridden), all plain numbers. Every bar passes.

What died: goals that pay in power (extra hull, a cheaper shop). They would make the balance bars depend on a player's history, and a returning player's first expedition would be easier than the one the bars measure.

## Round 30: controller pass

Holding a direction in a menu now repeats (after 0.42 s, then every 0.11 s), so the field guide and goals scroll without a press per line. LB and RB flip the field guide's tabs, and on the pilot screen flip between pilots. New first-time hints for the Kitewing's glide and for crystal spires name the pad button when a pad is in use. The pretend-gamepad check still drives the menus and every face button with no errors.

## Round 31: Survival

A sixth mission kind, picked on the pilot screen: Survival. There is no nightfall; a wave comes every fourth beat from a ring 55–80 m about the craft, with 2 more foes each wave (up to 16 alive), each tougher by 12% a wave, and new kinds joining as the waves climb (stingers from wave 3, lancers 4, brutes 5, shellbacks 6, burrowers 7). Every fourth wave brings an elite, and from wave 10 every wave brings one. Four mend caches give 4 hull and come back eight beats after they are taken. The HUD's drum shows the wave, the end screen leads with it, and the best wave per pilot is kept. A new goal, Unbroken, asks for wave 15.

A new bar: the autopilot's median wave per pilot must fall between 4 and 30. First try, with 6% a wave and no late elites, Ekora outlasted the 15-minute cap twice (wave 38). After: Rosh 15, Nedira 13, Echo 8, Ekora 16. Every other bar passes.

## Round 32: sound that follows the play

Each link of a combo (from the second on, guns aside) now plays a note a step higher on a pentatonic scale, an octave every five links, louder on every eighth link when the combo mints an Omni die, so a long chain audibly climbs. Under a quarter hull a low double heartbeat thumps once a second. A survival wave lands with the big drum, and a returning mend cache chimes. All synthesised in the page, so the offline build needs no new files. I have not heard these; they are built to the same envelope as the existing ticks and drums and need a listen.

## Round 33: the road forks

Before legs 2, 3 and 4 the haven shows a fork: the usual way, or a harder road that pays shards when crossed. The Glass Flats (tier 3 signal posts in a storm, +8), the Pilgrim Road (a tier 3 convoy at heat +1, +10), the Crystal Wastes (a tier 3 nest hunt in a quake at heat +1, +12). The pick is kept in the run (`run.road`), the expedition screen names the legs actually driven, and boss legs now draw from all three bosses (the expedition had been choosing only between the Maw and the Stormcrown).

A new bar: the hard road at every fork must still be winnable (15% or more) and no easier than the usual way. It failed on the first try at 78% against 59%, because the first hard roads were easier kinds at the same tier. Moving them to tier 3, two with heat +1: 31% against 59%. The shard bar now measures the usual road only, since the hard road's bonus is its own reward.

What died: a fork between two equal roads with different scenery. A choice with nothing at stake is not a choice.

## Round 34: bosses turn furious

At half hull every boss enters a second phase: it glows a smouldering red, moves a quarter faster (the Coil a tenth), three of its brood burst out at once, and its great strike comes sooner (the Maw furrows and the Stormcrown dives every second beat instead of every third; the Coil strikes closer behind you). A banner, a red shock ring, a big drum and a long rumble announce it; the boss bar adds "furious", and the field guide says so.

Autopilot as Echo, tier 3 boss, 12 seeds: Maw 6 wins, Stormcrown 5, Coil 3 (before: 6, 4, 4). The first cut also made the Coil rise every third beat and move a quarter faster; that dropped it to 1 win in 12, so its rise keeps its pace. Every bar passes.

## Round 35: tracks and squash

A sliding wheel on dry ground now lays dark dashes along its path (a ring of 700, the oldest reused), so a drift leaves its curve on the land and a fight leaves its scrawl; hover craft and water leave none. A hard landing squashes the craft's body down onto its springs and lets it spring back. View only: the sim and every bar are unchanged.

## Round 36: the first drive

A new player's title screen leads with First drive: an ordinary tier 1 signal-post country with a long day (40 extra beats) and a card of nine steps that tick off as the player does each thing, in any order: drive to 50 km/h, hop, boost, ride a pad (the card shows the nearest pad's distance), raise a ramp, land a trick, fell a foe, slip a mark, light a post. Each step names the pad button when a pad is in use. Finishing it says so and moves First drive into the title's smaller buttons, where it stays for anyone who wants it again. It only watches the mission's events, so the sim is untouched.

What died: a scripted tutorial track with gates. It would need its own country and could not teach the drum, which only makes sense among real foes.

## Round 37: foe silhouettes

The Lancer and the Burrower shared bodies with the Leaper and the Biter and differed only in colour. The Lancer now carries a long glowing lance horn and swept fins; the Burrower a ringed drill snout and digging claws. Died: separate meshes per kind (more draw calls for no read the parts don't already give).

## Round 38: weapon crates

Five armoured crates stand under pillars of light. Driving through one swaps the gun for a heavy weapon for 10 s that gathers no heat: the Storm Rail (a piercing beam), the Swarm Pod (a stream of seeking darts) or the Quake Mortar (wide shells that toss what they hit, which sets up juggles). The crate refills 45 s later with the next weapon in the ring, so a route through the map is also a choice of weapon. Taking one wakes its keepers, 1 + tier foes in a ring that the new weapon can answer; keepers carry no shards, so the shard bar is untouched. The autopilot detours to a full crate within 34 m that lies on its way.

Cost: the first version (12 s, Rail 3.5, Mortar 6, no keepers) pushed Nedira to 90–95% at tier 3 and Rosh in the Bulwark to 94%. Keepers and weaker weapons helped Nedira little: her losses are all to the clock, and the Bulwark was the common factor. Its power went from 170 to 158 kW and the Scattercannon fires every 0.95 s (was 0.85) for 1.2 splash (was 1.5). Then: Nedira 80%, Rosh in the Bulwark 75%. With Marauders (round 39) the Bulwark rose to 88% again, since it rams them apart, so its ram went from 1.5 to 1.35 and a Marauder drops 1 shard, not 2 (shards at a haven had reached the 60 ceiling).

Died: crates that always hold the same weapon (no reason to route); a held weapon that replaces the gun until it runs dry of ammo (a counter to read on top of heat and dice was one too many).

## Round 39: Marauders

A vehicular game needs cars to fight. A Marauder is an enemy rig: a fast armoured car (25 m/s, 16 hull) that circles the craft at 30 m on the side it is already on. It turns at most 1.5 rad/s and slows into hard turns, so a sharp turn, a jump or a Fold loses it, and a straight line lets it line up. Each beat it marks a long lane (up to 85 m) through where the craft is going and tears down it at the drum, like a Lancer with more reach. It can be rammed, tossed and juggled like any foe. One roams the open land at tier 2, two at tier 3, and they join Survival from wave 8. They are placed on their own random stream, so adding them moved no other foe.

Died: Marauders as full physics craft (a second rigid-body car per foe costs the sim budget and would need its own driving AI; the kinematic car reads the same from the cockpit); a gun that fires at the craft between beats (it breaks the rule that every blow is telegraphed and lands on the drum).

## Round 40: ember pods

Twelve clusters of volatile crystal stand near the goals, some in pairs. A pod bursts when the craft rams it, when a gun or a mortar shell hits it, or when a foe's blow lands on it at the drum, for 7 to every foe within 8 m (half to a boss), throwing and tossing them, and it sets off any pod beside it. It never hurts the craft: a pod is a tool for luring foes, not a trap. The auto-gun prefers a pod with two or more foes about it over any single foe, so the gun plays the tool for a player who hasn't learned it yet. A Marauder now drops no shards (shards at a haven read 60.1 with one).

Cost: pods are flat damage, so they were worth most where foes are toughest. Heat 3 rose to 44% won against 53% at heat 0, failing the bar that heat must cost 15 points, and the extra kills pushed shards at a haven to 60.2. A harder expedition now has drier land, 12 − 2 × heat pods (6 at heat 3), and a spire gives a shard every fourth smash rather than every third. That left shards at 60.2, so a pod's blast now burns what its victims carried: a cheap kill, but no loot, which is a choice rather than a free win.

Died: pods that hurt the craft too (a trap the player trips more often than the foes do); pods that come back (the land would fill with free bombs and the goals would stop mattering).

## Round 41: sky rings

Each of the six ramp lanes now has a hoop of light hung in its arc, 33 m past the pad and 4–5 m up. Flying through it gives 250 points and 1.4 s of boost, and it rests 3 s. Driven straight at the ramp from 20 m back, the craft threads it about two times in three (Tidestrider rarely, as it jumps low), so it rewards a fast, straight approach and some air control rather than handing out points. A ring is tested by the segment the craft moved through in a step, so a fast craft cannot skip it between steps.

Died: chains of rings across the open land (they pulled the player away from the goals, and with posts, crates, pods and spires there is enough to route through); rings that refill the dice (a resource on top of boost and points that would bend the dice economy).

## Round 42: the right stick looks around

Garrett plays with a pad, and the right stick did nothing. It now swings the chase camera round the craft, up to nearly the front at full tilt, and tips it up or down; let go and it eases back behind. Checking a Marauder on your flank or the lane behind no longer means turning the car. Moving only the right stick also switches the HUD to pad glyphs.

Died: a free-look camera that stays where it was left (the chase view is what makes the driving readable, so it must come back by itself).

## Round 43: air casts

A spell cast while the craft is more than 3 m up and airborne (and not flipped) works one rank higher than its card, for 120 points; the cast buttons glow gold with a +1 while it holds. This ties the driving to the spells: a ramp, a sky ring, a hop or the player's own Upheaval is also a spell booster, and an expert line through the land reads as a spell rotation. The rank is lent for that one cast only. All bars held with no retune.

Died: air casts that cost no die (free spells would let a good jumper ignore the dice); a separate air version of each spell (eight more spells to learn for one idea that a rank already expresses).

## Round 44: Rally

A racing mode, the staple a vehicular game was missing. 7 + tier gates are laid out as a course, each the nearest of those left, and only the next one counts (within 9 m: a great hoop between two pylons, numbered, the next one blazing). Three rival Marauders start on the grid beside the craft and drive the gates in order at 0.48 / 0.64 / 0.78 of 1.5 × their roaming speed by tier, each a little quicker than the last. They are racing rigs with 40 hull, so wrecking one is possible but costs time, and they still strafe a lane on the drum at anyone near them. The dial shows your place and the gate you are on; the arrow and markers show only the next gate and the one after. The first across the last gate wins; there is no nightfall. The autopilot wins 88% at tier 1 and 48% at tier 3 across the four pilots (new bars: tier 1 at least 80%, tier 3 25–85%).

Also this round: the Tidestrider was the weakest vehicle (about 31% for Rosh at tier 3), so the Tide Mortar hits 4.5 (was 4) and its shell flies 0.7 s (was 0.8): about 47% now. A salvage cache gives 2 shards (was 3), since the shard bar kept brushing 60. And a crash from round 40: a pod bursting at the drum could kill a Lancer or Marauder whose lane was being resolved in the same loop, leaving its charge with no lane end. It now charges to the mark being resolved.

Died: rivals as physics cars (see round 39); laps of one short course (the land is big, and a point-to-point course shows more of it).

## Round 45: the Juggernaut

A second enemy rig, built to make the player drive rather than aim. It is slow (17 m/s) and heavy (34 hull, stops a ram like a brute), turns at about half a Marauder's rate, and brawls at 16 m. Its nose carries a plough: guns and rams from within 60 degrees of its front do a third, and sparks say so. From the side or behind they do full damage, so the answer is to circle it, cut inside its turn, use a Fold, or lure it onto a pod; spells and pods ignore the plough. On the drum it charges a short (up to 42 m), wide (6 m) lane for 6. At tier 3 the last rig placed is a Juggernaut (one of the two), and it joins Survival from wave 11.

Died: a Juggernaut that is immune from the front (a hard counter to the gun, against the ability rules); one that rams outside the drum (every blow is telegraphed).

## Round 46: pad and quick-play polish

Overdrive was only on R3, a stick click, and the right stick now looks about, so pressing it in nudged the camera. D-pad up now also fires Overdrive, and the HUD shows ↑. The title has a Quick rally button once the first drive is done: straight into a tier 2 rally on a new course with the last pilot, vehicle and paint. The brief no longer says "You have 9999 beats" in modes without nightfall, and in a rally or Survival it explains gates or mend caches instead of posts.

## Round 47: the Warlord

A fourth boss, and the vehicular one: a war rig the size of a house (95 hull, shielded by the anchors like the others). It drives like a Juggernaut, circling at 26 m and turning slowly. Each beat it lays a broadside, a wall of seven marks across the craft's road ahead with one gap, so the answer is to find the gap, jump, or turn; every third beat (every second when furious) it charges a long lane instead. Furious at half hull, it calls two Marauders rather than a brood. Bosses are now picked by seed from four, on the expedition too.

Autopilot at tier 3, 12 seeds: Rosh 92%, Ekora 92%, Nedira 33–67%, Echo 17% (Echo also manages only 25% against the Coil; the light skimmer's narrow lance struggles with bosses that move, which is a known weakness rather than a Warlord problem). All bars hold, expedition 56–75% per pilot.

Died: a plough front on the Warlord too (with anchors already dividing its damage it took too long to fall); a broadside on both sides of it (unreadable from the cockpit).

## Round 48: the big rigs read as iron, not plastic

The Juggernaut and the Warlord used the foes' shiny shell, and their big flat plates caught the sky as pale grey, so the fourth boss looked less menacing than a biter. They now use a soot-dark, rough iron with glowing seams along the hull, and the Warlord's banners hang side-on in its own ember colour so they read from behind. The view only; the sim is unchanged.

## Round 49: slipstream

Rigs now share the road, so the road should reward riding with them. Drive close behind any rolling rig (a Marauder, a Juggernaut, the Warlord) above 14 m/s and on the ground, within 3–20 m and a cone that widens with distance, and pale wind threads stream past the craft. Hold it 0.9 s and you slingshot out: boost 1.2, 150 points, a "slipstream" banner, a goal (Slipstreamer, 3 in one mission) and a guide entry. After a slingshot the wake rests for 1.5 s. It matters most in a Rally, where a rival ahead becomes a tow rope rather than only a rival. The autopilot doesn't seek it (0.3 slingshots a tier 3 rally by accident), so the bars barely move; it is a skill reward for a person.

Died: making the wake shove the craft forward directly. A boost reuses the meter the player already reads, and a shove fought the drift physics.

## Round 50: the Needle Lance focuses

Echo's skimmer was the weakest boss fighter at tier 3 (Crown and Coil 20%), and its gun had no feel beyond "thin". The Needle Lance now focuses: each hit in a row on the same foe burns 15% hotter, up to +90% after six, shown as pips beside the gun name, with a "lance focused" banner the first time it peaks. Switching targets resets it; a borrowed Storm Rail doesn't focus. Holding your nose on one target is a pilot skill that suits the precise skimmer and pays most against bosses. The autopilot's tier 3 boss record for Echo moved from 15 of 40 to 15 of 40 (Maw down, the others up), so the bars stand; the gain is for a person who keeps aim.

## Round 51: sky kills

Ramps, hops, rings and air casts all put the craft in the air, but felling a foe from up there was worth no more than doing it on the ground. A kill made while the craft is lofted (more than 2.5 m up, not flipped; a ram from above counts) is now a sky kill: 150 points, a link in the combo (so it feeds Overdrive and the combo's Omni die like any feat), a banner and a goal (Dive bomber, 8 in one mission). The autopilot makes 3–6 a mission without trying, so the goal asks for a person who aims for them.

## Round 52: Echo's hull 20 → 23

Echo still lost most tier 3 boss fights by being wrecked, not by running out of time: the Needle Lance's focus did its job on damage, but a hull of 20 left no room for one mistake against a boss's pattern. Hull 23 puts Echo just above Rosh (22) and well below Ekora (28) and Nedira (30), so the skimmer still feels fragile, and moved the autopilot's tier 3 boss record for Echo from 15 of 40 to 20 of 40 (Maw 50%, Stormcrown 40%, Coil 50%, Warlord 60%).

## Round 53: the end screen counts the new tricks

Sky kills and slipstream slingshots now show among the end-of-mission numbers when you made any. The view only. Final full check after round 52: every physics and game bar passed (54 bars).

## Round 54: bosses introduce themselves

The first time you come within 90 m of a boss (after the countdown), a big banner names it and says in one line how it fights: the Maw is shielded by the anchors, the Stormcrown can be rammed when it dives, the Coil lies open after it bursts up, the Warlord's broadside has one gap and it charges every third beat. The view only. tools/shot-fx.js gained UNTIL=seconds to photograph a moment by mission time.
