namespace BachAta.Bots
{
    /// <summary>
    /// How well a bot plays: how late it sees things, how far, how far ahead it plans, how wide a
    /// berth it gives a threat, and how cleanly its hand follows what it means to do. Neither is a real person: compare runs
    /// of the same bot across tunings, not a bot against a player.
    /// </summary>
    public readonly struct BotSkill
    {
        public static readonly BotSkill Expert = new(
            "expert", reactionTime: 0.15f, sightRadius: 6f, horizon: 0.8f, warningHorizon: 2f, berth: 0.3f,
            sharpness: 30f, wobble: 0f, lapseInterval: 0f, lapseSeconds: 0f, pickupReach: 8f);

        public static readonly BotSkill Average = new(
            "average", reactionTime: 0.3f, sightRadius: 3.5f, horizon: 0.4f, warningHorizon: 1.35f, berth: 0.15f,
            sharpness: 8f, wobble: 0.25f, lapseInterval: 10f, lapseSeconds: 0.5f, pickupReach: 3f);

        public readonly string Name;

        /// <summary>Seconds between something happening and the bot acting on it: it sees the field as it was this long ago.</summary>
        public readonly float ReactionTime;

        /// <summary>How far the bot looks for ordinary bullets and bodies, in units.</summary>
        public readonly float SightRadius;

        /// <summary>How far ahead, in seconds, the bot plays threats forward when it plans a move.</summary>
        public readonly float Horizon;

        /// <summary>How far ahead the bot follows a visible boss warning, in seconds.</summary>
        public readonly float WarningHorizon;

        /// <summary>The room, in units beyond touching, the bot likes to keep between its hitbox and a threat's.</summary>
        public readonly float Berth;

        /// <summary>How fast the ship's heading follows the bot's intent, per second: low is a slow, loose hand.</summary>
        public readonly float Sharpness;

        /// <summary>Drift the bot doesn't mean, as a fraction of full speed.</summary>
        public readonly float Wobble;

        /// <summary>Average seconds between lapses of attention, when it carries on as it was; 0 for none.</summary>
        public readonly float LapseInterval;
        public readonly float LapseSeconds;

        /// <summary>Pickups within this distance of the ship, in units, are worth going for.</summary>
        public readonly float PickupReach;

        private BotSkill(
            string name, float reactionTime, float sightRadius, float horizon, float warningHorizon, float berth,
            float sharpness, float wobble, float lapseInterval, float lapseSeconds, float pickupReach)
        {
            Name = name;
            ReactionTime = reactionTime;
            SightRadius = sightRadius;
            Horizon = horizon;
            WarningHorizon = warningHorizon;
            Berth = berth;
            Sharpness = sharpness;
            Wobble = wobble;
            LapseInterval = lapseInterval;
            LapseSeconds = lapseSeconds;
            PickupReach = pickupReach;
        }

        /// <summary>The skill named <paramref name="name"/>: "expert" or "average", any case.</summary>
        public static bool TryParse(string name, out BotSkill skill)
        {
            switch (name?.Trim().ToLowerInvariant())
            {
                case "expert":
                    skill = Expert;
                    return true;
                case "average":
                    skill = Average;
                    return true;
                default:
                    skill = default;
                    return false;
            }
        }
    }
}
