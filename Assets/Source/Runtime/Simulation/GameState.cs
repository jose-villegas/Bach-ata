using BachAta.Bosses;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Simulation
{
    public enum GamePhase : byte
    {
        Playing,
        GameOver,
        Victory,

        /// <summary>
        /// Baked starting phase: content is loaded but the round has not begun. The loader starts
        /// it with a RestartRequest. Declared last so a default GameState is still Playing.
        /// </summary>
        Ready,
    }

    public static class GamePhaseExtensions
    {
        /// <summary>The round has ended and the result dialog applies.</summary>
        public static bool IsRoundOver(this GamePhase phase)
        {
            return phase == GamePhase.GameOver || phase == GamePhase.Victory;
        }

        /// <summary>
        /// Play begins from the menu or after a game over: a new run. Play after a victory is the same run continuing.
        /// </summary>
        public static bool BeginsARun(this GamePhase before, GamePhase now)
        {
            return now == GamePhase.Playing && (before == GamePhase.Ready || before == GamePhase.GameOver);
        }
    }

    // The default seed preserves the authored sequences for practice and unattended runs.
    internal readonly struct RunSeed
    {
        internal readonly uint Value;

        internal RunSeed(uint value)
        {
            Value = value;
        }

        internal Random Stream(Random initial)
        {
            return Value == 0 ? initial : Derive(initial.state);
        }

        internal uint BossOffset(int number)
        {
            // Extra spawns and missed kills must not reroll the next boss.
            return Value == 0 ? (uint)(number - 1) : Derive((uint)number).NextUInt();
        }

        private Random Derive(uint key)
        {
            return new Random(math.max(1u, math.hash(new uint2(Value, key))));
        }
    }

    /// <summary>Singleton: the round's state and stats. The HUD reads this; nothing else in UI touches entities.</summary>
    public struct GameState : IComponentData
    {
        public GamePhase Phase;
        internal RunSeed Seed;
        internal BossGoal Practice;
        internal BossStage Stage;
        internal int BossRemaining;
        public int Score;
        public int Lives;
        public int Kills;
        public int RoundsCleared;
        public float ElapsedSeconds;

        /// <summary>Levels won before this round; every win condition's target grows with it.</summary>
        public int Wins;

        /// <summary>Round time (<see cref="ElapsedSeconds"/>) before which no power pickup may drop.</summary>
        public float NextPowerDropAt;

        // Worms reserve slots before collision; the new pickups aren't visible to DropSystem until playback.
        internal int WormDropsThisStep;

        /// <summary>Damage was off, or a cheat helped, at some point in this run; a restart clears it with the rest.</summary>
        internal bool Assisted;

        internal int PlayerHits;
        internal int LifeLosses;
        internal float2 LastLossPosition;
        internal float LastLossSeconds;

        /// <summary>Seconds of play the gun has been at max power without a break; 0 below it.</summary>
        public float FullPowerSeconds;

        /// <summary>Seconds of play at full health on every life without a break; 0 when hurt.</summary>
        public float FullHealthSeconds;

        /// <summary>
        /// The stats when this level began. Objectives count from here, so continuing after a
        /// victory resets them while score, kills and rounds keep adding up.
        /// </summary>
        public int LevelStartScore;
        public int LevelStartKills;
        public int LevelStartRounds;
        public float LevelStartSeconds;

        /// <summary>The most lives the player can hold: the starting lives.</summary>
        public int MaxLives;

        /// <summary>Player bullets that hit an enemy without killing it, ever increasing; the sound cues play each new one.</summary>
        public int EnemyHits;

        /// <summary>Enemies the shockwave destroyed, ever increasing; the sound cues pop each (no score, no kill count).</summary>
        public int WaveKills;

        public readonly bool IsPlaying => Phase == GamePhase.Playing;

        /// <summary>The run may go on the score boards.</summary>
        internal readonly bool Ranked => Practice == BossGoal.None && !Assisted;
        internal readonly BossGoal Objective => Stage.Active ? Stage.Goal : Practice;
        internal readonly bool BossIncoming => IsPlaying && Stage.Active && BossRemaining == 0;
    }

    /// <summary>Singleton: the <see cref="GameState"/> a round starts from, kept for "play again".</summary>
    public struct InitialGameState : IComponentData
    {
        public GameState Value;
    }

    /// <summary>A one-shot request entity: after a victory, keep playing with fresh, harder objectives.</summary>
    public struct ContinueRequest : IComponentData
    {
    }

    /// <summary>
    /// A one-shot request entity for QUIT TO MENU: the UI creates it, <c>QuitSystem</c> consumes it and
    /// returns the game to its intro.
    /// </summary>
    public struct QuitRequest : IComponentData
    {
    }

    /// <summary>A one-shot request entity: the UI creates it, <see cref="RestartSystem"/> consumes it.</summary>
    public struct RestartRequest : IComponentData
    {
        internal BossGoal Practice;
        internal RunSeed Seed;

        /// <summary>The run starts with a cheat's help, so it won't count.</summary>
        internal bool Assisted;

        /// <summary>The saved win count (the UI owns persistence), so the new round's targets match it.</summary>
        public int Wins;
    }
}
