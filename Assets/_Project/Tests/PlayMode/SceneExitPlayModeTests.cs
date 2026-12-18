using System.Collections;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Aller-retour entre SceneExit_A (zone) et SceneExit_B (porte), générées par Build Scene Exit Test :
    /// PV, boulons et batterie de lampe conservés, arrivée au point de la sortie visée, point de contrôle
    /// enregistré avec l'état transmis, pas de renvoi immédiat par la zone d'arrivée.
    /// </summary>
    public sealed class SceneExitPlayModeTests
    {
        const string SceneAPath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string SceneBPath = "Assets/_Project/Scenes/SceneExit_B.unity";
        const string ExitAId = "A_North";
        const string ExitBId = "B_North";
        const float Health = 37f;
        const int Bolts = 7;
        const float Charge = 123f;
        const float TransitionTimeout = 10f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(SceneAPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{SceneAPath} introuvable (Tools/Harmont/Build Scene Exit Test).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f); // le joueur se pose au sol
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneExit.IsTransitioning) yield return null;
            Scene loaded = SceneManager.GetActiveScene();
            Scene empty = SceneManager.CreateScene("SceneExitTests_Empty");
            SceneManager.SetActiveScene(empty);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator RoundTrip_KeepsHealthBoltsAndBattery()
        {
            // Scène A : état non standard.
            PlayerHealth health = FindPlayer();
            health.Restore(Health);
            health.GetComponentInChildren<BoltPouch>().Restore(Bolts);
            Flashlight flashlight = health.GetComponentInChildren<Flashlight>(true);
            Assert.IsTrue(flashlight.HasBattery, "Lampe sans FlashlightConfig.");
            flashlight.SetOn(false); // éteinte : la charge ne bouge plus
            flashlight.RestoreCharge(Charge);

            // Aller : le joueur entre dans la zone de sortie de A.
            SceneExit zone = FindExit(ExitAId);
            Assert.AreEqual(SceneExitMode.Zone, zone.Mode);
            Teleport(health.transform, zone.transform.position);
            yield return WaitForArrival(SceneBPath);

            health = FindPlayer();
            AssertState(health, "après l'aller");
            SceneExit door = FindExit(ExitBId);
            AssertAt(health.transform, door, "arrivée dans B");
            Assert.AreEqual(Health, Object.FindAnyObjectByType<CheckpointSystem>().SavedHealth, 1e-4f,
                "Le point de contrôle de B n'a pas enregistré les PV transmis.");

            // Retour : interaction avec la porte de B.
            Assert.AreEqual(SceneExitMode.Door, door.Mode);
            Assert.IsTrue(door.CanInteract(health.gameObject));
            door.Interact(health.gameObject);
            yield return WaitForArrival(SceneAPath);

            health = FindPlayer();
            AssertState(health, "après le retour");
            zone = FindExit(ExitAId);
            AssertAt(health.transform, zone, "arrivée dans A");
            Assert.AreEqual(Bolts, Object.FindAnyObjectByType<CheckpointSystem>().SavedBolts);

            // Arrivée hors de la zone et zone désarmée : pas de renvoi vers B.
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(SceneExit.IsTransitioning, "La zone d'arrivée a relancé un passage.");
            Assert.AreEqual(SceneAPath, SceneManager.GetActiveScene().path);
        }

        static IEnumerator WaitForArrival(string scenePath)
        {
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(SceneExit.IsTransitioning, "Aucun passage lancé.");
            float waited = 0f;
            while (SceneExit.IsTransitioning && waited < TransitionTimeout)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsFalse(SceneExit.IsTransitioning, "Passage non terminé à temps.");
            Assert.AreEqual(scenePath, SceneManager.GetActiveScene().path);
        }

        static void AssertState(PlayerHealth health, string when)
        {
            Assert.AreEqual(Health, health.Current, 1e-4f, $"PV {when}.");
            Assert.AreEqual(Bolts, health.GetComponentInChildren<BoltPouch>().Count, $"Boulons {when}.");
            Flashlight flashlight = health.GetComponentInChildren<Flashlight>(true);
            Assert.AreEqual(Charge, flashlight.Charge, 1e-3f, $"Batterie {when}.");
            Assert.IsFalse(flashlight.IsOn, $"Lampe rallumée {when}.");
        }

        static void AssertAt(Transform player, SceneExit exit, string when)
        {
            Vector3 delta = player.position - exit.SpawnPosition;
            delta.y = 0f;
            Assert.Less(delta.magnitude, 0.2f, $"Position {when}.");
        }

        static PlayerHealth FindPlayer()
        {
            var health = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsNotNull(health, "Player absent.");
            return health;
        }

        static SceneExit FindExit(string id)
        {
            foreach (SceneExit exit in Object.FindObjectsByType<SceneExit>())
                if (exit.ExitId == id) return exit;
            Assert.Fail($"SceneExit « {id} » absente.");
            return null;
        }

        static void Teleport(Transform player, Vector3 position)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}
