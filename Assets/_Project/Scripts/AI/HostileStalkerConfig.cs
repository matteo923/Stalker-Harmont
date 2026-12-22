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
    }
}
