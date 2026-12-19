using System;
using System.Collections.Generic;
using LunarDeploy.Effects;
using LunarDeploy.Presentation.Localization;
using Shared.Localization;
using TMPro;
using Unity.Entities;
using UnityEngine;

namespace LunarDeploy.Presentation.Hud
{
    /// <summary>
    /// Floating score labels where enemies die: each pops in with an overshoot, drifts up and fades.
    /// Reads the <see cref="ScorePopup"/> ring by sequence number, so it never writes to the
    /// simulation. Labels are pooled; when every one is busy, the oldest is reused. A pickup's words come from the
    /// string tables, turned once per language into TextMesh Pro's own <c>{0}</c> templates, so writing a label
    /// builds no string.
    /// </summary>
    public class ScorePopups : MonoBehaviour
    {
        [SerializeField] private TMP_Text template;
        [SerializeField, Min(1)] private int poolSize = 24;
        [SerializeField, Min(0.1f)] private float lifetime = 0.9f;

        [Tooltip("How far a label drifts up over its life, in canvas units.")]
        [SerializeField] private float rise = 70f;

        [Tooltip("Fraction of the life spent popping in.")]
        [SerializeField, Range(0.05f, 0.5f)] private float popIn = 0.18f;

        [Tooltip("Fraction of the life after which the label starts fading.")]
        [SerializeField, Range(0f, 1f)] private float fadeFrom = 0.55f;

        [SerializeField] private Color scoreColor = new(1f, 0.75f, 0.15f);
        [SerializeField] private Color healColor = new(0.2f, 1f, 0.4f);
        [SerializeField] private Color powerColor = new(0.2f, 0.75f, 1f);
        [SerializeField] private Color shieldColor = new(0.45f, 0.85f, 1f);

        private readonly List<Label> labels = new();

        private string powerTemplate = "{0}";
        private string maxPower = string.Empty;
        private string shieldTemplate = "{0}";
        private string maxShield = string.Empty;
        private IDisposable language;
        private RectTransform area;
        private Camera view;
        private World world;
        private EntityQuery popupQuery;
        private int lastSequence;

        private void Awake()
        {
            area = (RectTransform)transform;
            template.gameObject.SetActive(false);
            for (var i = 0; i < poolSize; i++)
            {
                var text = Instantiate(template, area);
                labels.Add(new Label { Text = text, Age = float.MaxValue });
            }

            world = World.DefaultGameObjectInjectionWorld;
            popupQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ScorePopup>());
        }

        private void OnEnable()
        {
            language = LocalizerHost.Watch(ReadWords);
        }

        private void LateUpdate()
        {
            view = view != null ? view : Camera.main;
            ShowNew();
            Animate(Time.deltaTime);
        }

        private void OnDisable()
        {
            language?.Dispose();
            language = null;
        }

        private void OnDestroy()
        {
            if (world != null && world.IsCreated)
            {
                popupQuery.Dispose();
            }
        }

        /// <summary>Overshoots past 1 and settles back: the "pop" in pop-in.</summary>
        internal static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            var u = t - 1f;
            return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
        }

        /// <summary>A table's template with one named value, as TextMesh Pro's <c>{0}</c> template for that value.</summary>
        internal static string TmpTemplate(string template, string name)
        {
            return template.Replace("{" + name + "}", "{0}");
        }

        private void ShowNew()
        {
            if (view == null || !popupQuery.TryGetSingletonEntity<ScorePopup>(out var effects))
            {
                return;
            }

            var popups = world.EntityManager.GetBuffer<ScorePopup>(effects, true);
            for (var i = 0; i < popups.Length; i++)
            {
                if (popups[i].Sequence > lastSequence)
                {
                    Spawn(popups[i]);
                    lastSequence = popups[i].Sequence;
                }
            }
        }

        private void Spawn(in ScorePopup popup)
        {
            var label = Oldest();
            var screen = view.WorldToScreenPoint(new Vector3(popup.Position.x, popup.Position.y, 0f));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, view, out var local);

            label.Origin = local;
            label.Age = 0f;
            Write(label.Text, popup);
            label.Text.gameObject.SetActive(true);
        }

        private void Write(TMP_Text text, in ScorePopup popup)
        {
            switch (popup.Kind)
            {
                case PopupKind.Heal:
                    text.color = healColor;
                    text.SetText("+{0}", popup.Value);
                    break;
                case PopupKind.PowerUp:
                    text.color = powerColor;
                    text.SetText(powerTemplate, popup.Value);
                    break;
                case PopupKind.MaxPower:
                    text.color = powerColor;
                    text.SetText(maxPower);
                    break;
                case PopupKind.ShieldUp:
                    text.color = shieldColor;
                    text.SetText(shieldTemplate, popup.Value);
                    break;
                case PopupKind.MaxShield:
                    text.color = shieldColor;
                    text.SetText(maxShield);
                    break;
                default:
                    text.color = scoreColor;
                    text.SetText("{0}", popup.Value);
                    break;
            }
        }

        private void ReadWords(ILocalizer localizer)
        {
            powerTemplate = TmpTemplate(localizer.Get(LocalizationKeys.Popup.Power), LocalizationArgs.Value);
            maxPower = localizer.Get(LocalizationKeys.Popup.MaxPower);
            shieldTemplate = TmpTemplate(localizer.Get(LocalizationKeys.Popup.Shield), LocalizationArgs.Value);
            maxShield = localizer.Get(LocalizationKeys.Popup.MaxShield);
        }

        private Label Oldest()
        {
            var oldest = labels[0];
            foreach (var label in labels)
            {
                if (label.Age > oldest.Age)
                {
                    oldest = label;
                }
            }

            return oldest;
        }

        private void Animate(float deltaTime)
        {
            foreach (var label in labels)
            {
                if (label.Age >= lifetime)
                {
                    continue;
                }

                label.Age += deltaTime;
                if (label.Age >= lifetime)
                {
                    label.Text.gameObject.SetActive(false);
                    continue;
                }

                var t = label.Age / lifetime;
                var drift = 1f - (1f - t) * (1f - t) * (1f - t);
                label.Text.rectTransform.anchoredPosition = label.Origin + new Vector2(0f, rise * drift);
                label.Text.rectTransform.localScale = Vector3.one * EaseOutBack(Mathf.Min(1f, t / popIn));
                // CanvasRenderer alpha fades without rebuilding the text mesh.
                label.Text.canvasRenderer.SetAlpha(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeFrom, 1f, t)));
            }
        }

        private sealed class Label
        {
            public TMP_Text Text;
            public Vector2 Origin;
            public float Age;
        }
    }
}
