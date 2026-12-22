using Harmont.Combat;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>Réglages de comportement d'un Stalker hostile (<see cref="HostileStalkerAI"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/AI/Hostile Stalker Config", fileName = "HostileStalkerConfig")]
    public sealed class HostileStalkerConfig : ScriptableObject
    {
        [Header("Alerte")]
        [Tooltip("Secondes de recherche une fois arrivé à la dernière position connue.")]
        [Min(0f)] public float searchDuration = 10f;
        [Tooltip("Distance maximale (m) des endroits fouillés autour du point d'arrivée.")]
        [Min(0f)] public float searchRadius = 3f;
        [Tooltip("Secondes d'arrêt à chaque endroit fouillé.")]
        [Min(0f)] public float searchPause = 1f;

        [Header("Combat : distance")]
        [Tooltip("En dessous de cette distance (m) du joueur, il recule en visant.")]
        [Min(0f)] public float minCombatDistance = 6f;
        [Tooltip("Au-delà de cette distance (m) du joueur, il cesse de tirer et se rapproche.")]
        [Min(0f)] public float maxCombatDistance = 15f;
        [Tooltip("Secondes sans voir le joueur avant de passer en alerte à sa dernière position.")]
        [Min(0f)] public float loseSightDelay = 5f;

        [Header("Combat : couverture")]
        [Tooltip("Trajet maximal (m) vers une couverture (CoverPoint) ; 0 : il n'en cherche pas.")]
        [Min(0f)] public float coverSearchDistance = 12f;
        [Tooltip("Secondes à l'abri entre deux sorties.")]
        [Min(0f)] public float coverHideDuration = 2f;
        [Tooltip("Secondes à découvert, le temps de tirer.")]
        [Min(0f)] public float coverExposeDuration = 2.5f;

        [Header("Combat : cri")]
        [Tooltip("Cri poussé à chaque entrée en combat (vide : son provisoire).")]
        public AudioClip shoutClip;
        [Tooltip("Secondes entre le cri et le premier tir possible.")]
        [Min(0f)] public float shoutToShotDelay = 1.2f;

        [Header("Combat : tir")]
        [Tooltip("Arme : dégâts, portée, bruit, son et cadence maximale, équilibrés par CombatBalance (camp Enemy).")]
        public WeaponData weapon;
        [Tooltip("Layers arrêtant ses balles (Player compris, NPC exclu : ni lui ni ses alliés).")]
        public LayerMask shotMask = ~0;
        [Tooltip("Coups par minute, avant le multiplicateur de cadence de CombatBalance.")]
        [Min(1f)] public float shotsPerMinute = 50f;
        [Tooltip("Variation au hasard du délai entre deux coups (0,25 : ± 25 %).")]
        [Range(0f, 0.9f)] public float shotIntervalJitter = 0.25f;
        [Tooltip("Précision : demi-angle du cône de dispersion, en degrés (0 : parfaite).")]
        [Range(0f, 45f)] public float spreadDegrees = 4f;
        [Tooltip("Retard de la visée sur un joueur en mouvement (constante de temps, s) : courir fait manquer.")]
        [Min(0f)] public float aimLag = 0.35f;
        [Tooltip("Secondes de visée, arme épaulée, avant de pouvoir tirer.")]
        [Min(0f)] public float aimTime = 0.5f;

        [Header("Combat : escouade")]
        [Tooltip("Membres d'une même escouade (Squad) qui tirent en même temps, au plus.")]
        [Min(1)] public int squadMaxShooters = 2;

        [Header("Fuite")]
        [Tooltip("En dessous de cette part de ses PV, il lâche son arme et fuit ; 0 : jamais.")]
        [Range(0f, 1f)] public float fleeHealthRatio = 0.2f;
        [Tooltip("Il court jusqu'à cette distance (m) du joueur ou du dernier bruit.")]
        [Min(0f)] public float fleeDistance = 30f;
        [Tooltip("Longueur (m) de chaque étape de sa course.")]
        [Min(1f)] public float fleeStep = 12f;
        [Tooltip("Morale perdue par le joueur qui achève un fuyard.")]
        [Min(0f)] public float fleeingKillMoralLoss = 5f;
        [Tooltip("Raison inscrite dans l'historique de morale.")]
        public string fleeingKillReason = "Fuyard achevé";

        void OnValidate() => maxCombatDistance = Mathf.Max(maxCombatDistance, minCombatDistance);
    }
}
