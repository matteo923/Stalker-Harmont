using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>Réglages communs d'une anomalie : volume de déclenchement, layer, durées des états.</summary>
    [CreateAssetMenu(fileName = "AnomalyConfig", menuName = "Harmont/Anomalies/Anomaly Config")]
    public class AnomalyConfig : ScriptableObject
    {
        /// <summary>Taille minimale du volume de déclenchement sur chaque axe, en m.</summary>
        public const float MinTriggerSize = 1f;

        [Header("Volume")]
        [Tooltip("Taille du volume trigger (BoxCollider), en m ; au moins 1 m sur chaque axe.")]
        public Vector3 triggerSize = new(3f, 2f, 3f);
        [Tooltip("Centre du volume, en coordonnées locales.")]
        public Vector3 triggerCenter = new(0f, 1f, 0f);
        [Tooltip("Layer de l'anomalie.")]
        public string layerName = "Anomaly";

        [Header("États")]
        [Tooltip("Durée de l'état Triggered avant de passer en Recovering, en s (0 = jusqu'à BeginRecovery).")]
        [Min(0f)] public float triggeredDuration = 1f;
        [Tooltip("Durée de l'état Recovering avant le retour en Idle, en s.")]
        [Min(0f)] public float recoveryDuration = 3f;

        /// <summary>Taille du volume bornée à <see cref="MinTriggerSize"/> sur chaque axe.</summary>
        public Vector3 ClampedTriggerSize => Vector3.Max(triggerSize, Vector3.one * MinTriggerSize);

        protected virtual void OnValidate() => triggerSize = ClampedTriggerSize;
    }
}
