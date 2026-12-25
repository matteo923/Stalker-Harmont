using System;
using System.Collections.Generic;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Pile d'un objet posée dans l'inventaire, à partir de la case <see cref="Slot"/>.</summary>
    public sealed class InventoryStack
    {
        public ItemData Item { get; }
        public int Slot { get; internal set; }
        public int Amount { get; internal set; }
        public float WeightKg => Item.WeightKg * Amount;

        internal InventoryStack(ItemData item, int slot, int amount)
        {
            Item = item;
            Slot = slot;
            Amount = amount;
        }
    }

    /// <summary>Copie figée du contenu d'un inventaire (objet, case de départ, quantité de chaque pile).</summary>
    public sealed class InventorySnapshot
    {
        public readonly struct Entry
        {
            public readonly ItemData Item;
            public readonly int Slot;
            public readonly int Amount;

            public Entry(ItemData item, int slot, int amount)
            {
                Item = item;
                Slot = slot;
                Amount = amount;
            }
        }

        public IReadOnlyList<Entry> Entries { get; }

        internal InventorySnapshot(List<Entry> entries) => Entries = entries;
    }

    /// <summary>
    /// Cœur de l'inventaire, sans UI : cases (<see cref="InventoryConfig.slotCount"/>), objets de 1 ou 2 cases
    /// contiguës sur une même rangée, piles bornées par <see cref="ItemData.MaxStack"/>, poids plafonné.
    /// <see cref="TryAdd"/>, <see cref="Remove"/> et <see cref="TryMove"/> sont tout-ou-rien ; <see cref="OnChanged"/> est levé après chaque modification.
    /// </summary>
    public class InventoryManager : MonoBehaviour, ISaveable
    {
        const float WeightEpsilon = 1e-4f;

        [SerializeField] InventoryConfig config;

        readonly List<InventoryStack> stacks = new List<InventoryStack>();
        InventoryStack[] occupancy;
        float totalWeight;
        float bonusWeight;

        /// <summary>Levé après chaque ajout ou retrait effectif.</summary>
        public event Action OnChanged;

        public InventoryConfig Config { get { EnsureInitialized(); return config; } }
        public int SlotCount { get { EnsureInitialized(); return occupancy.Length; } }
        /// <summary>Poids maximal : celui de la configuration plus le bonus (<see cref="SetBonusWeight"/>).</summary>
        public float MaxWeightKg => Mathf.Max(0f, Config.maxWeightKg + bonusWeight);
        /// <summary>Poids transportable en plus de la configuration (artefact porté), en kg.</summary>
        public float BonusWeightKg => bonusWeight;
        public float TotalWeightKg { get { EnsureInitialized(); return totalWeight; } }
        public IReadOnlyList<InventoryStack> Stacks { get { EnsureInitialized(); return stacks; } }

        void Awake() => EnsureInitialized();

        /// <summary>Remplace la configuration et vide l'inventaire.</summary>
        public void Initialize(InventoryConfig newConfig)
        {
            config = newConfig;
            occupancy = null;
            EnsureInitialized();
        }

        /// <summary>
        /// Fixe le poids transportable en plus de la configuration (kg, négatif = en moins) et lève
        /// <see cref="OnChanged"/> s'il change : la charge du joueur est réévaluée. Le contenu n'est jamais retiré.
        /// </summary>
        public void SetBonusWeight(float kg)
        {
            EnsureInitialized();
            if (Mathf.Approximately(bonusWeight, kg)) return;
            bonusWeight = kg;
            OnChanged?.Invoke();
        }

        /// <summary>Pile occupant la case <paramref name="slot"/> (null si vide ou hors bornes).</summary>
        public InventoryStack GetStackAt(int slot)
        {
            EnsureInitialized();
            return slot >= 0 && slot < occupancy.Length ? occupancy[slot] : null;
        }

        /// <summary>Nombre total d'unités de <paramref name="item"/>.</summary>
        public int Count(ItemData item)
        {
            EnsureInitialized();
            if (item == null) return 0;
            int total = 0;
            foreach (var s in stacks)
                if (s.Item == item) total += s.Amount;
            return total;
        }

        /// <summary>Vrai si <paramref name="amount"/> unités tiennent en place et en poids.</summary>
        public bool CanFit(ItemData item, int amount = 1)
        {
            EnsureInitialized();
            if (item == null || amount <= 0) return false;
            if (totalWeight + item.WeightKg * amount > MaxWeightKg + WeightEpsilon) return false;
            return PlanNewStacks(item, amount, null);
        }

        /// <summary>Ajoute <paramref name="amount"/> unités (piles existantes d'abord) ; rien n'est ajouté si tout ne tient pas.</summary>
        public bool TryAdd(ItemData item, int amount = 1)
        {
            if (!CanFit(item, amount)) return false;

            var newSlots = new List<int>();
            PlanNewStacks(item, amount, newSlots);

            int remaining = amount;
            foreach (var s in stacks)
            {
                if (remaining == 0) break;
                if (s.Item != item) continue;
                int added = Mathf.Min(item.MaxStack - s.Amount, remaining);
                s.Amount += added;
                remaining -= added;
            }

            foreach (int slot in newSlots)
            {
                int added = Mathf.Min(item.MaxStack, remaining);
                var stack = new InventoryStack(item, slot, added);
                stacks.Add(stack);
                for (int i = 0; i < SizeOf(item); i++) occupancy[slot + i] = stack;
                remaining -= added;
            }

            totalWeight += item.WeightKg * amount;
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>Retire <paramref name="amount"/> unités (piles les plus récentes d'abord) ; rien n'est retiré s'il en manque.</summary>
        public bool Remove(ItemData item, int amount = 1)
        {
            EnsureInitialized();
            if (item == null || amount <= 0 || Count(item) < amount) return false;

            int remaining = amount;
            for (int i = stacks.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var s = stacks[i];
                if (s.Item != item) continue;
                int removed = Mathf.Min(s.Amount, remaining);
                s.Amount -= removed;
                remaining -= removed;
                if (s.Amount > 0) continue;
                for (int k = 0; k < SizeOf(item); k++) occupancy[s.Slot + k] = null;
                stacks.RemoveAt(i);
            }

            RecomputeWeight();
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Vrai si la pile occupant <paramref name="fromSlot"/> peut commencer en <paramref name="toSlot"/> :
        /// cases libres (ou occupées par elle-même) et sur une même rangée.
        /// </summary>
        public bool CanMove(int fromSlot, int toSlot)
        {
            InventoryStack stack = GetStackAt(fromSlot);
            if (stack == null || toSlot < 0 || toSlot >= occupancy.Length) return false;
            if (toSlot == stack.Slot) return true;
            var taken = new bool[occupancy.Length];
            for (int i = 0; i < occupancy.Length; i++) taken[i] = occupancy[i] != null && occupancy[i] != stack;
            return Fits(taken, toSlot, SizeOf(stack.Item), Mathf.Clamp(config.slotsPerRow, 1, occupancy.Length));
        }

        /// <summary>
        /// Déplace la pile occupant <paramref name="fromSlot"/> pour qu'elle commence en <paramref name="toSlot"/>,
        /// sans rien changer à son contenu ; refusé (faux, rien ne bouge) si la place manque.
        /// </summary>
        public bool TryMove(int fromSlot, int toSlot)
        {
            if (!CanMove(fromSlot, toSlot)) return false;
            InventoryStack stack = GetStackAt(fromSlot);
            if (toSlot == stack.Slot) return true;

            int size = SizeOf(stack.Item);
            for (int k = 0; k < size; k++) occupancy[stack.Slot + k] = null;
            stack.Slot = toSlot;
            for (int k = 0; k < size; k++) occupancy[toSlot + k] = stack;
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>Copie le contenu actuel (piles et cases) pour le rétablir plus tard avec <see cref="RestoreSnapshot"/>.</summary>
        public InventorySnapshot CaptureSnapshot()
        {
            EnsureInitialized();
            var entries = new List<InventorySnapshot.Entry>(stacks.Count);
            foreach (var s in stacks) entries.Add(new InventorySnapshot.Entry(s.Item, s.Slot, s.Amount));
            return new InventorySnapshot(entries);
        }

        /// <summary>
        /// Remplace tout le contenu par <paramref name="snapshot"/>, chaque pile à sa case d'origine ;
        /// une pile qui ne tient plus à sa case (configuration changée) est replacée ailleurs si possible.
        /// </summary>
        public void RestoreSnapshot(InventorySnapshot snapshot)
        {
            EnsureInitialized();
            stacks.Clear();
            Array.Clear(occupancy, 0, occupancy.Length);
            int perRow = Mathf.Clamp(config.slotsPerRow, 1, occupancy.Length);
            var taken = new bool[occupancy.Length];
            var misplaced = new List<InventorySnapshot.Entry>();

            if (snapshot != null)
            {
                foreach (var e in snapshot.Entries)
                {
                    if (e.Item == null || e.Amount <= 0) continue;
                    int size = SizeOf(e.Item);
                    if (e.Slot < 0 || !Fits(taken, e.Slot, size, perRow)) { misplaced.Add(e); continue; }
                    var stack = new InventoryStack(e.Item, e.Slot, e.Amount);
                    stacks.Add(stack);
                    for (int k = 0; k < size; k++)
                    {
                        occupancy[e.Slot + k] = stack;
                        taken[e.Slot + k] = true;
                    }
                }
            }

            RecomputeWeight();
            foreach (var e in misplaced)
            {
                if (!TryAdd(e.Item, e.Amount))
                    Debug.LogWarning($"{name} : {e.Item.DisplayName} x{e.Amount} ne tient plus à la restauration.", this);
            }
            OnChanged?.Invoke();
        }

        // Inventaire du joueur ; celui d'un conteneur passe par le WorldState.
        void ISaveable.SaveTo(SaveData data) => data.inventory = SavedStack.From(CaptureSnapshot());

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets) =>
            RestoreSnapshot(SavedStack.ToSnapshot(data.inventory, assets));

        /// <summary>
        /// Cherche les cases de départ des nouvelles piles nécessaires après remplissage des piles existantes.
        /// Remplit <paramref name="slots"/> si fourni ; faux si la place manque.
        /// </summary>
        bool PlanNewStacks(ItemData item, int amount, List<int> slots)
        {
            int remaining = amount;
            foreach (var s in stacks)
                if (s.Item == item) remaining -= item.MaxStack - s.Amount;
            if (remaining <= 0) return true;

            int needed = (remaining + item.MaxStack - 1) / item.MaxStack;
            int size = SizeOf(item);
            int perRow = Mathf.Clamp(config.slotsPerRow, 1, occupancy.Length);
            var taken = new bool[occupancy.Length];
            for (int i = 0; i < occupancy.Length; i++) taken[i] = occupancy[i] != null;

            for (int slot = 0; slot < occupancy.Length && needed > 0; slot++)
            {
                if (!Fits(taken, slot, size, perRow)) continue;
                for (int k = 0; k < size; k++) taken[slot + k] = true;
                slots?.Add(slot);
                needed--;
            }
            return needed == 0;
        }

        static bool Fits(bool[] taken, int slot, int size, int perRow)
        {
            if (slot + size > taken.Length) return false;
            if (slot / perRow != (slot + size - 1) / perRow) return false;
            for (int k = 0; k < size; k++)
                if (taken[slot + k]) return false;
            return true;
        }

        static int SizeOf(ItemData item) => Mathf.Clamp(item.Size, ItemData.MinSize, ItemData.MaxSize);

        void RecomputeWeight()
        {
            totalWeight = 0f;
            foreach (var s in stacks) totalWeight += s.WeightKg;
        }

        void EnsureInitialized()
        {
            if (occupancy != null) return;
            if (config == null)
            {
                Debug.LogWarning($"{name} : aucune InventoryConfig assignée, réglages par défaut utilisés.", this);
                config = ScriptableObject.CreateInstance<InventoryConfig>();
                config.hideFlags = HideFlags.DontSave;
            }
            occupancy = new InventoryStack[Mathf.Max(1, config.slotCount)];
            stacks.Clear();
            totalWeight = 0f;
        }
    }
}
