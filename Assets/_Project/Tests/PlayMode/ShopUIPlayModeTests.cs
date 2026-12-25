#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Fenêtre de boutique du prefab HUD, manette, clavier et souris virtuels : un achat et une vente mettent à jour
    /// stock, argent, inventaire, boulons et affichage ; confirmation des artefacts, refus motivés, fermeture.
    /// </summary>
    public sealed class ShopUIPlayModeTests
    {
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items/";
        const int Bandages = 0, Bolts = 1, Artifact = 2;

        readonly List<Object> _created = new();
        readonly List<InputDevice> _disabled = new();
        Keyboard _keyboard;
        Gamepad _gamepad;
        Mouse _mouse;
        GameStateController _gameState;
        ShopUI _ui;
        ShopManager _shop;
        GameObject _player;
        PlayerWallet _wallet;
        InventoryManager _inventory;
        BoltPouch _pouch;
        ItemData _bandage;
        ArtifactData _artifact;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // La vraie souris, posée sur la vue Game, fausserait la sélection.
            foreach (InputDevice device in InputSystem.devices)
                if (device is Mouse && device.enabled) _disabled.Add(device);
            foreach (InputDevice device in _disabled) InputSystem.DisableDevice(device);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
            _mouse = InputSystem.AddDevice<Mouse>();

            _bandage = AssetDatabase.LoadAssetAtPath<ItemData>(ItemsFolder + "Item_Bandage.asset");
            _artifact = AssetDatabase.LoadAssetAtPath<ArtifactData>(ItemsFolder + "Artifact_Goutte.asset");

            _player = Create("TestPlayer", typeof(PlayerWallet), typeof(InventoryManager), typeof(BoltPouch), typeof(ArtifactEquip));
            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            config.slotCount = 12;
            config.slotsPerRow = 6;
            config.maxWeightKg = 30f;
            _created.Add(config);
            _wallet = _player.GetComponent<PlayerWallet>();
            _wallet.Add(100);
            _inventory = _player.GetComponent<InventoryManager>();
            _inventory.Initialize(config);
            _pouch = _player.GetComponent<BoltPouch>(); // 20 boulons sur 30

            var economy = ScriptableObject.CreateInstance<EconomyConfig>();
            _created.Add(economy);
            economy.boltPrice = 2;
            economy.itemPrices.Add(new EconomyConfig.ItemPrice { item = _bandage, price = 15 });
            economy.itemPrices.Add(new EconomyConfig.ItemPrice { item = _artifact, price = 60 });
            economy.buybackRates.Add(new EconomyConfig.BuybackRate { category = ItemCategory.Artefact, percent = 100 });
            var data = ScriptableObject.CreateInstance<ShopData>();
            _created.Add(data);
            var so = new SerializedObject(data);
            so.FindProperty("economy").objectReferenceValue = economy;
            SerializedProperty offers = so.FindProperty("offers");
            offers.arraySize = 3;
            SetOffer(offers.GetArrayElementAtIndex(Bandages), ShopOfferKind.Item, _bandage, 4);
            SetOffer(offers.GetArrayElementAtIndex(Bolts), ShopOfferKind.Bolts, null, 50);
            SetOffer(offers.GetArrayElementAtIndex(Artifact), ShopOfferKind.Item, _artifact, 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            _shop = Create("TestShop", typeof(ShopManager)).GetComponent<ShopManager>();
            _shop.Initialize(data);

            Create("Input", typeof(PlayerInputReader));
            _gameState = Create("GameState", typeof(GameStateController)).GetComponent<GameStateController>();
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath));
            _created.Add(hud);
            _ui = hud.GetComponentInChildren<ShopUI>(true);
            Assert.IsNotNull(_ui, "ShopUI absent du HUD (Tools/Harmont/Build HUD).");
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_gamepad);
            InputSystem.RemoveDevice(_mouse);
            foreach (InputDevice device in _disabled) InputSystem.EnableDevice(device);
            _disabled.Clear();
            foreach (Object o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        GameObject Create(string name, params System.Type[] components)
        {
            var go = new GameObject(name, components);
            _created.Add(go);
            return go;
        }

        static void SetOffer(SerializedProperty offer, ShopOfferKind kind, ItemData item, int stock)
        {
            offer.FindPropertyRelative("kind").enumValueIndex = (int)kind;
            offer.FindPropertyRelative("item").objectReferenceValue = item;
            offer.FindPropertyRelative("stock").intValue = stock;
        }

        IEnumerator Press(GamepadButton button)
        {
            InputSystem.QueueStateEvent(_gamepad, new GamepadState(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_gamepad, new GamepadState());
            yield return null;
            yield return null;
        }

        IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        IEnumerator Click(Component target)
        {
            var rect = (RectTransform)target.transform;
            Vector2 position = rect.TransformPoint(rect.rect.center);
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = position });
            yield return null;
            yield return null;
        }

        IEnumerator Click(string name)
        {
            foreach (var button in _ui.GetComponentsInChildren<UnityEngine.UI.Button>())
            {
                if (button.name != name) continue;
                yield return Click(button);
                yield break;
            }
            Assert.Fail($"Bouton {name} introuvable ou masqué.");
        }

        [UnityTest]
        public IEnumerator Money_ExactAndFullyVisible_InShopAndInventory()
        {
            var inventoryUI = _ui.transform.root.GetComponentInChildren<InventoryUI>(true);
            inventoryUI.SetInventory(_inventory);
            Assert.IsTrue(_ui.Open(_shop, _player));
            foreach (int balance in new[] { 0, 99999, int.MaxValue })
            {
                _wallet.Restore(balance);
                Assert.AreEqual($"Argent : {balance}", _ui.MoneyText, "sans attendre la frame suivante");
                yield return null;
                AssertMoneyVisible(_ui, balance);
            }
            _ui.Close();
            _gameState.SetState(GameState.Inventory);
            Assert.IsTrue(inventoryUI.IsOpen);
            foreach (int balance in new[] { int.MaxValue, 99999, 0 })
            {
                _wallet.Restore(balance);
                Assert.AreEqual($"Argent : {balance}", inventoryUI.MoneyText);
                yield return null;
                AssertMoneyVisible(inventoryUI, balance);
            }
        }

        static void AssertMoneyVisible(Component ui, int balance)
        {
            Canvas.ForceUpdateCanvases();
            var label = ui.transform.Find("Content/Window/Money").GetComponent<UnityEngine.UI.Text>();
            TextGenerator shown = label.cachedTextGenerator;
            Assert.GreaterOrEqual(shown.characterCountVisible, label.text.Length, $"{ui.name} : solde {balance} coupé");
            if (balance <= 99999) Assert.AreEqual(1, shown.lineCount, $"{ui.name} : solde {balance} sur une ligne");
        }

        [UnityTest]
        public IEnumerator Gamepad_BuysThenSells_EverythingUpdates()
        {
            Assert.IsTrue(_inventory.TryAdd(_artifact, 1));
            Assert.IsTrue(_player.GetComponent<ArtifactEquip>().Equip(_artifact));
            Assert.IsTrue(_ui.Open(_shop, _player));
            yield return null;
            Assert.AreEqual(GameState.Shop, _gameState.Current);
            Assert.AreEqual(3, _ui.Rows.Count);
            string weightBefore = _ui.WeightText;

            yield return Press(GamepadButton.DpadRight);
            Assert.AreEqual(2, _ui.Quantity);
            StringAssert.Contains("30", _ui.QuantityText);
            yield return Press(GamepadButton.South);
            Assert.IsTrue(_ui.IsOpen, "Valider à la manette ne ferme pas la boutique.");
            Assert.AreEqual(2, _shop.GetStock(Bandages));
            Assert.AreEqual(70, _wallet.Balance);
            Assert.AreEqual(2, _inventory.Count(_bandage));
            StringAssert.Contains("70", _ui.MoneyText);
            StringAssert.Contains("En stock : 2", _ui.DetailsText);
            StringAssert.Contains("Possédés : 2", _ui.DetailsText);
            Assert.AreNotEqual(weightBefore, _ui.WeightText);
            Assert.AreEqual(1, _ui.Quantity);

            yield return Press(GamepadButton.DpadUp);
            yield return Press(GamepadButton.DpadRight);
            Assert.AreEqual(ShopTab.Sell, _ui.CurrentTab);
            Assert.AreEqual(1, _ui.Rows.Count, "Seul l'artefact se vend, pas les bandages.");
            yield return Press(GamepadButton.DpadDown);
            yield return Press(GamepadButton.South);
            Assert.IsTrue(_ui.IsConfirming);
            StringAssert.Contains("porté", _ui.ConfirmText);
            Assert.AreEqual(1, _inventory.Count(_artifact), "Rien n'est vendu avant la réponse.");

            yield return Press(GamepadButton.South); // « Annuler » est choisi d'office
            Assert.IsFalse(_ui.IsConfirming);
            Assert.AreEqual(1, _inventory.Count(_artifact));

            yield return Press(GamepadButton.South);
            yield return Press(GamepadButton.DpadLeft);
            yield return Press(GamepadButton.South);
            Assert.IsFalse(_ui.IsConfirming);
            Assert.AreEqual(0, _inventory.Count(_artifact));
            Assert.AreEqual(70 + _artifact.SellValue, _wallet.Balance);
            StringAssert.Contains(_wallet.Balance.ToString(), _ui.MoneyText);
            Assert.AreEqual(0, _ui.Rows.Count);
            Assert.IsNull(_player.GetComponent<ArtifactEquip>().Worn);

            yield return Press(GamepadButton.DpadLeft);
            Assert.AreEqual(ShopTab.Buy, _ui.CurrentTab, "Une liste vide n'enferme pas la manette.");
            yield return Press(GamepadButton.East);
            Assert.IsFalse(_ui.IsOpen);
            Assert.AreEqual(GameState.Playing, _gameState.Current);
        }

        [UnityTest]
        public IEnumerator Mouse_BuysThenSells_EverythingUpdates()
        {
            Assert.IsTrue(_ui.Open(_shop, _player));
            yield return null;
            yield return Click(_ui.Rows[Bolts]);
            Assert.AreEqual(Bolts, _ui.SelectedIndex);
            Assert.AreEqual(20, _pouch.Count, "Cliquer une ligne la choisit sans rien acheter.");
            yield return Click("MoreButton");
            yield return Click("MoreButton");
            yield return Click("LessButton");
            Assert.AreEqual(2, _ui.Quantity);
            yield return Click("TradeButton");
            Assert.AreEqual(22, _pouch.Count);
            Assert.AreEqual(96, _wallet.Balance);
            StringAssert.Contains("22 / 30", _ui.DetailsText);

            yield return Click(_ui.Rows[Artifact]);
            yield return Click("TradeButton");
            Assert.IsTrue(_ui.IsConfirming, "Acheter un artefact se confirme aussi.");
            yield return Click("YesButton");
            Assert.AreEqual(1, _inventory.Count(_artifact));
            Assert.AreEqual(36, _wallet.Balance);
            Assert.AreEqual(0, _shop.GetStock(Artifact));

            yield return Click("SellTab");
            Assert.AreEqual(ShopTab.Sell, _ui.CurrentTab);
            yield return Click("TradeButton");
            yield return Click("NoButton");
            Assert.AreEqual(1, _inventory.Count(_artifact));
            yield return Click("TradeButton");
            yield return Click("YesButton");
            Assert.AreEqual(0, _inventory.Count(_artifact));
            Assert.AreEqual(36 + _artifact.SellValue, _wallet.Balance);

            yield return Click("CloseButton");
            Assert.IsFalse(_ui.IsOpen);
            Assert.AreEqual(GameState.Playing, _gameState.Current);
        }

        [UnityTest]
        public IEnumerator Refusals_SayWhy_AndChangeNothing()
        {
            Assert.IsTrue(_ui.Open(_shop, _player));
            _ui.ChangeQuantity(-1);
            Assert.AreEqual(1, _ui.Quantity);
            for (int i = 0; i < 5; i++) _ui.ChangeQuantity(1);
            Assert.AreEqual(4, _ui.Quantity);
            StringAssert.Contains("Stock insuffisant", _ui.MessageText);

            // L'argent baisse fenêtre ouverte : la quantité suit.
            Assert.IsTrue(_wallet.TrySpend(65));
            yield return null;
            Assert.AreEqual(2, _ui.Quantity);
            StringAssert.Contains("35", _ui.MoneyText);

            _ui.SelectRow(Artifact);
            _ui.Submit();
            Assert.IsFalse(_ui.IsConfirming, "Pas de confirmation pour un achat impossible.");
            StringAssert.Contains("Pas assez d'argent", _ui.MessageText);

            _pouch.Restore(30);
            _ui.SelectRow(Bolts);
            _ui.Submit();
            StringAssert.Contains("Pas assez de place", _ui.MessageText);
            Assert.AreEqual(35, _wallet.Balance);
            Assert.AreEqual(50, _shop.GetStock(Bolts));
        }

        [UnityTest]
        public IEnumerator Escape_AndDestroyedShop_Close_OnlyOpensWhilePlaying()
        {
            _gameState.SetState(GameState.Inventory);
            Assert.IsFalse(_ui.Open(_shop, _player));
            _gameState.SetState(GameState.Playing);
            Assert.IsFalse(_ui.Open(_shop, _shop.gameObject), "Client sans portefeuille.");

            Assert.IsTrue(_inventory.TryAdd(_artifact, 1));
            Assert.IsTrue(_ui.Open(_shop, _player));
            _ui.ShowTab(ShopTab.Sell);
            _ui.Submit();
            Assert.IsTrue(_ui.IsConfirming);
            yield return Press(GamepadButton.East);
            Assert.IsFalse(_ui.IsConfirming);
            Assert.IsTrue(_ui.IsOpen, "Cancel n'annule que la confirmation.");
            _ui.Submit();
            yield return Press(Key.Escape);
            Assert.IsFalse(_ui.IsOpen);
            Assert.AreEqual(GameState.Playing, _gameState.Current, "Échap ferme sans mettre en pause.");
            Assert.AreEqual(1, _inventory.Count(_artifact));

            Assert.IsTrue(_ui.Open(_shop, _player));
            Assert.IsFalse(_ui.IsConfirming);
            Object.Destroy(_shop.gameObject);
            yield return null;
            yield return null;
            Assert.IsFalse(_ui.IsOpen);
            Assert.AreEqual(GameState.Playing, _gameState.Current);
        }
    }
}
#endif
