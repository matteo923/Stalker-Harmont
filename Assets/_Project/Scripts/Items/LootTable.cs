using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Ligne d'une table de butin : un objet, sa chance d'apparaître et sa quantité (bornes incluses).</summary>
    [Serializable]
    public struct LootTableEntry
    {
        public ItemData item;
        [Range(0f, 1f), Tooltip("Chance d'apparaître : 0 = jamais, 1 = toujours.")]
        public float chance;
        [Min(1)] public int minAmount;
        [Min(1)] public int maxAmount;
    }

    /// <summary>
    /// Table de butin : chaque ligne est tirée indépendamment des autres. Même table et même graine = même butin.
    /// Le résultat se donne tel quel à <see cref="LootContainer.SetContents"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Loot Table", fileName = "LootTable")]
    public sealed class LootTable : ScriptableObject
    {
        [SerializeField] List<LootTableEntry> entries = new List<LootTableEntry>();
        [SerializeField, Tooltip("Graine de Roll() ; pour varier d'un corps ou d'une caisse à l'autre, passer une graine à Roll(graine).")]
        int seed;

        public IReadOnlyList<LootTableEntry> Entries => entries;
        public int Seed => seed;

        /// <summary>Tire le butin avec la graine de la table.</summary>
        public List<LootEntry> Roll() => Roll(seed);

        /// <summary>Tire le butin avec une graine donnée, sans toucher à l'état de la table.</summary>
        public List<LootEntry> Roll(int rollSeed)
        {
            var random = new System.Random(rollSeed);
            var loot = new List<LootEntry>();
            foreach (LootTableEntry entry in entries)
            {
                // Toujours deux tirages par ligne : changer une chance ne décale pas le butin des lignes suivantes.
                double chanceRoll = random.NextDouble();
                double amountRoll = random.NextDouble();
                if (entry.item == null || chanceRoll >= entry.chance) continue;

                int min = Mathf.Max(1, entry.minAmount);
                int max = Mathf.Max(min, entry.maxAmount);
                loot.Add(new LootEntry(entry.item, min + (int)(amountRoll * (max - min + 1))));
            }
            return loot;
        }

        void OnValidate()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                LootTableEntry entry = entries[i];
                entry.minAmount = Mathf.Max(1, entry.minAmount);
                entry.maxAmount = Mathf.Max(entry.minAmount, entry.maxAmount);
                entries[i] = entry;
            }
        }
    }
}
