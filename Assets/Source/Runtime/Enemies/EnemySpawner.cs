using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Enemies
{
    internal enum EnemyRole : byte
    {
        Scout,
        Turret,
        Gunship,
    }

    public struct TurretTag : IComponentData
    {
    }

    public struct GunshipTag : IComponentData
    {
    }

    public enum SpawnerPhase : byte
    {
        /// <summary>Spawning this round's enemies, one per interval.</summary>
        Spawning,

        /// <summary>All spawned; waiting until every enemy is killed or has flown off.</summary>
        Clearing,

        /// <summary>Round cleared; a short breather before the next, faster round.</summary>
        Break,
    }

    /// <summary>
    /// Singleton: spawns enemies in rounds, each round bigger and faster than the last, up to a limit.
    /// Each round also rolls a <see cref="Multiplier"/> between 1 and a cap set by the player's power
    /// (1 at the starting gun up to <see cref="MaxMultiplier"/> at the top): the round has that many
    /// times the enemies, spread across its ticks to the decimal.
    /// </summary>
    public struct EnemySpawner : IComponentData
    {
        public float Interval;
        public float Timer;
        public Random Random;
        public int EnemiesPerRound;
        public float RoundBreak;
        public float IntervalScalePerRound;
        public float MinInterval;
        public int EnemiesPerRoundGrowth;
        public int MaxEnemiesPerRound;
        public SpawnerPhase Phase;

        // Weighted slots are baked in Scout, Turret, Gunship order.
        public int TurretSlots;
        public int GunshipSlots;

        /// <summary>Enemies spawned so far this round (not ticks: a tick may spawn several).</summary>
        public int SpawnedThisRound;

        /// <summary>The spawn multiplier's cap at the top power level.</summary>
        public float MaxMultiplier;

        /// <summary>This round's roll, in [1, the cap for the power level at the round's start].</summary>
        public float Multiplier;

        /// <summary>The fraction of an enemy each tick carries over, so 2.7x spawns 2, 3, 3, 2, ... averaging 2.7.</summary>
        public float Carry;

        /// <summary>This round's enemies: <see cref="EnemiesPerRound"/> times the multiplier, rounded.</summary>
        public int RoundTarget;
    }

    /// <summary>The spawner as baked, kept for "play again".</summary>
    public struct InitialEnemySpawner : IComponentData
    {
        public EnemySpawner Value;
    }

    public struct EnemyPrefabElement : IBufferElementData
    {
        public Entity Prefab;
    }

    /// <summary>The round state machine, kept pure so it is unit-testable without a World.</summary>
    public static class SpawnerRounds
    {
        /// <summary>
        /// Enemies a shockwave cleared go back into the round and spawn again, so clearing the board
        /// (a lost life) never finishes a round, or its objective, for the player.
        /// </summary>
        public static void GiveBack(ref EnemySpawner spawner, int count)
        {
            spawner.SpawnedThisRound = math.max(0, spawner.SpawnedThisRound - count);
            if (spawner.Phase == SpawnerPhase.Clearing && spawner.SpawnedThisRound < spawner.RoundTarget)
            {
                spawner.Phase = SpawnerPhase.Spawning;
            }
        }

        /// <summary>
        /// The highest multiplier a power level allows: 1 at the starting gun (level 0), rising evenly
        /// to <paramref name="maxMultiplier"/> at <paramref name="topLevel"/>.
        /// </summary>
        public static float MultiplierCap(int level, int topLevel, float maxMultiplier)
        {
            return topLevel > 0 ? math.lerp(1f, math.max(1f, maxMultiplier), math.saturate((float)level / topLevel)) : 1f;
        }

        /// <summary>
        /// Starts a round: rolls its multiplier in [1, <paramref name="cap"/>] and sets its enemy count.
        /// At a cap of 1 nothing is drawn, so a seed replays exactly as it did before power scaling.
        /// </summary>
        public static void BeginRound(ref EnemySpawner spawner, float cap)
        {
            spawner.Multiplier = cap > 1f ? spawner.Random.NextFloat(1f, cap) : 1f;
            spawner.RoundTarget = math.max(1, (int)math.round(spawner.EnemiesPerRound * spawner.Multiplier));
            spawner.SpawnedThisRound = 0;
            spawner.Carry = 0f;
        }

        /// <summary>A round more: faster and bigger, up to the limits.</summary>
        internal static void Grow(ref EnemySpawner spawner)
        {
            spawner.Interval = math.max(spawner.MinInterval, spawner.Interval * spawner.IntervalScalePerRound);
            spawner.EnemiesPerRound = math.min(spawner.MaxEnemiesPerRound, spawner.EnemiesPerRound + spawner.EnemiesPerRoundGrowth);
        }

        /// <summary>Advances one step. Returns how many enemies spawn this step (0 most steps).</summary>
        /// <param name="aliveEnemies">Enemies on the field at the start of the step.</param>
        /// <param name="multiplierCap">The cap for the player's power now; a round rolls it as it starts.</param>
        /// <param name="roundCleared">True on the step the current round is cleared.</param>
        public static int Step(ref EnemySpawner spawner, float deltaTime, int aliveEnemies, float multiplierCap, out bool roundCleared)
        {
            roundCleared = false;
            switch (spawner.Phase)
            {
                case SpawnerPhase.Spawning:
                    return Tick(ref spawner, deltaTime);

                case SpawnerPhase.Clearing:
                    if (aliveEnemies > 0)
                    {
                        return 0;
                    }

                    roundCleared = true;
                    spawner.Phase = SpawnerPhase.Break;
                    spawner.Timer = spawner.RoundBreak;
                    return 0;

                default:
                    spawner.Timer -= deltaTime;
                    if (spawner.Timer > 0f)
                    {
                        return 0;
                    }

                    spawner.Phase = SpawnerPhase.Spawning;
                    Grow(ref spawner);
                    spawner.Timer = 0f;
                    BeginRound(ref spawner, multiplierCap);
                    return 0;
            }
        }

        // One tick per interval, each spawning the multiplier's worth: its whole part now, the
        // fraction carried to the next, never past the round's count.
        private static int Tick(ref EnemySpawner spawner, float deltaTime)
        {
            spawner.Timer -= deltaTime;
            if (spawner.Timer > 0f)
            {
                return 0;
            }

            spawner.Timer += spawner.Interval;
            spawner.Carry += math.max(1f, spawner.Multiplier);
            var count = math.min((int)spawner.Carry, spawner.RoundTarget - spawner.SpawnedThisRound);
            spawner.Carry -= (int)spawner.Carry;
            spawner.SpawnedThisRound += count;
            if (spawner.SpawnedThisRound >= spawner.RoundTarget)
            {
                spawner.Phase = SpawnerPhase.Clearing;
            }

            return count;
        }
    }
}
