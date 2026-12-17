using UnityEngine;

namespace Harmont.Player
{
    /// <summary>Réglages de déplacement du joueur (capsule, marche, rotation, gravité).</summary>
    [CreateAssetMenu(fileName = "PlayerMotorConfig", menuName = "Harmont/Player/Motor Config")]
    public sealed class PlayerMotorConfig : ScriptableObject
    {
        [Header("Capsule (CharacterController)")]
        [Min(0.1f)] public float height = 1.8f;
        [Min(0.05f)] public float radius = 0.3f;

        [Header("Marche")]
        [Tooltip("Vitesse de marche en m/s, avant modificateurs.")]
        [Min(0f)] public float walkSpeed = 1.6f;
        [Tooltip("m/s² quand une direction est donnée.")]
        [Min(0f)] public float acceleration = 8f;
        [Tooltip("m/s² quand il n'y a plus d'entrée.")]
        [Min(0f)] public float deceleration = 12f;

        [Header("Rotation")]
        [Tooltip("Degrés par seconde pour s'orienter vers la direction de déplacement.")]
        [Min(0f)] public float rotationSpeed = 540f;

        [Header("Gravité")]
        public float gravity = -20f;
        [Tooltip("Vitesse verticale maintenue au sol pour rester collé aux pentes.")]
        public float groundedForce = -2f;
    }
}
