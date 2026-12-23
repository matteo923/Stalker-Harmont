using System.Collections;
using Harmont.Core;
using Harmont.Player;
using Harmont.Quests;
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
    /// Porte du bar, de Harmont_Street à Hub_BarBorscht et retour : visée par le joueur placé devant, elle le
    /// mène au bon point de l'autre scène, dos à la porte, au sol et sans renvoi.
    /// </summary>
    public sealed class BarDoorPlayModeTests
    {
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string StreetSpawnId = "Street_Bar";
        const string BarSpawnId = "Spawn_Player_Entrance";
        const float TransitionTimeout = 20f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(StreetPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{StreetPath} introuvable (Tools/Harmont/Build Harmont Street).");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            Scene empty = SceneManager.CreateScene("BarDoorTests_Empty");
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
        public IEnumerator Door_LinksStreetAndBarBothWays()
        {
            yield return PassDoor(StreetSpawnId, BarPath, BarSpawnId);
            yield return PassDoor(BarSpawnId, StreetPath, StreetSpawnId);
            yield return PassDoor(StreetSpawnId, BarPath, BarSpawnId);
        }

        /// <summary>Du point devant la porte, face à elle : elle est visée, on la passe, on arrive dos à l'autre.</summary>
        static IEnumerator PassDoor(string fromSpawnId, string targetPath, string targetSpawnId)
        {
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.IsNotNull(player, "Player absent.");
            Transform from = FindSpawn(fromSpawnId);
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(from.position, from.rotation * Quaternion.Euler(0f, 180f, 0f));
            controller.enabled = true;
            Physics.SyncTransforms();
            player.GetComponent<PlayerCameraController>().SnapBehindPlayer();
            yield return new WaitForSeconds(0.5f);

            var door = player.GetComponent<PlayerInteractor>().Current as SceneExit;
            Assert.IsNotNull(door, $"Porte non visée depuis {fromSpawnId}.");
            Assert.AreEqual(SceneExitMode.Door, door.Mode);
            door.Interact(player.gameObject);
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Aucun passage lancé.");

            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && waited < TransitionTimeout)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Renvoi à l'arrivée.");
            Assert.AreEqual(targetPath, SceneManager.GetActiveScene().path);

            Transform to = FindSpawn(targetSpawnId);
            Assert.Less(Vector3.Distance(player.transform.position, to.position), 0.2f, $"Position à {targetSpawnId}.");
            Assert.Less(Vector3.Angle(player.transform.forward, to.forward), 5f, $"Orientation à {targetSpawnId}.");
        }

        static Transform FindSpawn(string id)
        {
            SpawnPoint spawn = SpawnPoint.Find(SceneManager.GetActiveScene(), id);
            Assert.IsNotNull(spawn, $"SpawnPoint « {id} » absent.");
            return spawn.transform;
        }
    }
}
