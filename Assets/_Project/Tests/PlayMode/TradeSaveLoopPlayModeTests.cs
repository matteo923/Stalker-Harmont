#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Boucle complète dans Hub_BarBorscht, avec les vraies données : artefact vendu au Receleur, achats, sauvegarde au
    /// poste radio, puis rechargement depuis la partie en cours et depuis une partie neuve, comme après un redémarrage.
    /// </summary>
    public sealed class TradeSaveLoopPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity"; // première scène du build
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items/";
        const string FenceName = "Receleur";
        const string TradeChoice = "Commercer";
        const int Slot = 1;
        const int BandagesBought = 3;
        const int BoltsBought = 2;
        const float Timeout = 20f;

        string _folder;
        ArtifactData _sold, _kept;
        ItemData _bandage;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearStatics();
            _folder = Path.Combine(Application.temporaryCachePath, "TradeSaveLoopTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            _sold = Asset<ArtifactData>("Artifact_Goutte");
            _kept = Asset<ArtifactData>("Artifact_Eclat");
            _bandage = Asset<ItemData>("Item_Bandage");
            yield return Open(BarPath);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            yield return Forget();
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [UnityTest]
        public IEnumerator SellBuySave_ThenReload_GivesTheSameGameBack()
        {
            Assert.IsTrue(Inventory.TryAdd(_sold, 1));
            Assert.IsTrue(Inventory.TryAdd(_kept, 1));
            Wallet.Restore(0);
            Pouch.Restore(0);
            ShopManager shop = Fence.GetComponent<ShopManager>();
            int bandageOffer = OfferOf(shop, o => o.kind == ShopOfferKind.Item && o.item == _bandage);
            int boltOffer = OfferOf(shop, o => o.kind == ShopOfferKind.Bolts);
            int bandageStock = shop.GetStock(bandageOffer);
            int boltStock = shop.GetStock(boltOffer);
            Assert.IsTrue(shop.Data.TryGetPrice(bandageOffer, out int bandagePrice));
            Assert.IsTrue(shop.Data.TryGetPrice(boltOffer, out int boltPrice));

            // Vente : l'argent des achats vient de l'artefact.
            yield return OpenShop();
            ShopUI ui = Window<ShopUI>();
            Assert.AreEqual(ShopResult.NotEnoughMoney, shop.CheckBuy(Player.gameObject, bandageOffer));
            Sell(ui, _sold);
            int money = shop.Data.BuybackPrice(_sold);
            Assert.Greater(money, 0);
            Assert.AreEqual(money, Wallet.Balance, "Prix de vente.");
            Assert.AreEqual(0, Inventory.Count(_sold), "Artefact vendu encore porté.");

            // Achat.
            Buy(ui, bandageOffer, BandagesBought);
            Buy(ui, boltOffer, BoltsBought);
            ui.Close();
            yield return null;
            var expected = new Expected
            {
                money = money - BandagesBought * bandagePrice - BoltsBought * boltPrice,
                bandageOffer = bandageOffer, bandageStock = bandageStock - BandagesBought,
                boltOffer = boltOffer, boltStock = boltStock - BoltsBought,
                position = Player.transform.position
            };
            AssertGame(expected, "après les achats");

            // Sauvegarde au poste radio.
            Player.GetComponent<SaveManager>().Folder = _folder;
            SaveSlotUI slots = Window<SaveSlotUI>();
            yield return OpenRadio(slots);
            slots.SaveButton(Slot).onClick.Invoke();
            Assert.IsTrue(slots.LoadButton(Slot).interactable, $"Non sauvegardé : {slots.MessageText}");
            slots.Close();
            yield return null;

            // La partie continue : tout ce qui suit doit être oublié.
            yield return OpenShop();
            Sell(ui, _kept);
            Buy(ui, bandageOffer, 1);
            Buy(ui, boltOffer, 1);
            ui.Close();
            yield return null;
            Assert.AreNotEqual(expected.money, Wallet.Balance);
            Assert.AreNotEqual(expected.bandageStock, shop.GetStock(bandageOffer));

            // Rechargement depuis la partie en cours.
            PlayerHealth before = Player;
            yield return OpenRadio(slots);
            slots.LoadButton(Slot).onClick.Invoke();
            slots.AnswerConfirmation(true);
            yield return WaitForLoad();
            Assert.IsTrue(before == null, "Ancien joueur conservé.");
            AssertGame(expected, "partie rechargée");

            // Rechargement depuis une partie neuve : seul le fichier relie les deux.
            yield return Forget();
            yield return Open(StreetPath);
            Assert.AreEqual(0, Inventory.Count(_kept), "La partie neuve n'est pas vierge.");
            var manager = Player.GetComponent<SaveManager>();
            manager.Folder = _folder;
            Assert.IsTrue(manager.Load(Slot));
            yield return WaitForLoad();
            AssertGame(expected, "partie neuve");

            // La partie rendue reste jouable : la boutique vend toujours.
            yield return OpenShop();
            Buy(Window<ShopUI>(), bandageOffer, 1);
            Assert.AreEqual(expected.money - bandagePrice, Wallet.Balance);
            Assert.AreEqual(BandagesBought + 1, Inventory.Count(_bandage));
        }

        struct Expected
        {
            public int money, bandageOffer, bandageStock, boltOffer, boltStock;
            public Vector3 position;
        }

        void AssertGame(Expected expected, string when)
        {
            Assert.AreEqual(BarPath, SceneManager.GetActiveScene().path, when);
            Assert.AreEqual(1, Object.FindObjectsByType<PlayerHealth>(FindObjectsInactive.Include).Length, when);
            Assert.AreEqual(expected.money, Wallet.Balance, $"Argent, {when}.");
            Assert.AreEqual(0, Inventory.Count(_sold), $"Artefact vendu, {when}.");
            Assert.AreEqual(1, Inventory.Count(_kept), $"Artefact gardé, {when}.");
            Assert.AreEqual(BandagesBought, Inventory.Count(_bandage), $"Bandages, {when}.");
            Assert.AreEqual(BoltsBought, Pouch.Count, $"Boulons, {when}.");
            var shop = Fence.GetComponent<ShopManager>();
            Assert.AreEqual(expected.bandageStock, shop.GetStock(expected.bandageOffer), $"Stock de bandages, {when}.");
            Assert.AreEqual(expected.boltStock, shop.GetStock(expected.boltOffer), $"Stock de boulons, {when}.");
            Assert.Less(Vector3.Distance(expected.position, Player.transform.position), 0.1f, $"Position, {when}.");
            Assert.AreEqual(GameState.Playing, Object.FindAnyObjectByType<GameStateController>().Current, when);
            Assert.AreEqual(1f, Time.timeScale, when);
        }

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();
        static InventoryManager Inventory => Player.GetComponent<InventoryManager>();
        static PlayerWallet Wallet => Player.GetComponent<PlayerWallet>();
        static BoltPouch Pouch => Player.GetComponent<BoltPouch>();

        static DialogueNPC Fence
        {
            get
            {
                DialogueNPC npc = Array.Find(Object.FindObjectsByType<DialogueNPC>(), n => n.name.Contains(FenceName));
                Assert.IsNotNull(npc, $"{FenceName} absent du bar (Tools/Harmont/Build Hub).");
                return npc;
            }
        }

        static T Asset<T>(string name) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>($"{ItemsFolder}{name}.asset");
            Assert.IsNotNull(asset, name);
            return asset;
        }

        static T Window<T>() where T : Component
        {
            var window = Object.FindAnyObjectByType<T>();
            Assert.IsNotNull(window, $"{typeof(T).Name} absent du HUD (Tools/Harmont/Build HUD).");
            return window;
        }

        static int OfferOf(ShopManager shop, Predicate<ShopOffer> match)
        {
            for (int i = 0; i < shop.Data.Offers.Count; i++)
                if (match(shop.Data.Offers[i])) return i;
            Assert.Fail("Article absent de la boutique du Receleur.");
            return -1;
        }

        /// <summary>Parle au Receleur et choisit « Commercer ».</summary>
        static IEnumerator OpenShop()
        {
            var dialogue = Window<DialogueManager>();
            Fence.Interact(Player.gameObject);
            yield return null;
            Assert.IsTrue(dialogue.IsOpen, "Le Receleur ne répond pas.");
            dialogue.Advance(); // réplique affichée en entier : les choix apparaissent
            int trade = Array.FindIndex(dialogue.CurrentLine.choices, c => c.text == TradeChoice);
            Assert.GreaterOrEqual(trade, 0, $"Option « {TradeChoice} » absente.");
            dialogue.Choices[trade].onClick.Invoke();
            yield return null;
            Assert.IsTrue(Window<ShopUI>().IsOpen, $"« {TradeChoice} » n'ouvre pas la boutique.");
        }

        static void Sell(ShopUI ui, ItemData item)
        {
            ui.ShowTab(ShopTab.Sell);
            for (int i = 0; i < ui.Rows.Count; i++)
            {
                ui.SelectRow(i);
                ui.Submit();
                Assert.IsTrue(ui.IsConfirming, "Artefact vendu sans confirmation.");
                bool wanted = ui.ConfirmText.Contains(item.DisplayName);
                ui.AnswerConfirmation(wanted);
                if (wanted) return;
            }
            Assert.Fail($"{item.name} absent de l'onglet Vendre.");
        }

        static void Buy(ShopUI ui, int offer, int amount)
        {
            int stock = ui.Shop.GetStock(offer);
            ui.ShowTab(ShopTab.Buy);
            ui.SelectRow(offer);
            for (int i = 1; i < amount; i++) ui.ChangeQuantity(1);
            Assert.AreEqual(amount, ui.Quantity, ui.MessageText);
            ui.Submit();
            Assert.AreEqual(stock - amount, ui.Shop.GetStock(offer), $"Achat refusé : {ui.MessageText}");
        }

        static IEnumerator OpenRadio(SaveSlotUI slots)
        {
            Window<SaveTerminalInteractable>().Interact(Player.gameObject);
            yield return null;
            Assert.IsTrue(slots.IsOpen, "Le poste radio n'ouvre pas le choix de l'emplacement.");
        }

        static IEnumerator WaitForLoad()
        {
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Chargement non lancé.");
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Chargement non terminé à temps.");
            yield return null;
        }

        static IEnumerator Open(string path)
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{path} introuvable.");
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>Oublie toute la partie : joueur conservé, monde, quêtes, drapeaux, notes, scène.</summary>
        static IEnumerator Forget()
        {
            PersistentRoot.Clear();
            ClearStatics();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene($"TradeSaveLoopTests_Empty_{Time.frameCount}"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
        }

        static void ClearStatics()
        {
            WorldState.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
        }
    }
}
#endif
