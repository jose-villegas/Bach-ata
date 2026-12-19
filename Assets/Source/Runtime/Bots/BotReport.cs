using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LunarDeploy.Bots
{
    /// <summary>
    /// A bot's runs, one JSON line each in <c>bots/&lt;tag&gt;.jsonl</c> under the app's persistent data
    /// path (on Android, <c>/sdcard/Android/data/&lt;app id&gt;/files</c>, which adb can pull). A line
    /// is written as each run ends, so stopping the app loses only the run in progress.
    /// </summary>
    internal sealed class BotReport
    {
        private readonly string path;
        private readonly BotRunRecord template;
        private readonly List<BotLevelRecord> levels = new();
        private readonly List<BotDeathRecord> deaths = new();
        private BotRunRecord run;
        private BotLevelRecord level;
        private int runs;

        /// <summary>The run in progress, or null between runs.</summary>
        internal BotRunRecord Run => run;

        internal BotReport(string folder, BotLaunch launch)
        {
            path = Path.Combine(folder, launch.Tag + ".jsonl");
            template = new BotRunRecord
            {
                skill = launch.Skill.Name,
                tag = launch.Tag,
                device = SystemInfo.deviceModel,
                version = Application.version,
            };
        }

        /// <summary>Opens a run and its first level, at the run's <paramref name="seconds"/>.</summary>
        internal void BeginRun(float seconds)
        {
            run = JsonUtility.FromJson<BotRunRecord>(JsonUtility.ToJson(template));
            run.run = ++runs;
            run.startedAt = DateTime.UtcNow.ToString("o");
            levels.Clear();
            deaths.Clear();
            BeginLevel(seconds, 0, 0, 0);
        }

        /// <summary>Opens the run's next level where the last one ended.</summary>
        internal void BeginLevel(float seconds, int score, int kills, int rounds)
        {
            level = new BotLevelRecord
            {
                level = levels.Count + 1,
                startSeconds = seconds,
                startScore = score,
                startKills = kills,
                startRounds = rounds,
            };
        }

        // A heart can start a new life with a smaller health bar. Only combat counts hits.
        internal void ObserveHits(int runTotal)
        {
            level.hitsTaken += runTotal - run.hitsTaken;
            run.hitsTaken = runTotal;
        }

        internal void LifeLost(float seconds, string cause, int bulletsNear, int enemiesNear)
        {
            run.livesLost++;
            level.livesLost++;
            deaths.Add(new BotDeathRecord
            {
                level = level.level,
                second = seconds,
                cause = cause,
                bulletsNear = bulletsNear,
                enemiesNear = enemiesNear,
            });
        }

        internal void Power(int weaponLevel)
        {
            run.peakPower = Math.Max(run.peakPower, weaponLevel);
            level.peakPower = Math.Max(level.peakPower, weaponLevel);
        }

        /// <summary>Closes the level in progress: "cleared", "died", "timeout" or "stopped".</summary>
        internal void EndLevel(string outcome, float seconds, int score, int kills, int rounds)
        {
            if (level == null)
            {
                return;
            }

            level.outcome = outcome;
            level.seconds = seconds - level.startSeconds;
            level.score = score - level.startScore;
            level.kills = kills - level.startKills;
            level.rounds = rounds - level.startRounds;
            levels.Add(level);
            if (outcome == "cleared")
            {
                run.levelsCleared++;
            }

            level = null;
        }

        /// <summary>Closes the run, the level in progress with it, and appends its line to the file.</summary>
        internal void EndRun(string outcome, float seconds, int score, int kills, int rounds)
        {
            if (run == null)
            {
                return;
            }

            EndLevel(outcome == "gameover" ? "died" : outcome, seconds, score, kills, rounds);
            run.outcome = outcome;
            run.seconds = seconds;
            run.score = score;
            run.kills = kills;
            run.rounds = rounds;
            run.levels = levels.ToArray();
            run.deaths = deaths.ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.AppendAllText(path, JsonUtility.ToJson(run) + "\n");
            run = null;
        }
    }

    // Field names are the report's keys, so they stay camelCase.
    [Serializable]
    internal sealed class BotRunRecord
    {
        public string skill;
        public string tag;
        public string device;
        public string version;
        public int run;
        public string startedAt;

        /// <summary>"gameover", "timeout" (the run's game-time cap) or "stopped" (the app closed).</summary>
        public string outcome;
        public float seconds;
        public int levelsCleared;
        public int score;
        public int kills;
        public int rounds;
        public int hitsTaken;
        public int livesLost;
        public int peakPower;
        public BotLevelRecord[] levels;
        public BotDeathRecord[] deaths;
    }

    [Serializable]
    internal sealed class BotLevelRecord
    {
        public int level;
        public string outcome;
        public float seconds;
        public int score;
        public int kills;
        public int rounds;
        public int hitsTaken;
        public int livesLost;
        public int peakPower;

        [NonSerialized] public float startSeconds;
        [NonSerialized] public int startScore;
        [NonSerialized] public int startKills;
        [NonSerialized] public int startRounds;
    }

    [Serializable]
    internal sealed class BotDeathRecord
    {
        public int level;
        public float second;

        /// <summary>What was nearest the ship: "bullet", "worm" or "ram" (an enemy body).</summary>
        public string cause;
        public int bulletsNear;
        public int enemiesNear;
    }
}
