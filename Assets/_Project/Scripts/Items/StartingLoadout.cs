using System;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Équipement de départ posé par une scène de test : au réveil, ajoute ses objets à l'inventaire du joueur
    /// puis porte l'artefact indiqué (<see cref="ArtifactEquip"/>). En Awake, avant que le
    /// CheckpointSystem n'enregistre l'état de départ.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartingLoadout : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public ItemData item;
            [Min(1)] public int amount;
        }

        [SerializeField, Tooltip("Objets ajoutés à l'inventaire au démarrage.")]
        Entry[] items = Array.Empty<Entry>();

        [SerializeField, Tooltip("Artefact porté au démarrage (ajouté à l'inventaire s'il n'y est pas) ; vide = aucun.")]
        ArtifactData wornArtifact;

        void Awake()
        {
            var inventory = GetComponent<InventoryManager>();
            if (inventory == null)
            {
                Debug.LogError("[Items] StartingLoadout sans InventoryManager.", this);
                return;
            }

            foreach (Entry entry in items)
            {
                if (entry.item != null && !inventory.TryAdd(entry.item, Mathf.Max(1, entry.amount)))
                    Debug.LogWarning($"[Items] StartingLoadout : pas de place pour {entry.item.name}.", this);
            }

            if (wornArtifact == null) return;
            if (inventory.Count(wornArtifact) == 0 && !inventory.TryAdd(wornArtifact))
            {
                Debug.LogWarning($"[Items] StartingLoadout : pas de place pour {wornArtifact.name}.", this);
                return;
            }
            var equip = GetComponentInChildren<ArtifactEquip>();
            if (equip == null || !equip.Equip(wornArtifact))
                Debug.LogWarning($"[Items] StartingLoadout : impossible de porter {wornArtifact.name}.", this);
        }
    }
}
