#if UNITY_ENABLE_CHECKS
using BachAta.Presentation.Scores;
using UnityEngine;

namespace BachAta.Cheats
{
    /// <summary>
    /// Sets the saved scores aside, word for word, so tests start from an empty board, and puts them back
    /// beside any earned since. A copy already set aside is never written over.
    /// </summary>
    internal sealed class RecordShelf
    {
        private readonly string key;
        private readonly string asideKey;

        internal bool Aside => PlayerPrefs.HasKey(asideKey);

        internal RecordShelf(string key)
        {
            this.key = key;
            asideKey = key + ".aside";
        }

        internal void SetAside()
        {
            if (Aside)
            {
                return;
            }

            // Written and flushed before anything goes: a kill in between leaves both.
            PlayerPrefs.SetString(asideKey, PlayerPrefs.GetString(key, string.Empty));
            PlayerPrefs.Save();
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }

        internal void PutBack()
        {
            if (!Aside)
            {
                return;
            }

            var records = HighScores.Merge(PlayerPrefs.GetString(asideKey), PlayerPrefs.GetString(key, string.Empty));
            if (records == null)
            {
                Debug.LogWarning("[RecordShelf] One of the two boards can't be read; both stay where they are.");
                return;
            }

            if (string.IsNullOrEmpty(records))
            {
                PlayerPrefs.DeleteKey(key);
            }
            else
            {
                PlayerPrefs.SetString(key, records);
            }

            PlayerPrefs.Save();
            PlayerPrefs.DeleteKey(asideKey);
            PlayerPrefs.Save();
        }
    }
}
#endif
