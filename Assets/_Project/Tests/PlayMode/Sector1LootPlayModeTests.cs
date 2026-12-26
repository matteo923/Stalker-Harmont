#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Butin de S1_IndustrialDump (Build Sector 1) : trois artefacts vendables au sol, un par type d'anomalie, et des
    /// caisses de boulons et de munitions ; ce qui est pris le reste après un aller-retour au bar. Un paquet de
    /// boulons remplit la sacoche, et il est refusé quand il n'y tient pas.
    /// </summary>
    public sealed class Sector1LootPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string HubPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const float Timeout = 15f;
        const float GroundHeight = 0.3f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Sector 1).");
            while (!load.isDone) yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("Sector1LootTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator Loot_IsPlaced_ReachableFromSafePath()
        {
            var pairs = Spawner.Pairs;
            Assert.AreEqual(3, pairs.Count, "Artefacts posés.");
            Assert.AreEqual(3, pairs.Select(p => p.anomaly.GetType()).Distinct().Count(), "Un artefact par type d'anomalie.");
            foreach (var (anomaly, artifact) in pairs)
            {
                Assert.Less(artifact.transform.position.y, GroundHeight, $"{artifact.name} n'est pas au sol.");
                ItemData item = artifact.GetComponent<WorldItem>().Item;
                Assert.IsTrue(item is ArtifactData && item.SellValue > 0, $"{item.name} n'est pas vendable.");
            }

            var path = Object.FindAnyObjectByType<SafePath>();
            Assert.IsNull(path.Verify(out Vector3 at), $"Anomalie sur le chemin sûr en {at}.");
            for (int i = 0; i + 1 < path.PointCount; i++)
            {
                Assert.IsTrue(NavMesh.SamplePosition(path.Point(i), out NavMeshHit from, 0.5f, NavMesh.AllAreas), $"Point {i} hors NavMesh.");
                Assert.IsFalse(NavMesh.Raycast(from.position, path.Point(i + 1), out _, NavMesh.AllAreas), $"Obstacle après le point {i}.");
            }

            Assert.AreEqual(2, Crates().Count(c => Holds(c, "Item_Bolts")), "Caisses de boulons.");
            Assert.AreEqual(2, Crates().Count(c => c.Inventory.Stacks.Any(s => s.Item.Category == ItemCategory.Munition)), "Caisses de munitions.");
            yield break;
        }

        [UnityTest]
        public IEnumerator TakenLoot_StaysTaken_AfterTwoRoundTrips()
        {
            var inventory = Player.GetComponent<InventoryManager>();
            foreach (ArtifactPickup artifact in Spawner.Spawned.Take(2).ToArray())
                Assert.AreEqual(PickupResult.PickedUp, artifact.GetComponent<WorldItem>().TryPickup(inventory));
            yield return null; // détruits en fin d'image
            string left = Artifacts().Single();

            // Une caisse vidée, une autre entamée, les deux dernières intactes.
            LootContainer[] crates = Crates();
            foreach (InventoryStack stack in crates[0].Inventory.Stacks.ToArray())
                Assert.IsTrue(crates[0].Inventory.Remove(stack.Item, stack.Amount));
            Assert.IsTrue(crates[1].Inventory.Remove(crates[1].Inventory.Stacks[0].Item, 1));
            string[] contents = Contents();

            for (int trip = 1; trip <= 2; trip++)
            {
                yield return Travel(HubPath);
                yield return Travel(ScenePath);
                yield return null;
                CollectionAssert.AreEqual(new[] { left }, Artifacts(), $"Artefacts, aller-retour {trip}.");
                CollectionAssert.AreEqual(contents, Contents(), $"Caisses, aller-retour {trip}.");
                Assert.IsTrue(Crates()[0].IsEmpty, $"Caisse vidée remplie, aller-retour {trip}.");
            }
        }

        [UnityTest]
        public IEnumerator BoltPack_FillsPouch_RefusedWhenItDoesNotFit()
        {
            ItemData pack = Crates().First(c => Holds(c, "Item_Bolts")).Inventory.Stacks[0].Item;
            var pouch = Player.GetComponent<BoltPouch>();
            var user = Player.GetComponent<BoltPackUser>();
            Assert.IsTrue(user.CanUse(pack), "Le joueur ne sait pas utiliser le paquet (Build Player).");

            pouch.Restore(pouch.Max - user.BoltsPerPack);
            Assert.IsTrue(user.Use(pack));
            Assert.AreEqual(pouch.Max, pouch.Count);
            pouch.Restore(pouch.Max - user.BoltsPerPack + 1);
            Assert.IsFalse(user.Use(pack), "Des boulons seraient perdus.");
            Assert.AreEqual(pouch.Max - user.BoltsPerPack + 1, pouch.Count);
            yield break;
        }

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();
        static ArtifactSpawner Spawner => Object.FindAnyObjectByType<ArtifactSpawner>();
        static LootContainer[] Crates() => Object.FindObjectsByType<LootContainer>()
            .Where(c => c.name.StartsWith("LootCrate_")).OrderBy(c => c.name, System.StringComparer.Ordinal).ToArray();
        static bool Holds(LootContainer crate, string asset) => crate.Inventory.Stacks.Any(s => s.Item.name == asset);
        static string[] Contents() => Crates()
            .Select(c => $"{c.name}: {string.Join(", ", c.Inventory.Stacks.Select(s => $"{s.Item.Id} x{s.Amount}"))}").ToArray();
        static string[] Artifacts() => Object.FindObjectsByType<ArtifactPickup>()
            .Select(a => a.name + a.transform.position).ToArray();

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
#endif
