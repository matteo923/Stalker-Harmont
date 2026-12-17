using Harmont.Items;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Compteur HUD des boulons (mis à jour sur BoltPouch.Changed) et jauge de charge du lancer,
    /// visible seulement pendant le maintien de ThrowBolt (BoltThrower.IsCharging).
    /// </summary>
    public sealed class BoltCounter : MonoBehaviour
    {
        [Tooltip("Sacoche suivie ; cherchée dans la scène si vide.")]
        [SerializeField] BoltPouch pouch;
        [Tooltip("Lanceur suivi ; cherché dans la scène si vide.")]
        [SerializeField] BoltThrower thrower;
        [SerializeField] Text countLabel;
        [Tooltip("Format du compteur : {0} = nombre, {1} = maximum.")]
        [SerializeField] string countFormat = "Boulons  {0}";
        [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.85f);
        [SerializeField] Color emptyColor = new Color(0.9f, 0.25f, 0.2f, 0.9f);
        [Tooltip("Groupe de la jauge de charge, masqué hors charge.")]
        [SerializeField] CanvasGroup chargeGroup;
        [Tooltip("Rectangle de remplissage, étiré de 0 à 1 en largeur par ses ancres.")]
        [SerializeField] RectTransform chargeFill;

        bool subscribed;

        void Start()
        {
            if (pouch == null) pouch = FindAnyObjectByType<BoltPouch>();
            if (thrower == null) thrower = FindAnyObjectByType<BoltThrower>();
            Subscribe();
            if (chargeGroup != null) chargeGroup.alpha = 0f;
        }

        void OnEnable()
        {
            if (pouch != null) Subscribe();
        }

        void OnDisable()
        {
            if (subscribed && pouch != null) pouch.Changed -= OnCountChanged;
            subscribed = false;
        }

        void Subscribe()
        {
            if (pouch == null)
            {
                if (countLabel != null) countLabel.enabled = false;
                return;
            }
            if (!subscribed)
            {
                pouch.Changed += OnCountChanged;
                subscribed = true;
            }
            OnCountChanged(pouch.Count);
        }

        void OnCountChanged(int count)
        {
            if (countLabel == null) return;
            countLabel.enabled = true;
            countLabel.text = string.Format(countFormat, count, pouch != null ? pouch.Max : 0);
            countLabel.color = count > 0 ? normalColor : emptyColor;
        }

        void LateUpdate()
        {
            if (chargeGroup == null) return;
            bool charging = thrower != null && thrower.IsCharging;
            chargeGroup.alpha = charging ? 1f : 0f;
            if (charging && chargeFill != null)
                chargeFill.anchorMax = new Vector2(thrower.Charge, chargeFill.anchorMax.y);
        }
    }
}
