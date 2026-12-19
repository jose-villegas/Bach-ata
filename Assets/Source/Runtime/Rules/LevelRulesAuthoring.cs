using LunarDeploy.Simulation;
using Unity.Entities;
using UnityEngine;

namespace LunarDeploy.Rules
{
    /// <summary>Bakes a <see cref="LevelRules"/> asset into the GameState, WinRules and win-condition singletons.</summary>
    public class LevelRulesAuthoring : MonoBehaviour
    {
        [SerializeField] private LevelRules rules;

        private class Baker : Baker<LevelRulesAuthoring>
        {
            public override void Bake(LevelRulesAuthoring authoring)
            {
                if (authoring.rules == null)
                {
                    return;
                }

                // Re-bake whenever the asset changes, not only when this component does.
                DependsOn(authoring.rules);

                var entity = GetEntity(TransformUsageFlags.None);
                // The subscene streams in frozen (Ready); the loader starts the round through
                // RestartSystem, which resets to the Playing initial state.
                var initial = new GameState { Phase = GamePhase.Playing, Lives = authoring.rules.StartingLives, MaxLives = authoring.rules.StartingLives };
                AddComponent(entity, new GameState { Phase = GamePhase.Ready, Lives = initial.Lives, MaxLives = initial.MaxLives });
                AddComponent(entity, new InitialGameState { Value = initial });
                AddComponent(entity, new WinRules
                {
                    Mode = authoring.rules.WinMode,
                    ScoreBonusPerRound = authoring.rules.ScoreBonusPerRound,
                    ScoreStep = authoring.rules.ScoreStep,
                    PowerDropCooldown = authoring.rules.PowerDropCooldown,
                    MaxPickups = authoring.rules.MaxPickups,
                    HealthPity = authoring.rules.HealthPity,
                    PowerPity = authoring.rules.PowerPity,
                    PowerPaceRounds = authoring.rules.PowerPaceRounds,
                    FullPity = authoring.rules.FullPity,
                    FullPitySeconds = authoring.rules.FullPitySeconds,
                });

                var conditions = AddBuffer<WinConditionElement>(entity);
                foreach (var condition in authoring.rules.WinConditions)
                {
                    conditions.Add(condition);
                }
            }
        }
    }
}
