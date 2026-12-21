# Generated bosses · playtest draft

![Unity captures of Halo, Spine, Pincer, Comet, Wing and Carrier, seeds 19–24](Bosses.png)

| Start | Objective |
|---|---|
| **G** on the start screen | Break the pulsing core while its violet ring is gone. |
| **Shift+G** | Dismantle every colored part. The central joint is passive. |

Move with **WASD** or the arrow keys, fire with **Space** or **Z**, and hold **Left Shift** to slow down. Dragging also steers and fires.

**Start** launches a regular run. In practice, **Continue** advances the seed, **Play again** restores the first seed and **Quit** returns to the menu. Practice results stay off the scoreboard.

Seeds **19–26**: Halo, Spine, Pincer, Comet, Wing, Carrier, Octopus, Spider. **Continue** after Spider to grow a new creature for each seed.

## Grow a creature

![Four creatures moving in Unity: seeds 31, 35, 37 and 45](BossCreatures.gif)

[Compare 24 consecutive seeds](BossCreatures.png). Follow the blue branches from the pink core. Some limbs start at the core, some sprout along a spine and others share a shoulder before they fork. The two sides grow together. A single rear socket can swing out from behind the core.

On `EnemySpawnerAuthoring` in the Gameplay subscene, set **Boss → Sequence**:

- **Tour Then Creatures** (default): start at Halo 19 and grow creatures from seed 27 onward.
- **Creatures**: grow a creature from the first seed.
- **Templates**: repeat the eight named families from seed 19. Try **First Seed** 25 for Octopus or 26 for Spider.

The generator checks 32 poses before the fight. It rejects crowded targets, joints outside the arena and sockets without a clear shot from below in two consecutive poses. After 24 rejected attempts it uses Carrier. The same seed keeps its joints when you switch objectives or turn off brood.

## Eight moving limbs

![Octopus passes a bend down each arm. Spider plants four feet as the others step.](BossLimbs.gif)

- **Octopus · 25** — follow the bend from the mantle to the tips. The outer arms curl back on themselves. The other three pairs carry violet projectors, green pods and cyan guns, from outside in.
- **Spider · 26** — watch the grid release under the lifting feet. The cyan fangs fire in turns. A single green pod rides on the abdomen.

[Four seeds of each family in Templates mode](BossLimbs.png) · [Both in combat](BossLimbsCombat.gif). The motion clips delay attacks so you can follow the joints.

## Read the grid

![The grid dips under both bodies, then springs back when Spine loses its right projector](BossWeight.gif)

The grid sinks and draws inward under the whole silhouette, even between attacks. Watch the rows beneath Pincer's claws and the right side of Spine as its projector breaks away. **Boss → Weight** controls how quickly the body settles, how far the field bends, and how much the armor, modules and moving arms weigh. These two grid clips predate the brood pod.

![Guard, pin and strike in Unity practice](BossArms.gif)

The arm coils as the grid tightens. **Dashed** marks show where it will land. A **solid pink** edge costs one hit or shield point, once per move. The blue links are safe to cross. Destroying the part at the shoulder cancels the move, even on the landing tick.

- **Guard · violet projector** — catches shots below the core for 1.5 s. Shots into the violet disc damage the projector. The grid pulls inward around its grip.
- **Pin · amber drive** — grips a strip beside the ship for 1.65 s. The grid bunches along the strip. Dodge around the free end or take the open side.
- **Strike · cyan gun** — locks the ship's position, winds up for 1.15 s and punches the field outward. Leave the marked circle before impact.

One arm acts at a time. Each surviving mount contributes its **Boss → Arms** weight. Nearby lanes get more weight, an exposed core favors guarding, and repeats get 18% of their usual weight. Set a weight to zero to disable that move. **Pull Radius**, **Pull Strength** and **Impact** tune the grid independently of the hitbox.

## Watch the brood pods

![Halo's two green pods take turns releasing minions that follow the ship](BossSwarm.gif)

[Compare guns and pods on the same six frames](BossMounts.png). Each template decides which mounts go together:

- **Halo, Spine, Pincer and Wing** take matching guns or pods on the lower rim, jaws, claws and wingtips respectively.
- **Carrier** pairs its outer bays. When the inner guns are present, the outer bays always carry pods.
- **Comet** carries a single pod at the end of its tail and keeps its nose gun.
- **Octopus** carries two pods and keeps its inner guns. **Spider** keeps both fangs and carries one pod on its abdomen.
- **Generated creatures** keep a pair of guns. Look for a single swinging pod on 35 or a pair of green pods on 37.

**Boss → Swarm → Pair Chance** is 0.5 for frames with one gun pair. The comparison and clip use 1 to show every pod placement. Set **Count** or **Limit** to zero to keep all guns. All variants use the original joints, spars, drives and projector mounts.

One pod swells and releases five minions at **2.4 s**. Its partner answers **0.65 s** later. A lone pod plays both beats. The rhythm repeats every **6 s**, with at most **12** minions alive across the boss. The clip delays arm attacks to show the chase.

The young turn toward the ship, match nearby headings and spread apart when crowded. They hurt on contact and die in one hit. Destroying a pod clears its own minions and silences its beat. Its partner keeps going. Only the pods count toward dismantling.

**Boss → Brood** sets the shared Gielis shape and color. The young inherit the pod's lobes, with a closed outline where the neck attaches. **Boss → Swarm** controls timing, numbers, size, lifespan and steering.

## What the silhouette tells you

| Part | HP | Outline | What its loss changes |
|---|---:|---|---|
| Core | 120 | Pulsing pink rosette | Ends a core fight. |
| Projector | 32 | Lobed violet shell | One fewer guard arm and more time to hit the core. |
| Drive | 28 | Swept amber fin | One fewer pinning arm and less sideways travel. |
| Brood | 38 | Swelling green pod | Clears its minions and stops hatching. |
| Fan | 36 | Flared cyan jaws | Removes a spread and a striking arm. |
| Spiral | 42 | Curled cyan petals | Removes a rotating volley and a striking arm. |
| Aimed | 30 | Tapered cyan beak | Removes tracking fire and a striking arm. |

The [Gielis superformula](https://doi.org/10.3732/ajb.90.3.333) supplies the hollow neon outlines. A second edge suggests thickness. Each colored tip grows from its spar, turning with it. Its circular hitbox stays centered on the lobe. The blue frame has no health or collision.

Tune spars, blades, shells, ridges and the central mantle under **Plating**. Each module under **Boss** has its own neck width, flare, curl and bend.

The [mobile sketch](https://htmlpreview.github.io/?https://github.com/jose-villegas/Bach-ata/blob/b635f84a17a1de702c2e552b6f11b74e585eb9ed/Docs/BossStudy.html) explores target shapes and color. The plated bodies and arm actions are in Unity.

## How the fight changes

The generator connects joints in parent-first order. Each joint inherits its parent's turn and adds a timed swing. Shooting off a colored module leaves the other branches attached. Dismantle mode replaces both projectors with aimed guns on the same frame.

| Surviving pair | 2 | 1 | 0 |
|---|---:|---:|---:|
| Projectors: core open per 6 s | 1.5 s | 3.6 s | Always |
| Drives: sideways travel | 100% | 70% | 40% |

Try taking out a drive first to remove a pinning arm, or let a guard catch shots while you line up the core. Can you tell where the next strike will land while dodging gunfire?
