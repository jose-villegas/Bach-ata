#if UNITY_ENABLE_CHECKS
using System;
using System.Linq;
using BachAta.Bosses;
using BachAta.Bots;
using BachAta.Combat;
using BachAta.Input;
using BachAta.Presentation.Diagnostics;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Localization;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using Shared.Cheats;
using Shared.Localization;
using Unity.Entities;
using UnityEngine;

namespace BachAta.Cheats
{
    /// <summary>
    /// The cheat menu, in the Editor and builds with checks: three fingers down or backquote. The start menu and a run
    /// each bring their own cheats. The game stands still while it is open. Nothing here is saved except scores set
    /// aside (<see cref="RecordShelf"/>).
    /// </summary>
    internal sealed class GameCheats : MonoBehaviour
    {
        private const int Normal = 2;
        private const int ScoreStep = 1000;
        private const int MostRounds = 999;
        private const string BotTag = "menu";

        private static readonly float[] Paces = { 0f, 0.25f, 1f, 2f, 4f };
        private static readonly string[] PaceNames = { "Stop", "1/4", "1x", "2x", "4x" };
        private static readonly string[] Bots = { "Off", BotSkill.Average.Name, BotSkill.Expert.Name };

        private readonly RecordShelf shelf = new(HighScores.PlayerPrefsKey);
        private RunCheats run;
        private EntityQuery bullets;
        private EntityQuery enemies;
        private World world;
        private HudPresenter hud;
        private HudView view;
        private DiagnosticsOverlay diagnostics;
        private BotDirector bot;
        private IDisposable screen;
        private string shown;
        private int pace = Normal;
        private int level = 1;
        private int round = 1;

        internal CheatMenu Menu { get; private set; }

        internal RunCheats Run => run;

        private void Update()
        {
            if (hud == null)
            {
                return;
            }

            run.Tick(pace != Normal || BotDirector.IsPlaying);
            ShowScreen();
        }

        private void OnDestroy()
        {
            Menu?.Dispose();
            Menu = null;
            InputHold.Active = false;
            Time.timeScale = 1f;
            run?.Dispose();
            if (bot != null)
            {
                Destroy(bot.gameObject);
            }

            if (world != null && world.IsCreated)
            {
                bullets.Dispose();
                enemies.Dispose();
            }
        }

        /// <summary>Puts the menu over the game; its cheats come with the HUD (<see cref="Attach"/>).</summary>
        internal static GameCheats Mount(GameObject host, CheatSkin skin)
        {
            var cheats = host.AddComponent<GameCheats>();
            cheats.Menu = CheatMenu.Create(skin);
            cheats.Menu.Opened += cheats.Hold;
            cheats.Menu.Closed += cheats.Release;
            return cheats;
        }

        internal void Attach(GameObject hudObject)
        {
            world = World.DefaultGameObjectInjectionWorld;
            run = new RunCheats(world);
            bullets = world.EntityManager.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new[] { ComponentType.ReadOnly<EnemyBulletTag>(), ComponentType.ReadOnly<PlayerBulletTag>() },
            });
            enemies = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<EnemyTag>());
            hud = hudObject.GetComponent<HudPresenter>();
            view = hudObject.GetComponent<HudView>();
            diagnostics = hudObject.GetComponentInChildren<DiagnosticsOverlay>(true);
            Menu.Register(Everywhere());
        }

        private MenuEntry[] Everywhere()
        {
            return new MenuEntry[]
            {
                new CheatRow("game.pace", "Game", "Speed", "time").Choice("Speed", PaceNames, () => pace, SetPace),
                new CheatRow("game.bot", "Game", "Bot plays", "bot").Choice("Bot plays", Bots, BotShown, SetBot),
                new CheatRow("game.language", "Game", "Language", "text").Dropdown("Language", Languages(), LanguageShown, UseLanguage),
                new CheatRow("game.records", "Game", "High scores", "scores")
                    .Label(() => shelf.Aside ? "Yours are set aside" : "Yours are on the board")
                    .Inline(line => line.Button("Set aside", SetAside).Button("Put back", PutBack)),
                new CheatRow("game.load", "Load", "Bullet load", "load")
                    .Label(() => "×" + new Stress { Level = run.Load }.Multiplier + (run.Load > 0 ? " bullets, no damage" : ", off"))
                    .Stepper("Level", () => run.Load, SetLoad, 0, Stress.MaxLevel)
                    .Button("Benchmark", Benchmark),
                Diagnostic.Reading("run.counts", "Run", "Run counts", () => run.Ranked ? "yes" : "no"),
                Diagnostic.Reading("run.bullets", "Run", "Bullets", text => text.Append(bullets.CalculateEntityCountWithoutFiltering())),
                Diagnostic.Reading("run.enemies", "Run", "Enemies", text => text.Append(enemies.CalculateEntityCountWithoutFiltering())),
            };
        }

        private MenuEntry[] StartScreen()
        {
            return new MenuEntry[]
            {
                new CheatRow("start.level", "New run", "Start at level", "level")
                    .Stepper("Level", () => level, value => level = value, 1, MostRounds)
                    .Button("Start", StartAtLevel),
                new CheatRow("start.boss", "New run", "Boss practice", "boss")
                    .Buttons(new[] { "Core", "Dismantle" }, goal => Begin(goal == 0 ? BossGoal.Core : BossGoal.Dismantle)),
            };
        }

        private MenuEntry[] RunScreen()
        {
            round = run.Round;
            return new MenuEntry[]
            {
                new CheatRow("run.safe", "Ship", "No damage", "ship").Switch(() => run.Safe, on => run.Safe = on),
                new CheatRow("run.lives", "Ship", "Lives", "ship").Stepper("Lives", () => run.Lives, value => run.Lives = value, 1, run.MaxLives),
                new CheatRow("run.gun", "Ship", "Gun level", "ship").Stepper("Gun level", () => run.Gun, value => run.Gun = value, 1, run.GunLevels),
                new CheatRow("run.shield", "Ship", "Shield level", "ship").Stepper("Shield level", () => run.Shield, value => run.Shield = value, 0, run.ShieldLevels),
                new CheatRow("run.round", "Progress", "Go to round", "level", "boss")
                    .Stepper("Round", () => round, value => round = value, 1, MostRounds)
                    .Inline(line => line.Button("Go", () => run.GoToRound(round)).Button("Next boss", run.GoToBoss)),
                new CheatRow("run.clear", "Progress", "Clear the field").Button(run.ClearField),
                new CheatRow("run.score", "Progress", "Score", "scores")
                    .Stepper("Score", () => run.Score, value => run.Score = value, 0, int.MaxValue)
                    .Button("+" + ScoreStep, () => run.Score += ScoreStep),
                new CheatRow("run.end", "Progress", "End the run", "level").Buttons(new[] { "Win", "Lose" }, end => run.Finish(end == 0)),
            };
        }

        // The result screens have no cheats of their own.
        private void ShowScreen()
        {
            var name = run.Playing ? "Run" : view.Starting ? "Start" : null;
            if (name == shown)
            {
                return;
            }

            shown = name;
            screen?.Dispose();
            screen = name == null ? null : Menu.Enter(name, name == "Run" ? RunScreen() : StartScreen());
        }

        private void Hold()
        {
            InputHold.Active = true;
            Time.timeScale = 0f;
        }

        private void Release()
        {
            InputHold.Active = false;
            Time.timeScale = Paces[pace];
        }

        private void SetPace(int choice)
        {
            pace = choice;
            if (!InputHold.Active)
            {
                Time.timeScale = Paces[pace];
            }
        }

        private void StartAtLevel()
        {
            hud.NextLevel = level;
            Begin(BossGoal.None);
        }

        private void Begin(BossGoal goal)
        {
            if (view.StartRun(goal))
            {
                Menu.Close();
            }
            else
            {
                hud.NextLevel = null;
            }
        }

        private static int BotShown()
        {
            return BotDirector.IsPlaying ? Mathf.Max(0, Array.IndexOf(Bots, BotDirector.Playing.Name)) : 0;
        }

        private void SetBot(int choice)
        {
            if (bot != null)
            {
                // At once: the next one says it is playing before a delayed one would say it stopped.
                DestroyImmediate(bot.gameObject);
                bot = null;
            }

            if (choice > 0 && !BotDirector.IsPlaying && BotLaunch.TryParse($"skill={Bots[choice]} tag={BotTag}", out var launch))
            {
                bot = BotDirector.Install(launch);
            }
        }

        private static string[] Languages()
        {
            return GameLanguage.Selection.Languages.Select(language => language.Code).Prepend("Player's").ToArray();
        }

        private static int LanguageShown()
        {
            var selection = GameLanguage.Selection;
            var now = ((Localizer)GameLanguage.Current).Language;
            return now == (selection.Choice ?? selection.Detected) ? 0 : selection.Languages.ToList().IndexOf(now) + 1;
        }

        // Past the player's choice, which writes itself down.
        private static void UseLanguage(int choice)
        {
            var selection = GameLanguage.Selection;
            ((Localizer)GameLanguage.Current).Use(choice == 0 ? selection.Choice ?? selection.Detected : selection.Languages[choice - 1]);
        }

        private void SetAside()
        {
            if (shelf.Aside)
            {
                return;
            }

            // Its entry goes with the old board, so a run that went on would come back with a second one.
            run.Discount();
            shelf.SetAside();
            hud.ReloadScores();
        }

        private void PutBack()
        {
            shelf.PutBack();
            hud.ReloadScores();
        }

        private void SetLoad(int load)
        {
            // The benchmark owns the load while it runs.
            if (!diagnostics.Benchmarking)
            {
                run.Load = load;
            }
        }

        // It restarts the round for every level, so it needs one to be playing, at normal speed.
        private void Benchmark()
        {
            if (!run.Playing)
            {
                return;
            }

            SetPace(Normal);
            Menu.Close();
            _ = diagnostics.RunBenchmark(classic: false, quitWhenDone: false);
        }
    }
}
#endif
