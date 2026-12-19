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

    /// <summary>Décharge répulsive (ArtifactRepulsor) : 0 charge = artefact sans décharge.</summary>
    [System.Serializable]
    public struct ArtifactRepulse
    {
        [Min(0), Tooltip("Décharges disponibles (0 = pas de décharge).")]
        public int charges;
        [Min(0f), Tooltip("Rayon de la décharge, en m.")]
        public float radius;
        [Min(0f), Tooltip("Force transmise aux cibles IRepellable.")]
        public float force;
        [Min(0f), Tooltip("Durée de la répulsion, en s.")]
        public float duration;
        [Min(0f), Tooltip("Intensité de pointe du flash.")]
        public float flashIntensity;
        [Min(0f), Tooltip("Durée du flash, en s.")]
        public float flashDuration;

        public bool IsRepulsor => charges > 0 && radius > 0f;
    }

    /// <summary>Artefact : objet d'inventaire avec origine, effet porté, rareté, lueur et décharge répulsive.</summary>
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
        [SerializeField, Tooltip("Décharge répulsive à l'utilisation (ArtifactRepulsor) ; 0 charge = aucune.")]
        ArtifactRepulse repulse;

        public ArtifactOrigin Origin => origin;
        public ArtifactRarity Rarity => rarity;
        public ArtifactWornEffect WornEffect => wornEffect;
        public Color GlowColor => glowColor;
        public float GlowRange => glowRange;
        public float GlowPulseHz => glowPulseHz;
        public ArtifactRepulse Repulse => repulse;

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
            repulse.charges = Mathf.Max(0, repulse.charges);
            repulse.radius = Mathf.Max(0f, repulse.radius);
            repulse.force = Mathf.Max(0f, repulse.force);
            repulse.duration = Mathf.Max(0f, repulse.duration);
            repulse.flashIntensity = Mathf.Max(0f, repulse.flashIntensity);
            repulse.flashDuration = Mathf.Max(0f, repulse.flashDuration);
        }
    }
}
