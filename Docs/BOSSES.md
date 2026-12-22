# Generated bosses

**Rounds 1–4 → 5: core → 6–9 → 10: dismantle → 11–14 → 15: major core**

Every fifth round is a boss. **Continue** keeps the count across levels, even if you reached a score target early. A new run starts at round 1. Defeating a boss clears one round. If you met a level target during the fight, victory appears when the boss falls.

Each normal run gets a fresh seed. The seed and encounter number determine the boss layout and entrance. The objective, major rounds and health scaling follow the same schedule every run.

## Read the warning

![Violet sweeps on round 5 and gold chevrons on round 15](BossWarnings.webp)

[Watch both fights with music](BossStages.mp4) · 0:00 regular, 0:16 major. The Unity captures use a protected ship and scripted module breaks. The preview mixes the music files using the recorded playback positions, pitch and volume.

After the last ordinary enemy leaves, reinforcements stop. Worms wind back into their holes, Looms finish their sweep and shots keep flying. Dodge them as three waves run down the springs over four seconds. The main theme drops in pitch as the boss track fades in.

- **Violet:** *Undertow* (136 BPM) signals a regular boss.
- **Orange with a gold edge:** every third boss is a major. *Iron Choir* (150 BPM) brings in a heavier, syncopated beat. Watch for Shock Ring → Rotor on core fights and Pincers → Mines on dismantle fights with pods.

[Compare 15-second and six-second fades](BossReturn.mp3) · *Iron Choir* at **0:00** and **0:25**, *Undertow* at **0:50** and **1:15**. Each pair plays the 15-second fade first. The boss falls three seconds into each example.

The main theme fades back over **four seconds**. The boss music fades out over **15 seconds**, reaching half volume at 7.5 seconds and about 10% at 12 seconds. The HUD’s **Music Tuning** sets each duration separately.

[Compare the opening cuts](BossOpening.mp3) · **0:00** and **0:20** cut before the drum hit at **0:16.64**. **0:10** and **0:30** keep the hit. Hear the full revised bridges at **0:40** and **1:10**.

Successive wins cycle through five returns. Each jump blends the two phrases over the last 160 ms before the cut.

1. Opening **0:00 → 0:15.94**, then **1:34.50**.
2. Breakdown **0:49.88**, playing straight through.
3. Breakdown **0:47.10 → 1:01.27**, then **1:34.50**.
4. Opening **0:00 → 0:15.94**, then **1:01.27**.
5. Quiet opening **0:05.57**, playing straight through.

[Compare the two endings](BossReprise.mp3) · **0:00** original continuation, **0:30** new bridge. Both use the original four-second boss fade. Listen at **0:17** and **0:47** for where the paths diverge.

On `EnemySpawnerAuthoring` in the Gameplay subscene, **Stages** controls the interval, warning, colours and health. **Every Rounds** below 2 disables scheduled fights. **Major Every** at 0 disables majors. Module HP grows 5% per encounter up to 1.5× base, with another 1.35× multiplier on majors. Majors request four pairs of sockets, including two brood pods when enabled. The same spacing and firing-lane checks apply.

## Entrances

![Four regular entrances and a major unfolding from its centre](BossEntrances.webp)

**Regular:** the seed selects a hover, a rising dissolve, a glitch or a walk. Walking requires legs. The feet take turns planting on the grid as the body descends below the HUD. A small shake marks the end.

The hover starts invisible, even when the game draws a frame before the first movement update. [Compare the first frames on round 25](BossHover.webp).

**Major:** the centre rises through the grid. Each beat unfurls another mirrored pair, sending ripples out from both tips. The whole body lifts and slams down, sending a second large wave across the field. On dismantle rounds the centre is an empty frame.

All entrance waves are safe. Shots pass through the boss until it settles. Contact, firing, hatching and attack timers start after the entrance. **Boss → Entrance** sets the timing, shake, rise, curl and spring impulse.

## Find the target

![Three rings turning inside the core, with a close-up of the shield window and the outline left on the grid](BossCore.webp)

- **Rotating rings:** destroy the core. Wait for the outer violet shield to drop and the rings to turn warmer. Breaking the violet projectors keeps the core open longer.
- **No rings at the centre:** destroy every coloured module.

Each heartbeat pushes the springs outward and stamps the core’s outline on the grid. The ripple and scar are harmless. **Boss → Heartbeat** sets the pulses per orbit, expansion, ripple radius, kick and scar life.

The round 5 clip delays attacks so you can see a full shield cycle. The lower view is a 2× close-up.

## Break a limb

![A detached module, falling armor and the major's chain of explosions](BossBreakup.webp)

Destroy a module and its attack stops immediately. The module falls first. Its plates peel away toward the body, leaving coloured trails on the springs. A shared shoulder holds until its last working branch breaks.

Each piece shrinks and its trail dims as soon as it breaks free. Halfway through the fall it’s about **44%** of its original size. **Travel Drag** builds as it falls, shortening the arc without changing the initial kick or fall time. The fall and spin slow to a stop, leaving a quarter-size Gielis outline on the grid.

Majors leave longer scars and erupt in eight bursts, ending at the centre. The debris and blasts are harmless. **Boss → Breakup** controls the fall, final size, trails and explosions.

## Collect the rewards

![Boss drops spreading out with spark trails over the fading outlines](BossRewards.webp)

[Watch with sound](BossRewards.mp4) · 0:00 minor, 0:08.5 major. The Unity captures use scripted shots and a protected ship. The mix follows the recorded music and sound cues.

- **Modules:** 20 points per max HP. The usual round bonus and rounding apply to each part.
- **Core:** one popup pays for the core and every module still attached. A module destroyed earlier or by another shot on the same tick pays once. Dismantle fights pay as each module breaks.
- **Power-ups:** majors always drop **three**. Minor bosses drop **one (60%)**, **two (30%)** or **three (10%)**. Each can be health, weapon power or a shield, including repeats. If the level ends, **Continue** resumes their flight. **Boss → Rewards** controls the odds, arc, lifetime and trails.

## Practice

![Unity captures of walking tentacles, winged legs, a swinging tail and a carrier with curling arms](BossHybrids.gif)

[Compare 24 seeds](BossHybrids.png). The clip delays attacks so you can follow the joints. Practice starts with seed **19** by default.

| Start | Objective |
|---|---|
| **G** on the start screen | Break the pulsing core while its violet ring is gone. |
| **Shift+G** | Dismantle every colored part. The central joint is passive. |

Move with **WASD** or the arrow keys, fire with **Space** or **Z**, and hold **Left Shift** to slow down. Dragging also steers and fires.

**Start** launches a regular run. Practice skips the warning and entrance and uses base HP. **Continue** advances the seed, **Play again** restores the first seed and **Quit** returns to the menu. Practice results stay off the scoreboard.

## Mix anatomy

On `EnemySpawnerAuthoring` in the Gameplay subscene, set **Boss → First Seed**. With the default weights, try:

- **19** — six walking legs and two tentacles around a ring.
- **171** — four planted feet, feathered wings and two curling arms.
- **30** — a jointed tail swings its single green pod out from behind the core.
- **937** — eight tentacles on a broad hull. Watch the bend travel toward the tips.

**Boss → Bias** replaces the old sequence selector. Each trait starts at **1**. Raise **Spider** for more walking legs or **Octopus** for more tentacles. **Halo** adds a ring, **Spine** adds vertebrae or ribs, **Carrier** adds a hull or braced bays, **Comet** adds a tail, **Wing** adds feathers and **Pincer** adds claws.

Set a trait to **0** to exclude it. Try **Wing** and **Spider** at **1** with everything else at **0**. Plain branches always remain available. **Focus** gives one randomly favored trait extra weight wherever it fits (default **10**, for 11× its usual weight). Set Focus to **0** to use the same weights throughout.

The generator picks the most constrained position first: the centerline or a mirrored pair. Each choice narrows the remaining options. Bays need a second anchor, claws need an inner pair and wings need an outer pair. Branches can share a shoulder. Feet alternate even on creatures with just one pair of legs.

Before the fight, 32 poses test joint bounds, target spacing and clear shots from below. Every socket needs two consecutive clear poses; a rear socket also needs ten clear poses in total. After 32 rejected layouts, three plain pairs keep the fight playable with default tuning. Switching objectives or disabling brood keeps the same skeleton.

## Dodge the special attacks

![Three pairs of tentacles, a web, a sweeping beam and a spiral barrage in Unity](BossPatterns.webp)

The clip uses normal attack timers and a protected ship following a scripted path. **Amber rings contract** as a module pulls the grid inward. **Cyan rings expand** as the springs kick back on release. Watch for that rhythm on ordinary shots, hatches, dives and special attacks. **Pink lines** hurt. Blue tentacle links carry the load on the grid and are safe to cross.

- **937 · Tentacles.** Up to three pairs reach across the field, 0.94 s apart. Follow the shifting opening as the rows descend. Destroy a tip module to release its half of a row.
- **[26 · Web](BossWeb.webp).** A leg winds a 9×9 patch of springs into a spiral. Watch the amber strands turn violet. Inside the last diagonal strands, speed drops to 42%. The colour fades along the grid beyond them, where you can move at full speed. Leave the web, break the casting module or wait 3.6 s for the springs to release.
- **41 · Laser.** A wing, claw, hull or ring mount sweeps a beam across the arena. The dashed line along the bottom shows the extent of the sweep. Move past the far end of that line or destroy the emitter.
- **102 · Barrage.** Two guns fire alternating rings in opposite rotation, up to nine volleys of 16 shots each. Break a gun to silence its remaining volleys. The volley guard can skip a ring to preserve a dodge.

The boss cycles through attacks supported by surviving modules. Guard, pin and strike take turns with the specials. Ordinary shots, brood and body movement continue. A beam or a set of tentacles can cost one life point or shield point per attack.

Under **Boss → Specials**, tune **Warning** for the special attack, **Shot Warning** for each gun and **Release** for the recoil. **Boss → Weight → Pulse** controls how hard the firing module pulls and releases the springs. A skipped shot or a pod at the swarm limit gives no kick.

**Web Depth** pulls the centre inward like a wormhole (0 is flat, −0.99 is deepest). **Web Twist Degrees** sets the clockwise turn, up to 90°. **Web Tint** sets the active colour and **Web Fade Cells** controls how far it spreads past the slowed area. The web follows the grid through ripples and scrolling.

### Break the combinations

[Watch four more attacks](BossSpecials.webp) · [Watch both combinations](BossCombos.webp) · [Compare mine modes](BossMines.webp)

The boss alternates the original four attacks with the following four, skipping any that lack a live module. The seed picks where to start in the second group. Amber arrows show which way the pink edges will move.

- **19 · Shock Ring.** A projector (an aimed gun in dismantle mode) draws the grid inward, then pushes a broken wave outward. Move sideways toward the gap.
- **20 · Pincers.** Two drives drag columns inward from both walls. Escape above or below the teeth. Breaking a drive releases its side.
- **30 · Mines.** A brood pod pulls the grid into each shrinking amber circle. On detonation, broken cyan and violet rings flicker outward and dissolve as the wave travels. Avoid the pink discs. The wake is safe to cross.
- **23 · Rotor.** A fan or spiral gun twists the grid around a safe hub. Slip into the centre during the warning or stay outside the four spinning beams.

With **Chain** enabled, dodging the ring can lead straight into the rotor, and escaping the pincers can trigger mines. The next module aims again and gives a full warning. Destroy it to prevent the follow-up. A hit costs one life or shield point and ends the combination.

Under **Boss → Specials → Patterns**:

- **Opening** starts a compatible boss with the chosen attack. **None** restores the usual rotation.
- **Mine Mode** defaults to **Sequential**: three detonations, 0.75 s apart. **Simultaneous** arms five mines in two rows and fires them together. Both modes can cost at most one hit per cast.
- **Warp Strength** and **Warp Spread** control how far the four attacks bend the grid and how wide an area they affect. **Mine Kick** controls the outgoing wave and **Glitch Seconds** sets the dissolve time. These settings leave the damage zones unchanged.

The clips use a protected ship following a scripted path. The mine comparison uses seed **20** with other attacks delayed.

## Follow the movement

Watch the short amber trails under the modules before a fast dive. **171** swoops on wings, **21** lunges on claws, **26** follows the ship in steps, **937** weaves and **23** strafes. A swinging tail also supports a swoop; ribs can weave. Hybrids alternate their available moves.

[Watch both rams](BossRam.webp) with gunfire and specials delayed. The grid bunches in front of the boss and spreads along its flanks. As it pulls back, the wave keeps travelling in the attack direction. The wake is safe to cross. Under **Boss → Weight**, tune **Ram Kick** for strength, **Ram Half Width** for reach to each side and **Ram Band** for the depth of the moving front.

Breaking the module leading a move sends the body back toward its orbit. Breaking drives reduces its travel. The lowest module leaves room along the bottom. Tune timing, depth and speed under **Boss → Routes** and the attacks under **Boss → Specials**.

## Read the grid

![The grid dips under both bodies, then springs back when Spine loses its right projector](BossWeight.gif)

The grid sinks and draws inward under the whole silhouette, even between attacks. Watch the rows beneath the claws and the grid as a projector breaks away. **Boss → Weight** controls settling, bending and the weight of the armor, modules and arms. **Min Spacing Fraction** reserves at least 10% of each spring's resting length along its axis. When several forces squeeze a cell diagonally, the springs stop sooner to keep its triangles facing forward. This also keeps scars on the right side of the grid during a breakup. The grid, arm and swarm clips below show earlier bodies.

![Guard, pin and strike in Unity practice](BossArms.gif)

The arm coils as the grid tightens. **Dashed** marks show where it will land. A **solid pink** edge costs one hit or shield point, once per move. The blue links are safe to cross. Destroying the part at the shoulder cancels the move, even on the landing tick.

- **Guard · violet projector** — catches shots below the core for 1.5 s. Shots into the violet disc damage the projector. The grid pulls inward around its grip.
- **Pin · amber drive** — grips a strip beside the ship for 1.65 s. The grid bunches along the strip. Dodge around the free end or take the open side.
- **Strike · cyan gun** — locks the ship's position, winds up for 1.15 s and punches the field outward. Leave the marked circle before impact.

One arm acts at a time. Each surviving mount contributes its **Boss → Arms** weight. Nearby lanes get more weight, an exposed core favors guarding, and repeats get 18% of their usual weight. Set a weight to zero to disable that move. **Pull Radius**, **Pull Strength** and **Impact** tune the grid independently of the hitbox.

## Watch the brood pods

![Two green pods take turns releasing minions that follow the ship](BossSwarm.gif)

Each creature keeps a pair of guns. A fourth pair of sockets takes matching guns or green pods (**Boss → Swarm → Pair Chance**, default **0.5**). A creature with three pairs may carry one rear pod instead. Set **Count** or **Limit** to zero to restore the guns on all pod mounts.

One pod swells and releases five minions at **2.4 s**. Its partner answers **0.65 s** later. A lone pod plays both beats. The rhythm repeats every **6 s**, with at most **12** minions alive across the boss. The clip delays arm attacks to show the chase.

The young turn toward the ship, match nearby headings and spread apart when crowded. They nudge the grid as they fly and hurt on contact. One hit earns **50 base points** (100 on round 5), with a pop, a small ripple and a green outline.

Each minion kill has a **3%** base chance to drop a heart during the fight (**Boss → Swarm → Health Chance**). Missing health raises the chance. The usual three-pickup cap applies.

Destroying a pod clears its own minions and silences its beat. Its partner keeps going. Expired minions and those lost with a pod give no points or hearts. Only the pods count toward dismantling.

**Boss → Brood** sets the shared Gielis shape and color. The young inherit the pod's lobes, with a closed outline where the neck attaches. **Boss → Swarm** controls timing, numbers, size, lifespan and steering.

## What the silhouette tells you

| Part | Base HP | Outline | What its loss changes |
|---|---:|---|---|
| Core | 120 | Pulsing pink rosette | Ends a core fight. |
| Projector | 40 | Lobed violet shell | One fewer guard arm and more time to hit the core. |
| Drive | 35 | Swept amber fin | One fewer pinning arm and less sideways travel. |
| Brood | 48 | Swelling green pod | Clears its minions and stops hatching. |
| Fan | 45 | Flared cyan jaws | Removes a spread and a striking arm. |
| Spiral | 53 | Curled cyan petals | Removes a rotating volley and a striking arm. |
| Aimed | 38 | Tapered cyan beak | Removes tracking fire and a striking arm. |

Regular bosses reach **1.5×** base HP on round 55. Majors reach **2.025×** on round 60, putting the outer modules at **71–107 HP**. At full power, a stationary spiral gun directly above the muzzle takes 15 hits per second at eight units and 45 at three units.

The [Gielis superformula](https://doi.org/10.3732/ajb.90.3.333) shapes the thick neon rims around hollow plates and modules. The [blue bevels](BossFinish.webp) catch the light as they turn. A [soft shadow](BossShadows.webp) separates overlapping strokes. Each colored tip grows from its spar, turning with it. Its circular hitbox stays centered on the lobe. The blue frame has no health or collision.

Tune spars, blades, shells, ridges and the central mantle under **Plating**. Each module under **Boss** has its own neck width, flare, curl and bend.

The [mobile sketch](https://htmlpreview.github.io/?https://github.com/jose-villegas/Bach-ata/blob/b635f84a17a1de702c2e552b6f11b74e585eb9ed/Docs/BossStudy.html) explores target shapes and color. The plated bodies and arm actions are in Unity.

## How the fight changes

The generator connects joints in parent-first order. Each joint inherits its parent's turn and adds a timed swing. Shooting off a colored module leaves the other branches attached. Dismantle mode replaces both projectors with aimed guns on the same frame.

| Surviving pair | 2 | 1 | 0 |
|---|---:|---:|---:|
| Projectors: core open per 6 s | 1.5 s | 3.6 s | Always |
| Drives: sideways travel | 100% | 70% | 40% |

Try taking out a drive first to remove a pinning arm, or let a guard catch shots while you line up the core. Can you tell where the next strike will land while dodging gunfire?
