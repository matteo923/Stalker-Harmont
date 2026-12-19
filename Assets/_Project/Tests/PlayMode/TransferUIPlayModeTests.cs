#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Items;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode du conteneur et de l'écran de transfert, sans scène : contenu réglé par script,
    /// prendre / ranger une pile, « Tout prendre » limité par le poids, caisse qui reste vide après réouverture.
    /// </summary>
    public class TransferUIPlayModeTests
    {
        readonly List<Object> created = new List<Object>();
        InventoryManager inventory;
        GameObject player;
        LootContainer crate;
        TransferUI ui;
        ItemData bandage, ammo, scrap;

        [SetUp]
        public void SetUp()
        {
            player = new GameObject("Player");
            created.Add(player);
            inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(MakeConfig(6, 3, 10f));

            var crateGo = new GameObject("Crate");
            created.Add(crateGo);
            crateGo.SetActive(false);
            crateGo.AddComponent<InventoryManager>().Initialize(MakeConfig(6, 3, 100f));
            crate = crateGo.AddComponent<LootContainer>();
            crateGo.SetActive(true);

            bandage = MakeItem("Bandage", 0.1f, maxStack: 5);
            ammo = MakeItem("Munitions", 0.01f, maxStack: 50);
            scrap = MakeItem("Ferraille", 1f, maxStack: 50);

            var root = new GameObject("TransferPanel", typeof(RectTransform), typeof(Canvas));
            created.Add(root);
            root.SetActive(false);
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(root.transform, false);
            var containerList = new GameObject("ContainerList", typeof(RectTransform));
            containerList.transform.SetParent(content.transform, false);
            var inventoryList = new GameObject("InventoryList", typeof(RectTransform));
            inventoryList.transform.SetParent(content.transform, false);
            var weight = new GameObject("Weight", typeof(RectTransform)).AddComponent<Text>();
            weight.transform.SetParent(content.transform, false);
            var message = new GameObject("Message", typeof(RectTransform)).AddComponent<Text>();
            message.transform.SetParent(content.transform, false);
            var takeAll = new GameObject("TakeAll", typeof(RectTransform)).AddComponent<Button>();
            takeAll.transform.SetParent(content.transform, false);

            ui = root.AddComponent<TransferUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("containerList").objectReferenceValue = containerList.transform;
            so.FindProperty("inventoryList").objectReferenceValue = inventoryList.transform;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("messageLabel").objectReferenceValue = message;
            so.FindProperty("takeAllButton").objectReferenceValue = takeAll;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
        }

        InventoryConfig MakeConfig(int slots, int perRow, float maxKg)
        {
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            config.slotCount = slots;
            config.slotsPerRow = perRow;
            config.maxWeightKg = maxKg;
            created.Add(config);
            return config;
        }

        ItemData MakeItem(string displayName, float weightKg, int maxStack)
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

        [UnityTest]
        public IEnumerator Interact_OpensColumns_TakeAllEmpties_ReopenStaysEmpty()
        {
            crate.SetContents(new[] { new LootEntry(bandage, 3), new LootEntry(ammo, 20) });
            yield return null;
            StringAssert.DoesNotContain("(vide)", crate.Prompt);

            crate.Interact(player);
            yield return null;
            Assert.IsTrue(ui.IsOpen, "Fouiller ouvre l'écran de transfert.");
            Assert.AreSame(crate, ui.Container);
            Assert.AreEqual(2, ui.ContainerRowCount, "une ligne par pile du conteneur");
            Assert.AreEqual(0, ui.InventoryRowCount);

            Assert.IsTrue(ui.TakeAll());
            yield return null;
            Assert.IsTrue(crate.IsEmpty);
            Assert.AreEqual(0, ui.ContainerRowCount);
            Assert.AreEqual(2, ui.InventoryRowCount);
            Assert.AreEqual(3, inventory.Count(bandage));
            Assert.AreEqual(20, inventory.Count(ammo));

            ui.Close();
            yield return null;
            Assert.IsFalse(ui.IsOpen);
            StringAssert.Contains("(vide)", crate.Prompt);

            crate.Interact(player);
            yield return null;
            Assert.IsTrue(ui.IsOpen);
            Assert.IsTrue(crate.IsEmpty, "la caisse reste vide");
            Assert.AreEqual(0, ui.ContainerRowCount);
        }

        [UnityTest]
        public IEnumerator TakeAndStoreStack_MoveOneStackEachWay()
        {
            crate.SetContents(new[] { new LootEntry(bandage, 2) });
            Assert.IsTrue(inventory.TryAdd(ammo, 10));
            crate.Interact(player);
            yield return null;

            Assert.AreEqual(2, ui.TakeStack(0));
            yield return null;
            Assert.IsTrue(crate.IsEmpty);
            Assert.AreEqual(2, inventory.Count(bandage));

            int ammoIndex = -1;
            for (int i = 0; i < inventory.Stacks.Count; i++) if (inventory.Stacks[i].Item == ammo) ammoIndex = i;
            Assert.AreEqual(10, ui.StoreStack(ammoIndex));
            yield return null;
            Assert.AreEqual(0, inventory.Count(ammo));
            Assert.AreEqual(10, crate.Inventory.Count(ammo), "l'objet rangé reste dans la caisse");
            Assert.AreEqual(1, ui.ContainerRowCount);
        }

        [UnityTest]
        public IEnumerator TakeAll_LimitedByWeight_LeavesTheRest()
        {
            crate.SetContents(new[] { new LootEntry(scrap, 15) });
            crate.Interact(player);
            yield return null;

            Assert.IsFalse(ui.TakeAll(), "15 kg ne tiennent pas dans 10 kg");
            yield return null;
            Assert.AreEqual(10, inventory.Count(scrap), "autant d'unités qu'il en tient");
            Assert.AreEqual(5, crate.Inventory.Count(scrap), "le reste ne disparaît pas");
            StringAssert.Contains("Trop lourd", ui.MessageText);
        }

        [UnityTest]
        public IEnumerator Close_SameFrameInteract_DoesNotReopen()
        {
            crate.SetContents(new[] { new LootEntry(bandage, 1) });
            crate.Interact(player);
            yield return null;
            Assert.IsTrue(ui.IsOpen);

            // E referme l'écran ; le même appui atteint aussi le conteneur toujours visé.
            ui.Close();
            crate.Interact(player);
            Assert.IsFalse(ui.IsOpen);
            yield return null;
            crate.Interact(player);
            Assert.IsTrue(ui.IsOpen, "un nouvel appui rouvre la caisse");
        }
    }
}
#endif
