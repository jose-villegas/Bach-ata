# Lunar Deploy

A vertical scrolling shooter in the vein of *1942*, grown into a bullet hell. Built in Unity 6 (2D)
on **ECS + Burst + Jobs** for everything numerous, with a Geometry Wars neon look on top.

- **Play (WebGL, desktop or phone):** https://jose-villegas.github.io/lunar-deploy/
- **Design:** [Docs/DESIGN.md](Docs/DESIGN.md) · **Performance:** [Docs/PERFORMANCE.md](Docs/PERFORMANCE.md) · **AI usage:** [Docs/AI_USAGE.md](Docs/AI_USAGE.md)

## Features

| Feature | Where |
|---|---|
| Player plane, enemy planes, bullets | ECS simulation, `Assets/Source/Runtime` |
| HUD: score and remaining lives | uGUI + TextMeshPro, fed by `HudModel` |
| Keyboard controls | Input System → `PlayerInput` singleton |
| Game-over dialog, play again | result dialog → `RestartRequest` → `RestartSystem` |
| Assets loaded asynchronously | `GameLoader`: subscene streaming + Addressables HUD |
| Win conditions configurable in the editor | `Assets/Settings/Levels/Level01.asset` (`LevelRules`): survive, score, kills, rounds; any or all |
| Health bar that blinks when low | HUD health bar |
| Saved high scores | `HighScores`: top 20 in PlayerPrefs, the top 5 on the result screen, all with MORE |

## Highlights

| | |
|---|---|
| **Performance** | Tens of thousands of bullets: at 12,700 objects, 1.4 ms with ECS vs 1,484 ms with classic GameObjects ([benchmark](Docs/PERFORMANCE.md)). Press **B** in the web build to stress it. |
| **Look** | Neon vector shapes, bloom, spark explosions, screen shake, a spring grid that warps under explosions and bullets and glows with what flies over it |
| **Progression** | Endless rounds; win targets grow with each win; kills score more each round; health and power pickups (5 weapon levels, a lost life costs one) |
| **Enemies** | Each shape moves its own way (the kite aims, the pinwheel spins, the square pulses); from round 2, flank waves stop bottom-centre camping |
| **Feel** | Hit sparks, score pop-ups, i-frame flashing, ship lean, synthesized sound effects |
| **Platforms** | WebGL (desktop and mobile: drag to move), Windows and Android (64-bit, Android 8 and later, at the screen's refresh rate up to 120 fps); portrait 9:16 everywhere. Android and Windows open with the studio logo Balloon Party shares |

The sprites are drawn as unlit instanced quads by a small custom renderer, not `SpriteRenderer`,
so tens of thousands of bullets cost one draw call per 1,023 (see [Rendering](Docs/DESIGN.md#rendering)).

## Controls

| Input | Action |
|---|---|
| Drag (mouse or touch) | move; fires while held |
| WASD / arrows | move |
| Space / Z | fire |
| Shift / X | focus (slow, precise) |
| Enter | play again |
| Esc | pause / options |
| M | mute |

Dev tools: **I** stats overlay, **B** stress (multiply every volley), **P** benchmark every stress level.

## Run it

1. Open the project in **Unity 6000.6.2f1**.
2. Open `Assets/Scenes/Game.unity` and press Play. It streams `Gameplay` (the ECS subscene) and loads the HUD asynchronously.
3. Tests: Test Runner → EditMode (about 180 tests) and PlayMode (a boot test).
4. Git hooks: `git config core.hooksPath Tools` runs the style audit and diagram check on commit, and the tests on push.

## Where to look

| Folder | What |
|---|---|
| `Assets/Source/Runtime` | simulation (ECS), presentation, HUD and flow, one folder per feature |
| `Assets/Source/Editor/Setup` | CLI commands: project settings, builds |
| `Assets/Tests` | EditMode (isolated ECS worlds, pure helpers) and PlayMode |
| `Docs` | design (diagrams and decision tables), benchmark, AI usage |
| `Tools` | quality gates, test and benchmark runners, web publish |

## License

Code: [MIT](LICENSE). Fonts: Orbitron and Liberation Sans, both under the SIL Open Font License 1.1
(`Assets/Art/Fonts/OFL.txt`, `Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt`). Country flags:
flag-icons, MIT (`Assets/Art/UI/Flags/LICENSE-flag-icons.txt`). The Play Games plugin for Unity
(the package `com.google.play.games`, from `jose-villegas/unity-shared`): Google, Apache 2.0, as each of its
files states; its post-build hook is changed to log a warning in place of its dialog.
