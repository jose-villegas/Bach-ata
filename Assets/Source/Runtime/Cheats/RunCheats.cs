#if UNITY_ENABLE_CHECKS
using System;
using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using BachAta.Worms;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Cheats
{
    /// <summary>
    /// What the cheat menu does to the run in play. Every change marks the run <see cref="GameState.Assisted"/>, so it
    /// never reaches a score board. Main thread, between frames; nothing happens unless a round is playing.
    /// </summary>
    internal sealed class RunCheats : IDisposable
    {
        // At least this much time without damage is left after every frame, so no step ever runs without it.
        private const float SafeSeconds = 1f;
        private const float BreakSeconds = 0.5f;

        private readonly World world;
        private readonly EntityManager manager;
        private readonly EntityQuery games;
        private readonly EntityQuery ships;
        private readonly EntityQuery spawners;
        private readonly EntityQuery stages;
        private readonly EntityQuery stress;
        private readonly EntityQuery field;
        private readonly EntityQuery bosses;

        /// <summary>Nothing hurts the ship; lasts from run to run, and each of them is marked.</summary>
        internal bool Safe { get; set; }

        internal bool Playing => games.TryGetSingleton(out GameState game) && game.IsPlaying;

        internal bool Ranked => games.TryGetSingleton(out GameState game) && game.Ranked;

        internal int Score
        {
            get => games.TryGetSingleton(out GameState game) ? game.Score : 0;
            set => Change((ref GameState game) =>
            {
                // The level's objective counts from its start: it moves along, or a big score wins at once.
                game.LevelStartScore += value - game.Score;
                game.Score = value;
            });
        }

        internal int Lives
        {
            get => games.TryGetSingleton(out GameState game) ? game.Lives : 0;
            set => Change((ref GameState game) => game.Lives = math.clamp(value, 1, math.max(1, game.MaxLives)));
        }

        internal int MaxLives => games.TryGetSingleton(out GameState game) ? math.max(1, game.MaxLives) : 1;

        /// <summary>The round being played, from 1.</summary>
        internal int Round => games.TryGetSingleton(out GameState game) ? game.RoundsCleared + 1 : 1;

        /// <summary>The gun's level, from 1.</summary>
        internal int Gun
        {
            get => TryShip(out var ship) && manager.HasComponent<WeaponLevel>(ship) ? manager.GetComponentData<WeaponLevel>(ship).Level + 1 : 1;
            set
            {
                if (!Playing || !TryShip(out var ship) || !manager.HasComponent<WeaponLevel>(ship))
                {
                    return;
                }

                var level = manager.GetComponentData<WeaponLevel>(ship);
                level.Level = math.clamp(value, 1, GunLevels) - 1;
                manager.SetComponentData(ship, level);
                Mark();
            }
        }

        internal int GunLevels => TryShip(out var ship) && manager.HasBuffer<WeaponLevelStats>(ship)
            ? math.max(1, manager.GetBuffer<WeaponLevelStats>(ship, true).Length) : 1;

        /// <summary>The shield's level, full; 0 for none.</summary>
        internal int Shield
        {
            get => TryShip(out var ship) && manager.HasComponent<Shield>(ship) ? manager.GetComponentData<Shield>(ship).Level : 0;
            set
            {
                if (!Playing || !TryShip(out var ship) || !manager.HasComponent<Shield>(ship))
                {
                    return;
                }

                var shield = manager.GetComponentData<Shield>(ship);
                shield.Level = math.clamp(value, 0, shield.Levels);
                shield.Points = ShieldMath.Cap(shield);
                manager.SetComponentData(ship, shield);
                Mark();
            }
        }

        internal int ShieldLevels => TryShip(out var ship) && manager.HasComponent<Shield>(ship) ? manager.GetComponentData<Shield>(ship).Levels : 0;

        /// <summary>The bullet load, 0 to <see cref="Stress.MaxLevel"/>. Collision marks the run while it is on.</summary>
        internal int Load
        {
            get => stress.TryGetSingleton(out Stress load) ? load.Level : 0;
            set
            {
                if (stress.IsEmptyIgnoreFilter)
                {
                    manager.CreateEntity(typeof(Stress));
                }

                stress.SetSingleton(new Stress { Level = math.clamp(value, 0, Stress.MaxLevel) });
            }
        }

        private delegate void Edit(ref GameState game);

        internal RunCheats(World world)
        {
            this.world = world;
            manager = world.EntityManager;
            games = manager.CreateEntityQuery(typeof(GameState));
            ships = manager.CreateEntityQuery(typeof(PlayerTag), typeof(Invulnerability));
            spawners = manager.CreateEntityQuery(typeof(EnemySpawner), typeof(InitialEnemySpawner));
            stages = manager.CreateEntityQuery(typeof(BossStages));
            stress = manager.CreateEntityQuery(typeof(Stress));

            // What a restart clears (RestartSystem).
            field = manager.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[]
                {
                    typeof(EnemyTag), typeof(PlayerBulletTag), typeof(EnemyBulletTag), typeof(Spark), typeof(Pickup), typeof(WormHole), typeof(LoomDissolve),
                },
            });
            bosses = manager.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[] { typeof(BossBody), typeof(BossRequest), typeof(BossDebris) },
            });
        }

        public void Dispose()
        {
            // Queries belong to their world; only dispose while it still exists.
            if (!world.IsCreated)
            {
                return;
            }

            games.Dispose();
            ships.Dispose();
            spawners.Dispose();
            stages.Dispose();
            stress.Dispose();
            field.Dispose();
            bosses.Dispose();
        }

        /// <summary>Once a frame: cheats that last are applied again, and mark whichever run is playing.</summary>
        internal void Tick(bool helped)
        {
            if (!Playing)
            {
                return;
            }

            if (Safe && TryShip(out var ship))
            {
                var invulnerability = manager.GetComponentData<Invulnerability>(ship);
                invulnerability.Remaining = math.max(invulnerability.Remaining, SafeTime(invulnerability.BlinkInterval));
                manager.SetComponentData(ship, invulnerability);
            }

            if (Safe || helped)
            {
                Mark();
            }
        }

        /// <summary>Time without damage that ends in the shown part of a blink, or the ship could stay hidden all along.</summary>
        internal static float SafeTime(float blinkInterval)
        {
            var period = 2f * blinkInterval;
            return period > 0f ? period * (math.ceil(SafeSeconds / period) + 0.45f) : SafeSeconds;
        }

        /// <summary>
        /// Clears the field and goes to a round, from 1, with the spawner as that round finds it. The level's objective
        /// moves along, so skipped rounds don't win it. A practice becomes an ordinary run.
        /// </summary>
        internal void GoToRound(int round)
        {
            if (!Playing)
            {
                return;
            }

            var cleared = math.max(1, round) - 1;
            Clear();
            Change((ref GameState game) =>
            {
                game.LevelStartRounds += cleared - game.RoundsCleared;
                game.RoundsCleared = cleared;
                game.Practice = BossGoal.None;
            });
            if (!spawners.TryGetSingletonEntity<EnemySpawner>(out var entity))
            {
                return;
            }

            var spawner = manager.GetComponentData<InitialEnemySpawner>(entity).Value;
            spawner.Random = manager.GetComponentData<EnemySpawner>(entity).Random;
            if (cleared > 0)
            {
                // The break before the round makes its last step of growth itself.
                for (var grown = 1; grown < cleared; grown++)
                {
                    SpawnerRounds.Grow(ref spawner);
                }

                spawner.Phase = SpawnerPhase.Break;
                spawner.Timer = BreakSeconds;
            }

            manager.SetComponentData(entity, spawner);
        }

        /// <summary>Goes to the next round that is a boss, past the one being fought.</summary>
        internal void GoToBoss()
        {
            if (!stages.TryGetSingleton(out BossStages settings) || settings.EveryRounds < 2)
            {
                return;
            }

            var fighting = games.TryGetSingleton(out GameState game) && game.Stage.Active;
            var from = Round + (fighting ? 1 : 0);
            GoToRound((from + settings.EveryRounds - 1) / settings.EveryRounds * settings.EveryRounds);
        }

        /// <summary>Removes everything that flies; a boss round counts as done.</summary>
        internal void ClearField()
        {
            if (!Playing)
            {
                return;
            }

            if (games.GetSingleton<GameState>().Stage.Active)
            {
                GoToRound(Round + 1);
                return;
            }

            manager.DestroyEntity(field);
            Mark();
        }

        internal void Finish(bool win)
        {
            if (!Playing)
            {
                return;
            }

            Clear();
            Change((ref GameState game) =>
            {
                game.Phase = win ? GamePhase.Victory : GamePhase.GameOver;
                game.Lives = win ? game.Lives : 0;
            });
        }

        // The field and any boss with it, so a round that follows never finds two.
        private void Clear()
        {
            manager.DestroyEntity(field);
            manager.DestroyEntity(bosses);
            Change((ref GameState game) =>
            {
                game.Stage = default;
                game.BossRemaining = 0;
            });
        }

        private void Mark()
        {
            Change((ref GameState _) => { });
        }

        private void Change(Edit edit)
        {
            if (!Playing)
            {
                return;
            }

            var game = games.GetSingleton<GameState>();
            edit(ref game);
            game.Assisted = true;
            games.SetSingleton(game);
        }

        private bool TryShip(out Entity ship)
        {
            return ships.TryGetSingletonEntity<PlayerTag>(out ship);
        }
    }
}
#endif
