using UnityEngine;

namespace Harmont.AI
{
    /// <summary>Réglages de déplacement d'un type de PNJ (<see cref="NPCLocomotion"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/AI/NPC Locomotion Config", fileName = "NPCLocomotionConfig")]
    public sealed class NPCLocomotionConfig : ScriptableObject
    {
        [Header("Vitesses (m/s)")]
        [Min(0.1f)] public float walkSpeed = 1.6f;
        [Min(0.1f)] public float runSpeed = 3.6f;
        [Tooltip("Vitesse pendant la visée, à la marche comme à la course.")]
        [Min(0.1f)] public float aimSpeed = 1f;
        [Tooltip("Accélération et freinage, en m/s².")]
        [Min(0.1f)] public float acceleration = 8f;

        [Header("Rotation")]
        [Tooltip("Degrés par seconde vers la direction du chemin, ou vers le point visé.")]
        [Min(1f)] public float turnSpeed = 360f;
        [Tooltip("Hors visée : écart (degrés) entre l'avant du PNJ et le chemin jusqu'auquel il garde sa pleine vitesse.")]
        [Range(0f, 180f)] public float fullSpeedAngle = 30f;
        [Tooltip("Hors visée : écart (degrés) à partir duquel il s'arrête et pivote avant de repartir.")]
        [Range(1f, 180f)] public float pivotAngle = 90f;

        [Tooltip("Visée : écart (degrés) au-delà de 45° avant que les jambes changent de sens de marche (avant, côté, arrière).")]
        [Range(0f, 40f)] public float strafeHysteresis = 10f;

        [Header("Arrivée")]
        [Tooltip("Distance restante, en mètres, sous laquelle la destination est atteinte.")]
        [Min(0.01f)] public float arrivalTolerance = 0.1f;

        [Header("Animation")]
        [Tooltip("Amortissement en secondes de MoveX/MoveY.")]
        [Min(0f)] public float animationDampTime = 0.05f;
        [Tooltip("Cadence minimale de la marche ; en dessous, mélange avec la pose d'idle.")]
        [Range(0.1f, 1f)] public float animationMinCadence = 0.5f;
        [Tooltip("Cadence maximale de la marche ; au-delà, passage progressif à la course.")]
        [Range(1f, 3f)] public float animationMaxCadence = 1.2f;
        [Tooltip("Durée en secondes de l'apparition et de la disparition de la visée (couche UpperBody).")]
        [Min(0.01f)] public float aimBlendTime = 0.15f;
    }
}
