# Generated bosses · playtest draft

![Unity captures of Halo, Spine, Pincer, Comet, Wing and Carrier, seeds 19–24](Bosses.png)

| Start | Objective |
|---|---|
| **G** on the start screen | Break the pulsing core while its violet ring is gone. |
| **Shift+G** | Dismantle every colored part. The central joint is passive. |

Move with **WASD** or the arrow keys, fire with **Space** or **Z**, and hold **Left Shift** to slow down. Dragging also steers and fires.

**Start** launches a regular run. In practice, **Continue** advances the seed, **Play again** restores the first seed and **Quit** returns to the menu. Practice results stay off the scoreboard.

Seeds **19–24**: Halo, Spine, Pincer, Comet, Wing, Carrier. Later seeds repeat the families with new proportions, attachments and gun choices. Change **Boss → First Seed** on `EnemySpawnerAuthoring` in the Gameplay subscene to start elsewhere.

## What the silhouette tells you

| Part | HP | Outline | What its loss changes |
|---|---:|---|---|
| Core | 120 | Pulsing pink hexagon | Ends a core fight. |
| Projector | 32 | Violet diamond | More time to hit the core. |
| Drive | 28 | Amber rounded box | Less sideways travel. |
| Fan | 36 | Broad cyan triangle | Removes a spread. |
| Spiral | 42 | Rotating cyan star | Removes a rotating volley. |
| Aimed | 30 | Tapered cyan spindle | Removes tracking fire. |

The [Gielis superformula](https://doi.org/10.3732/ajb.90.3.333) supplies one contour per role and seed. The [mobile sketch](https://htmlpreview.github.io/?https://github.com/jose-villegas/Bach-ata/blob/b635f84a17a1de702c2e552b6f11b74e585eb9ed/Docs/BossStudy.html) lets you vary it and hide the color. Unity uses circular hitboxes and independent health pools. The sketch removes a whole part per tap.

## How the fight changes

The generator connects joints in parent-first order. Each joint inherits its parent's turn and adds a timed swing. Only the colored modules can take damage. Shooting one off leaves the other branches attached. Dismantle mode replaces both projectors with aimed guns on the same frame.

| Surviving pair | 2 | 1 | 0 |
|---|---:|---:|---:|
| Projectors: core open per 6 s | 1.5 s | 3.6 s | Always |
| Drives: sideways travel | 100% | 70% | 40% |

## First playtest

In scripted starter-gun runs on seeds 19–24, targeting a projector first cleared the core in about 10–15 seconds. Clearing guns and projectors first took 13–15 seconds and cost no lives. Rushing the core took 23–24 seconds. Dismantling took 11–13 seconds.

Try the same routes by hand: can you read the next target while dodging, and does rushing the core feel worth the risk?
