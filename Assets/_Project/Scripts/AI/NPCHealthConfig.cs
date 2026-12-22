using UnityEngine;

namespace Harmont.AI
{
    /// <summary>Réglages de santé d'un type de PNJ (<see cref="NPCHealth"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/AI/NPC Health Config", fileName = "NPCHealthConfig")]
    public sealed class NPCHealthConfig : ScriptableObject
    {
        [Min(1f), Tooltip("Points de vie au départ.")]
        public float maxHealth = 100f;
        [Min(1f), Tooltip("Multiplicateur des dégâts physiques reçus à la tête.")]
        public float headMultiplier = 2f;
    }
}
