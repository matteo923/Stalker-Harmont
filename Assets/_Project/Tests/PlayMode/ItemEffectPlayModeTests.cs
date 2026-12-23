#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Soins (ItemEffect, assets générés par Build Items) : la trousse rend 50 PV en 2 s, utilisée depuis le menu de
    /// l'inventaire, qui la consomme ; refus à PV pleins sans consommation. Le bandage rend 20 PV et arrête la brûlure
    /// de la gelée de sorcière (scène AnomalyField).
    /// </summary>
    public sealed class ItemEffectPlayModeTests
    {
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string FieldScenePath = "Assets/_Project/Scenes/AnomalyField.unity";

        readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
        }

        static ItemData LoadItem(string file)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{file}.asset");
            Assert.IsNotNull(item, $"{file} introuvable (Tools/Harmont/Build Items).");
            Assert.IsNotNull(item.Effect, $"{file} sans ItemEffect (Tools/Harmont/Build Items).");
            return item;
        }

        [UnityTest]
        public IEnumerator Medkit_Heals50In2Seconds_IsConsumed_RefusedAtFullHealth()
        {
            ItemData medkit = LoadItem("Item_Medkit");

            var config = ScriptableObject.CreateInstance<InventoryConfig>();
            _created.Add(config);
            var player = new GameObject("Player");
            _created.Add(player);
            var health = player.AddComponent<PlayerHealth>();
            var user = player.AddComponent<ItemEffectUser>();
            var inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            Assert.IsTrue(inventory.TryAdd(medkit, 2));
            InventoryUI ui = BuildUI(inventory);
            yield return null;

            // PV pleins : refus, rien n'est consommé.
            Assert.IsTrue(ui.OpenItemMenu(0));
            Assert.IsTrue(ui.IsActionAvailable(ItemAction.Use), "« Utiliser » proposé pour la trousse.");
            Assert.IsFalse(ui.ChooseAction(ItemAction.Use), "Impossible à PV pleins.");
            Assert.AreEqual(2, inventory.Count(medkit));

            health.TakeDamage(new DamageInfo(70f, DamageType.Physical));
            Assert.AreEqual(30f, health.Current, 0.01f);
            Assert.IsTrue(ui.OpenItemMenu(0));
            Assert.IsTrue(ui.ChooseAction(ItemAction.Use));
            Assert.AreEqual(1, inventory.Count(medkit), "Utiliser consomme la trousse.");
            Assert.AreEqual(1, user.ActiveHealCount);

            yield return new WaitForSeconds(1f);
            Assert.Greater(health.Current, 40f, "Le soin est progressif.");
            Assert.Less(health.Current, 75f, "Le soin est progressif.");

            yield return new WaitForSeconds(1.3f);
            Assert.AreEqual(80f, health.Current, 0.01f, "+50 PV au bout de 2 s.");
            Assert.AreEqual(0, user.ActiveHealCount);
        }

        [UnityTest]
        public IEnumerator Bandage_Heals20_AndStopsWitchJellyBurn()
        {
            ItemData bandage = LoadItem("Item_Bandage");
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(FieldScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{FieldScenePath} introuvable (Tools/Harmont/Build Field).");
            while (!load.isDone) yield return null;
            Scene scene = SceneManager.GetSceneByPath(FieldScenePath);
            SceneManager.SetActiveScene(scene);

            try
            {
                var health = Object.FindAnyObjectByType<PlayerHealth>();
                Assert.IsNotNull(health, "Player absent d'AnomalyField.");
                var user = health.GetComponent<ItemEffectUser>();
                Assert.IsNotNull(user, "ItemEffectUser absent du Player (Tools/Harmont/Build Player).");
                var cameraController = health.GetComponent<PlayerCameraController>();
                if (cameraController != null) cameraController.enabled = false;
                var cc = health.GetComponent<CharacterController>();
                yield return new WaitForSeconds(0.3f);

                var jelly = Object.FindAnyObjectByType<WitchJellyAnomaly>();
                Assert.IsNotNull(jelly, "Gelée de sorcière absente d'AnomalyField.");
                Vector3 center = jelly.GetComponent<BoxCollider>().bounds.center;
                center.y = jelly.transform.position.y;

                Teleport(health.gameObject, cc, center);
                yield return new WaitForSeconds(0.3f);
                Teleport(health.gameObject, cc, center + Vector3.back * 3f);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.Greater(jelly.BurnRemaining(health), 0f, "Le joueur brûle après la sortie.");

                float before = health.Current;
                Assert.IsTrue(user.Use(bandage));
                Assert.AreEqual(Mathf.Min(before + 20f, health.Max), health.Current, 0.01f, "+20 PV immédiats.");
                Assert.AreEqual(0f, jelly.BurnRemaining(health), "Le bandage arrête la brûlure.");

                float after = health.Current;
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual(after, health.Current, 0.01f, "Plus de dégâts de brûlure.");
            }
            finally
            {
                Harmont.Core.PersistentRoot.Clear(); // joueur, HUD et morale ne partent pas avec la scène
                SceneManager.UnloadSceneAsync(scene);
                UnityEngine.InputSystem.InputSystem.actions.FindActionMap("UI").Disable();
                UnityEngine.InputSystem.InputSystem.actions.FindActionMap("Player").Enable();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator QuickHeal_H_UsesBestHeal_WithoutInventory()
        {
            ItemData medkit = LoadItem("Item_Medkit");
            ItemData bandage = LoadItem("Item_Bandage");
            var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            try
            {
                var config = ScriptableObject.CreateInstance<InventoryConfig>();
                _created.Add(config);
                var player = new GameObject("Player");
                _created.Add(player);
                player.SetActive(false);
                player.AddComponent<PlayerInputReader>();
                var health = player.AddComponent<PlayerHealth>();
                var user = player.AddComponent<ItemEffectUser>();
                var inventory = player.AddComponent<InventoryManager>();
                inventory.Initialize(config);
                Assert.IsTrue(inventory.TryAdd(bandage, 2));
                Assert.IsTrue(inventory.TryAdd(medkit, 1));
                player.SetActive(true);
                yield return null;

                // PV pleins : rien n'est consommé.
                yield return PressH(keyboard);
                Assert.AreEqual(2, inventory.Count(bandage));
                Assert.AreEqual(1, inventory.Count(medkit));

                // 70 PV manquants : la trousse rend le plus.
                health.TakeDamage(new DamageInfo(70f, DamageType.Physical));
                yield return PressH(keyboard);
                Assert.AreEqual(0, inventory.Count(medkit), "H consomme la trousse.");
                Assert.AreEqual(2, inventory.Count(bandage));
                Assert.AreEqual(1, user.ActiveHealCount, "Soin progressif lancé sans ouvrir l'inventaire.");

                // Sans trousse : le bandage.
                yield return PressH(keyboard);
                Assert.AreEqual(1, inventory.Count(bandage), "H consomme un bandage.");

                // Choix : à 15 PV manquants, trousse et bandage rendent autant ; le plus petit gagne.
                Assert.IsTrue(inventory.TryAdd(medkit, 1));
                user.enabled = false; // arrête les soins progressifs
                user.enabled = true;
                health.Heal(health.Max);
                health.TakeDamage(new DamageInfo(15f, DamageType.Physical));
                Assert.AreSame(bandage, user.FindBestHeal());
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
            }
        }

        static IEnumerator PressH(UnityEngine.InputSystem.Keyboard keyboard)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.H));
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
        }

        static void Teleport(GameObject player, CharacterController cc, Vector3 position)
        {
            cc.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.identity);
            cc.enabled = true;
            Physics.SyncTransforms();
        }

        InventoryUI BuildUI(InventoryManager inventory)
        {
            var root = new GameObject("InventoryPanel", typeof(RectTransform), typeof(Canvas));
            _created.Add(root);
            root.SetActive(false);
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(root.transform, false);
            var grid = new GameObject("Grid", typeof(RectTransform));
            grid.transform.SetParent(content.transform, false);
            var weight = new GameObject("Weight", typeof(RectTransform)).AddComponent<Text>();
            weight.transform.SetParent(content.transform, false);
            var details = new GameObject("Details", typeof(RectTransform)).AddComponent<Text>();
            details.transform.SetParent(content.transform, false);

            var ui = root.AddComponent<InventoryUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("grid").objectReferenceValue = grid.transform;
            so.FindProperty("weightLabel").objectReferenceValue = weight;
            so.FindProperty("detailsLabel").objectReferenceValue = details;
            so.FindProperty("inventory").objectReferenceValue = inventory;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            return ui;
        }
    }
}
#endif
