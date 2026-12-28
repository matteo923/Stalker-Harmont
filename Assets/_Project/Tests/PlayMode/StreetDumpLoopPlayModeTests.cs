using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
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
    /// Boucle Harmont_Street → S1_IndustrialDump → Hub_BarBorscht → Harmont_Street, deux fois, par les vraies sorties
    /// (passage nord sans contrat, extraction, porte du bar) : inventaire, morale, quêtes et artefacts pris sont conservés.
    /// </summary>
    public sealed class StreetDumpLoopPlayModeTests
    {
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";
        const string DumpPath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string DumpSpawnId = "S1_Entrance";
        const string StreetSpawnId = "Street_Bar";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Quest_TestRoom.asset";
        const string BandagePath = "Assets/_Project/ScriptableObjects/Items/Item_Bandage.asset";
        const float MoralDelta = -7f;
        const float Timeout = 20f;

        QuestData _quest;
        ItemData _bandage;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
#if UNITY_EDITOR
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            _bandage = AssetDatabase.LoadAssetAtPath<ItemData>(BandagePath);
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(StreetPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{StreetPath} introuvable (Tools/Harmont/Build Harmont Street).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            Assert.IsNotNull(_quest, QuestPath);
            Assert.IsNotNull(_bandage, BandagePath);
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("StreetDumpLoopTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator Loop_KeepsInventoryMoralQuestsAndWorld()
        {
            // Dans la rue : un objet, un choix moral, une quête à sa deuxième étape.
            Assert.IsTrue(Inventory.TryAdd(_bandage, 2));
            float startMoral = MoralManager.Instance.Score;
            MoralManager.Instance.ModifyMoral(MoralDelta, "test");
            float moral = MoralManager.Instance.Score;
            Assert.AreNotEqual(startMoral, moral);
            Assert.IsTrue(QuestManager.TryStart(_quest));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, _quest.steps[0].id));
            string[] carried = Carried();

            yield return TakeExit(DumpPath);
            AssertKept(carried, moral, "arrivée à la décharge");
            AssertArrivedAt(DumpSpawnId);

            // À la décharge : un artefact pris, un second choix moral.
            string[] all = Artifacts();
            Assert.Greater(all.Length, 1, "Il faut un artefact à prendre et un à laisser.");
            ArtifactPickup artifact = Object.FindObjectsByType<ArtifactPickup>()[0];
            string taken = Describe(artifact);
            Assert.AreEqual(PickupResult.PickedUp, artifact.GetComponent<WorldItem>().TryPickup(Inventory));
            string[] left = all.Where(a => a != taken).ToArray();
            MoralManager.Instance.ModifyMoral(MoralDelta, "test");
            moral = MoralManager.Instance.Score;
            string[] loaded = Carried();
            CollectionAssert.AreNotEqual(carried, loaded, "L'artefact doit être dans l'inventaire.");

            yield return TakeExit(BarPath);
            yield return TakeExit(StreetPath);
            AssertKept(loaded, moral, "retour dans la rue");
            AssertArrivedAt(StreetSpawnId);

            yield return TakeExit(DumpPath);
            AssertKept(loaded, moral, "second aller");
            CollectionAssert.AreEquivalent(left, Artifacts(), "Artefact pris réapparu, ou un autre perdu.");

            yield return TakeExit(BarPath);
            yield return TakeExit(StreetPath);
            AssertKept(loaded, moral, "second retour");
        }

        static void AssertArrivedAt(string spawnId)
        {
            Vector3 arrival = SpawnPoint.Find(SceneManager.GetActiveScene(), spawnId).transform.position;
            Assert.Less(Vector3.Distance(arrival, Player.transform.position), 0.2f, $"Arrivée à {spawnId}.");
        }

        /// <summary>Prend la sortie menant à <paramref name="targetPath"/> (entre dans la zone ou ouvre la porte), sans renvoi à l'arrivée.</summary>
        static IEnumerator TakeExit(string targetPath)
        {
            string target = System.IO.Path.GetFileNameWithoutExtension(targetPath);
            SceneExit exit = Object.FindObjectsByType<SceneExit>()
                .SingleOrDefault(e => e.TargetScene == target);
            Assert.IsNotNull(exit, $"Aucune sortie vers {target} dans {SceneManager.GetActiveScene().name}.");

            PlayerHealth player = Player;
            if (exit.Mode == SceneExitMode.Door)
            {
                exit.Interact(player.gameObject);
            }
            else
            {
                var controller = player.GetComponent<CharacterController>();
                controller.enabled = false;
                player.transform.position = exit.transform.position;
                controller.enabled = true;
                Physics.SyncTransforms();
            }

            float waited = 0f;
            while (!SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < 2f) yield return null;
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, $"La sortie vers {target} n'a rien déclenché.");
            waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Renvoi à l'arrivée.");
            Assert.AreEqual(targetPath, SceneManager.GetActiveScene().path);
            Assert.AreSame(player, Player, "Le joueur doit rester le même, et unique.");
        }

        void AssertKept(string[] carried, float moral, string when)
        {
            CollectionAssert.AreEqual(carried, Carried(), $"Inventaire, {when}.");
            Assert.AreEqual(moral, MoralManager.Instance.Score, 1e-4f, $"Morale, {when}.");
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest), $"Quête, {when}.");
            Assert.AreSame(_quest.steps[1], QuestManager.GetCurrentStep(_quest), $"Étape de quête, {when}.");
        }

        static PlayerHealth Player => Object.FindObjectsByType<PlayerHealth>().Single();
        static InventoryManager Inventory => Player.GetComponent<InventoryManager>();

        static string[] Carried()
        {
            var stacks = new List<string>();
            foreach (InventoryStack stack in Inventory.Stacks) stacks.Add($"{stack.Slot} {stack.Item.name} x{stack.Amount}");
            stacks.Sort(System.StringComparer.Ordinal);
            return stacks.ToArray();
        }

        static string[] Artifacts() => Object.FindObjectsByType<ArtifactPickup>().Select(Describe).ToArray();
        static string Describe(ArtifactPickup artifact) => artifact.name + artifact.transform.position;
    }
}
