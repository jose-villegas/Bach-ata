using System;
using System.Globalization;
using UnityEngine;

namespace LunarDeploy.Bots
{
    /// <summary>
    /// The bot a run was launched with: a spec like <c>skill=expert runs=20 minutes=30 tag=n1</c>. On
    /// Android it's the launch intent's <c>bot</c> extra (<c>adb shell am start ... -e bot "skill=average"</c>);
    /// elsewhere the argument after <c>-bot</c> on the command line. <c>runs</c> is how many runs to
    /// play before quitting (0, the default, plays until stopped), <c>minutes</c> caps a run's game
    /// time (30 by default; 0 for none), and <c>tag</c> names the report file (the skill by default).
    /// </summary>
    public readonly struct BotLaunch
    {
        private const string Key = "bot";
        private const float DefaultMinutes = 30f;

        private static bool read;
        private static bool requested;
        private static BotLaunch launched;

        public readonly BotSkill Skill;
        public readonly int Runs;
        public readonly float Minutes;
        public readonly string Tag;

        /// <summary>Whether this run was launched with a bot: the loader then skips the start menu.</summary>
        public static bool IsRequested => TryRead(out _);

        private BotLaunch(BotSkill skill, int runs, float minutes, string tag)
        {
            Skill = skill;
            Runs = runs;
            Minutes = minutes;
            Tag = tag;
        }

        /// <summary>The bot this run was launched with, read once.</summary>
        public static bool TryRead(out BotLaunch launch)
        {
            if (!read)
            {
                read = true;
                requested = TryParse(ReadSpec(), out launched);
            }

            launch = launched;
            return requested;
        }

        /// <summary>A spec's bot; false without a known skill. Unknown keys and bad numbers are ignored.</summary>
        public static bool TryParse(string spec, out BotLaunch launch)
        {
            launch = default;
            if (string.IsNullOrWhiteSpace(spec))
            {
                return false;
            }

            var skill = default(BotSkill);
            var known = false;
            var runs = 0;
            var minutes = DefaultMinutes;
            string tag = null;
            foreach (var part in spec.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=');
                var value = pair.Length == 2 ? pair[1] : string.Empty;
                switch (pair[0].ToLowerInvariant())
                {
                    case "skill":
                        known = BotSkill.TryParse(value, out skill);
                        break;
                    case "runs":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out runs);
                        break;
                    case "minutes":
                        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out minutes);
                        break;
                    case "tag":
                        tag = value;
                        break;
                }
            }

            if (!known)
            {
                return false;
            }

            launch = new BotLaunch(skill, Math.Max(runs, 0), Math.Max(minutes, 0f), string.IsNullOrEmpty(tag) ? skill.Name : tag);
            return true;
        }

        private static string ReadSpec()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = activity.Call<AndroidJavaObject>("getIntent");
                return intent?.Call<string>("getStringExtra", Key);
            }
            catch (AndroidJavaException)
            {
                return null;
            }
#else
            if (Application.isEditor)
            {
                return null;
            }

            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-" + Key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
#endif
        }
    }
}
