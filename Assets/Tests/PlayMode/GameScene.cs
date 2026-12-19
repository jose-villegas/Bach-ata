using System.Collections;
using LunarDeploy.Presentation.Hud;
using LunarDeploy.Presentation.Loading;
using LunarDeploy.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LunarDeploy.Tests.PlayMode
{
    /// <summary>Loads Game.unity, presses START, and reads the HUD's buttons and the round's state for the PlayMode tests.</summary>
    internal static class GameScene
    {
        internal const float TimeoutSeconds = 30f;

        /// <summary>Loads the game and presses START until the round plays (or the timeout passes).</summary>
        internal static IEnumerator Boot()
        {
            Application.runInBackground = true;
            yield return SceneManager.LoadSceneAsync("Game");

            var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline && !Booted())
            {
                // The start menu is the result screen's big button, relabelled START, once it's clickable.
                var start = MenuButton("PlayAgainButton");
                if (start != null && Phase() == GamePhase.Ready)
                {
                    start.onClick.Invoke();
                }

                yield return null;
            }
        }

        internal static bool Booted()
        {
            // The loader hides its screen a frame after the phase flips; wait for both, not the first.
            return Object.FindAnyObjectByType<HudPresenter>() != null
                && Phase() == GamePhase.Playing
                && Object.FindAnyObjectByType<LoadingScreen>() == null;
        }

        /// <summary>A button on the result screen while it is clickable, else null.</summary>
        internal static Button MenuButton(string name)
        {
            var hud = Object.FindAnyObjectByType<HudView>();
            var dialog = hud != null ? hud.transform.Find("SafeArea/ResultDialog")?.GetComponent<CanvasGroup>() : null;
            return dialog != null && dialog.interactable ? Named(dialog.transform, name) : null;
        }

        /// <summary>Any button in the HUD by name, shown or not.</summary>
        internal static Button HudButton(string name)
        {
            var hud = Object.FindAnyObjectByType<HudView>();
            return hud != null ? Named(hud.transform, name) : null;
        }

        internal static GamePhase? Phase()
        {
            return TryGetState(out var state) ? state.Phase : null;
        }

        internal static bool TryGetState(out GameState state)
        {
            state = default;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<GameState>());
            return query.TryGetSingleton(out state);
        }

        internal static bool Paused()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<GamePause>());
            return !query.IsEmptyIgnoreFilter;
        }

        private static Button Named(Transform root, string name)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.name == name)
                {
                    return button;
                }
            }

            return null;
        }
    }
}
