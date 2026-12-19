using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// One row of the language list: AUTO, or a language in its own words and its own script's font, framed and lit
    /// when it is the player's choice. <see cref="LanguageMenuView"/> copies a hidden template row for each.
    /// </summary>
    public class LanguageRowView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private TMP_Text label;
        [Tooltip("Shown around the row that is the choice.")]
        [SerializeField] private GameObject chosenFrame;
        [SerializeField] private Color color = new(0.8f, 0.9f, 1f, 0.85f);
        [SerializeField] private Color chosenColor = new(0.2f, 0.75f, 1f, 1f);

        private Face face;

        internal event Action Pressed;

        /// <summary>The row's own font, whatever script font it shows now: the face a script font is picked for.</summary>
        internal TMP_FontAsset OwnFont => face.Font != null ? face.Font : label.font;

        private void Awake()
        {
            button.onClick.AddListener(() => Pressed?.Invoke());
        }

        /// <summary>Writes the row. A null font leaves the row's own; a script font keeps the row's look on it.</summary>
        internal void Show(string text, TMP_FontAsset font, bool chosen)
        {
            gameObject.SetActive(true);
            Write(text, font);
            chosenFrame.SetActive(chosen);
            label.color = chosen ? chosenColor : color;
        }

        // A script font takes the label's own material's look (its glow) the way TextMesh Pro gives it to a fallback
        // font, so a row in Korean is drawn as one in English.
        private void Write(string text, TMP_FontAsset font)
        {
            if (face.Font == null)
            {
                face = new Face(label.font, label.fontSharedMaterial, label.font);
            }

            var wanted = font != null ? font : face.Font;
            if (wanted != face.Shown)
            {
                label.font = wanted;
                label.fontSharedMaterial = font != null
                    ? TMP_MaterialManager.GetFallbackMaterial(face.Material, font.material)
                    : face.Material;
                face = new Face(face.Font, face.Material, wanted);
            }

            label.SetText(text);
        }

        // The label's own font and material, and the font it shows now.
        private readonly struct Face
        {
            internal readonly TMP_FontAsset Font;
            internal readonly Material Material;
            internal readonly TMP_FontAsset Shown;

            internal Face(TMP_FontAsset font, Material material, TMP_FontAsset shown)
            {
                Font = font;
                Material = material;
                Shown = shown;
            }
        }
    }
}
