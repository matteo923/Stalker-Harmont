using UnityEngine;

namespace Harmont.UI
{
    /// <summary>Réglages du retour visuel et sonore des dégâts (DamageFeedback).</summary>
    [CreateAssetMenu(menuName = "Harmont/UI/Feedback Config", fileName = "FeedbackConfig")]
    public sealed class FeedbackConfig : ScriptableObject
    {
        [Header("Global")]
        [Tooltip("Multiplie l'ensemble des effets (0 = désactivés).")]
        [Range(0f, 1f)] public float intensity = 1f;

        [Header("Coup reçu")]
        [Tooltip("Dégâts d'un coup qui donnent l'impulsion maximale ; les coups rapprochés s'additionnent.")]
        [Min(0.1f)] public float damageForFullHit = 20f;
        [Tooltip("Vignette ajoutée à pleine impulsion.")]
        [Range(0f, 1f)] public float hitVignette = 0.45f;
        [Tooltip("Retour de l'impulsion à zéro, en unités par seconde.")]
        [Min(0.01f)] public float hitDecay = 1.5f;
        public Color vignetteColor = new Color(0.45f, 0f, 0f, 1f);
        [Range(0f, 1f)] public float vignetteSmoothness = 0.6f;

        [Header("PV bas")]
        [Tooltip("PV sous lesquels la désaturation et le battement de coeur commencent.")]
        [Min(1f)] public float lowHealthThreshold = 35f;
        [Tooltip("Désaturation à 0 PV (ColorAdjustments.saturation, -100 = noir et blanc).")]
        [Range(-100f, 0f)] public float lowHealthSaturation = -70f;
        [Tooltip("Vignette permanente à 0 PV.")]
        [Range(0f, 1f)] public float lowHealthVignette = 0.3f;
        [Tooltip("Vitesse de montée et de disparition de l'effet PV bas, en unités par seconde.")]
        [Min(0.01f)] public float lowHealthFadeSpeed = 2f;

        [Header("Battement de coeur")]
        [Range(0f, 1f)] public float heartbeatVolume = 0.8f;
        [Tooltip("Hauteur (donc cadence) au seuil (x) et à 0 PV (y).")]
        public Vector2 heartbeatPitch = new Vector2(1f, 1.6f);

        [Header("Secousse caméra")]
        [Tooltip("Force de l'impulsion Cinemachine à pleine impulsion de coup.")]
        [Min(0f)] public float shakeForce = 0.5f;
        [Tooltip("Durée de la secousse, en secondes.")]
        [Min(0.01f)] public float shakeDuration = 0.25f;

        [Header("Vibration manette")]
        [Tooltip("Moteur basse fréquence à pleine impulsion de coup.")]
        [Range(0f, 1f)] public float rumbleLow = 0.6f;
        [Tooltip("Moteur haute fréquence à pleine impulsion de coup.")]
        [Range(0f, 1f)] public float rumbleHigh = 0.8f;
        [Tooltip("Durée de la vibration, en secondes (temps réel).")]
        [Min(0.01f)] public float rumbleDuration = 0.18f;

        [Header("Cicatrices psychologiques")]
        [Tooltip("Score de morale où l'effet est à son maximum ; il commence au seuil d'instabilité de MoralConfig.")]
        public float psychFullScore = 10f;
        [Tooltip("Inclinaison (Dutch) des caméras à plein effet, en degrés.")]
        [Range(0f, 15f)] public float psychMaxDutch = 4f;
        [Tooltip("Part de l'inclinaison qui ondule lentement autour de sa valeur.")]
        [Range(0f, 1f)] public float psychDutchWobble = 0.35f;
        [Tooltip("Fréquence de l'ondulation, en Hz.")]
        [Min(0f)] public float psychWobbleFrequency = 0.12f;
        [Tooltip("Intensité du grain 16 mm à plein effet (remplace celle de l'étalonnage, mélangée selon l'effet).")]
        [Range(0f, 1f)] public float psychGrainIntensity = 0.9f;
        [Tooltip("Réponse du grain à plein effet (bas = grain aussi dans les hautes lumières).")]
        [Range(0f, 1f)] public float psychGrainResponse = 0.5f;
        [Tooltip("Vitesse de montée et de retrait de l'effet, en unités par seconde.")]
        [Min(0.01f)] public float psychFadeSpeed = 0.25f;

        [Header("Volume")]
        [Tooltip("Priorité du Volume global dédié, au-dessus des autres.")]
        public float volumePriority = 100f;
    }
}
