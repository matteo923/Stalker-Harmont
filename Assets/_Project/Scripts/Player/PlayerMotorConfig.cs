using UnityEngine;
using UnityEngine.Serialization;

namespace Harmont.Player
{
    /// <summary>Réglages de déplacement du joueur (capsule, marche, course, visée, rotation, gravité).</summary>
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
        [Tooltip("Hors visée : pas d'accélération tant que le cosinus entre l'avant du personnage et la direction voulue est sous ce seuil (0 = plus de 90° : il pivote d'abord). La vitesse acquise est gardée dans les virages.")]
        [Range(-1f, 1f)] public float accelerateFacingDot = 0f;
        [Tooltip("Secondes pendant lesquelles une direction relâchée est conservée (changement de touche au clavier sans couper la marche ni la course).")]
        [Min(0f)] public float moveInputGrace = 0.1f;

        [Header("Course")]
        [Tooltip("Vitesse de course en m/s, avant modificateurs (Run maintenu et déplacement dans n'importe quelle direction).")]
        [Min(0f)] public float runSpeed = 3.6f;
        [Tooltip("Amplitude minimale de Move, toutes directions, pour autoriser la course.")]
        [FormerlySerializedAs("runForwardThreshold")]
        [Range(0f, 1f)] public float runInputThreshold = 0.1f;
        [Tooltip("Rayon du bruit émis en courant, en mètres.")]
        [Min(0f)] public float runNoiseRadius = 8f;
        [Tooltip("Intervalle entre deux bruits de course, en secondes.")]
        [Min(0.01f)] public float runNoiseInterval = 0.4f;

        [Header("Visée")]
        [Tooltip("Vitesse en m/s pendant la visée (Aim maintenu), avant modificateurs. Course impossible.")]
        [Min(0f)] public float aimSpeed = 1f;

        [Header("Endurance")]
        [Tooltip("Secondes de course pour vider une jauge pleine.")]
        [Min(0.01f)] public float staminaRunDuration = 5f;
        [Tooltip("Secondes pour recharger une jauge vide (hors course).")]
        [Min(0.01f)] public float staminaRechargeDuration = 8f;
        [Tooltip("Après épuisement, fraction à retrouver avant de pouvoir recourir.")]
        [Range(0f, 1f)] public float staminaExhaustedThreshold = 0.2f;

        [Header("Charge (poids de l'inventaire)")]
        [Tooltip("Fraction du poids maximal de l'inventaire au-delà de laquelle le joueur est surchargé.")]
        [Range(0f, 1f)] public float overloadThreshold = 0.8f;
        [Tooltip("Multiplicateur de vitesse en surcharge (0,75 = -25 %).")]
        [Range(0f, 1f)] public float overloadSpeedMultiplier = 0.75f;

        [Header("Rotation")]
        [Tooltip("Degrés par seconde pour s'orienter vers la direction de déplacement.")]
        [Min(0f)] public float rotationSpeed = 540f;

        [Header("Animation")]
        [Tooltip("Amortissement en secondes des paramètres MoveX/MoveY de l'Animator (PlayerAnimator).")]
        [Min(0f)] public float animationDampTime = 0.1f;
        [Tooltip("Cadence minimale de la marche ralentie sous sa vitesse naturelle (PlayerAnimator) ; en dessous, mélange avec la pose d'idle.")]
        [Range(0.1f, 1f)] public float animationMinCadence = 0.5f;
        [Tooltip("Cadence maximale de la marche accélérée au-dessus de sa vitesse naturelle (PlayerAnimator) ; au-delà, l'allure passe progressivement de la marche à la course. Bas : la foulée de course apparaît dès le début de l'accélération au lieu d'une marche pressée.")]
        [Range(1f, 3f)] public float animationMaxCadence = 1.2f;

        [Header("Haut du corps (visée, lancer)")]
        [Tooltip("Durée en secondes de l'apparition et de la disparition de la couche UpperBody (PlayerAnimator).")]
        [Min(0.01f)] public float upperBodyBlendTime = 0.15f;
        [Tooltip("Poids global de l'orientation vers la cible (OnAnimatorIK) quand la couche UpperBody est pleine.")]
        [Range(0f, 1f)] public float lookAtWeight = 1f;
        [Tooltip("Part du buste dans l'orientation vers la cible.")]
        [Range(0f, 1f)] public float lookAtBodyWeight = 0.6f;
        [Tooltip("Part de la tête dans l'orientation vers la cible.")]
        [Range(0f, 1f)] public float lookAtHeadWeight = 0.9f;
        [Tooltip("Limite de rotation (0 = libre, 1 = aucune) de l'orientation vers la cible.")]
        [Range(0f, 1f)] public float lookAtClamp = 0.5f;
        [Tooltip("Arme en main : part de l'angle de visée vertical prise par le buste, le reste par les bras (WeaponAimRig).")]
        [Range(0f, 1f)] public float aimTorsoShare = 0.6f;
        [Tooltip("Arme en main : distance minimale en mètres du point vers lequel le canon s'oriente (évite de loucher sur un obstacle proche).")]
        [Min(0.5f)] public float aimMinDistance = 4f;
        [Tooltip("Pas chassés, en visée ou penché : part de la rotation du bassin du clip annulée, pieds en place (StrafeStance).")]
        [Range(0f, 1f)] public float strafePelvisTurn = 0.5f;
        [Tooltip("Pas chassés, en visée ou penché : part de la rotation du bassin du clip que le buste garde (0 = toujours de face).")]
        [Range(0f, 1f)] public float strafeTorsoFollow = 0.15f;
        [Tooltip("Intervalle minimal en secondes entre deux animations de coup reçu (état Hit).")]
        [Min(0f)] public float hitMinInterval = 1f;

        [Header("Gravité")]
        public float gravity = -20f;
        [Tooltip("Vitesse verticale maintenue au sol pour rester collé aux pentes.")]
        public float groundedForce = -2f;
    }
}
