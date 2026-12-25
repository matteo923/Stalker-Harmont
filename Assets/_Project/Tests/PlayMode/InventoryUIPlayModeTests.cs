#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    public class InventoryUIPlayModeTests
    {
        readonly List<Object> created = new List<Object>();
        InventoryManager inventory;
        PlayerWallet wallet;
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
            wallet = player.AddComponent<PlayerWallet>();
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
            var money = new GameObject("Money", typeof(RectTransform)).AddComponent<Text>();
            money.transform.SetParent(content.transform, false);
            var details = new GameObject("Details", typeof(RectTransform)).AddComponent<Text>();
            details.transform.SetParent(content.transform, false);

            ui = root.AddComponent<InventoryUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("grid").objectReferenceValue = grid.transform;
            so.FindProperty("moneyLabel").objectReferenceValue = money;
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
        public IEnumerator Money_FollowsEveryBalanceChange()
        {
            yield return null;
            Assert.AreEqual("Argent : 0", ui.MoneyText);
            wallet.Add(250);
            Assert.AreEqual("Argent : 250", ui.MoneyText, "sans attendre la frame suivante");
            Assert.IsTrue(wallet.TrySpend(70));
            Assert.AreEqual("Argent : 180", ui.MoneyText);
            Assert.IsFalse(wallet.TrySpend(1000));
            Assert.AreEqual("Argent : 180", ui.MoneyText, "une dépense refusée ne change rien");
            wallet.Restore(40);
            Assert.AreEqual("Argent : 40", ui.MoneyText, "reprise à un point de contrôle");

            // Un changement pendant que le panneau est désactivé est relu à la réactivation.
            ui.gameObject.SetActive(false);
            wallet.Add(int.MaxValue);
            ui.gameObject.SetActive(true);
            Assert.AreEqual($"Argent : {int.MaxValue}", ui.MoneyText);

            // Autre porteur : son solde, puis plus rien sans portefeuille.
            var other = new GameObject("Other");
            created.Add(other);
            other.AddComponent<PlayerWallet>().Add(7);
            var otherInventory = other.AddComponent<InventoryManager>();
            otherInventory.Initialize(created[0] as InventoryConfig);
            ui.SetInventory(otherInventory);
            Assert.AreEqual("Argent : 7", ui.MoneyText);
            wallet.Restore(1);
            Assert.AreEqual("Argent : 7", ui.MoneyText, "l'ancien portefeuille n'est plus suivi");
            ui.SetInventory(null);
            Assert.AreEqual(string.Empty, ui.MoneyText);
        }

        GameObject Cell(int slot) =>
            ui.transform.GetComponentsInChildren<RectTransform>(true).FirstOrDefaultByName($"Slot{slot}").gameObject;

        void AssertNothingLost(ItemData bandage, ItemData rifle)
        {
            Assert.AreEqual(3, inventory.Count(bandage));
            Assert.AreEqual(1, inventory.Count(rifle));
            Assert.AreEqual(2, inventory.Stacks.Count);
            Assert.AreEqual(3.3f, inventory.TotalWeightKg, 1e-4f);
            Assert.AreEqual(2, ui.DisplayedStackCount);
        }

        [UnityTest]
        public IEnumerator SubmitThenChoose_MovesToFreeSlot_RefusesWithoutRoom()
        {
            var bandage = MakeItem("Bandage", 0.1f, maxStack: 5);
            var rifle = MakeItem("Fusil", 3f, size: 2);
            Assert.IsTrue(inventory.TryAdd(bandage, 3));   // case 0
            Assert.IsTrue(inventory.TryAdd(rifle));        // cases 1-2
            yield return null;

            // Valider (Submit / clic) l'objet ouvre son menu ; Déplacer puis une case occupée : refus, le mode déplacement reste.
            Cell(0).GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(ui.IsMenuOpen);
            Assert.IsTrue(ui.ChooseAction(ItemAction.Move));
            Assert.IsTrue(ui.IsMoving);
            Cell(2).GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(ui.IsMoving);
            StringAssert.Contains("Pas assez de place", ui.DetailsText);
            Assert.AreEqual(0, inventory.GetStackAt(0).Slot);

            // Puis une case libre : déplacé.
            ui.SubmitSlot(3);
            Assert.IsFalse(ui.IsMoving);
            Assert.IsNull(inventory.GetStackAt(0));
            Assert.AreEqual(bandage, inventory.GetStackAt(3).Item);
            AssertNothingLost(bandage, rifle);

            // Objet de 2 cases : la case 5 déborderait de la rangée, la case 4 convient.
            ui.SubmitSlot(2);
            ui.SubmitSlot(5);
            Assert.IsTrue(ui.IsMoving);
            Assert.AreEqual(1, inventory.GetStackAt(1).Slot);
            ui.SubmitSlot(4);
            Assert.IsFalse(ui.IsMoving);
            Assert.AreEqual(rifle, inventory.GetStackAt(4).Item);
            Assert.AreEqual(rifle, inventory.GetStackAt(5).Item);
            Assert.IsNull(inventory.GetStackAt(1));

            // Valider l'objet lui-même annule sans rien changer.
            ui.SubmitSlot(3);
            ui.SubmitSlot(3);
            Assert.IsFalse(ui.IsMoving);
            Assert.AreEqual(3, inventory.GetStackAt(3).Slot);
            yield return null;
            AssertNothingLost(bandage, rifle);
        }

        [UnityTest]
        public IEnumerator DragAndDrop_MovesToFreeSlot_RefusesWithoutRoom()
        {
            var bandage = MakeItem("Bandage", 0.1f, maxStack: 5);
            var rifle = MakeItem("Fusil", 3f, size: 2);
            Assert.IsTrue(inventory.TryAdd(bandage, 3));   // case 0
            Assert.IsTrue(inventory.TryAdd(rifle));        // cases 1-2
            content.SetActive(true);                       // fenêtre ouverte : les cases reçoivent les événements
            yield return null;

            void Drag(int from, int to)
            {
                var data = new PointerEventData(EventSystem.current);
                ExecuteEvents.Execute(Cell(from), data, ExecuteEvents.beginDragHandler);
                ExecuteEvents.Execute(Cell(from), data, ExecuteEvents.dragHandler);
                ExecuteEvents.Execute(Cell(to), data, ExecuteEvents.dropHandler);
                ExecuteEvents.Execute(Cell(from), data, ExecuteEvents.endDragHandler);
            }

            // Fusil saisi par sa 2e case (2) et lâché sur 5 : il commence en 4.
            Drag(2, 5);
            Assert.AreEqual(rifle, inventory.GetStackAt(4).Item);
            Assert.IsNull(inventory.GetStackAt(1));
            Assert.IsFalse(ui.IsMoving);

            // Bandage lâché sur le fusil : refus, il reste en 0.
            Drag(0, 4);
            Assert.AreEqual(bandage, inventory.GetStackAt(0).Item);
            StringAssert.Contains("Pas assez de place", ui.DetailsText);

            Drag(0, 2);
            Assert.AreEqual(bandage, inventory.GetStackAt(2).Item);
            Assert.IsNull(inventory.GetStackAt(0));
            yield return null;
            AssertNothingLost(bandage, rifle);
        }

        [UnityTest]
        public IEnumerator Examine_Artifact_ShowsSellValueWeightAndWornEffect()
        {
            string[] files = { "Artifact_Goutte", "Artifact_Braise", "Artifact_Noeud" };
            var artifacts = new List<ArtifactData>();
            foreach (var file in files)
            {
                var a = AssetDatabase.LoadAssetAtPath<ArtifactData>($"Assets/_Project/ScriptableObjects/Items/{file}.asset");
                Assert.IsNotNull(a, file);
                Assert.IsTrue(inventory.TryAdd(a), file);
                artifacts.Add(a);
            }
            yield return null;

            foreach (var a in artifacts)
            {
                int slot = -1;
                foreach (var s in inventory.Stacks) if (s.Item == a) slot = s.Slot;
                Assert.IsTrue(ui.OpenItemMenu(slot));
                Assert.IsTrue(ui.ChooseAction(ItemAction.Examine));
                string text = ui.DetailsText;
                Debug.Log($"Fiche {a.name} :\n{text}");
                StringAssert.Contains(a.DisplayName, text);
                StringAssert.Contains($"Valeur de vente : {a.SellValue}", text);
                StringAssert.Contains($"Poids : {a.WeightKg:0.00} kg", text);
                StringAssert.Contains("Effet porté : ", text);
                StringAssert.DoesNotContain("Effet porté : aucun", text);
            }
        }

        [UnityTest]
        public IEnumerator ItemMenu_ExamineDropThenPickup_ReturnsSameItem_QuestCannotBeDropped()
        {
            var bandage = MakeItem("Bandage", 0.1f, maxStack: 5);
            var quest = MakeItem("Clé", 0.05f);
            var so = new SerializedObject(quest);
            so.FindProperty("category").enumValueIndex = (int)ItemCategory.Quete;
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.IsTrue(inventory.TryAdd(bandage, 3));   // case 0
            Assert.IsTrue(inventory.TryAdd(quest));        // case 1
            yield return null;

            // Sans effet d'utilisation sur le joueur, « Utiliser » n'est pas proposé.
            Assert.IsTrue(ui.OpenItemMenu(0));
            Assert.IsFalse(ui.IsActionAvailable(ItemAction.Use));
            Assert.IsTrue(ui.IsActionAvailable(ItemAction.Examine));
            Assert.IsTrue(ui.IsActionAvailable(ItemAction.Drop));
            Assert.IsTrue(ui.ChooseAction(ItemAction.Examine));
            Assert.IsFalse(ui.IsMenuOpen);
            StringAssert.Contains("Divers", ui.DetailsText);  // fiche complète : catégorie affichée
            Assert.AreEqual(3, inventory.Count(bandage));

            // Jeter : la pile disparaît de l'inventaire et revient au sol devant le joueur.
            Assert.IsTrue(ui.OpenItemMenu(0));
            Assert.IsTrue(ui.ChooseAction(ItemAction.Drop));
            Assert.AreEqual(0, inventory.Count(bandage));
            WorldItem dropped = Object.FindAnyObjectByType<WorldItem>();
            Assert.IsNotNull(dropped);
            created.Add(dropped.gameObject);
            Assert.AreEqual(bandage, dropped.Item);
            Assert.AreEqual(3, dropped.Amount);
            Assert.Greater(Vector3.Dot(dropped.transform.position - player.transform.position, player.transform.forward), 0f);

            // Ramasser : le même objet, la même quantité.
            Assert.AreEqual(PickupResult.PickedUp, dropped.TryPickup(inventory));
            yield return null;
            Assert.AreEqual(3, inventory.Count(bandage));
            Assert.AreEqual(2, ui.DisplayedStackCount);

            // Objet de quête : Jeter est grisé et refusé.
            Assert.IsTrue(ui.OpenItemMenu(1));
            Assert.IsFalse(ui.IsActionAvailable(ItemAction.Drop));
            Assert.IsFalse(ui.ChooseAction(ItemAction.Drop));
            Assert.AreEqual(1, inventory.Count(quest));
            StringAssert.Contains("quête", ui.DetailsText);
            Assert.IsNull(Object.FindAnyObjectByType<WorldItem>());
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
