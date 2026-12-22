using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Réglages du buste penché sur le côté, communs au joueur et aux PNJ (<see cref="BodyLean"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Lean Config", fileName = "LeanConfig")]
    public sealed class LeanConfig : ScriptableObject
    {
        [Tooltip("Inclinaison du buste, en degrés, une fois penché à fond.")]
        [Range(0f, 45f)] public float angle = 30f;
        [Tooltip("Hauteur (m) autour de laquelle le buste s'incline, accordée à la pose : l'IA y calcule d'où ses yeux verront.")]
        [Min(0f)] public float pivotHeight = 1.25f;
        [Tooltip("Durée approximative (s) pour se pencher ou se redresser.")]
        [Min(0.01f)] public float duration = 0.25f;
        [Tooltip("Part de l'inclinaison que la tête compense pour rester droite.")]
        [Range(0f, 1f)] public float headLevel = 0.5f;
        [Tooltip("Décalage latéral (m) de la caméra du joueur, penché à fond.")]
        [Min(0f)] public float cameraShift = 0.45f;

        [Header("Place sur le côté")]
        [Tooltip("Layers qui empêchent de se pencher (exclure Player et NPC).")]
        public LayerMask obstacles = 1;
        [Tooltip("Rayon (m) à garder libre autour de la tête.")]
        [Min(0.01f)] public float clearance = 0.2f;

        /// <summary>Point du corps à <paramref name="height"/> m au-dessus des pieds, penché à fond vers <paramref name="side"/> (unitaire ; nul : debout).</summary>
        public Vector3 PointAt(Vector3 feet, float height, Vector3 side)
        {
            float above = height - pivotHeight;
            if (above <= 0f || side == Vector3.zero) return feet + Vector3.up * height;
            float radians = angle * Mathf.Deg2Rad;
            return feet + Vector3.up * (pivotHeight + above * Mathf.Cos(radians)) + side * (above * Mathf.Sin(radians));
        }
    }
}
