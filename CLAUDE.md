# Bach-ata — Claude Code Guide

Bullet hell (1942-style vertical shooter) on **Unity 6.6 ECS + Jobs + Burst**.
Design: `Docs/DESIGN.md`.

## Pull requests and review

- For each new change request, work on a feature branch and open a PR against `main`. Never push directly to `main`.
- Review the PR, address findings, rerun affected checks and review the updated diff. Repeat until the latest revision has been reviewed, all blocking feedback is resolved and required checks pass.
- A request to push publishes the branch and PR. Keep merging separate until authorized.

## Layers

| Layer | Tech | Rule |
|-------|------|------|
| Simulation | Entities, Jobs, Burst | everything numerous and per-frame; no UI or MonoBehaviour references |
| Presentation | own instanced renderer, URP Forward | unlit instanced quads; no `SpriteRenderer`, no 2D Renderer |
| Flow / UI | MonoBehaviour, uGUI + TextMeshPro | one-instance, event-driven; reads `GameState`, writes request entities (`RestartRequest`) |

## ECS rules
- Components: small unmanaged structs. Tags / `IEnableableComponent` over add/remove on hot paths.
- Systems: `ISystem` + `[BurstCompile]`; `IJobEntity` + `ScheduleParallel` for hot loops.
- Structural changes only through an `EntityCommandBuffer`. No `.Complete()` without a reason.
- Tuning lives in authoring assets, baked to components, singletons or `BlobAsset`s — never hardcoded.
- Dispose every `Allocator.Persistent`; use `WorldUpdateAllocator` / `Temp` for per-frame data.

## Code style
- Allman braces, braces always. Why-comments only; no banners; XML docs only on non-obvious API.
- Field order: `const` → `static readonly` → `[SerializeField]` → `readonly` → mutable → properties.
- Methods: constructors → Unity lifecycle → interface impls → public → internal/protected → private.
- `private` by default, `internal` over `public`. Namespaces mirror folders (`BachAta.<Folder>`).
- Async: `Awaitable` / `async`, no coroutines.
- Scenes, prefabs, UI and Addressables groups are ordinary assets. Structural changes go through the editor (Pipeline commands); small value changes may edit the prefab/scene YAML directly, keeping fileIDs and GUIDs intact, then reimport.

## Quality gates (`git config core.hooksPath Tools`)

| Gate | When | Blocks on |
|---|---|---|
| `Tools/style_audit.py` | pre-commit, staged `Assets/Source/**/*.cs` | braces, member/method ordering, namespace, **cognitive complexity > 15** |
| `Tools/test_style_audit.py` | pre-commit, when the auditor changes | its fixture tests |
| `Tools/validate-mermaid.mjs` | pre-commit, staged `.md` with diagrams | any diagram that fails to parse |
| EditMode suite | pre-push, always | any failing test (in the open editor, or batch when closed) |
| PlayMode boot test | pre-push, when the branch touches loader, phases, scenes, UI, Addressables or setup | the game failing to boot into Playing |

Over the complexity limit? Split the method into named steps — don't `--no-verify`.

## Docs style
**Visual first** (Mermaid, tables), then **as short as possible**. No walls of text.
Load the `mermaid` skill before any diagram; `node Tools/validate-mermaid.mjs` must pass.

## Drive Unity — official `unity` CLI + Pipeline package
Use the `unity-cli` skill (Unity plugin, project-local). `unity status` first.

| Editor open (Pipeline, ~0.5 s, no relaunch) | Editor closed (batch) |
|---|---|
| `Tools/recompile.sh` (recompile + structured errors; exit 0/1/2) | `unity run` |
| `Tools/run-tests.sh editmode\|playmode` (exit 0/1/2) | `unity test --mode EditMode\|PlayMode` (exit 8 = failures, 6 = no verdict) |
| `unity command bachata_project_setup` | `unity run --command bachata_project_setup` |
| `unity command bachata_build_webgl --detach` + `unity job wait <id>` | — (batch can't open the project while the editor has it) |
| `unity command bachata_build_windows --detach` (target Windows first) | — |
| `unity command bachata_build_android --detach` (target Android first) | — |
| `--checks true` on any of the three builds: with checks and the cheat menu, into its own `-checks` place; on Android an app of its own, beside the game. Without it the build is Release and fails if it holds any of the menu | — |
| `unity command bachata_build_studio_intro` | rebuilds the studio logo into Game.unity |
| `Tools/benchmark-windows.sh`: ECS vs classic GameObjects, 2 runs of the Windows build, one merged table (`--merge` re-merges) | same |
| `Tools/publish-webgl.sh` (build → public Pages repo) | same |
| `unity command capture_game_view` / `editor_play` | — |

Gotchas (all hit in practice):
- Play mode freezes while the editor is unfocused: `eval 'UnityEngine.Application.runInBackground = true;'` (runtime only; the shipped setting stays off). That eval can time out during play-mode entry; re-send it until `Time.frameCount` advances. A "stuck" load at frame 2 is this, not the loader.
- In `eval`, count entities via `GetAllEntities` + `HasComponent`; ad-hoc `CreateEntityQuery` counts returned 0.
- `capture_game_view` stretches to the requested size — read `Screen.width/height` and capture at that aspect (play mode is portrait).
- `eval` quirks: no extension methods (call `UQueryExtensions.Q(...)` statically); use `World.CreateSystem(typeof(T))` for ISystems.
- Trust only `Tools/recompile.sh` for compile state: it waits for the compile **and** the domain reload, so tests never run stale code.
- An `EnabledRefRW<T>` job parameter matches only **enabled** T — add `[WithPresent(typeof(T))]`.
- Switching git branches with a tracked scene open raises a modal "modified externally" dialog that blocks every Pipeline call — open an empty scene first.
- Never edit a shell script while it runs: bash reads it incrementally and executes the mix.
- PlayMode `run_tests` must be `--async_tests true` + `test_status` polling (play-mode entry reloads the domain and drops a sync request → 0 tests), filtered by test name, not assembly. `Tools/run-tests.sh playmode` does this.
- Play-testing high scores writes the real PlayerPrefs board: back up the `HighScores` key first and restore it after.
- `capture_game_view --save_path` is relative to `Assets/`; move the file out and delete the stray `.meta`.
- WebGL build: the active target must already be WebGL; Addressables packs bundles for the active target, so a Windows editor ships Windows bundles (no HUD). `bachata_build_webgl` refuses otherwise.
- Addressables' first content build pops a modal dialog that freezes CLI builds; `AddressablesSetup.SkipFirstBuildDialog` pre-answers it.
- Never enable `InputAction`s in a system's `OnCreate`: in players the world is created before the Input System's BeforeSceneLoad reset, which silently drops them (editor unaffected). Enable in `OnStartRunning`.
- Every WebGL build re-saves the URP assets and `DefaultVolumeProfile` with no real change: revert them before committing.
- `await Awaitable.NextFrameAsync(token)` allocates a cancellation registration on every call: in per-frame loops await without a token and check `IsCancellationRequested`.
- GC attribution: record with `ProfilerDriver`, then walk `GetHierarchyFrameDataView` for `GC.Alloc` items and their marker paths (a parent lookup does not exist; carry the path down the walk).
- Mutation-testing an **untracked** file: back it up first; `git checkout` cannot restore it.
- Addressables: the HUD is `UI/Hud` in the `UI` group (LZ4, built with the player). No `WaitForCompletion` (throws on WebGL).

Our editor commands are `[CliCommand]` methods in `Assets/Source/Editor/Setup/`: project settings
(`bachata_project_setup`) and builds. Change `ProjectSettings/*.asset` through `ProjectSetup`, not by hand.

## Agents (`.claude/agents/`)
architect (design) · researcher (verify APIs, prior art) · test-everything (tests) ·
reviewer (post-change) · optimizer (perf) · scribe (docs).

## AI usage log (`Docs/AI_USAGE.md`)
One-liner entries. The user decides what is logged — only add when asked.
Commit log edits with the related work, or alone as "Update AI usage doc".
