using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Anomalie dans laquelle un artefact se forme.</summary>
    public enum ArtifactOrigin
    {
        Gravite,
        Gelee,
        CheveuxDAnge
    }

    /// <summary>Rareté d'un artefact.</summary>
    public enum ArtifactRarity
    {
        Commun,
        Rare,
        Unique
    }

    /// <summary>Effet porté : modificateurs appliqués tant que l'artefact est équipé.</summary>
    [System.Serializable]
    public struct ArtifactWornEffect
    {
        [Tooltip("Poids transportable en plus, en kg (négatif = en moins).")]
        public float carryWeightBonusKg;
        [Tooltip("PV rendus par seconde (négatif = PV perdus).")]
        public float healthPerSecond;
        [Tooltip("Multiplicateur de récupération d'endurance (1 = neutre).")]
        public float staminaRegenMultiplier;
        [Range(0f, 1f), Tooltip("Part des dégâts de brûlure ignorée.")]
        public float burnResistance;
        [Range(0f, 1f), Tooltip("Part des dégâts physiques (chocs, coups) ignorée.")]
        public float impactResistance;
        [Tooltip("Multiplicateur de consommation de la batterie de la lampe (1 = neutre).")]
        public float flashlightDrainMultiplier;
        [Tooltip("Multiplicateur du rayon de bruit des pas (1 = neutre).")]
        public float footstepNoiseMultiplier;
        [Tooltip("Multiplicateur de vitesse de déplacement (1 = neutre).")]
        public float moveSpeedMultiplier;

        public static ArtifactWornEffect Neutral => new ArtifactWornEffect
        {
            staminaRegenMultiplier = 1f,
            flashlightDrainMultiplier = 1f,
            footstepNoiseMultiplier = 1f,
            moveSpeedMultiplier = 1f
        };
    }

    /// <summary>Artefact : objet d'inventaire avec origine, effet porté, rareté et lueur.</summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Artifact", fileName = "Artifact")]
    public sealed class ArtifactData : ItemData
    {
        [Header("Artefact")]
        [SerializeField] ArtifactOrigin origin;
        [SerializeField] ArtifactRarity rarity = ArtifactRarity.Commun;
        [SerializeField] ArtifactWornEffect wornEffect = ArtifactWornEffect.Neutral;
        [SerializeField, ColorUsage(false, true), Tooltip("Couleur HDR de la lueur.")]
        Color glowColor = Color.white;
        [SerializeField, Min(0f), Tooltip("Portée de la lumière émise, en m.")]
        float glowRange = 1.5f;
        [SerializeField, Min(0f), Tooltip("Pulsations de la lueur par seconde (0 = fixe).")]
        float glowPulseHz = 0.5f;

        public ArtifactOrigin Origin => origin;
        public ArtifactRarity Rarity => rarity;
        public ArtifactWornEffect WornEffect => wornEffect;
        public Color GlowColor => glowColor;
        public float GlowRange => glowRange;
        public float GlowPulseHz => glowPulseHz;

        protected override void OnValidate()
        {
            base.OnValidate();
            wornEffect.staminaRegenMultiplier = Mathf.Max(0f, wornEffect.staminaRegenMultiplier);
            wornEffect.burnResistance = Mathf.Clamp01(wornEffect.burnResistance);
            wornEffect.impactResistance = Mathf.Clamp01(wornEffect.impactResistance);
            wornEffect.flashlightDrainMultiplier = Mathf.Max(0f, wornEffect.flashlightDrainMultiplier);
            wornEffect.footstepNoiseMultiplier = Mathf.Max(0f, wornEffect.footstepNoiseMultiplier);
            wornEffect.moveSpeedMultiplier = Mathf.Max(0f, wornEffect.moveSpeedMultiplier);
            glowRange = Mathf.Max(0f, glowRange);
            glowPulseHz = Mathf.Max(0f, glowPulseHz);
        }
    }
}
