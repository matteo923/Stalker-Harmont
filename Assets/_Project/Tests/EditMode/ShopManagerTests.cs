using System.Collections.Generic;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    public class ShopManagerTests
    {
        const int Bolts = 0, Ammo = 1, Medkit = 2;

        readonly List<Object> created = new List<Object>();
        GameObject player;
        PlayerWallet wallet;
        InventoryManager inventory;
        BoltPouch pouch;
        ItemData ammo, medkit;
        ArtifactData artifact;
        ShopData data;
        EconomyConfig economy;
        ShopManager shop;
        int changes;

        [SetUp]
        public void SetUp()
        {
            player = new GameObject("Player");
            created.Add(player);
            wallet = player.AddComponent<PlayerWallet>();
            inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(Create<InventoryConfig>());
            pouch = player.AddComponent<BoltPouch>(); // 20 boulons sur 30

            ammo = MakeItem<ItemData>("ammo", 0.01f, 50, 2);
            medkit = MakeItem<ItemData>("medkit", 0.5f, 3, 300);
            artifact = MakeItem<ArtifactData>("artifact", 3f, 1, 2500, ItemCategory.Artefact);

            economy = Create<EconomyConfig>();
            economy.boltPrice = 10;
            economy.itemPrices.Add(new EconomyConfig.ItemPrice { item = ammo, price = 5 });
            economy.itemPrices.Add(new EconomyConfig.ItemPrice { item = medkit, price = 600 });
            economy.buybackRates.Add(new EconomyConfig.BuybackRate { category = ItemCategory.Artefact, percent = 60 });

            data = Create<ShopData>();
            var so = new SerializedObject(data);
            SerializedProperty offers = so.FindProperty("offers");
            offers.arraySize = 3;
            SetOffer(offers, Bolts, ShopOfferKind.Bolts, null, 50);
            SetOffer(offers, Ammo, ShopOfferKind.Item, ammo, 100);
            SetOffer(offers, Medkit, ShopOfferKind.Item, medkit, 2);
            so.FindProperty("economy").objectReferenceValue = economy;
            so.ApplyModifiedPropertiesWithoutUndo();

            var go = new GameObject("Shop");
            created.Add(go);
            shop = go.AddComponent<ShopManager>();
            shop.Initialize(data);
            changes = 0;
            shop.Changed += () => changes++;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        T Create<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            created.Add(asset);
            return asset;
        }

        T MakeItem<T>(string id, float weightKg, int maxStack, int sellValue,
            ItemCategory category = ItemCategory.Divers) where T : ItemData
        {
            T item = Create<T>();
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("weightKg").floatValue = weightKg;
            so.FindProperty("maxStack").intValue = maxStack;
            so.FindProperty("sellValue").intValue = sellValue;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        static void SetOffer(SerializedProperty offers, int index, ShopOfferKind kind, ItemData item, int stock)
        {
            SerializedProperty offer = offers.GetArrayElementAtIndex(index);
            offer.FindPropertyRelative("kind").intValue = (int)kind;
            offer.FindPropertyRelative("item").objectReferenceValue = item;
            offer.FindPropertyRelative("stock").intValue = stock;
        }

        void AssertRefused(ShopResult expected, ShopResult actual, int balance, int offer, int stock)
        {
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(balance, wallet.Balance, "argent intact");
            Assert.AreEqual(stock, shop.GetStock(offer), "stock intact");
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void Buy_AmmoAndHealing_GoToInventory_AndUseMoneyAndStock()
        {
            wallet.Add(1000);
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Ammo, 60));
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Medkit));
            Assert.AreEqual(60, inventory.Count(ammo));
            Assert.AreEqual(1, inventory.Count(medkit));
            Assert.AreEqual(100, wallet.Balance);
            Assert.AreEqual(40, shop.GetStock(Ammo));
            Assert.AreEqual(1, shop.GetStock(Medkit));
            Assert.AreEqual(2, changes);
            Assert.AreEqual(100, data.Offers[Ammo].stock, "l'asset n'est jamais modifié");
        }

        [Test]
        public void Buy_Bolts_GoToPouch()
        {
            wallet.Add(100);
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Bolts, 10));
            Assert.AreEqual(30, pouch.Count);
            Assert.AreEqual(0, wallet.Balance);
            Assert.AreEqual(40, shop.GetStock(Bolts));
            Assert.AreEqual(0, inventory.Stacks.Count);
        }

        [Test]
        public void Buy_IsRefused_WithoutEnoughMoney()
        {
            wallet.Add(599);
            AssertRefused(ShopResult.NotEnoughMoney, shop.Buy(player, Medkit), 599, Medkit, 2);
            Assert.AreEqual(0, inventory.Count(medkit));
        }

        [Test]
        public void Buy_IsRefused_WhenPouchCannotHoldEverything()
        {
            wallet.Add(1000);
            AssertRefused(ShopResult.NotEnoughRoom, shop.Buy(player, Bolts, 11), 1000, Bolts, 50);
            Assert.AreEqual(20, pouch.Count);
        }

        [Test]
        public void Buy_IsRefused_WhenInventoryIsFull()
        {
            ItemData filler = MakeItem<ItemData>("filler", 0f, 1, 0);
            Assert.IsTrue(inventory.TryAdd(filler, inventory.SlotCount));
            wallet.Add(1000);
            AssertRefused(ShopResult.NotEnoughRoom, shop.Buy(player, Medkit), 1000, Medkit, 2);
        }

        [Test]
        public void Buy_IsRefused_WhenTooHeavy()
        {
            ItemData anvil = MakeItem<ItemData>("anvil", 24.8f, 1, 0);
            Assert.IsTrue(inventory.TryAdd(anvil));
            wallet.Add(1000);
            AssertRefused(ShopResult.NotEnoughRoom, shop.Buy(player, Medkit), 1000, Medkit, 2);
        }

        [Test]
        public void Buy_IsRefused_BeyondStock()
        {
            wallet.Add(10000);
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Medkit, 2));
            changes = 0;
            AssertRefused(ShopResult.OutOfStock, shop.Buy(player, Medkit), 8800, Medkit, 0);
            Assert.AreEqual(2, inventory.Count(medkit));
        }

        [Test]
        public void Buy_CostBeyondInt_IsRefused_InsteadOfOverflowing()
        {
            economy.itemPrices[0] = new EconomyConfig.ItemPrice { item = ammo, price = int.MaxValue };
            wallet.Add(1000);
            AssertRefused(ShopResult.NotEnoughMoney, shop.Buy(player, Ammo, 2), 1000, Ammo, 100);
        }

        [Test]
        public void InvalidRequests_ChangeNothing()
        {
            wallet.Add(1000);
            Assert.AreEqual(ShopResult.Invalid, shop.Buy(player, -1));
            Assert.AreEqual(ShopResult.Invalid, shop.Buy(player, 3));
            Assert.AreEqual(ShopResult.Invalid, shop.Buy(player, Ammo, 0));
            Assert.AreEqual(ShopResult.Invalid, shop.Buy(player, Ammo, -5));
            Assert.AreEqual(ShopResult.Invalid, shop.Buy(null, Ammo));
            Assert.AreEqual(ShopResult.Invalid, shop.Sell(player, null));
            Assert.AreEqual(ShopResult.Invalid, shop.Sell(player, artifact, -1));
            Assert.AreEqual(1000, wallet.Balance);
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void Sell_Artifact_PaysBuybackPrice()
        {
            Assert.IsTrue(inventory.TryAdd(artifact, 2));
            Assert.AreEqual(ShopResult.Success, shop.Sell(player, artifact));
            Assert.AreEqual(1, inventory.Count(artifact));
            Assert.AreEqual(1500, wallet.Balance, "60 % de 2500");
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void ChangingConfig_AppliesToNextTransaction()
        {
            wallet.Add(100);
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Ammo));
            Assert.AreEqual(95, wallet.Balance);

            economy.itemPrices[0] = new EconomyConfig.ItemPrice { item = ammo, price = 20 };
            economy.boltPrice = 25;
            economy.buybackRates[0] = new EconomyConfig.BuybackRate { category = ItemCategory.Artefact, percent = 10 };
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Ammo));
            Assert.AreEqual(ShopResult.Success, shop.Buy(player, Bolts));
            Assert.AreEqual(50, wallet.Balance);
            Assert.IsTrue(inventory.TryAdd(artifact));
            Assert.AreEqual(ShopResult.Success, shop.Sell(player, artifact));
            Assert.AreEqual(300, wallet.Balance);
        }

        [Test]
        public void Buy_IsRefused_WithoutPrice()
        {
            economy.itemPrices.Clear();
            wallet.Add(1000);
            AssertRefused(ShopResult.Invalid, shop.Buy(player, Ammo), 1000, Ammo, 100);
        }

        [Test]
        public void ProjectShops_HaveAPriceForEveryOffer()
        {
            string[] guids = AssetDatabase.FindAssets("t:ShopData", new[] { "Assets/_Project/ScriptableObjects" });
            Assert.IsNotEmpty(guids);
            foreach (string guid in guids)
            {
                var asset = AssetDatabase.LoadAssetAtPath<ShopData>(AssetDatabase.GUIDToAssetPath(guid));
                for (int i = 0; i < asset.Offers.Count; i++)
                    Assert.IsTrue(asset.TryGetPrice(i, out _), $"{asset.name} : article {i} sans prix (EconomyConfig).");
            }
        }

        [Test]
        public void Sell_IsRefused_ForOtherItems_AndMissingArtifacts()
        {
            Assert.IsTrue(inventory.TryAdd(medkit));
            Assert.AreEqual(ShopResult.NotBought, shop.Sell(player, medkit));
            Assert.AreEqual(ShopResult.NotOwned, shop.Sell(player, artifact));
            Assert.AreEqual(1, inventory.Count(medkit));
            Assert.AreEqual(0, wallet.Balance);
            Assert.AreEqual(0, changes);
        }
    }
}
