using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Harmont.AI
{
    /// <summary>Situations où un PNJ parle.</summary>
    public enum NPCBarkSituation
    {
        Alert,
        Combat,
        Flee,
        Plea,
    }

    /// <summary>Répliques d'un type de PNJ, par situation, et leur affichage en sous-titre (<see cref="NPCBarks"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/AI/NPC Bark Set", fileName = "NPCBarks")]
    public sealed class NPCBarkSet : ScriptableObject
    {
        [Tooltip("Nom affiché devant la réplique ; vide : aucun.")]
        public string speakerName;
        [Min(0.1f), Tooltip("Durée d'affichage d'une réplique, en s.")]
        public float duration = 3f;
        [Min(0f), Tooltip("Distance (m) au-delà de laquelle le joueur n'entend pas la réplique.")]
        public float audibleDistance = 30f;

        [Header("Répliques : au moins deux par situation, pour ne pas se répéter ; aucune : il se tait")]
        public string[] alert = Array.Empty<string>();
        public string[] combat = Array.Empty<string>();
        public string[] flee = Array.Empty<string>();
        public string[] plea = Array.Empty<string>();

        public string[] Lines(NPCBarkSituation situation) => situation switch
        {
            NPCBarkSituation.Alert => alert,
            NPCBarkSituation.Combat => combat,
            NPCBarkSituation.Flee => flee,
            NPCBarkSituation.Plea => plea,
            _ => throw new ArgumentOutOfRangeException(nameof(situation), situation, null),
        };

        /// <summary>Réplique au hasard, autre que <paramref name="previous"/> si la situation en compte plusieurs ; null s'il n'y en a pas.</summary>
        public string Pick(NPCBarkSituation situation, string previous)
        {
            string[] lines = Lines(situation);
            if (lines == null || lines.Length == 0) return null;
            int last = Array.IndexOf(lines, previous);
            return last < 0 ? lines[Random.Range(0, lines.Length)]
                : lines[(last + Random.Range(1, lines.Length)) % lines.Length];
        }
    }
}
