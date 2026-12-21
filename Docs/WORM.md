# Worms and their holes

From the second round on, worm waves alternate with the Loom. A worm wave lasts 30 seconds and keeps a number of
worms alive: three as it starts, rising to five by its end. When it is short of one, because one was
shot down or the wave has just risen, a new hole opens after a delay that shortens as the wave goes
on, from 3 seconds at its start to half a second at its end, so it ends in a rush of new holes. When
the wave ends, every worm still out goes back down its hole the way it came, worth nothing, and the
hole closes. Each encounter is followed by at least 20 seconds of regular spawning.

Holes open no closer together than 4.5 units and no nearer than 3 units to the player, and leave
at least 2.5 units between a hole's rim and the bottom of the field, so the player can still slip
past underneath. A worm of chained links spirals out of each one, small at first and growing to full
size at the rim, the spiral turning as it comes. Once the head is past the rim the spiral stops,
and the worm crawls off around the field in a snake-like weave, its body coming out of the hole
behind it. It never lets go of the hole and keeps growing while its wave lasts. At zero health its
links burst one by one, from the head back toward the hole, each leaving its outline scarred on the
grid; it leaves a pickup where its hole was (a heart or a power-up at even odds, with the drops'
pity rules), and the grid snaps back: the pinch lets go, overshoots into a bulge toward the camera
and settles flat.

The code is in `Assets/Source/Runtime/Worms/`; the grid's side of it is `GridHole` in `Effects/`.

## Enemy combinations

At most three enemy types share the field. Regular rounds draw Scouts, Turrets and Gunships
with weights 2:1:1. During worm waves, Scouts and Turrets keep their 2:1 ratio and the round
keeps its full enemy count. Worms spawn separately.

Gunships stop spawning **4 seconds before** each worm wave (`GunshipPauseLead`). The first pause
starts when round 1 clears. If a Gunship is still out when the wave is due, the first hole waits
until the last Gunship dies or flies off. The wave still gets all 30 seconds. Gunships return to
the draw once the wave ends and the last worm link is gone.

The Loom gets Scouts and Gunships at 2:1. Turrets stop spawning 4 seconds before the Loom
(`TurretPauseLead`). The first pass waits for the last Turret and for worm holes to close.

## The Loom

| Phase | What to look for |
|---|---|
| Warp · 0.3 s | The grid pinches inward at two points. Shots pass through. |
| Growth · 0.25 s | The diamonds grow out of the pinches. Their hitboxes grow with them. |
| Weave · 0.65 s | A groove forms toward each edge of the field. A dashed pink thread grows along it. |
| Hold · 0.15 s | The completed threads stay harmless until the 1.35-second warning ends. The opening between the diamonds is two units wide. |
| Sweep · 3.9 s | The threads turn solid and sweep down, trailing sparks along their full length. Fly between the diamonds or shoot one to release its side. |
| Recovery · 0.15 s | The grid springs back. The opening shifts to the opposite side for the next pass. |

Five passes over 27 seconds. Each diamond takes 25 damage and scores 500 before round bonuses.
Each diamond you destroy has a **25%** base chance to drop a heart. Missing health raises the chance.
Diamonds that finish their sweep or vanish in a shockwave drop nothing.
Breaking one releases its side immediately, even on the crossing tick. The harmless thread
dissolves outward in 0.4 seconds and sends two tall waves up and down the grid. The other side keeps sweeping.
Each sweep can cost at most one shield point or one hit. A lost life's shockwave clears the
fold and skips any pass due while the ring is active. The next pass gets its full warning.

Tuning: `Worms` → `Loom` in `Gameplay.unity`. Set `Passes` to zero for worm-only waves. Set `Health Chance` on `Loom.prefab` to adjust the drop rate.

## Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Opening: the wave is short of a worm
    Opening --> Open: full depth
    Open --> Dissolving: worm health 0
    Open --> Hiding: a shockwave's ring comes close
    Hiding --> Open: the ring is past the hole, the worm starting over
    Hiding --> Dissolving: worm health 0
    Hiding --> Withdrawing: the wave ends
    Opening --> Withdrawing: the wave ends
    Open --> Withdrawing: the wave ends
    Withdrawing --> Dissolving: worm health 0
    Withdrawing --> Releasing: back in the centre
    Dissolving --> Releasing: last link bursts
    Releasing --> [*]: spring settles
```

| State | Hole | Worm |
|---|---|---|
| Opening | never appears at once: its strength eases from 0 (flat) to -0.99 (the middle falls almost to a point) over 1.5 s, ease-in-out. The grid's lines swirl into it, up to 90° at full depth | from when the hole is half deep, the head winds out along the spiral from the centre |
| Open | stays where it opened | the head reaches the rim and crawls off; the body follows its trail, and new links keep coming out of the centre |
| Hiding | still deep | a shockwave's ring is within 2.5 units of some part of it: its links sink into the grid over 0.2 s, hitboxes shrinking with them, and are gone without a burst. Once the ring is past the whole hole it comes out again from nothing, growing as it did at first, with the health it had. No hole opens while a wave runs |
| Withdrawing | still deep | goes back the way it came at 8 units/s, the spiral winding the other way, links vanishing into the centre without a burst; worth nothing |
| Dissolving | still deep | links burst one by one, head first, 0.05 s apart (closer for a long worm, so the burst takes at most 3 s), each a small explosion that ripples the grid and leaves the link's outline on it as a scar, as a killed enemy does (`DeathScar` on the link prefabs, posted as a `ScarMark`) |
| Releasing | a damped spring drives the strength from -0.99 through 0 to about +0.37 (a bulge), then back to 0, and the hole is removed | gone |

The release is one underdamped spring on the strength (`s'' = -k·s - c·s'`, damping 0.3 of
critical). It overshoots by about a third, well inside the 1.2 limit where grid lines would cross.

## The worm's path

```mermaid
flowchart LR
    Centre["Hole centre"] -->|"spiral, one turn"| Rim["Rim"]
    Rim -->|"the head's trail"| Head["Head"]
```

Each link sits at a place on one path, given in radians of spiral: link `i` is `i × 18°` behind the
head. Up to the rim the path is an Archimedean spiral (distance out = b × angle). Equal angle steps
put links closer together toward the centre in step with how far out they are, and a link's size
goes with its distance too, so the chain keeps its proportions as it winds down into the hole and
comes out small. Past the rim the path is the head's trail, links a rim's step apart at full size.

While the head is inside the hole, the whole spiral turns, 60° for every second of winding out.
It turns with the head's progress, not with time, so the hole's starting spin decides which way the
head faces at the rim: toward the middle of the field, give or take 30°, never at the edge the hole
is near. At the rim the spiral stops turning and the head sets off the way the spiral ran there. It
crawls at 1.4 units/s, its heading weaving 40° either side once every two seconds, the weave coming
in over its first three links' length so the path runs on smoothly from the spiral. It turns back
from the field's edges and from other worms' heads, which hold it inside the field without ever
pulling it in: a rim that lies past the edge lets the head out where it is.

The path turns at most 30° over one link's length. Links are drawn rigid, each turned along the
path, so past that their outer edges come apart on the outside of a bend. Steering and weave
together can ask for more; the head turns only as far as the limit allows.
`WormTrail` keeps the head's positions with the distance crawled to each, all the way back to the
rim, since the body always reaches back into the hole.

The worm grows from its hole. A new link waits in the centre, too small to see, until the one ahead
of it has come out; then another takes its place. So links come out as fast as the head crawls
(about three a second), and the chain always runs unbroken from the head down into the centre. A
ceiling of 400 links (`WormSettings.MaxLinks`) is there for the frame's sake: a worm that grows that
long, after about two and a half minutes, stops where it is.

## The chain

- **Links** are enemies: bullets hit them and they hurt the player on contact. Each has a
  `WormLink` (its hole, its place in the chain) and a `HealthOwner` pointing at the hole.
- **Two sprites alternate**: a loop seen face-on and a bar seen edge-on that reaches into the loops
  either side, each turned along the path, so it reads as a metal chain.
- **Health is one pool**, on the hole's entity (80 hits). `CollisionSystem` sends a link's hit
  there; the kill scores once (2,500, scaled like other kills) and counts as one kill. A ram only
  hurts the player.
- **A link's hitbox shrinks with it**, so the part still deep in the hole is hard to hit.

## Systems

```mermaid
flowchart TD
    Worm["WormSystem: spawn, open, crawl, place and burst links"] --> Coll["CollisionSystem: link hits go to the worm"]
    Coll --> Grid["GridSystem: every hole's hold"]
    Grid --> Death[DeathSystem]
```

| Part | What it does |
|---|---|
| `WormSystem` | One job steps the holes and heads (spawning, phases, crawling, trails), the next places and bursts the links. Before collisions, so hits are tested where the links are drawn |
| `GridSystem` | Adds up every `GridHole`'s hold, once per point per step, and springs the grid toward it |
| `CollisionSystem` | A hit on a part with a `HealthOwner` damages the owner instead |
| `EnemySpawnSystem` | Leaves worm links out of the round's count: worms never hold up a round |
| `ShockwaveSystem` | Leaves worm links alone: a lost life never closes holes for free. The worms hide from its ring instead (`WormSystem`) |
| `RestartSystem` | Play again removes every hole and worm and starts the worm clock again |

Tuning lives on the `Worms` object in the `Gameplay` scene (`WormSpawnerAuthoring`).
