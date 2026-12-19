using LunarDeploy.Rules;
using LunarDeploy.Simulation;
using Unity.Mathematics;

namespace LunarDeploy.Pickups
{
    /// <summary>
    /// Self-balancing drops: a struggling player's drop chances rise, up to a capped boost. Health
    /// rises with the health missing across every life; power with how far the gun trails the pace
    /// the rounds cleared expect. A pickup that can't help leans toward the other, more the longer
    /// it has been so, never all the way. Pure, so it is unit-tested without a World.
    /// </summary>
    internal static class DropPity
    {
        /// <summary>
        /// Health missing, 0 (every life full) to 1 (nothing left): lives are stacked bars, so the
        /// last life's sliver counts as nearly empty.
        /// </summary>
        internal static float HealthNeed(int health, int maxHealth, int lives, int maxLives)
        {
            if (maxHealth <= 0 || maxLives <= 0)
            {
                return 0f;
            }

            var total = math.max(0, lives - 1) * maxHealth + math.max(0, health);
            return math.saturate(1f - (float)total / (maxLives * maxHealth));
        }

        /// <summary>
        /// How far the gun trails the expected pace, 0 (on pace or ahead) to 1: the pace climbs from
        /// the starting gun to <paramref name="topLevel"/> over <paramref name="paceRounds"/> rounds.
        /// </summary>
        internal static float PowerDeficit(int roundsCleared, int paceRounds, int level, int topLevel)
        {
            if (topLevel <= 0 || paceRounds <= 0)
            {
                return 0f;
            }

            var expected = math.saturate((float)roundsCleared / paceRounds);
            return math.saturate(expected - (float)level / topLevel);
        }

        /// <summary>
        /// The share of a chance that leans to the other pickup after <paramref name="seconds"/> full:
        /// rising evenly to <paramref name="cap"/> over <paramref name="rampSeconds"/>.
        /// </summary>
        internal static float FullShare(float seconds, float cap, float rampSeconds)
        {
            var ramp = rampSeconds > 0f ? math.saturate(seconds / rampSeconds) : math.step(1e-6f, seconds);
            return math.saturate(cap) * ramp;
        }

        /// <summary>
        /// The heart and power chances, x and y, with <paramref name="powerShare"/> of the power chance
        /// moved to hearts and <paramref name="healthShare"/> of the heart chance moved to power.
        /// </summary>
        internal static float2 Lean(float health, float power, float powerShare, float healthShare)
        {
            var moved = power * math.saturate(powerShare) - health * math.saturate(healthShare);
            return new float2(health + moved, power - moved);
        }

        /// <summary>
        /// A drop's heart and power chances, x and y, as it rolls them: each raised for a player who
        /// lacks it, then leaned away from one held full a while; power trimmed so the two never pass
        /// certainty, as health keeps first claim on the roll.
        /// </summary>
        internal static float2 Chances(float health, float power, float healthNeed, float powerDeficit, in GameState state, in WinRules rules)
        {
            health = Boost(health, healthNeed, rules.HealthPity);
            power = Boost(power, powerDeficit, rules.PowerPity);
            var powerShare = FullShare(state.FullPowerSeconds, rules.FullPity, rules.FullPitySeconds);
            var healthShare = FullShare(state.FullHealthSeconds, rules.FullPity, rules.FullPitySeconds);
            var leaned = Lean(health, power, powerShare, healthShare);
            health = math.saturate(leaned.x);
            return new float2(health, math.min(math.max(leaned.y, 0f), 1f - health));
        }

        /// <summary>The chance raised by up to <paramref name="maxBoost"/> of itself (0.3 = +30%) as <paramref name="need"/> goes to 1.</summary>
        internal static float Boost(float chance, float need, float maxBoost)
        {
            return math.saturate(chance * (1f + math.max(0f, maxBoost) * math.saturate(need)));
        }
    }
}
