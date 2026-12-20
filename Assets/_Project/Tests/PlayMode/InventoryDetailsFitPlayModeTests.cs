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
    /// Détail de l'inventaire du vrai HUD (InventoryConfig du jeu) : pour chaque objet de l'ItemDatabase, la description
    /// et la fiche « Examiner » s'affichent en entier, sans ligne coupée en bas de la fenêtre.
    /// </summary>
    public sealed class InventoryDetailsFitPlayModeTests
    {
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";

        readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
        }

        [UnityTest]
        public IEnumerator EveryItem_DescriptionAndExamineSheet_FitWithoutTruncation()
        {
            var hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
            Assert.IsNotNull(hudPrefab, $"{HudPrefabPath} introuvable (Tools/Harmont/Build HUD).");
            var database = AssetDatabase.LoadAssetAtPath<ItemDatabase>($"{ItemsFolder}/ItemDatabase.asset");
            var config = AssetDatabase.LoadAssetAtPath<InventoryConfig>($"{ItemsFolder}/InventoryConfig.asset");
            Assert.IsNotNull(database, "ItemDatabase introuvable (Tools/Harmont/Build Items).");
            Assert.IsNotNull(config, "InventoryConfig introuvable (Tools/Harmont/Build Test Room).");

            var player = new GameObject("Player");
            _created.Add(player);
            var inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            var hud = Object.Instantiate(hudPrefab);
            _created.Add(hud);
            var ui = hud.GetComponentInChildren<InventoryUI>(true);
            Assert.IsNotNull(ui, "InventoryUI absente du HUD.");
            ui.SetInventory(inventory);
            ui.transform.Find("Content").gameObject.SetActive(true);
            Text details = ui.transform.Find("Content/Window/Details").GetComponent<Text>();
            yield return null;

            foreach (ItemData item in database.Items)
            {
                Assert.IsTrue(inventory.TryAdd(item), item.name);
                yield return null;
                int slot = inventory.Stacks[0].Slot;

                Assert.IsTrue(ui.OpenItemMenu(slot), item.name);
                AssertFits(details, $"{item.name} (description)");
                Assert.IsTrue(ui.ChooseAction(ItemAction.Examine), item.name);
                AssertFits(details, $"{item.name} (fiche)");

                Assert.IsTrue(inventory.Remove(item), item.name);
                yield return null;
            }
        }

        /// <summary>
        /// Le texte affiché garde tous ses caractères : comparé au même texte sans limite de hauteur, il ne perd pas de
        /// ligne (une ligne coupée retire des dizaines de caractères ; l'écart toléré couvre les espaces de fin de ligne).
        /// </summary>
        static void AssertFits(Text label, string what)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsNotEmpty(label.text, what);
            Vector2 size = label.rectTransform.rect.size;
            TextGenerationSettings unbounded = label.GetGenerationSettings(size);
            unbounded.resizeTextForBestFit = false;
            unbounded.fontSize = label.resizeTextForBestFit ? label.resizeTextMinSize : label.fontSize;
            unbounded.verticalOverflow = VerticalWrapMode.Overflow;
            var reference = new TextGenerator();
            reference.Populate(label.text, unbounded);

            int shown = label.cachedTextGenerator.characterCountVisible;
            int full = reference.characterCountVisible;
            Assert.GreaterOrEqual(shown, full - 5,
                $"{what} : texte coupé ({shown}/{full} caractères visibles, zone {size.y:0} px).\n{label.text}");
        }
    }
}
#endif
