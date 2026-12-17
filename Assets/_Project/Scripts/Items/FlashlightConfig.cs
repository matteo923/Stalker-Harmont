using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Réglages de la batterie de la lampe torche (autonomie, batterie faible, scintillement).</summary>
    [CreateAssetMenu(fileName = "FlashlightConfig", menuName = "Harmont/Items/Flashlight Config")]
    public sealed class FlashlightConfig : ScriptableObject
    {
        [Header("Batterie")]
        [Tooltip("Autonomie de la batterie pleine, en secondes d'éclairage.")]
        [Min(0.1f)] public float batteryCapacity = 600f;
        [Tooltip("Charge au démarrage, fraction de la capacité.")]
        [Range(0f, 1f)] public float startCharge = 1f;

        [Header("Batterie faible")]
        [Tooltip("Sous cette fraction de charge, la lampe faiblit et scintille.")]
        [Range(0f, 1f)] public float lowThreshold = 0.15f;
        [Tooltip("Intensité relative quand la batterie est vide (1 au seuil, interpolée en dessous).")]
        [Range(0f, 1f)] public float emptyIntensityFactor = 0.3f;
        [Tooltip("Délai aléatoire entre deux scintillements au seuil, en secondes (min, max).")]
        public Vector2 flickerIntervalAtThreshold = new Vector2(3f, 6f);
        [Tooltip("Délai aléatoire entre deux scintillements batterie presque vide, en secondes (min, max).")]
        public Vector2 flickerIntervalNearEmpty = new Vector2(0.4f, 1.2f);
        [Tooltip("Force du scintillement au seuil et batterie presque vide (0..1).")]
        public Vector2 flickerForce = new Vector2(0.4f, 0.9f);
        [Tooltip("Durée d'un scintillement, en secondes (min, max).")]
        public Vector2 flickerDuration = new Vector2(0.2f, 0.6f);
    }
}
