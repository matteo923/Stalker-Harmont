using System.Text;
using Harmont.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Charges HUD de l'artefact répulsif porté (ArtifactRepulsor.WornRepulsor) : nom, pastilles pleines/vides et
    /// rappel des touches. Masqué sans répulsif porté ; mis à jour au changement d'artefact porté et à chaque décharge.
    /// </summary>
    public sealed class ArtifactChargesDisplay : MonoBehaviour
    {
        [Tooltip("Répulsif suivi ; cherché dans la scène si vide.")]
        [SerializeField] ArtifactRepulsor repulsor;
        [Tooltip("Artefact porté suivi ; cherché dans la scène si vide.")]
        [SerializeField] ArtifactEquip equip;
        [SerializeField] Text label;
        [Tooltip("Format : {0} = nom de l'artefact, {1} = pastilles, {2} = charges restantes, {3} = charges max, {4} = touches (selon la disposition du clavier).")]
        [SerializeField] string format = "{0}  {1}   [{4}]";
        [Tooltip("Action project-wide dont les touches sont rappelées.")]
        [SerializeField] string actionPath = "Player/UseArtifact";
        [SerializeField] string fullCharge = "●";
        [SerializeField] string emptyCharge = "○";
        [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.85f);
        [SerializeField] Color emptyColor = new Color(0.9f, 0.25f, 0.2f, 0.9f);

        readonly StringBuilder _pips = new();
        bool _subscribed;
        string _keys = string.Empty;

        void Start()
        {
            InputAction action = InputSystem.actions != null ? InputSystem.actions.FindAction(actionPath) : null;
            if (action != null) _keys = action.GetBindingDisplayString();
            if (repulsor == null) repulsor = FindAnyObjectByType<ArtifactRepulsor>();
            if (equip == null && repulsor != null) equip = repulsor.GetComponent<ArtifactEquip>();
            if (equip == null) equip = FindAnyObjectByType<ArtifactEquip>();
            Subscribe();
        }

        void OnEnable()
        {
            if (repulsor != null || equip != null) Subscribe();
        }

        void OnDisable()
        {
            if (!_subscribed) return;
            if (repulsor != null)
            {
                repulsor.Discharged -= OnDischarged;
                repulsor.ChargesRestored -= Refresh;
            }
            if (equip != null) equip.Changed -= OnWornChanged;
            _subscribed = false;
        }

        void Subscribe()
        {
            if (!_subscribed)
            {
                if (repulsor != null)
                {
                    repulsor.Discharged += OnDischarged;
                    repulsor.ChargesRestored += Refresh;
                }
                if (equip != null) equip.Changed += OnWornChanged;
                _subscribed = true;
            }
            Refresh();
        }

        void OnDischarged(ArtifactData _, int __) => Refresh();
        void OnWornChanged(ArtifactData _) => Refresh();

        /// <summary>Texte affiché, vide si masqué (lecture pour les tests).</summary>
        public string Text => label != null && label.enabled ? label.text : string.Empty;

        void Refresh()
        {
            if (label == null) return;
            ArtifactData worn = repulsor != null ? repulsor.WornRepulsor : null;
            if (worn == null)
            {
                label.enabled = false;
                return;
            }

            int max = worn.Repulse.charges;
            int left = repulsor.ChargesLeft(worn);
            _pips.Clear();
            for (int i = 0; i < max; i++) _pips.Append(i < left ? fullCharge : emptyCharge);
            label.text = string.Format(format, worn.DisplayName, _pips, left, max, _keys);
            label.color = left > 0 ? normalColor : emptyColor;
            label.enabled = true;
        }
    }
}
