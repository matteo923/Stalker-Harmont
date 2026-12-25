using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>Stock de boutique : rendu par une reprise au point de contrôle, conservé au retour dans la scène.</summary>
    public sealed class ShopStockPlayModeTests
    {
        readonly List<Object> _created = new List<Object>();
        GameObject _player;
        PlayerWallet _wallet;
        BoltPouch _pouch;
        ShopData _data;

        [SetUp]
        public void SetUp()
        {
            WorldState.Clear();
            _player = CreateObject("TestPlayer", typeof(PlayerHealth), typeof(PlayerWallet), typeof(BoltPouch));
            _wallet = _player.GetComponent<PlayerWallet>();
            _wallet.Add(100);
            _pouch = _player.GetComponent<BoltPouch>(); // 20 boulons sur 30
            var economy = ScriptableObject.CreateInstance<EconomyConfig>();
            _created.Add(economy);
            economy.boltPrice = 10;
            _data = ScriptableObject.CreateInstance<ShopData>();
            _created.Add(_data);
            JsonUtility.FromJsonOverwrite($"{{\"offers\":[{{\"kind\":{(int)ShopOfferKind.Bolts},\"stock\":8}}]}}", _data);
            SetEconomy(_data, economy);
        }

        static void SetEconomy(Object target, EconomyConfig economy)
        {
            var so = new UnityEditor.SerializedObject(target);
            so.FindProperty("economy").objectReferenceValue = economy;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [UnityTest]
        public IEnumerator Wallet_StartsWithConfiguredMoney()
        {
            var economy = ScriptableObject.CreateInstance<EconomyConfig>();
            _created.Add(economy);
            economy.startingMoney = 250;
            GameObject player = CreateObject("TestWallet");
            player.SetActive(false); // Awake après la mise en place de la référence
            var wallet = player.AddComponent<PlayerWallet>();
            SetEconomy(wallet, economy);
            player.SetActive(true);
            yield return null;
            Assert.AreEqual(250, wallet.Balance);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Object o in _created) Object.Destroy(o);
            _created.Clear();
            yield return null;
            WorldState.Clear();
            Time.timeScale = 1f;
        }

        GameObject CreateObject(string name, params System.Type[] components)
        {
            var go = new GameObject(name, components);
            _created.Add(go);
            return go;
        }

        ShopManager CreateShop()
        {
            var shop = CreateObject("TestShop", typeof(UniqueId), typeof(ShopManager)).GetComponent<ShopManager>();
            JsonUtility.FromJsonOverwrite("{\"id\":\"TestShop\"}", shop.GetComponent<UniqueId>());
            shop.Initialize(_data);
            return shop;
        }

        [UnityTest]
        public IEnumerator Retry_RestoresStock_WithMoneyAndGoods()
        {
            ShopManager shop = CreateShop();
            var checkpoints = CreateObject("TestSystems", typeof(GameStateController), typeof(CheckpointSystem))
                .GetComponent<CheckpointSystem>();
            var zone = CreateObject("TestCheckpoint", typeof(BoxCollider));
            zone.GetComponent<BoxCollider>().isTrigger = true;
            zone.transform.position = new Vector3(0f, 0f, 20f); // hors de portée du joueur
            var checkpoint = zone.AddComponent<Checkpoint>();
            yield return null;

            Assert.AreEqual(ShopResult.Success, shop.Buy(_player, 0, 2));
            checkpoints.Reach(checkpoint);

            for (int retry = 1; retry <= 2; retry++)
            {
                Assert.AreEqual(ShopResult.Success, shop.Buy(_player, 0, 3));
                Assert.AreEqual(3, shop.GetStock(0));
                EventBus.Publish(new RetryRequested());
                yield return null;
                Assert.AreEqual(6, shop.GetStock(0), $"Stock du point de contrôle, reprise {retry}.");
                Assert.AreEqual(80, _wallet.Balance);
                Assert.AreEqual(22, _pouch.Count);
            }
        }

        [UnityTest]
        public IEnumerator WorldState_GivesStockBack_ToReloadedShop()
        {
            ShopManager shop = CreateShop();
            Scene scene = shop.gameObject.scene;
            Assert.AreEqual(ShopResult.Success, shop.Buy(_player, 0, 5));
            WorldState.Capture(scene);

            Object.Destroy(shop.gameObject);
            yield return null;
            shop = CreateShop();
            Assert.AreEqual(8, shop.GetStock(0), "Boutique neuve.");
            WorldState.Restore(scene);
            Assert.AreEqual(3, shop.GetStock(0), "Stock au départ de la scène.");

            WorldState.Clear();
            Object.Destroy(shop.gameObject);
            yield return null;
            shop = CreateShop();
            WorldState.Restore(scene);
            Assert.AreEqual(8, shop.GetStock(0), "Partie oubliée : stock de départ.");
        }
    }
}
