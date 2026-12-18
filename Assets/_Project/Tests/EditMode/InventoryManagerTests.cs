using System.Collections.Generic;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    public class InventoryManagerTests
    {
        readonly List<Object> created = new List<Object>();
        InventoryManager inventory;
        int changes;

        [SetUp]
        public void SetUp()
        {
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            created.Add(config);
            var go = new GameObject("InventoryTest");
            created.Add(go);
            inventory = go.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            changes = 0;
            inventory.OnChanged += () => changes++;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        ItemData MakeItem(string id, float weightKg = 0.1f, int size = 1, int maxStack = 1)
        {
            var item = ScriptableObject.CreateInstance<ItemData>();
            item.name = "Item_" + id;
            created.Add(item);
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("weightKg").floatValue = weightKg;
            so.FindProperty("size").intValue = size;
            so.FindProperty("maxStack").intValue = maxStack;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        [Test]
        public void Defaults_12Slots_25Kg()
        {
            Assert.AreEqual(12, inventory.SlotCount);
            Assert.AreEqual(25f, inventory.MaxWeightKg);
            Assert.AreEqual(0f, inventory.TotalWeightKg);
        }

        [Test]
        public void Full_RejectsThirteenthItem()
        {
            var item = MakeItem("can");
            for (int i = 0; i < 12; i++) Assert.IsTrue(inventory.TryAdd(item), $"objet {i}");

            Assert.IsFalse(inventory.CanFit(item));
            Assert.IsFalse(inventory.TryAdd(item));
            Assert.AreEqual(12, inventory.Count(item));
            Assert.AreEqual(12, changes);
        }

        [Test]
        public void Full_TwoSlotItemsNeedContiguousSlotsOnOneRow()
        {
            var small = MakeItem("bandage");
            var large = MakeItem("rifle", 1f, size: 2);

            for (int i = 0; i < 6; i++) Assert.IsTrue(inventory.TryAdd(large), $"fusil {i}");
            Assert.IsFalse(inventory.TryAdd(large));
            Assert.IsFalse(inventory.TryAdd(small));
            Assert.AreSame(inventory.GetStackAt(0), inventory.GetStackAt(1));

            Assert.IsTrue(inventory.Remove(large));
            Assert.IsTrue(inventory.TryAdd(small));
            Assert.IsFalse(inventory.CanFit(large), "une seule case libre : pas de place pour 2 cases");

            var fresh = new GameObject("Fresh").AddComponent<InventoryManager>();
            created.Add(fresh.gameObject);
            fresh.Initialize(created[0] as InventoryConfig);
            for (int i = 0; i < 5; i++) Assert.IsTrue(fresh.TryAdd(small));
            // Case 5 libre en fin de rangée 0 : un objet de 2 cases ne doit pas chevaucher les rangées.
            for (int i = 0; i < 3; i++) Assert.IsTrue(fresh.TryAdd(large));
            Assert.IsNull(fresh.GetStackAt(5));
            Assert.IsFalse(fresh.TryAdd(large));
            Assert.IsTrue(fresh.TryAdd(small));
        }

        [Test]
        public void TooHeavy_RejectedWithoutPartialAdd()
        {
            var heavy = MakeItem("anvil", 10f);
            Assert.IsTrue(inventory.TryAdd(heavy, 2));
            Assert.AreEqual(20f, inventory.TotalWeightKg, 1e-4f);

            Assert.IsFalse(inventory.CanFit(heavy));
            Assert.IsFalse(inventory.TryAdd(heavy));
            Assert.AreEqual(2, inventory.Count(heavy));
            Assert.AreEqual(1, changes);

            var ammo = MakeItem("ammo", 0.5f, maxStack: 30);
            Assert.IsFalse(inventory.TryAdd(ammo, 11), "5,5 kg dépasse les 25 kg");
            Assert.AreEqual(0, inventory.Count(ammo));
            Assert.IsTrue(inventory.TryAdd(ammo, 10), "exactement 25 kg");
            Assert.AreEqual(25f, inventory.TotalWeightKg, 1e-4f);
        }

        [Test]
        public void Stacking_FillsExistingStackThenOpensNewOne()
        {
            var ammo = MakeItem("ammo", 0.01f, maxStack: 30);

            Assert.IsTrue(inventory.TryAdd(ammo, 20));
            Assert.AreEqual(1, inventory.Stacks.Count);
            Assert.IsTrue(inventory.TryAdd(ammo, 10));
            Assert.AreEqual(1, inventory.Stacks.Count, "la pile existante est complétée");
            Assert.AreEqual(30, inventory.Stacks[0].Amount);

            Assert.IsTrue(inventory.TryAdd(ammo, 45));
            Assert.AreEqual(3, inventory.Stacks.Count);
            Assert.AreEqual(75, inventory.Count(ammo));
            Assert.AreEqual(15, inventory.Stacks[2].Amount);
        }

        [Test]
        public void Stacking_FullSlotsStillAcceptRoomInExistingStack()
        {
            var ammo = MakeItem("ammo", 0.01f, maxStack: 30);
            var junk = MakeItem("junk");
            Assert.IsTrue(inventory.TryAdd(ammo, 5));
            for (int i = 0; i < 11; i++) Assert.IsTrue(inventory.TryAdd(junk));

            Assert.IsTrue(inventory.CanFit(ammo, 25));
            Assert.IsFalse(inventory.CanFit(ammo, 26));
            Assert.IsFalse(inventory.TryAdd(ammo, 26));
            Assert.AreEqual(5, inventory.Count(ammo), "tout ou rien");
            Assert.IsTrue(inventory.TryAdd(ammo, 25));
            Assert.AreEqual(30, inventory.Count(ammo));
        }

        [Test]
        public void Remove_EmptiesSlotsAndWeight()
        {
            var ammo = MakeItem("ammo", 0.5f, maxStack: 10);
            Assert.IsTrue(inventory.TryAdd(ammo, 15));

            Assert.IsFalse(inventory.Remove(ammo, 16));
            Assert.AreEqual(15, inventory.Count(ammo));
            Assert.IsTrue(inventory.Remove(ammo, 7));
            Assert.AreEqual(8, inventory.Count(ammo));
            Assert.AreEqual(1, inventory.Stacks.Count);
            Assert.AreEqual(4f, inventory.TotalWeightKg, 1e-4f);
            Assert.IsTrue(inventory.Remove(ammo, 8));
            Assert.IsNull(inventory.GetStackAt(0));
            Assert.AreEqual(0f, inventory.TotalWeightKg, 1e-4f);
            Assert.AreEqual(3, changes);
        }

        [Test]
        public void Move_ToFreeSlots_KeepsContent()
        {
            var ammo = MakeItem("ammo", 0.5f, maxStack: 10);
            var rifle = MakeItem("rifle", 3f, size: 2);
            Assert.IsTrue(inventory.TryAdd(ammo, 7));   // case 0
            Assert.IsTrue(inventory.TryAdd(rifle));     // cases 1-2
            changes = 0;

            Assert.IsTrue(inventory.TryMove(0, 7));
            Assert.IsNull(inventory.GetStackAt(0));
            Assert.AreEqual(7, inventory.GetStackAt(7).Slot);
            Assert.AreEqual(7, inventory.Count(ammo));

            // Décalage d'une case sur lui-même (cases 2-3).
            Assert.IsTrue(inventory.TryMove(1, 2));
            Assert.IsNull(inventory.GetStackAt(1));
            Assert.AreSame(inventory.GetStackAt(2), inventory.GetStackAt(3));
            Assert.AreEqual(2, changes);
            Assert.AreEqual(6.5f, inventory.TotalWeightKg, 1e-4f);
            Assert.AreEqual(2, inventory.Stacks.Count);
        }

        [Test]
        public void Move_WithoutRoom_Refused()
        {
            var can = MakeItem("can");
            var rifle = MakeItem("rifle", 3f, size: 2);
            int perRow = inventory.Config.slotsPerRow;
            Assert.IsTrue(inventory.TryAdd(can));       // case 0
            Assert.IsTrue(inventory.TryAdd(rifle));     // cases 1-2
            changes = 0;

            Assert.IsFalse(inventory.TryMove(0, 1), "case occupée");
            Assert.IsFalse(inventory.TryMove(1, perRow - 1), "2 cases à cheval sur deux rangées");
            Assert.IsFalse(inventory.TryMove(1, inventory.SlotCount - 1), "hors de la grille");
            Assert.IsFalse(inventory.TryMove(1, -1));
            Assert.IsFalse(inventory.TryMove(5, 6), "case d'origine vide");
            Assert.IsTrue(inventory.TryMove(0, 0), "même case : accepté sans changement");
            Assert.AreEqual(0, changes);
            Assert.AreEqual(0, inventory.GetStackAt(0).Slot);
            Assert.AreEqual(1, inventory.GetStackAt(2).Slot);
        }

        [Test]
        public void InvalidArguments_Rejected()
        {
            var item = MakeItem("can");
            Assert.IsFalse(inventory.TryAdd(null));
            Assert.IsFalse(inventory.TryAdd(item, 0));
            Assert.IsFalse(inventory.Remove(item));
            Assert.AreEqual(0, inventory.Count(null));
            Assert.AreEqual(0, changes);
        }
    }
}
