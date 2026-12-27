using System;
using BachAta.Bosses;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Hud;
using BachAta.Presentation.Localization;
using BachAta.Presentation.Scores;
using BachAta.Simulation;
using Shared.Localization;
using Unity.Entities;
using Unity.Scenes;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace BachAta.Presentation.Loading
{
    /// <summary>
    /// Boots the game asynchronously: instantiates the HUD through Addressables while the gameplay
    /// subscene streams in, waits for the HUD's sound clips to finish loading, reports all of it on
    /// the loading screen, shows the start menu until the player presses START, then starts the
    /// round. The
    /// subscene bakes <see cref="GamePhase.Ready"/>, so nothing simulates until this posts the
    /// first <see cref="RestartRequest"/>, its only write into the simulation.
    /// </summary>
    public class GameLoader : MonoBehaviour
    {
        [SerializeField] private SubScene gameplay;
        [SerializeField] private AssetReferenceGameObject hud;
        [SerializeField] private LoadingScreen loadingScreen;
        [SerializeField, Range(0f, 1f)] private float hudShareOfProgress = 0.4f;

        [Tooltip("Keeps the screen up long enough to read instead of flashing on fast loads.")]
        [SerializeField] private float minimumDisplaySeconds = 0.6f;

        [Tooltip("The string tables and script fonts, set up before the loading screen writes a word.")]
        [SerializeField] private LocalizationSettings localization;

#if UNITY_ENABLE_CHECKS
        // Only here, and only with checks, so a Release build finds no way to the menu's assets.
        [SerializeField] private Shared.Cheats.CheatSkin cheatSkin;
        private Cheats.GameCheats cheats;
#endif

        private AsyncOperationHandle<GameObject> hudHandle;
        private SoundCues sounds;
        private World world;
        private Entity sceneEntity;
        private EntityQuery gameStateQuery;
        private float progress;

        private void Awake()
        {
            GameLanguage.Install(localization);
#if UNITY_ENABLE_CHECKS
            cheats = cheatSkin != null ? Cheats.GameCheats.Mount(gameObject, cheatSkin) : null;
#endif
        }

        private async Awaitable Start()
        {
            var shownAt = Time.unscaledTime;
            loadingScreen.Show();
            WebAudio.Install();

            try
            {
                BeginLoads();
                while (!Poll())
                {
                    loadingScreen.SetProgress(progress);
                    await Awaitable.NextFrameAsync(destroyCancellationToken);
                }

#if UNITY_ENABLE_CHECKS
                cheats?.Attach(hudHandle.Result);
#endif
                loadingScreen.SetProgress(1f);
                await Awaitable.WaitForSecondsAsync(Mathf.Max(0f, minimumDisplaySeconds - (Time.unscaledTime - shownAt)), destroyCancellationToken);
                var request = await WaitForStart();
                await StartGame(request);
                loadingScreen.Hide();
            }
            catch (OperationCanceledException)
            {
                // The loader was destroyed mid-load (scene change, play mode exit); OnDestroy cleans up.
            }
            catch (Exception exception)
            {
                // Load failures and anything unexpected end on the error screen, never a frozen bar.
                Debug.LogError("[GameLoader] " + exception.Message);
                ReleaseHud();
                loadingScreen.ShowError(exception.Message);
            }
        }

        private void OnDestroy()
        {
            ReleaseHud();

            // Queries belong to their world; only dispose while it still exists.
            if (world != null && world.IsCreated)
            {
                gameStateQuery.Dispose();
            }

            GameLanguage.Uninstall();
        }

        // Entities reports subscene streaming only as a state, so the bar moves in coarse stages.
        private static float SceneStage(SceneSystem.SceneStreamingState state)
        {
            switch (state)
            {
                case SceneSystem.SceneStreamingState.LoadedSectionEntities:
                    return 0.25f;
                case SceneSystem.SceneStreamingState.Loading:
                    return 0.5f;
                case SceneSystem.SceneStreamingState.LoadedSuccessfully:
                    return 1f;
                case SceneSystem.SceneStreamingState.FailedLoadingSceneHeader:
                case SceneSystem.SceneStreamingState.LoadedWithSectionErrors:
                    throw new InvalidOperationException("gameplay subscene failed to stream: " + state);
                default:
                    return 0f;
            }
        }

        private void BeginLoads()
        {
            world = World.DefaultGameObjectInjectionWorld;
            gameStateQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            hudHandle = hud.InstantiateAsync();

            // SubScene (auto-load off) already registered the scene and loaded its header in
            // OnEnable; streaming its sections in is what makes this load asynchronous.
            sceneEntity = SceneSystem.GetSceneEntity(world.Unmanaged, gameplay.SceneGUID);
            if (sceneEntity == Entity.Null)
            {
                throw new InvalidOperationException("gameplay subscene is not registered");
            }

            SceneSystem.LoadSceneAsync(world.Unmanaged, sceneEntity);
        }

        // Updates the progress (never backwards) and returns true once every load is done.
        private bool Poll()
        {
            if (hudHandle.Status == AsyncOperationStatus.Failed)
            {
                throw new InvalidOperationException(hudHandle.OperationException?.Message ?? "HUD failed to load");
            }

            var scene = SceneStage(SceneSystem.GetSceneStreamingState(world.Unmanaged, sceneEntity));
            var audio = hudHandle.IsDone ? AudioStage() : 0f;
            var hudStage = 0.5f * (hudHandle.PercentComplete + audio);
            progress = Mathf.Max(progress, hudShareOfProgress * hudStage + (1f - hudShareOfProgress) * scene);

            // The GameState singleton must exist before the start request is posted, or
            // RestartSystem consumes the request with nothing to reset.
            return hudHandle.IsDone && audio >= 1f && scene >= 1f && !gameStateQuery.IsEmptyIgnoreFilter;
        }

        // The sound clips ride in with the HUD but finish loading later (WebGL decodes them
        // asynchronously); starting before they are ready makes the first seconds silent.
        private float AudioStage()
        {
            if (sounds == null)
            {
                sounds = hudHandle.Result.GetComponentInChildren<SoundCues>(true);
            }

            return sounds != null ? sounds.LoadClips() : 1f;
        }

        // The start menu (the HUD's dialog: top scores, volume, START) over the waiting scene. The
        // START tap is also the user activation browsers require before audio plays, so the round
        // never opens silent. The unattended benchmark, showcase and bots skip it.
        private async Awaitable<RestartRequest> WaitForStart()
        {
            if ((!Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-benchmark") >= 0) || Showcase.ShowcaseDirector.IsRequested || Showcase.WormShotDirector.IsRequested || Bots.BotLaunch.IsRequested)
            {
                // Automated runs keep the baked sequences. Bots always start at level one.
                return new RestartRequest { Wins = Bots.BotLaunch.IsRequested ? 0 : new HighScores(HighScores.PlayerPrefsKey).Wins };
            }

            var hud = hudHandle.Result;
            var hudView = hud.GetComponent<HudView>();
            var sounds = hud.GetComponent<SoundCues>();
            var token = destroyCancellationToken;
            BossGoal? selected = null;
            void OnStart(BossGoal mode) => selected ??= mode;

            loadingScreen.Hide();
            hudView.StartClicked += OnStart;
            hudView.ShowStart(sounds.MusicVolume, sounds.EffectsVolume);
            try
            {
                while (!selected.HasValue)
                {
                    await Awaitable.NextFrameAsync();
                    token.ThrowIfCancellationRequested();
                }
            }
            finally
            {
                hudView.StartClicked -= OnStart;
            }

            hudView.HideStart();
            return hud.GetComponent<HudPresenter>().NewRun(selected.Value);
        }

        // The round starts as a restart from the baked initial state: one path for "start" and "play again".
        private async Awaitable StartGame(RestartRequest request)
        {
            world.EntityManager.AddComponentData(world.EntityManager.CreateEntity(), request);
            while (!gameStateQuery.GetSingleton<GameState>().IsPlaying)
            {
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
        }

        private void ReleaseHud()
        {
            if (hudHandle.IsValid())
            {
                Addressables.ReleaseInstance(hudHandle);
            }
        }
    }
}
