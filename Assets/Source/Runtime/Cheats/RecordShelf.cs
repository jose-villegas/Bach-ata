#if UNITY_ENABLE_CHECKS
using UnityEngine;

namespace BachAta.Cheats
{
    /// <summary>
    /// Sets the saved scores aside, word for word, so tests start from an empty board, and puts them back. A copy
    /// already set aside is never written over.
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

            var records = PlayerPrefs.GetString(asideKey);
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
