using System.Collections;
using System.Linq;
using Harmont.AI;
using Harmont.Anomalies;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Mémoire du monde (<see cref="WorldState"/>) : objet au sol, caisse, porte et PNJ de SceneExit_A, artefacts
    /// d'AnomalyField, retrouvés tels quels après un aller-retour par SceneExit_B.
    /// </summary>
    public sealed class WorldStatePlayModeTests
    {
        const string SceneAPath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string SceneBPath = "Assets/_Project/Scenes/SceneExit_B.unity";
        const string FieldPath = "Assets/_Project/Scenes/AnomalyField.unity";
        const string HubPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const float Timeout = 15f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("WorldStateTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator RoundTrips_NothingComesBack()
        {
            yield return Open(SceneAPath);
            var inventory = Player.GetComponent<InventoryManager>();
            Assert.AreEqual(2, Items().Length, "Objets au sol de SceneExit_A (Build Scene Exit Test).");

            Vector3 left = Items()[1].transform.position;
            Assert.AreEqual(PickupResult.PickedUp, Items()[0].TryPickup(inventory));
            ItemData medkit = Crate().Inventory.Stacks[0].Item;
            Assert.IsTrue(Crate().Inventory.Remove(medkit));
            int crateUnits = Units(Crate());
            Object.FindAnyObjectByType<Door>().Interact(Player.gameObject);

            // Tué sans auteur, puis fouillé : un seul malus, compté avant de partir.
            NPCHealth npc = Npc();
            npc.TakeDamage(new DamageInfo(1000f, DamageType.Physical));
            LootContainer corpse = npc.GetComponent<LootContainer>();
            corpse.Add(medkit, 2);
            float moral = MoralManager.Instance.Score;
            Assert.IsTrue(corpse.Inventory.Remove(medkit));
            Assert.Less(MoralManager.Instance.Score, moral, "Fouiller un innocent doit coûter.");
            moral = MoralManager.Instance.Score;
            int corpseUnits = Units(corpse);

            float waited = 0f;
            while (!npc.GetComponent<Ragdoll>().IsSettled && (waited += Time.deltaTime) < Timeout) yield return null;
            yield return new WaitForSeconds(1f);
            Vector3 chest = Chest(npc).position;
            Pose weapon = npc.GetComponent<NPCWeapon>().DroppedPose.Value;
            Quaternion door = Hinge().rotation;
            Assert.Greater(Quaternion.Angle(door, Quaternion.identity), 45f, "Porte non ouverte.");

            int deaths = 0;
            void Count(NPCDied _) => deaths++;
            EventBus.Subscribe<NPCDied>(Count);
            try
            {
                for (int trip = 1; trip <= 2; trip++)
                {
                    yield return Travel(SceneBPath);
                    yield return Travel(SceneAPath);
                    yield return new WaitForSeconds(0.5f); // un corps ou une arme mal posés bougeraient
                    string when = $"aller-retour {trip}";

                    Assert.AreEqual(1, Items().Length, $"Objet ramassé réapparu ou objet laissé perdu, {when}.");
                    Assert.Less(Vector3.Distance(left, Items()[0].transform.position), 0.01f, $"Mauvais objet retiré, {when}.");
                    Assert.AreEqual(0, Crate().Inventory.Count(medkit), $"Caisse remplie, {when}.");
                    Assert.AreEqual(crateUnits, Units(Crate()), $"Contenu de la caisse, {when}.");
                    Assert.IsTrue(Object.FindAnyObjectByType<Door>().IsOpen, $"Porte refermée, {when}.");
                    Assert.Less(Quaternion.Angle(door, Hinge().rotation), 1f, $"Battant déplacé, {when}.");

                    npc = Npc();
                    corpse = npc.GetComponent<LootContainer>();
                    Assert.IsTrue(npc.IsDead, $"PNJ ressuscité, {when}.");
                    Assert.IsTrue(npc.GetComponent<Ragdoll>().IsActive, $"Cadavre debout, {when}.");
                    Assert.Less(Vector3.Distance(chest, Chest(npc).position), 0.1f, $"Cadavre déplacé, {when}.");
                    Pose dropped = npc.GetComponent<NPCWeapon>().DroppedPose.Value;
                    Assert.Less(Vector3.Distance(weapon.position, dropped.position), 0.1f, $"Arme déplacée, {when}.");
                    Assert.IsTrue(corpse.CanInteract(Player.gameObject), $"Cadavre non fouillable, {when}.");
                    Assert.AreEqual(corpseUnits, Units(corpse), $"Butin du cadavre, {when}.");
                    Assert.AreEqual(moral, MoralManager.Instance.Score, 1e-4f, $"Morale, {when}.");
                }
                Assert.AreEqual(0, deaths, "Mort publiée une seconde fois.");
                Assert.IsTrue(corpse.Inventory.Remove(medkit));
                Assert.AreEqual(moral, MoralManager.Instance.Score, 1e-4f, "Second malus pour le même cadavre.");
            }
            finally
            {
                EventBus.Unsubscribe<NPCDied>(Count);
            }
        }

        /// <summary>Artefact pris : absent au retour. Artefact rendu par une reprise au point de contrôle : présent.</summary>
        [UnityTest]
        public IEnumerator RoundTrip_TakenArtifactStaysGone_RestoredOneStays()
        {
            yield return Open(FieldPath);
            string[] all = Artifacts();
            Assert.Greater(all.Length, 1);

            string taken = Take();
            yield return Travel(SceneBPath);
            yield return Travel(FieldPath);
            string[] expected = all.Where(n => n != taken).ToArray();
            CollectionAssert.AreEquivalent(expected, Artifacts(), "Artefact pris réapparu, ou un autre perdu.");

            Take();
            yield return null; // l'artefact pris est détruit en fin d'image
            Object.FindAnyObjectByType<CheckpointSystem>().Restore();
            yield return null;
            CollectionAssert.AreEquivalent(expected, Artifacts(), "Reprise au point de contrôle.");
            yield return Travel(SceneBPath);
            yield return Travel(FieldPath);
            CollectionAssert.AreEquivalent(expected, Artifacts(), "Artefact rendu par la reprise, perdu au retour.");

            string Take()
            {
                ArtifactPickup artifact = Object.FindAnyObjectByType<ArtifactSpawner>().Spawned.First(a => a != null);
                string name = artifact.name + artifact.transform.position;
                Assert.AreEqual(PickupResult.PickedUp,
                    artifact.GetComponent<WorldItem>().TryPickup(Player.GetComponent<InventoryManager>()));
                return name;
            }
        }

        /// <summary>Partie oubliée (PersistentRoot.Clear) : la scène repart à neuf.</summary>
        [UnityTest]
        public IEnumerator Clear_ForgetsTheWorld()
        {
            yield return Open(SceneAPath);
            Items()[0].TryPickup(Player.GetComponent<InventoryManager>());
            yield return Travel(SceneBPath);
            WorldState.Clear();
            yield return Travel(SceneAPath);
            Assert.AreEqual(2, Items().Length);
            Assert.IsFalse(Npc().IsDead);
        }

#if UNITY_EDITOR
        /// <summary>Sauvegarde du vrai joueur et de quatre scènes : même JSON une fois relue, et chaque scène retrouvée.</summary>
        [UnityTest]
        public IEnumerator SaveData_JsonRoundTrip_IsIdentical_AndGivesTheWorldBack()
        {
            yield return Open(SceneAPath);
            Assert.AreEqual(PickupResult.PickedUp, Items()[0].TryPickup(Player.GetComponent<InventoryManager>()));
            Object.FindAnyObjectByType<Door>().Interact(Player.gameObject);
            Npc().TakeDamage(new DamageInfo(1000f, DamageType.Physical));

            yield return Travel(FieldPath);
            ArtifactPickup artifact = Object.FindAnyObjectByType<ArtifactSpawner>().Spawned.First(a => a != null);
            Assert.AreEqual(PickupResult.PickedUp,
                artifact.GetComponent<WorldItem>().TryPickup(Player.GetComponent<InventoryManager>()));
            yield return null; // l'artefact pris est détruit en fin d'image
            string[] artifacts = Artifacts();

            yield return Travel(HubPath);
            var shop = Object.FindAnyObjectByType<ShopManager>();
            Player.GetComponent<PlayerWallet>().Add(100000);
            Assert.IsTrue(Enumerable.Range(0, shop.Data.Offers.Count)
                .Any(i => shop.Buy(Player.gameObject, i, 1) == ShopResult.Success), "Aucun achat possible.");
            int[] stock = shop.CaptureStock();

            yield return Travel(SceneBPath);
            string json = SaveAll();
            SaveData data = SaveData.FromJson(json);
            Assert.AreEqual(json, data.ToJson());
            Assert.AreEqual(SceneBPath, data.scene);
            Assert.IsTrue(data.world.Any(w => w.corpses.Length > 0), "Cadavre absent.");
            Assert.IsTrue(data.world.Any(w => w.doors.Length > 0), "Porte absente.");
            Assert.IsTrue(data.world.Any(w => w.artifacts.Length > 0), "Artefacts absents.");
            Assert.IsTrue(data.world.Any(w => w.shops.Length > 0), "Boutique absente.");

            WorldState.Clear();
            Player.Restore(1f);
            Player.GetComponent<InventoryManager>().RestoreSnapshot(null);
            Player.GetComponent<PlayerWallet>().Restore(0);
            Player.transform.position += Vector3.up;
            Assert.AreNotEqual(json, SaveAll());
            var assets = new ProjectAssets();
            foreach (ISaveable system in Systems().OrderBy(s => s.LoadOrder)) system.LoadFrom(data, assets);
            Assert.AreEqual(json, SaveAll());

            yield return Travel(SceneAPath);
            Assert.AreEqual(1, Items().Length, "Objet ramassé réapparu.");
            Assert.IsTrue(Object.FindAnyObjectByType<Door>().IsOpen, "Porte refermée.");
            Assert.IsTrue(Npc().IsDead, "PNJ ressuscité.");
            yield return Travel(FieldPath);
            CollectionAssert.AreEquivalent(artifacts, Artifacts(), "Artefacts.");
            yield return Travel(HubPath);
            CollectionAssert.AreEqual(stock, Object.FindAnyObjectByType<ShopManager>().CaptureStock(), "Stock.");
        }

        static ISaveable[] Systems() => Player.GetComponentsInChildren<ISaveable>(true).Concat(new[]
        {
            MoralManager.Instance, QuestManager.Saveable, DialogueFlags.Saveable, NoteArchive.Saveable, WorldState.Saveable,
        }).ToArray();

        static string SaveAll()
        {
            var data = new SaveData();
            foreach (ISaveable system in Systems()) system.SaveTo(data);
            return data.ToJson();
        }

        sealed class ProjectAssets : ISaveAssets
        {
            readonly ItemDatabase _items =
                AssetDatabase.LoadAssetAtPath<ItemDatabase>("Assets/_Project/ScriptableObjects/Items/ItemDatabase.asset");

            public ItemData FindItem(string id) => _items.Get(id);
            public QuestData FindQuest(string id) => null; // aucune quête dans ce test
            public NoteData FindNote(string assetName) => null;
        }
#endif

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();
        static WorldItem[] Items() => Object.FindObjectsByType<WorldItem>().OrderBy(i => i.transform.position.z).ToArray();
        static LootContainer Crate() => Object.FindObjectsByType<LootContainer>().First(c => !c.TryGetComponent(out NPCHealth _));
        static NPCHealth Npc() => Object.FindAnyObjectByType<NPCHealth>();
        static Transform Hinge() => Object.FindAnyObjectByType<Door>().transform.Find("Hinge");
        static Transform Chest(NPCHealth npc) => npc.GetComponent<Ragdoll>().Parts[Ragdoll.ChestPart].bone;
        static int Units(LootContainer container) => container.Inventory.Stacks.Sum(s => s.Amount);
        static string[] Artifacts() => Object.FindObjectsByType<ArtifactPickup>()
            .Select(a => a.name + a.transform.position).ToArray();

        static IEnumerator Open(string path)
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{path} introuvable.");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
        }

        static IEnumerator Travel(string path)
        {
            Assert.IsTrue(SceneTransitionManager.Load(Player, path, null, 0.05f, Color.black), $"Passage vers {path} refusé.");
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            Assert.AreEqual(path, SceneManager.GetActiveScene().path);
        }
    }
}
