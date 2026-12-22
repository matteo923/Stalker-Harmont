using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Réglages de l'effondrement d'un corps (<see cref="Ragdoll"/>), communs au joueur et aux PNJ.</summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Ragdoll Config", fileName = "RagdollConfig")]
    public sealed class RagdollConfig : ScriptableObject
    {
        [Header("Tonus : le corps résiste un instant, puis lâche")]
        [Tooltip("Secondes avant que les muscles du buste, du cou et des bras ne tiennent plus rien.")]
        [Min(0.01f)] public float bodyToneDuration = 0.7f;
        [Tooltip("Secondes avant que les jambes ne tiennent plus rien.")]
        [Min(0.01f)] public float legToneDuration = 0.55f;
        [Tooltip("Force de ce tonus (1 : de quoi freiner la chute, sans tenir debout).")]
        [Min(0f)] public float toneStrength = 1f;
        [Tooltip("Flexion (degrés) vers laquelle cèdent les genoux ; les hanches et le buste suivent.")]
        [Range(0f, 120f)] public float kneeBuckle = 40f;
        [Tooltip("Part de hasard sur la durée du tonus et la flexion de chaque jambe : deux morts ne se ressemblent pas.")]
        [Range(0f, 0.9f)] public float variation = 0.6f;

        [Header("Élan")]
        [Tooltip("Impulsion (N·s) de la balle mortelle, à l'endroit touché.")]
        [Min(0f)] public float hitImpulse = 45f;
        [Tooltip("Variation maximale de vitesse (m/s) du membre touché ; le reste de l'impulsion passe au buste.")]
        [Min(0f)] public float maxHitSpeed = 3f;
        [Tooltip("Part gardée de la vitesse du corps à l'instant de la mort.")]
        [Range(0f, 1f)] public float inheritedVelocity = 1f;

        [Header("Chair")]
        [Tooltip("Frottement des articulations, tonus éteint : évite l'effet pantin.")]
        [Min(0f)] public float jointDamping = 1f;
        [Min(0f)] public float linearDamping = 0.05f;
        [Min(0f)] public float angularDamping = 0.3f;

        [Header("Fin de la chute")]
        [Tooltip("Vitesse (m/s) sous laquelle le corps est considéré immobile.")]
        [Min(0.01f)] public float settleSpeed = 0.2f;
        [Tooltip("Secondes au bout desquelles la chute est finie, même si le corps bouge encore.")]
        [Min(0.5f)] public float maxFallDuration = 2.6f;
    }
}
