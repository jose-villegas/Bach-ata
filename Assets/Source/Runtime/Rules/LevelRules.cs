using System.Collections.Generic;
using UnityEngine;

namespace LunarDeploy.Rules
{
    /// <summary>
    /// A level's rules as a designer-editable asset: starting lives and how the level is won.
    /// Each win condition is a stat (<see cref="WinConditionKind"/>) and the target to reach.
    /// </summary>
    [CreateAssetMenu(menuName = "Lunar Deploy/Level Rules", fileName = "LevelRules")]
    public class LevelRules : ScriptableObject
    {
        [SerializeField, Min(1)] private int startingLives = 3;
        [SerializeField] private WinMode winMode = WinMode.Any;

        [Tooltip("Each target grows by its Growth Per Win every time the level is won; losing keeps it.")]
        [SerializeField] private List<WinConditionElement> winConditions = new();

        [Tooltip("Each round cleared adds this fraction to every kill's score (0.25 = +25% per round).")]
        [SerializeField, Range(0f, 1f)] private float scoreBonusPerRound = 0.25f;

        [Tooltip("Kill scores round to a multiple of this (50: 215 becomes 200, 225 becomes 250).")]
        [SerializeField, Min(1)] private int scoreStep = 50;

        [Tooltip("Seconds of play after a power pickup drops before another can: paces the gun's upgrades.")]
        [SerializeField, Min(0f)] private float powerDropCooldown = 20f;

        [Tooltip("No pickup of any kind drops while this many are on the board, so they can't pile up. 0: no cap.")]
        [SerializeField, Min(0)] private int maxPickups = 3;

        [Tooltip("Pity: health chances rise by up to this fraction of themselves as the player's health (every life) runs out.")]
        [SerializeField, Range(0f, 1f)] private float healthPity = 0.15f;

        [Tooltip("Pity: power chances rise by up to this fraction of themselves as the gun trails the pace below.")]
        [SerializeField, Range(0f, 1f)] private float powerPity = 0.3f;

        [Tooltip("The pace power pity measures against: the gun is expected at max after this many rounds cleared.")]
        [SerializeField, Min(1)] private int powerPaceRounds = 10;

        [Tooltip("Pity: at max power, up to this share of each power chance goes to hearts, and at full health on every life up to this share of each heart chance goes to power. Kept below 1 so neither ever replaces the other.")]
        [SerializeField, Range(0f, 0.9f)] private float fullPity = 0.5f;

        [Tooltip("Seconds of play held full before that share reaches its most, rising evenly.")]
        [SerializeField, Min(1f)] private float fullPitySeconds = 60f;

        public int StartingLives => startingLives;
        public WinMode WinMode => winMode;
        public IReadOnlyList<WinConditionElement> WinConditions => winConditions;
        public float ScoreBonusPerRound => scoreBonusPerRound;
        public int ScoreStep => scoreStep;
        public float PowerDropCooldown => powerDropCooldown;
        public int MaxPickups => maxPickups;
        public float HealthPity => healthPity;
        public float PowerPity => powerPity;
        public int PowerPaceRounds => powerPaceRounds;
        public float FullPity => fullPity;
        public float FullPitySeconds => fullPitySeconds;
    }
}
