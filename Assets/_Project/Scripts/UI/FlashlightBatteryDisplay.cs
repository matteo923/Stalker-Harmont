using Harmont.Items;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Jauge de batterie de la lampe : remplissage proportionnel à la charge, couleur d'alerte sous le seuil.
    /// Visible tant que la lampe est allumée ou que la batterie est faible ; clignote batterie vide.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class FlashlightBatteryDisplay : MonoBehaviour
    {
        [Tooltip("Lampe suivie ; cherchée dans la scène si vide.")]
        [SerializeField] Flashlight flashlight;
        [Tooltip("Rectangle de remplissage, étiré de 0 à 1 en largeur par ses ancres.")]
        [SerializeField] RectTransform fill;
        [SerializeField] Graphic fillGraphic;
        [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.8f);
        [SerializeField] Color lowColor = new Color(0.9f, 0.25f, 0.2f, 0.9f);
        [Tooltip("Fréquence de clignotement batterie vide, en Hz.")]
        [SerializeField, Min(0f)] float emptyBlinkRate = 2f;

        CanvasGroup _group;

        void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            _group.alpha = 0f;
        }

        void Start()
        {
            if (flashlight == null) flashlight = FindAnyObjectByType<Flashlight>();
        }

        void LateUpdate()
        {
            if (flashlight == null || !flashlight.HasBattery)
            {
                _group.alpha = 0f;
                return;
            }

            float charge = flashlight.Charge01;
            if (fill != null) fill.anchorMax = new Vector2(charge, fill.anchorMax.y);
            if (fillGraphic != null) fillGraphic.color = flashlight.IsBatteryLow ? lowColor : normalColor;

            float alpha = 0f;
            if (flashlight.IsBatteryEmpty)
                alpha = Mathf.Repeat(Time.unscaledTime * emptyBlinkRate, 1f) < 0.5f ? 1f : 0.2f;
            else if (flashlight.IsOn || flashlight.IsBatteryLow)
                alpha = 1f;
            _group.alpha = alpha;
        }
    }
}
