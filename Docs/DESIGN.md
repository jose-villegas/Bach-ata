# Bach-ata design

**1942-style shooter grown into a bullet hell**, on **Unity ECS + Jobs + Burst** for everything
that exists in the thousands.

## Why ECS

| | GameObject per bullet | ECS |
|---|---|---|
| Per-object cost | `Update()` + transform sync + physics | none — batched jobs over packed chunks |
| Cores used | 1 | all on desktop (Burst jobs), 1 on web |
| Spawn / despawn | GC pressure | zero managed allocation |
| Draw | batching best-effort | one instanced call per material |

Measured in [PERFORMANCE.md](PERFORMANCE.md): classic GameObjects take **1,484 ms** per frame at 12,700 objects, ECS + Burst + jobs **1.4 ms**.

## Architecture

```mermaid
flowchart LR
    subgraph Flow["Flow / UI · MonoBehaviour + uGUI"]
        Boot[GameLoader + loading screen]
        HUD[HUD + result dialog]
        Scores[High scores]
    end

    subgraph Sim["Simulation · Entities + Jobs + Burst"]
        Systems[Systems]
        State[(GameState singleton)]
        Request[(Run requests and GamePause)]
    end

    Render[Instanced sprite renderer · URP]

    Systems --> State
    State -->|read by bridge, on change| HUD
    Boot -->|first START| Request
    HUD -->|restart, continue, quit, pause| Request
    Request --> Systems
    Systems --> Render
    HUD --> Scores
    Boot -->|loads| Sim
```

`GameLoader` posts the first `RestartRequest`. `HudPresenter` reads `GameState`, posts
`RestartRequest`, `ContinueRequest` or `QuitRequest`, and toggles the `GamePause` singleton.
The simulation owns movement, combat and scoring.

## Frame pipeline

```mermaid
flowchart LR
    Input[Input, per frame] --> PMove[Player move]
    Spawn[Emitters + spawner + enemy motion] --> Motion[Movement + cull]
    PMove --> Motion
    Motion --> Pick[Pickups: collect, age]
    Pick --> Hit[Collision + damage]
    Hit --> Drop[Drops]
    Hit --> Life[Player life]
    Life --> Grid[Grid]
    Life --> Lvl[Weapon level]
    Pick --> Lvl
    Lvl --> Fire[Player weapon]
    Life --> Rules[Round rules]
    Drop --> Death[DeathSystem, last]
    Fire --> Death
    Grid --> Death
    Rules --> Death
    Death --> ECB[(Fixed-step command buffer)]
```

Fixed step, all Burst jobs. Spawns and deaths share **one** structural-change point: the fixed-step command buffer. A heal lands before the step's hits, and the gun fires after the weapon level updates, so a pickup or a lost life changes it on the same step.

## Death: mark, then destroy once

| Step | Who | How |
|---|---|---|
| Mark | collision, cull, damage | enable the `Dead` tag (no structural change, idempotent) |
| Destroy | `DeathSystem` only | one batched `DestroyEntity(query)` at playback |

Why: an ECB destroy of an already-destroyed entity throws. A bullet can hit **and** leave the screen in one step.

## Collision: spatial hash

```mermaid
flowchart LR
    E[Enemies, dozens] -->|hash to 2-unit cells| G[(Grid: cell to enemies)]
    B[Player bullets, thousands] -->|read own cell + 8 neighbours| G
    G --> C{Circle overlap?}
    C -->|yes| Q[(Hit queue)]
    X[Enemy bullets + enemy bodies] -->|vs the one player| Q
    Q --> A[ApplyHits, single job]
```

| Choice | Why |
|---|---|
| Hash the **targets**, bullets query | bullets only read, so thousands run in parallel with no write races |
| Queue hits, apply in one job | each kill scores once; damage never races |
| Enemy bullets test the player directly | one target, no grid needed |
| Hitboxes smaller than sprites | bullet-hell fairness (player core 0.12) |
| No Unity Physics | 3D and overkill for circles on a plane |

## HUD

```mermaid
flowchart LR
    S[(GameState + player Health)] -->|read once per frame| P[HudPresenter]
    P -->|Apply| M[HudModel]
    M -->|PropertyChanged, only on change| V[HudView, uGUI]
    V --> W[TMP text, fill bar, life icons, blink]
```

| Layer | Knows about | Tech |
|---|---|---|
| `HudPresenter` | ECS state, menu requests, pause and the model | MonoBehaviour |
| `HudModel` | nothing: plain C#, `INotifyPropertyChanged` | .NET only, unit-tested |
| `HudView` | the model + its widgets | uGUI, TextMeshPro |

| Choice | Why |
|---|---|
| uGUI + TextMeshPro | the production UI stack for mobile live games |
| Model has no UI types | swapping UI Toolkit → uGUI changed only the view; the model's logic and tests stayed |
| Canvas scales with height, 540×960 reference | same HUD size inside the 9:16 column |
| Canvas in Screen Space - Camera | it fills the camera's portrait viewport, and the game's Bloom lights it too |
| Glow by brightness: `UIGlow` / `Orbitron SDF Glow` materials (×5 / ×3 HDR) | frames, bars and headings bloom like the ships; body text stays crisp. No per-colour materials |
| Every panel and button frame runs capsules of light round its line (`UINeonRim` shader, fed by `NeonRim`): soft, about 110 units long, one per 420 units of line, at 120 units a second, adding the frame's own tint around the line so the bloom swells as they pass | the frames feel live; the same pace and spacing on a small tab as on a big panel |
| Lunar Display, derived from Orbitron (OFL) | the [HUD atlas and script fonts](../Tools/fonts/README.md) cover all 19 locales |
| Every word from a string table (`Assets/Settings/Localization/en.txt`), through the shared package `com.sharedkit.localization`; keys named in `LocalizationKeys`, each label tagged with where its text comes from | a language is a table, not a code change; tests fail on a word written in code or a label left untagged ([Localization](LOCALIZATION.md)) |
| Blink via `CanvasRenderer.SetAlpha` | no canvas mesh rebuild per blink |

## Game flow

```mermaid
stateDiagram-v2
    [*] --> Loading
    Loading --> Ready: subscene + HUD loaded
    Ready --> Playing: START
    Playing --> GameOver: lives = 0
    Playing --> Victory: win conditions met
    GameOver --> Playing: play again
    Victory --> Playing: continue to next level
    Playing --> Ready: quit from pause
    GameOver --> Ready: quit to menu
    Victory --> Ready: quit to menu
```

In `Ready`, only the ship's cruise, trail, grid and entity cleanup run. Opening Options during
play adds `GamePause`, freezing `GameplaySystemGroup` without changing the phase. RESUME
removes the tag. Quitting a paused run leaves it off the scoreboard.

## Explosions and screen shake

```mermaid
flowchart LR
    Kill[ApplyHitsJob: kill, or a hit's smaller burst] --> Events[(ExplosionEvent buffer)]
    Life[PlayerLifeSystem: life lost] --> Events
    Events --> Explode[ExplosionSystem job]
    Explode -->|ring of sparks| Sparks[Spark entities]
    Explode -->|+ trauma| Shake[(ScreenShake)]
    Sparks --> SparkSys[SparkSystem: move, drag, shrink, destroy]
    Shake --> Cam[CameraShake: offset and roll by trauma squared]
```

| Choice | Why |
|---|---|
| Events only from hits, kills and lost lives | culled enemies leave quietly; stress mode resolves no hits, so benchmarks stay clean |
| A hit that doesn't kill reuses the event: `Explosion.Hit()`, fewer and slower sparks | one path for every burst; the target's own sparks, so a hit reads in the victim's colour |
| `ExplosionSystem` is a scheduled job, outside the gameplay group, after the grid | reading events never stalls the main thread; it only consumes events, so running every step is safe |
| Death scars: a dying enemy (shot or waved) posts a `ScarMark`; `GridScarSystem` maps its outline (traced vertex lines, `DeathScar` blob) into the grid's mesh space exactly as drawn that frame (the displaced triangle under each point, blended by barycentric weights) and paints it into a render texture in mesh space (16 texels a square, scrolling with the grid's wraps); the grid's triangle surface shows it through the mesh-space Bayer cells while a fade pass lowers it over 2/3 s (everything the shockwave touches is painted at 1.5 strength, so it lasts 1.5x). Enemy bullets it clears leave their ring, pickups it crosses are stamped once and stay collectible, and a collected pickup stamps its outline at the usual strength; bullet scars queue from the parallel clear job, and at most 512 marks land per step. Segments off the grid are skipped (the map repeats vertically, so a kill above the screen would alias onto a visible row). With no scar alive, the fade and the surface are skipped | a shape is glued to its patch of grid: it bends with later ripples and keeps the stretch it was mapped with; it dissolves cell by cell, and a new death repaints at full strength |
| Showcase (`-showcase <folder>`, Windows player only): `ShowcaseDirector` stages a veteran's run (about 500,000 points, round 46): the spawner is frozen and `ShowcaseWaves` formations open calm (up to 6 alive, one every 1.8 s), surge 7.5 s into the take and refill to 16 after the shockwave, kills drop pickups often, and a steering autopilot holds the bottom, weaving through predicted bullet paths and darting up for pickups; camera shake is held low, and ends on a lost life's shockwave, capturing frames at a fixed 60 fps (`captureFramerate`) and the mix through `AudioRenderer` (`TakeCapture`); `Tools/record-showcase.sh` encodes the 20 s MP4. The worm take (`-wormshot <folder>`, `WormShotDirector`, `Tools/record-wormshot.sh`) films about 5 s the same way on a quiet board, rolling as the first of three worm holes opens, each opening where the take places it: the shielded ship lines up under the first worm, high up on the left, where no other worm is in the way, and shoots it down; the other two grow on through its burst, then the wave ends and they go back down; a stream of scouts down the far side keeps the ship firing until the last hole's bulge eases flat | a filming rig, not gameplay: it writes simulation state directly (input, health, shield, score, spawner, drops, shake), the one exception to the UI's request-entity rule, and never runs in the editor or WebGL |
| Board-clearing shockwave on a lost life (from the wreck) and on continuing (from the ship): `ShockwaveSystem` grows one ring; enemies and enemy bullets it reaches are marked Dead, enemies burst in their own sparks, no score, no shake; the grid is shoved along the ring; `ShockwaveRenderSystem` draws the ring (one line mesh, fading) | the wave front is visible and is exactly what kills; chunks skip in one check while no wave runs |
| Sparks carry their own velocity and run outside the gameplay group | a final death plays out over the result screen instead of freezing |
| Sparks draw with `BachAta/DitheredSprite`: pixels kept or dropped by a Bayer pattern that lives in the warped grid's space (one uniform tiling, 8 cells per grid square), looked up by inverting the warp per corner (`_GridWarpTex`, written by `GridRenderSystem`) and interpolated across the quad; the quads ride the displacement too; player sparks tinted the ship's cyan | smoke reads as painted on the rippling grid, bending and scrolling with it; see-through without blending order issues; falls back to screen-space cells without a grid |
| Trails: `TrailSystem` sheds the entity's own sparks every `Spacing` units travelled, laid along the step's path and kicked backward; from `Offset` (the ship's exhaust); a change of velocity adds `Kick` sparks per unit/s; `Heat` builds over `RampSeconds` with speed plus velocity change and scales it all | Geometry Wars flair from the existing spark path, one colour per entity; a tap leaves a wisp, hard flying a full plume, idle is quiet; a spawn or respawn jump leaves no streak |
| Shake = trauma², Perlin noise, decaying | small hits barely register, big ones stack; the camera only reads the value |

## Sound

| Choice | Why |
|---|---|
| `SoundCues` on the HUD reads what the simulation already exposes: the popup ring (kills, heals, power), `GameState` + player health (hits, lost lives, results), the fire input | no audio code in the simulation, no new events; the UI still never writes back |
| Pure `CueRules` decides cues from two snapshots, reads the popup ring past a cursor (`NewCues`) and paces repeats (`Throttle`) | "a lost life is one boom, not also a hit" and "restart is silent" are unit-tested |
| Shots and kills round-robin over 6 voices (kills throttled to 40 ms, shots to 0.12 s); one-off cues get 2 voices of their own; pitch jitter; clips preloaded and awaited by the loader | a wave dying at once is one crunch, never cutting off a lost life or a power-up; the first sound plays on time |
| Music follows the player's flow (`MusicFlow`): kills raise it, the weapon level floors it, hits knock it down, a lost life keeps a third, it drains when idle; volume follows it, the tempo edges up at the top, a hit dips the pitch, game over is a tape stop | volume and playback rate work on WebGL and follow the active theme |
| Shockwave flanger: a second copy of the track at the music's level (started with `PlayScheduled`, in step to the sample), its delay swept from 0.3 to 10 ms by the ring's progress (a playback-rate change) with a decaying train of 4 swells riding it, like a ripple's rings, plus copies at 2x and 3x the delay (0.7, 0.49: a feedback loop's first echoes), fading over the ring's last quarter | WebGL audio has no effects, but a signal plus a slightly delayed copy is exactly a flanger; driven by the ring, the whoosh ripples out with the wave |
| Enemies the shockwave destroys pop (`GameState.WaveKills`, at most every 70 ms) with the kill crunch lowered by the ring's progress (a stylised Doppler, to 0.7 at its reach) and 2 echoes 140 ms apart, each quieter and lower, on their own voices | the wave rolls away audibly and its explosions trail off; before, they were silent (no score, no popup) |
| Music loops use separate bundles. `Audio/Music` loads on play or options. During the warning `BattleMusic` crossfades into `Audio/Undertow` or `Audio/IronChoir` while the main theme slows. Defeat brings it back at normal pitch. `Tools/audio/boss_music.py` synthesizes both themes | the start never waits on music |
| A press on any HUD button taps: `Tap.wav` (a soft sine tick at 1.6 kHz with its overtones, 45 ms, made by `Tools/audio/ui_sounds.py`) on the one-off voices, at half volume | every press answers; no square wave, so it is never heard as a shot; quiet and short, so it never covers the game, and the shots never cut it off |
| A volume slider sounds the level it sets as it moves (`VolumePreview`, pure): SFX ticks the kill crunch at most every 0.12 s; MUSIC, when no track plays (the start menu, after a game over), plays the track at its mid-flow level, held 0.8 s after the slider last moved, then faded over 0.6 s. In a round the playing track follows the slider | the player hears the volume they set without leaving the menu; a drag is a patter, not a buzz |
| The gun sounds only while the ship is the player's (`CueRules.Firing`): not while it flies itself home after START, though the touch that pressed START still holds fire | a press on START is a tap, not a shot |
| Haptics follow the sound cues (`HapticCues`, over the shared Haptics package): a light tick per kill (a shockwave's cascade included), a click for a hit, a thud for a lost life and a game over, a swell for a pickup or a victory, a tick for a button; shots and bullets landing on enemies play none. A pulse weaker than one still running is dropped. The VIBRATION slider scales them all, 0 turning them off, and plays a hit's pulse at the new strength as it moves | the player feels what matters without a constant buzz; a lost life is never cut short by the kills around it |
| Start menu: the result screen with the title panel, the top 5 and the big START button, the title, board and button equally spaced; the volumes (MUSIC, SFX), the haptics' intensity (VIBRATION, hidden where the device can't vibrate), all saved in PlayerPrefs, and the language are in the options pop-up behind the cog | START is also the tap browsers need before audio plays; `-benchmark` skips it |
| The cog at the end of the top bar opens the options pop-up on every screen; during a round it is the pause (PAUSED, RESUME, QUIT TO MENU), Escape too | one button for the volumes, the language, the pause and the way out of a run, reachable by touch |
| The pop-up's dim is an ordered dither (`UIDither` shader, a 4x4 Bayer pattern of opaque and clear pixels) whose density follows the fade | the neon look has no soft blends; the dim thickens in dots |
| The result dialog (start menu, game over, victory) dims the same way: its dim is drawn with `UIDither` | the dim thickens and thins in dots, as the pop-up's does |
| The pop-up's card, the result dialog's panels and buttons, and the language list's card open as a CRT screen powers on (`VerticalReveal`): a 2-unit line across the element's full width for 0.06 s, then growing to full height over 0.15 s, easing out; closing runs it back, collapsing to the line before it goes. Only the height scales, from the element's middle, so the layout around it stays put. MORE and LESS switch the scoreboard the same way: it collapses to its line (the title with it on MORE), the layout changes while it is a line, and it opens again at its new size | a screen switching on and off suits the neon look; each element opens where it stands, and a close cut short turns back from where it is; the board's switch happens while it is a line, so the jump of the layout never shows |
| Behind the start menu the ship cruises (`ShipCruiseSystem`, while it is `Cruising`): it chases a point sweeping the lower playfield, and `GameplaySystemGroup` runs only the cruise, the trail and the grid while the phase is `Ready` | the menu shows the ship flying, not a still scene; nothing spawns or scores before START |
| START flies the ship home to its spawn (the restart leaves a cruising ship where it is) and hands it over when it lands; until then the player's input neither moves it nor fires | the run starts from the usual place without a jump |
| Pausing adds the `GamePause` singleton, which holds `GameplaySystemGroup` still as the end of a round does | one check freezes all of gameplay; nothing else reads it |
| QUIT TO MENU, in the pause or under the result screen's big button, returns the game to its intro behind the start menu (`QuitSystem`), leaving a run in play unrecorded: every enemy dies as the shockwave kills (its scar and sparks, no shake), bullets and pickups go, the phase is `Ready`, and the ship, whole with its starting lives, cruises again from where it is; its speed warms up over 3 s and the grid gathers its menu speed and wake over 4 s; START begins a new run | quitting isn't a result; the board keeps only finished runs. The menu looks the same however it was reached, and the change eases in rather than cutting |
| A bullet that hits an enemy without killing it bumps `GameState.EnemyHits`; the cues play a chip of the kill sound (its first 70 ms, pitched up, fast fade) quietly, at most every 60 ms, on the shared shot/kill voices | a hit sounds like a smaller kill, so the kill reads as its finish; the simulation stays audio-free |
| Effects synthesized by a script (`Assets/Art/Audio`) | like the sprites: consistent, no licensing, tiny |
| The shield's points ride the snapshot: a drop in play is a muffled hit (on the shared voices, at most every 60 ms), a drop to zero the break; a pickup or a restart raising or emptying it is silent | a hit the shield takes for the ship must not sound like one the ship takes |

## Pickups and weapon levels

```mermaid
flowchart LR
    Kill[Enemy killed: Dead + health <= 0] --> Drop[DropSystem: roll Drop chances]
    Drop -->|ECB| Pickup[Pickup entity: falls, flashes, expires]
    Pickup --> Collect[PickupSystem: touches player?]
    Collect -->|Health| Heal[heal up to Max]
    Collect -->|Power| Level[(WeaponLevel.Level + 1)]
    Collect -->|Shield| Shield[(Shield.Points + a level)]
    Life[PlayerLifeSystem: life lost] -->|Level - 1| Level
    Level --> Apply[WeaponLevelSystem: on change, copy level stats into Weapon]
```

| Choice | Why |
|---|---|
| Kill vs. cull by health | both set `Dead`; only a kill leaves health at or below zero, so enemies flying off never drop |
| Per-enemy random stream (`hash(seed, entity)`); one small single-threaded job | rolls are independent of iteration order; the job is single-threaded because the power-drop cooldown is one shared gate. Unlike spawns, drops don't replay from a seed |
| Ordinary drops, including worms, check `MaxPickups` (3; 0 = no cap). `CountPickupsJob` counts all kinds on the board and each dropper counts its own (`PickupsOnBoard.TryTake`). A full board refuses a power drop before its cooldown starts | a refused power drop doesn't hold back the next |
| [Boss rewards](BOSSES.md#collect-the-rewards) roll with replacement: minors give 1/2/3 pickups at 60/30/10%, majors always give 3. They bypass the cap and power cooldown, then count toward the cap while on screen | the boss always pays out, even with other pickups on the board |
| Drop pity (`DropPity`): missing health across all lives raises heart chances by up to 30% of their base value (`HealthPity`). Falling behind the 10-round pace to max power raises power chances by up to 30% (`PowerPity`). | At 1 HP on the last of three lives, a Gunship's base 20% heart chance rises to 25.3% before any bonus from a full weapon. Hearts roll first. Power still waits out its cooldown. |
| A destroyed Loom diamond has a 25% base chance to drop a heart; a killed boss minion has a 3% chance. | Both use the same low-health bonus and three-pickup cap as ordinary enemies. Boss victory prizes roll separately. |
| Full pity: `FullTimeSystem` counts the seconds the gun has been at max power and the player at full health on every life; the longer either is held, the more of that pickup's chance goes to the other (`DropPity.FullShare`, rising evenly to `FullPity`, 50%, over `FullPitySeconds`, 60 s), and back to none once it isn't full | a pickup that can't help gives way to one that can, softly and growing with time; the cap (at most 90%) keeps some of each, so neither ever replaces the other |
| Spawn scaling by power: each round rolls a multiplier in [1, cap], cap rising evenly from 1 (starting gun) to `MaxMultiplier` (3, max power); the round holds `EnemiesPerRound` x multiplier enemies, spread over the same ticks with a fractional carry (2.7x spawns 2, 3, 3, 2, ...), each drawing its own type and lane | a stronger gun meets a denser board; rolled so rounds vary, spread to the decimal so the scaling never jumps. At a cap of 1 nothing is drawn, so seeds replay as before |
| Level stats copied only when the level changes | anything that sets `Weapon` directly (the benchmark) keeps its values |
| Pickups reuse `Velocity`, `Dead`, `SpriteHidden` and the popup ring | falling, culling, flashing and "+1" / "POWER n" labels come for free |
| Chances on `DropAuthoring`, levels on `WeaponAuthoring`, lifetime and fall speed on `PickupAuthoring` | tuned in the Inspector |

## Shield

The player's `Shield` is one pool of points. A shield pickup adds 10 to it (`PerLevel`, on
`ShieldAuthoring`) and raises its level by one, up to 4, as many as the gun's upgrades. The level
only sets the most the pool can hold, level × 10: what it would hold had it lost none. So two
pickups make level 2, at most 20, though the pool may hold 17 if the first had lost 3 before the
second came. Run dry, the shield is gone, level and all; it never drops a level while it holds
points. As it goes, `ShieldBreakSystem` leaves its outline on the grid where the ship was, four
times 0.07 s apart, each 1.35 times bigger than the last, so the loss spreads out from the ship. "SHIELD n" shows the new level; reaching the top level, or taking a pickup there, shows
"MAX SHIELD". The enemies drop it at half their power chance (Scout 2.5%, Turret 6%,
Gunship 12%), rolled after health and power.

While it holds points, `CollisionSystem` meets it before the ship, inside its radius (0.65, the
ship's hitbox is 0.12). An enemy bullet that reaches it costs a point. An enemy body that touches
it trades with it (`ShieldMath.Exchange`): each side loses what the two hold in common, the shield
points and the enemy as much health. A stronger shield kills the enemy, which scores and drops as
if shot; a weaker one breaks and the enemy keeps the rest, and rams the ship if it reaches it. A
worm's link trades with the whole worm. Each hit stamps the shield's outline on the grid, at most
once every 0.12 s. A hit on it sounds muffled, a soft thump at most every 60 ms, as it does the
ship no harm; its running dry has a sound of its own, the power-up's notes falling and breaking up
over a crackle (`ShieldHit`, `ShieldBreak`, made by `Tools/audio/shield_sounds.py`).

`ShieldRenderSystem` draws it as one quad on the ship, turning and leaning with it, in
`BachAta/Shield`: the ship's outline 0.26 of the ship out from it, worked out in the shader
from the ship's polygon as a distance field. Each level makes the line thicker. A glitch runs over
it (sliding slices, split colours, static, flicker, a rolling scanline) and flares for a moment
after each hit. Inside the outline a faint, tight grid covers the ship, glitches running along a
few of its rows. How far it covers says how much of its most the pool holds (`ShieldMath.Left`):
a full pool covers all of it, and as the pool runs down the cover's inner edge draws back from the
centre toward the outline, until at a tenth left (`_Bare`) only the outline remains, a sign the
shield is about to go. Its colour stays blue until the pool runs low, then jumps through danger
colours: amber at 30% left, orange at 20%, and a reddish orange at 10%, where only the outline is
left. At each of those steps it also fades, an ordered dither
keeping three pixels in four, then half, then about a third.

| Choice | Why |
|---|---|
| Hits on it go through the hit queue as `HitKind.ShieldBullet` and `ShieldRam`, applied by the one job that applies every hit | a contact and the kill it makes score once, and the shield's points are only ever written there |
| It works through the ship's i-frames | it is its own object; only the ship is a ghost |
| Its outline comes from the ship's polygon, not a texture | the line's distance and thickness are shader values, and there is no art to keep in step with the ship |
| Its scar is that outline as segments on `ShieldAuthoring`, worked out once from the same polygon | the grid's scars take segments, like every enemy's |

## Enemy body language

| Shape | `EnemyMotionMode` | Reads as |
|---|---|---|
| Kite (Scout) | FacePlayer: turns toward the player | "it's aiming at me" |
| Pinwheel (Gunship) | Spin | matches its spiral volleys |
| Square (Turret) | Pulse: scale breathes | a charging turret |
| Paired diamonds (Loom) | Each pulls a thread toward its edge of the field, then sweeps down | fly between them or shoot one to open its side |

| Choice | Why |
|---|---|
| Rotation and scale only | collision stays a circle; paths and hitboxes don't change |
| Fire pulse from `Emitter.SinceFired` | the emitter records a fact; the look (kick size, fade) is tuned per prefab on `EnemyAuthoring` |
| Bullets take their shooter's colour | one prefab + material per enemy; three instanced batches instead of one |
| Player blinks while invulnerable: enableable `SpriteHidden` | the renderer's query skips it; toggling costs no structural change. Shown whenever the round isn't playing |

## Warping grid

```mermaid
flowchart LR
    Ev[(ExplosionEvent)] --> Impulse
    Ship[Player position] --> Impulse
    subgraph GridSystem[GridSystem, in the gameplay group]
        Impulse[Impulse job] --> Spring[Spring job] --> Move[Move job]
    end
    Move --> Buffers[(GridDisplacement, GridVelocity)]
    Buffers --> Render["GridRenderSystem: split each square into four"]
    Render --> Light["Dotted surface with per-vertex lighting"]
```

| Choice | Why |
|---|---|
| [23 × 38 spring points drive 45 × 75 mesh vertices](GridDensity.webp) | edge and diagonal midpoints add lighting samples while preserving the original waves and web attacks |
| Displacement and velocity in separate buffers | the spring job reads one and writes the other: no data races across threads |
| Freezes when the round is over | the whole scene holds still behind the result dialog |
| Scrolls down, and shifts rows on wrap | 1942's vertical flight; ripples ride the scroll instead of jumping |
| Behind the start menu it scrolls faster (`GridCruise`), and the ship leaves a wake: the top gun's volley fired backward from its tail with no shots, each point pushing the grid as a bullet does, at a share of the top gun's push; START stops the volleys and eases the scroll back over the settle time while the wake fades | the ship reads as cruising fast; the wake is the shots' own ripple, so it looks like the game's; it fires only before the round, so the ship flying home never meets it |
| [Dark blue grid](DottedGrid.webp) with faint dots inside each square, larger dots along the edges and bold intersections | one draw call; mesh UVs keep dots and scars together through ripples and scroll wraps |
| Bullets nudge the four points around them (bilinear), in one Burst job | the grid ripples along bullet streams; a few operations per bullet, so tens of thousands stay under a millisecond |
| Player bullets push `PlayerBulletGrowth`^weapon level harder, set once per chunk | every power-up visibly deepens the warp; no per-bullet cost |
| `GridAuthoring` controls the springs, spacing, pushes and wake. `Grid.mat` controls dots, colour and glow. | both can be tuned in the Inspector |
| [Grid lighting](BossGridGlow.webp): `GlowCapture` renders sprites into a small HDR texture. Each vertex samples a sharp and a blurred mip. | the frame lights nearby dots blue while the grid under each weapon keeps its colour |

## Win conditions (editor-configurable)

```mermaid
classDiagram
    class LevelRules {
        <<ScriptableObject>>
        startingLives
        winMode : Any or All
        winConditions : list of Kind + Target + GrowthPerWin
        scoreBonusPerRound
        scoreStep
        powerDropCooldown
    }
    class WinConditionKind {
        <<enum>>
        SurviveSeconds
        ReachScore
        DestroyEnemies
        ClearRounds
    }
    LevelRules --> WinConditionKind
```

| Piece | Role |
|---|---|
| `Level01.asset` | designers add conditions in the default inspector: a kind, a target and its growth per win |
| Baker | asset → `GameState`, `InitialGameState`, `WinRules`; the conditions are copied as-is into a `WinConditionElement` buffer |
| `GameRulesSystem` | adds elapsed time; evaluates `WinConditions.AreMet` outside boss encounters, including the step that clears a scheduled boss (game over in the same step wins) |
| [Boss stages](BOSSES.md) | Every fifth round, spawns stop while worms withdraw and Looms finish their sweep. After four seconds `BossSpawnSystem` builds the next seed. `BossMotionSystem` enables combat after the entrance. `BossVictorySystem` counts one round; only practice guarantees the victory screen. |
| Boss debris | `BossBreakup` releases plates from broken branches up to the nearest live support. `BossDebrisSystem` moves the pieces and posts scar strokes and major explosions even behind the victory dialog. |
| Rounds | spawner: spawn N → wait until the field is clear → break → next round: +2 enemies (cap 30), 12% faster (floor 0.35 s) |
| Flank waves | Round 1 enters from above. From round 2, a growing share of enemies (+10% a round, up to 50%) enters from a side edge at mid-height, angled inward and down (`SpawnLanes`, tuned on `EnemySpawnerAuthoring`). Off under stress. |
| Endless progression | target = `Target + GrowthPerWin × wins` (rounds 5 → 10 → 15). Wins are saved with the high scores and passed in on `RestartRequest`; losing keeps the target |
| Deeper rounds pay more | kill score × (1 + rounds cleared × `scoreBonusPerRound`), so the score condition races the round count |
| Score labels | kills, heals and power-ups append `ScorePopup` to a 32-entry ring. The HUD labels (pool of 24: pop, drift, fade) and the sound cues each keep their own `Sequence` cursor and never write back |

New condition = one `WinConditionKind` value + one case in `WinConditions.Progress`.

## Play again

```mermaid
sequenceDiagram
    participant UI as HUD (button or Enter)
    participant R as RestartSystem
    participant W as ECS world
    UI->>W: create RestartRequest with a fresh seed for normal play
    R->>W: destroy enemies, bullets, sparks, pickups
    R->>W: reset GameState and seed the enemy and worm spawners
    R->>W: player health, position, i-frames, lean, weapon level reset
    R->>W: consume request
```

**Start** and **Play Again** give each normal run a fresh seed. `RestartSystem` resets the run in one frame without a scene reload. Waves and worms draw independently. Bosses use the run seed and encounter number. Practice, bots, benchmarks and showcases keep the authored sequences.

**Continue** keeps the seed, both spawners' progress, score, lives, weapon and rounds. `ContinueSystem` raises the targets and starts counting each objective from the new level's starting values.

## High scores

```mermaid
flowchart LR
    P[HudPresenter] -->|Apply returns true once, when the round ends| H[HighScores]
    H -->|JSON| S[(IHighScoreStorage: PlayerPrefs)]
    H -->|board + new rank| M[HudModel]
    M --> V[HI label + board in the result dialog]
```

| Choice | Why |
|---|---|
| Top 20 kept, highest first; a tie ranks below the older score | first to reach a score keeps it |
| The board panel shows the top 5; MORE hides the title and spreads the panel down to the button, a scrolling list of all 20 with a second line each (kills, time, the date the run ended); LESS folds it back | the screen stays uncluttered; the details are a tap away |
| Entries saved before kills, time and date were kept load with none, and their details line leaves each out | an old board keeps working rather than showing zeros |
| With an online board, two tabs over the board, WORLD and the player's country (its flag and code) when it has a board, opening on WORLD; without one (web, Windows) no tabs, and the board is the saved runs | one board per screen: the world's where there is one, the device's own where there isn't |
| Online boards behind `ILeaderboardService` (sign-in, send, load a page), from the shared package `com.sharedkit.leaderboards`; `Scoreboard` (plain C#) drives the tabs, `HudView` draws them | the Play Games service plugs in without the HUD changing; the tab logic is unit-tested with a fake |
| `NoLeaderboardService` until Play Games: a made-up board in the Editor and builds with checks (`LeaderboardSetup.SamplePage`), none in a release | the tabs can be seen and tried on any platform; a release shows only what is real |
| Each recorded round's score goes to the world's board and the country's (`LeaderboardSubmitter`), kept as the best unsent per board (`PlayerPrefsUnsentScoreStore`) until the service has it | the service keeps each player's best; an offline round still counts once the player signs in |
| Builds with checks send to a test board; bots never send | dev tools can inflate a score; a bot's runs aren't the player's |
| The country from the SIM, else the network, else the locale (`DeviceCountry`); a board per country listed in `LeaderboardSettings` with its flag | Play Games can't split one board by country |
| PlayerPrefs, not a file in `persistentDataPath` | IndexedDB on WebGL with no manual filesystem sync |
| Plain C# with a PlayerPrefs key | ranking, persistence and corrupt-data rules unit-tested under their own key |
| Corrupt or missing data → empty board + warning | a bad save never breaks the game |
| `HI` shows max(saved best, live score) | beating the record is visible mid-round |

## Async loading

```mermaid
sequenceDiagram
    participant L as GameLoader
    participant A as Addressables
    participant S as Gameplay subscene
    participant W as ECS world
    L->>A: InstantiateAsync("UI/Hud")
    L->>S: LoadSceneAsync (auto-load off)
    loop every frame until all done
        A-->>L: PercentComplete
        S-->>L: streaming state
        A-->>L: HUD sound clips loaded (after the HUD)
        L->>L: weighted progress bar
    end
    opt Interactive run
        L->>L: hide loading screen and show start menu
        L->>L: wait for START
    end
    L->>W: RestartRequest
    W-->>L: Playing
```

| Choice | Why |
|---|---|
| HUD is an Addressable (`UI/Hud`, LZ4, built with the player) | loaded, not scene-referenced; released on destroy |
| Subscene `AutoLoadScene` off | the loader owns when gameplay streams in; still packed into builds |
| Wait for the HUD's sound clips (`SoundCues.LoadClips`) before starting | WebGL decodes audio asynchronously after the bundle loads; starting earlier opens the round in silence |
| Show the start menu on all platforms; benchmarks, showcase recordings and bots skip it | START also provides the user gesture browsers require to unlock audio |
| Poll with `Awaitable.NextFrameAsync` | `WaitForCompletion` throws on WebGL |
| Progress is weighted and never goes backwards; any failure throws | one error path to the loading screen |
| A heal past full starts the next life with the remaining health | the bar always shows the top life |
| Start = the play-again path | one reset code path; the loader's only write into the sim |
| Failure shows on the loading screen | never a silent frozen frame |

## Feature map

| Feature | Where |
|---|---|
| Player, enemies, bullets | ECS simulation |
| [Overlapping volleys](DODGING.md) | `DodgeOptions` samples straight paths; `VolleyGuard` rejects a volley that removes the last surviving option |
| [Worms and the Loom](WORM.md) | `Worms/` alternates the encounters. `GridHole` pulls the grid around a worm; `LoomFold` draws a row tight and sweeps it down the field. |
| [Automated runs](BOTS.md) | `BotSight` and `BotPilot` feed movement and fire into `PlayerInput` |
| HUD: score, lives | uGUI + TextMeshPro, fed by `HudModel` |
| Keyboard control | Input System → `PlayerInput` singleton |
| Mouse / touch: drag to move, auto-fire while held | `PlayerInputSystem` (`Pointer`, relative drag) → `PlayerInput.Target`; keyboard wins |
| Game over + play again | HUD result dialog → `RestartRequest` → `RestartSystem` |
| Async assets | `GameLoader`: subscene streaming + Addressables HUD |
| Editor win conditions | `LevelRules` asset: kind, target and growth per win; any or all |
| Blinking health bar | pink + blinking at ≤ 1/3 health |
| High scores | `HighScores`: top 20, JSON in PlayerPrefs, the top 5 on the result screen and all with MORE |

## Rendering

```mermaid
flowchart LR
    Q[Entities with RenderSprite + LocalToWorld] -->|filter by material| B[Batch per material]
    B -->|copy LocalToWorld as Matrix4x4| M[(Matrix array)]
    M --> D[Graphics.RenderMeshInstanced]
```

Own renderer instead of Entities Graphics (no Web support). One quad mesh, one call per material,
WebGL 2 safe. Also runs in the editor world, so baked sprites show while editing.

**[Neon outlines](UnitOutlines.webp)**: ships, boss parts and pickups have solid strokes, soft halos and open centres. Material queues draw the grid first, then the outlines, then additive bullets and effects. The bright HDR rims glow through URP Bloom (`NeonBloom`).

**2D** is the game, not the renderer: a 2D project with an orthographic camera and everything on the XY plane.
Sprites are ECS quads rather than `SpriteRenderer`s, because a `SpriteRenderer` needs a GameObject per bullet
([PERFORMANCE.md](PERFORMANCE.md) measures what that costs).

## Platforms

| | Web | Windows | Android |
|---|---|---|---|
| Build | WebGL **wasm32**, Gzip + decompression fallback | x64 | ARM64, IL2CPP, Android 8+ |
| Jobs | main thread | worker threads | worker threads |
| Display | portrait template, canvas locked 9:16 | 540×960, fixed | upright portrait, 9:16 viewport |

Why wasm32: every browser runs it. Burst still compiles to it, so the web build runs the same Burst code, only on one thread.

[`ProjectSetup`](../Assets/Source/Editor/Setup/ProjectSetup.cs) sets the studio `Baiyuandian`,
product `Bach-ata` and Android ID `com.baiyuandian.bachata`. Assemblies, C# namespaces and shader
paths use `BachAta`. [Build commands](../README.md#build) use the `bachata_` prefix.

Edit the [app icon](../Tools/art/AppIcon.svg), then run `python Tools/art/export_app_icon.py`
with `resvg-py` and Pillow to refresh the default icon, Android adaptive layers and web favicon.

## Portrait 9:16 everywhere

| Layer | How |
|---|---|
| Camera | `PortraitViewport` pillarboxes or letterboxes; a backdrop camera clears the bars black |
| Web page | `WebGLTemplates/Portrait`: canvas `min(100vw, 100vh·9/16)` |
| Desktop | fixed 540×960 window |

## Hosting

```mermaid
flowchart LR
    Src["Source: jose-villegas/Bach-ata"] -->|bachata_build_webgl| Out[Builds/WebGL]
    Out -->|Tools/publish-webgl.sh, build only| Pub["Pages: jose-villegas/lunar-deploy"]
    Pub --> Pages[GitHub Pages]
```

Each publish goes to `builds/<version>/` (last 3 kept); only `index.html` changes. Pages caches
files for 10 minutes, so a browser with a stale file still gets a complete older build, never a mix.

The [source repository](https://github.com/jose-villegas/Bach-ata) and
[Pages repository](https://github.com/jose-villegas/lunar-deploy) are separate.
The [play URL](https://jose-villegas.github.io/lunar-deploy/) stays the same across the rename.
The page title comes from `ProjectSetup.PublicName` when Unity builds the player. Only publishing
that build updates the live title.

## Packages

ECS is core in Unity 6.6: Entities 6.6.0, Burst 2.0.0, URP 17.6.0 ship with the editor.
Registry: Input System 1.20.0, Addressables 2.11.2, Pipeline 0.7.0-exp.1 (CLI editor control).
See the [manifest](../Packages/manifest.json) for the shared packages and their pinned tags.

Project settings and builds come from `[CliCommand]`s run through the official `unity` CLI. Scenes, prefabs and UI were generated by code in the first milestones and are now ordinary assets, edited in the editor.

## Tests

- **`BachAta.Tests.EditMode`**: isolated ECS worlds, dodge geometry, bots, scoring, localization, HUD layout and asset checks.
- **`BachAta.Tests.PlayMode`**: boot into `Playing`, pause/resume and quit, language switching, and scoreboard expansion and collapse.
