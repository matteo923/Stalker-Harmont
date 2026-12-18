#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    public class InventoryUIPlayModeTests
    {
        readonly List<Object> created = new List<Object>();
        InventoryManager inventory;
        GameObject player;
        GameObject content;
        InventoryUI ui;

        [SetUp]
        public void SetUp()
        {
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            config.slotCount = 6;
            config.slotsPerRow = 3;
            config.maxWeightKg = 10f;
            created.Add(config);
            player = new GameObject("Player");
            created.Add(player);
            inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(config);

            var root = new GameObject("InventoryPanel", typeof(RectTransform), typeof(Canvas));
            created.Add(root);
            root.SetActive(false);
            content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(root.transform, false);
            var grid = new GameObject("Grid", typeof(RectTransform));
            grid.transform.SetParent(content.transform, false);
            var weight = new GameObject("Weight", typeof(RectTransform)).AddComponent<Text>();
            weight.transform.SetParent(content.transform, false);
            var details = new GameObject("Details", typeof(RectTransform)).AddComponent<Text>();
            details.transform.SetParent(content.transform, false);

            ui = root.AddComponent<InventoryUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("grid").objectReferenceValue = grid.transform;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("detailsLabel").objectReferenceValue = details;
            so.FindProperty("inventory").objectReferenceValue = inventory;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.Destroy(o);
            created.Clear();
        }

        ItemData MakeItem(string displayName, float weightKg, int maxStack = 1, int size = 1)
        {
            var item = ScriptableObject.CreateInstance<ItemData>();
            created.Add(item);
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = displayName.ToLowerInvariant();
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("weightKg").floatValue = weightKg;
            so.FindProperty("maxStack").intValue = maxStack;
            so.FindProperty("size").intValue = size;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        static string Weight(float kg) => $"Poids : {kg:0.0} / {10f:0.0} kg";

        [UnityTest]
        public IEnumerator GridReflectsEachPickup()
        {
            yield return null;
            Assert.AreEqual(0, ui.DisplayedStackCount);
            Assert.AreEqual(Weight(0.0f), ui.WeightText);

            var bandage = MakeItem("Bandage", 0.1f, maxStack: 5);
            var worldItem = new GameObject("WorldItem").AddComponent<WorldItem>();
            created.Add(worldItem.gameObject);
            worldItem.Setup(bandage, 3);
            worldItem.Interact(player);
            yield return null;
            Assert.AreEqual(1, ui.DisplayedStackCount);
            Assert.AreEqual(Weight(0.3f), ui.WeightText);

            var rifle = MakeItem("Fusil", 3f, size: 2);
            Assert.IsTrue(inventory.TryAdd(rifle));
            yield return null;
            Assert.AreEqual(2, ui.DisplayedStackCount);
            Assert.AreEqual(Weight(3.3f), ui.WeightText);

            var rifleView = ui.transform.GetComponentsInChildren<RectTransform>(true)
                .FirstOrDefaultByName("Fusil");
            Assert.IsNotNull(rifleView, "la pile de 2 cases doit être affichée");
            var cell = ui.transform.GetComponentsInChildren<RectTransform>(true).FirstOrDefaultByName("Slot0");
            Assert.Greater(rifleView.sizeDelta.x, cell.sizeDelta.x * 1.5f, "un objet de 2 cases couvre deux cases");

            inventory.Remove(bandage, 3);
            yield return null;
            Assert.AreEqual(1, ui.DisplayedStackCount);
        }

        [UnityTest]
        public IEnumerator InventoryStateOpensAndClosesWindow()
        {
            var stateGo = new GameObject("GameState");
            created.Add(stateGo);
            var gameState = stateGo.AddComponent<GameStateController>();
            yield return null;
            Assert.IsFalse(ui.IsOpen);

            gameState.SetState(GameState.Inventory);
            Assert.IsTrue(ui.IsOpen);

            gameState.SetState(GameState.Playing);
            Assert.IsFalse(ui.IsOpen);
        }
    }

    static class RectTransformSearch
    {
        public static RectTransform FirstOrDefaultByName(this RectTransform[] rects, string name)
        {
            foreach (var r in rects) if (r.name == name) return r;
            return null;
        }
    }
}
#endif
