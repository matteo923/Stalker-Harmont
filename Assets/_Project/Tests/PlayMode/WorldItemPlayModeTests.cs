#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    public class WorldItemPlayModeTests
    {
        readonly List<Object> created = new List<Object>();
        InventoryManager inventory;
        GameObject player;

        [SetUp]
        public void SetUp()
        {
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            config.slotCount = 2;
            config.slotsPerRow = 2;
            config.maxWeightKg = 5f;
            created.Add(config);
            player = new GameObject("Player");
            created.Add(player);
            inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(config);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
        }

        ItemData MakeItem(string displayName, float weightKg, int maxStack = 1)
        {
            var item = ScriptableObject.CreateInstance<ItemData>();
            created.Add(item);
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = displayName.ToLowerInvariant();
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("weightKg").floatValue = weightKg;
            so.FindProperty("maxStack").intValue = maxStack;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        WorldItem MakeWorldItem(ItemData item, int amount)
        {
            var go = new GameObject("WorldItem");
            created.Add(go);
            var worldItem = go.AddComponent<WorldItem>();
            worldItem.Setup(item, amount);
            return worldItem;
        }

        [UnityTest]
        public IEnumerator PickupAddsToInventoryAndRemovesObject()
        {
            var item = MakeItem("Bandage", 0.1f, maxStack: 5);
            var worldItem = MakeWorldItem(item, 3);
            Assert.AreEqual("Ramasser Bandage (3)", worldItem.Prompt);
            Assert.IsTrue(worldItem.CanInteract(player));

            worldItem.Interact(player);
            yield return null;

            Assert.AreEqual(3, inventory.Count(item));
            Assert.IsTrue(worldItem == null, "l'objet ramassé doit disparaître");
        }

        [UnityTest]
        public IEnumerator FullInventoryRefusesAndKeepsObject()
        {
            var item = MakeItem("Trousse", 0.5f);
            inventory.TryAdd(item, 2); // 2 cases occupées
            var worldItem = MakeWorldItem(item, 1);

            Assert.AreEqual(PickupResult.InventoryFull, worldItem.TryPickup(inventory));
            Assert.AreEqual("Inventaire plein", worldItem.Prompt);
            yield return null;

            Assert.IsTrue(worldItem != null);
            Assert.AreEqual(2, inventory.Count(item));
        }

        [UnityTest]
        public IEnumerator TooHeavyRefusesAndKeepsObject()
        {
            var item = MakeItem("Ferraille", 1f, maxStack: 10);
            var worldItem = MakeWorldItem(item, 6); // 6 kg > 5 kg

            Assert.AreEqual(PickupResult.TooHeavy, worldItem.TryPickup(inventory));
            Assert.AreEqual("Trop lourd", worldItem.Prompt);
            yield return null;

            Assert.IsTrue(worldItem != null);
            Assert.AreEqual(0, inventory.Count(item));
        }
    }
}
#endif
