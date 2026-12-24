# Bach-ata

A portrait bullet-hell shooter built with **Unity 6.6, ECS, Jobs and Burst**. Dodge overlapping
volleys, collect shields and shoot down worms before they retreat. The first level starts with
three lives. Clear five rounds or score 25,000 points to win.

**[Play in your browser](https://jose-villegas.github.io/lunar-deploy/)** · [Source](https://github.com/jose-villegas/Bach-ata) · [Design](Docs/DESIGN.md) · [Performance](Docs/PERFORMANCE.md)

The browser link serves the last published build, still titled **Lunar Deploy**. The
[Pages repository](https://github.com/jose-villegas/lunar-deploy) keeps its original URL.

## Playing Bach-ata

| Feature | How it works |
|---|---|
| [Worms and the Loom](Docs/WORM.md) | From round two, worm waves alternate with the Loom. Shoot worms for pickups. When the Loom pulls the grid tight, fly between the diamonds or shoot one to open its side. |
| [Dodging](Docs/DODGING.md) | The volley guard skips a burst if it would close the last straight escape route it can predict. |
| [Upgrades](Docs/DESIGN.md#pickups-and-weapon-levels) | Collect health, upgrade the gun through five levels and stack up to four [shield levels](Docs/DESIGN.md#shield). |
| Progression | CONTINUE after a victory keeps your score, lives and weapon. The next level raises the targets. |
| [Scores](Docs/SCOREBOARD.md) | The local board shows the top five. Select MORE to see up to 20 runs with dates, kills and times. |
| [Language](Docs/LOCALIZATION.md) | Choose from 19 locales in Options or let the game follow your device. |

## Controls

| Input | Action |
|---|---|
| Drag (mouse or touch) | move; fires while held |
| WASD / arrows | move |
| Space / Z | fire |
| Shift / X | focus (slow, precise) |
| Enter | play again after defeat or continue after victory |
| Esc | pause / options |
| M | mute |

**[Boss practice](Docs/BOSSES.md)** in this source build: press **G** on the start screen to attack a defended core or **Shift+G** to dismantle every part. Watch the grid tighten before a strike. Shoot the arm's colored base to stop it. Practice leaves saved scores and progression unchanged.

**Cheat menu**, in the Editor and builds with checks only: put three fingers down, or press the backquote key. The game stands still while it is open. A run with a cheat never reaches the high scores or the leaderboards.

## Run and test

1. Open the `Bach-ata` project in **Unity 6000.6.3f1** ([version file](ProjectSettings/ProjectVersion.txt)).
2. Open `Assets/Scenes/Game.unity`, press Play, then select **START**. The loader streams the `Gameplay` subscene and loads the HUD through Addressables.
3. Run **EditMode** and **PlayMode** in Test Runner. PlayMode covers startup, pause and quit, language switching, and expanding the scoreboard.

With the editor closed, run `unity test . --mode EditMode` and `unity test . --mode PlayMode`.
To enable the repository's commit and push checks, run `git config core.hooksPath Tools`.

## Build

With the project open, run `unity status` and switch to the target in **File → Build Profiles**.
The [build commands](Assets/Source/Editor/Setup/BuildSetup.cs) require the matching active target
so Unity packs the HUD for the right platform. Wait for each build with `unity job wait <id>`.

| Target | Command | Output |
|---|---|---|
| WebGL | `unity command bachata_build_webgl --detach` | `Builds/WebGL/` |
| Windows x64 | `unity command bachata_build_windows --detach` | `Builds/Windows/Bach-ata.exe` |
| Android 8+ ARM64 | `unity command bachata_build_android --detach` | `Builds/Android/Bach-ata.apk` |

**Existing players:** Baiyuandian’s Bach-ata starts with fresh Windows preferences and installs as
a separate Android app (`com.baiyuandian.bachata`). Earlier scores and settings stay with the old game.
Publishing a [WebGL build](Docs/DESIGN.md#hosting) is a separate step.

## Where to look

| Folder | What |
|---|---|
| `Assets/Source/Runtime` | `BachAta.Runtime`: ECS simulation, [instanced rendering](Docs/DESIGN.md#rendering), HUD and game flow |
| `Assets/Source/Editor/Setup` | `BachAta.Editor`: project settings, UI tools and builds |
| `Assets/Settings/Levels` | `Level01.asset`: starting lives, [win conditions](Docs/DESIGN.md#win-conditions-editor-configurable) and target growth |
| `Assets/Tests` | EditMode (isolated ECS worlds, pure helpers) and PlayMode |
| `Docs` | [Design](Docs/DESIGN.md), [benchmarks](Docs/PERFORMANCE.md), [AI usage](Docs/AI_USAGE.md) |
| `Tools` | checks, test runners, [bot runs](Docs/BOTS.md), [font generation](Tools/fonts/README.md) and web publishing |

## License

Code: [MIT](LICENSE). Fonts: Orbitron, Lunar Display, Liberation Sans and the
[script fonts](Assets/Art/Fonts/Scripts) use the SIL Open Font License 1.1.
See the [font guide](Tools/fonts/README.md) and [Liberation Sans license](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt). Country flags:
flag-icons, MIT (`Assets/Art/UI/Flags/LICENSE-flag-icons.txt`). The Play Games plugin for Unity
(the package `com.google.play.games`, from `jose-villegas/unity-shared`): Google, Apache 2.0, as each of its
files states; its post-build hook is changed to log a warning in place of its dialog.
