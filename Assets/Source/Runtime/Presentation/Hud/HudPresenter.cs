using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Player;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Localization;
using BachAta.Presentation.Scores;
using BachAta.Presentation.Vibration;
using BachAta.Rules;
using BachAta.Simulation;
using Shared.Leaderboards;
using Shared.Localization;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BachAta.Presentation.Hud
{
    /// <summary>
    /// The bridge from the simulation into <see cref="HudModel"/> and <see cref="HudView"/> (the popups and
    /// the sound cues read the same state independently, for their own jobs). Reads the GameState, player Health and
    /// win-condition singletons once per frame into <see cref="HudModel"/>, which
    /// <see cref="HudView"/> renders, and records each finished round in <see cref="HighScores"/> and sends it to
    /// the online leaderboard (<see cref="LeaderboardSubmitter"/>), whose boards the scoreboard's tabs show
    /// (<see cref="Scoreboard"/>).
    /// Its writes into the simulation are a request entity from the view's button (or Enter):
    /// <see cref="ContinueRequest"/> after a victory, <see cref="RestartRequest"/> after a game over,
    /// and the <see cref="GamePause"/> singleton while the options pop-up is open mid-round (the cog,
    /// or Escape). QUIT TO MENU leaves the run unrecorded, still paused under the start menu, whose
    /// START begins a new run.
    /// </summary>
    [RequireComponent(typeof(HudView))]
    public class HudPresenter : MonoBehaviour
    {
        [SerializeField] private float lowHealthFraction = 0.34f;
        [SerializeField] private LeaderboardSettings leaderboardSettings;
        [SerializeField] private LanguageMenuView languageView;

        private HudModel model;
        private ObjectiveFormatter objectives;
        private HudView view;
        private SoundCues sounds;
        private HapticCues haptics;
        private HighScores highScores;
        private LeaderboardSubmitter submitter;
        private Scoreboard scoreboard;
        private LanguageMenu languageMenu;
        private InputAction submit;
        private InputAction practiceKey;
        private InputAction pauseKey;
        private Unity.Mathematics.Random runSeeds;
        private bool quitting;
        private int startingLives;
        private HighScoreEntry runEntry;
        private bool runRecorded;
        private bool runWon;
        private GamePhase lastPhase = GamePhase.Ready;
        private World world;
        private EntityQuery gameStateQuery;
        private EntityQuery playerQuery;
        private EntityQuery rulesQuery;

        // The HUD is instantiated by the loader after the world exists, and destroyed with the scene.
        private void Awake()
        {
            runSeeds = new Unity.Mathematics.Random((uint)Random.Range(1, int.MaxValue));
            var localizer = GameLanguage.Current;
            model = new HudModel(localizer) { LowHealthFraction = lowHealthFraction };
            objectives = new ObjectiveFormatter(localizer);
            view = GetComponent<HudView>();
            sounds = GetComponent<SoundCues>();
            haptics = GetComponent<HapticCues>();
            view.Bind(model, localizer);
            view.ShowVibration(haptics.Supported, haptics.Intensity);
            highScores = new HighScores(HighScores.PlayerPrefsKey);
            model.SetHighScores(highScores.Entries, HighScores.NotRanked);
            Leaderboards(localizer);
            if (GameLanguage.Selection != null)
            {
                languageView.Bind(localizer, GameLanguage.Fonts);
                languageMenu = new LanguageMenu(GameLanguage.Selection, languageView);
            }

            world = World.DefaultGameObjectInjectionWorld;
            var entityManager = world.EntityManager;
            gameStateQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>(), ComponentType.ReadOnly<Health>());
            rulesQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<WinRules>(), ComponentType.ReadOnly<WinConditionElement>());
        }

        private void OnEnable()
        {
            view.PlayAgainClicked += RequestRestart;
            view.MusicVolumeChanged += SetMusicVolume;
            view.EffectsVolumeChanged += SetEffectsVolume;
            view.VibrationChanged += SetVibration;
            view.OptionsClicked += OpenOptions;
            view.OptionsClosed += OnOptionsClosed;
            view.QuitClicked += QuitToMenu;
            view.Tapped += sounds.PlayTap;
            view.Tapped += haptics.PlayTap;
            languageView.Tapped += sounds.PlayTap;
            languageView.Tapped += haptics.PlayTap;

            pauseKey = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            pauseKey.performed += OnPauseKey;
            pauseKey.Enable();

            submit = new InputAction("Submit", InputActionType.Button);
            submit.AddBinding("<Keyboard>/enter");
            submit.AddBinding("<Keyboard>/numpadEnter");
            submit.performed += OnSubmit;
            submit.Enable();
            practiceKey = new InputAction("Boss practice", InputActionType.Button, "<Keyboard>/g");
            practiceKey.performed += OnPractice;
            practiceKey.Enable();
        }

        private void LateUpdate()
        {
            if (!gameStateQuery.TryGetSingleton(out GameState gameState) || !playerQuery.TryGetSingleton(out Health health))
            {
                return;
            }

            // A score kept while the player was signed in but offline goes as the next run starts, not after it.
            if (lastPhase.BeginsARun(gameState.Phase))
            {
                submitter?.SendKept();
            }

            lastPhase = gameState.Phase;
            if (startingLives == 0)
            {
                startingLives = gameState.Lives;
                view.SetStartingLives(startingLives);
            }

            if (model.Apply(new HudSnapshot(gameState, health.Value, health.Max, ReadObjective(gameState))))
            {
                RecordRound(gameState);
            }
        }

        private void OnDisable()
        {
            view.PlayAgainClicked -= RequestRestart;
            view.MusicVolumeChanged -= SetMusicVolume;
            view.EffectsVolumeChanged -= SetEffectsVolume;
            view.VibrationChanged -= SetVibration;
            view.OptionsClicked -= OpenOptions;
            view.OptionsClosed -= OnOptionsClosed;
            view.QuitClicked -= QuitToMenu;
            view.Tapped -= sounds.PlayTap;
            view.Tapped -= haptics.PlayTap;
            languageView.Tapped -= sounds.PlayTap;
            languageView.Tapped -= haptics.PlayTap;
            view.StartClicked -= StartAfterQuit;
            pauseKey.performed -= OnPauseKey;
            pauseKey.Dispose();
            submit.performed -= OnSubmit;
            submit.Dispose();
            practiceKey.performed -= OnPractice;
            practiceKey.Dispose();
        }

        private void OnDestroy()
        {
            scoreboard?.Dispose();
            languageMenu?.Dispose();
            submitter?.Dispose();
            model?.Dispose();
            if (world.IsCreated)
            {
                gameStateQuery.Dispose();
                playerQuery.Dispose();
                rulesQuery.Dispose();
            }
        }

        internal RestartRequest NewRun(BossGoal practice)
        {
            return new RestartRequest
            {
                Wins = highScores.Wins,
                Practice = practice,
                // NextUInt excludes uint.MaxValue, so shifting by one reserves zero.
                Seed = practice == BossGoal.None ? new RunSeed(runSeeds.NextUInt() + 1u) : default,
            };
        }

        // One board entry per run: a run that continued past a victory replaces its earlier one.
        // Practice and bots leave both the local board and online leaderboards alone.
        private void RecordRound(in GameState gameState)
        {
            if (Bots.BotDirector.IsPlaying || gameState.Practice != BossGoal.None)
            {
                return;
            }

            if (gameState.Phase == GamePhase.Victory)
            {
                highScores.AddWin();
                runWon = true;
            }

            var date = System.DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var entry = new HighScoreEntry(gameState.Score, gameState.RoundsCleared, runWon, gameState.Kills, (int)gameState.ElapsedSeconds, date);
            var rank = runRecorded ? highScores.Replace(runEntry, entry) : highScores.Record(entry);
            runEntry = entry;
            runRecorded = rank != HighScores.NotRanked;
            model.SetHighScores(highScores.Entries, rank);
            submitter.Submit(gameState.Score);
        }

        private void Leaderboards(ILocalizer localizer)
        {
            var targets = LeaderboardTargets.For(leaderboardSettings, LeaderboardSetup.Board, DeviceCountry.Code());
            var service = PlayGamesLeaderboards.CreateOr(LeaderboardSetup.StandIn(), leaderboardSettings, targets, !Bots.BotDirector.IsPlaying);
            submitter = new LeaderboardSubmitter(service, new PlayerPrefsUnsentScoreStore(LeaderboardSetup.UnsentKey), targets);
            scoreboard = new Scoreboard(localizer, view, service, targets, submitter);
        }

        private string ReadObjective(in GameState gameState)
        {
            if (!rulesQuery.TryGetSingletonEntity<WinRules>(out var rulesEntity))
            {
                return string.Empty;
            }

            var entityManager = world.EntityManager;
            return objectives.Format(
                entityManager.GetComponentData<WinRules>(rulesEntity).Mode,
                entityManager.GetBuffer<WinConditionElement>(rulesEntity, true),
                gameState);
        }

        private void SetMusicVolume(float volume)
        {
            sounds.MusicVolume = volume;
            sounds.PreviewMusic();
        }

        private void SetEffectsVolume(float volume)
        {
            sounds.EffectsVolume = volume;
            sounds.PreviewEffects();
        }

        private void SetVibration(float intensity)
        {
            haptics.Intensity = intensity;
            haptics.Preview();
        }

        private void OnPauseKey(InputAction.CallbackContext context)
        {
            if (view.OptionsShown)
            {
                view.CloseOptions();
            }
            else
            {
                OpenOptions();
            }
        }

        // Only a round in play pauses; on the menus the pop-up is just the volumes. The phase is read
        // live, not from the model, which catches up in LateUpdate: a press in a round's first frame
        // must still pause.
        private void OpenOptions()
        {
            var pausing = !quitting && gameStateQuery.TryGetSingleton(out GameState gameState) && gameState.IsPlaying;
            languageMenu?.Open();
            sounds.LoadMusic();
            view.OpenOptions(pausing);
            if (pausing)
            {
                SetPaused(true);
            }
        }

        private void OnOptionsClosed()
        {
            languageMenu?.Close();
            if (!quitting)
            {
                SetPaused(false);
            }
        }

        // The run is left unrecorded and the game goes back to its intro behind the menu (QuitSystem).
        private void QuitToMenu()
        {
            quitting = true;
            view.StartClicked += StartAfterQuit;
            view.ShowStart(sounds.MusicVolume, sounds.EffectsVolume);
            if (world.IsCreated)
            {
                world.EntityManager.CreateEntity(typeof(QuitRequest));
            }

            SetPaused(false);
        }

        private void StartAfterQuit(BossGoal practice)
        {
            view.StartClicked -= StartAfterQuit;
            quitting = false;
            view.HideStart();
            SetPaused(false);
            if (world.IsCreated)
            {
                world.EntityManager.AddComponentData(world.EntityManager.CreateEntity(), NewRun(practice));
            }

            runRecorded = false;
            runWon = false;
        }

        private void SetPaused(bool paused)
        {
            if (!world.IsCreated)
            {
                return;
            }

            var entityManager = world.EntityManager;
            using var pauses = entityManager.CreateEntityQuery(ComponentType.ReadOnly<GamePause>());
            if (paused && pauses.IsEmptyIgnoreFilter)
            {
                entityManager.CreateEntity(typeof(GamePause));
            }
            else if (!paused)
            {
                entityManager.DestroyEntity(pauses);
            }
        }

        private void OnPractice(InputAction.CallbackContext context)
        {
            view.StartPractice(((Keyboard)context.control.device).shiftKey.isPressed);
        }

        private void OnSubmit(InputAction.CallbackContext context)
        {
            if (!view.OptionsOpen)
            {
                RequestRestart();
            }
        }

        // The UI never edits entities directly: it posts a request that RestartSystem consumes.
        private void RequestRestart()
        {
            if (!world.IsCreated || !model.Phase.IsRoundOver())
            {
                return;
            }

            var entityManager = world.EntityManager;
            if (model.Phase == GamePhase.Victory)
            {
                using var continuing = entityManager.CreateEntityQuery(ComponentType.ReadOnly<ContinueRequest>());
                if (continuing.IsEmptyIgnoreFilter)
                {
                    entityManager.CreateEntity(typeof(ContinueRequest));
                }

                return;
            }

            using var pending = entityManager.CreateEntityQuery(ComponentType.ReadOnly<RestartRequest>());
            if (pending.IsEmptyIgnoreFilter)
            {
                var practice = gameStateQuery.GetSingleton<GameState>().Practice;
                entityManager.AddComponentData(entityManager.CreateEntity(), NewRun(practice));
                runRecorded = false;
                runWon = false;
            }
        }
    }
}
