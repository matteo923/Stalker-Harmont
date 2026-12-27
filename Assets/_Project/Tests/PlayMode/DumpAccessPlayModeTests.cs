#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using Harmont.Core;
using Harmont.Dialogue;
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

namespace Harmont.Tests
{
    /// <summary>
    /// Aller et retour entre Hub_BarBorscht et S1_IndustrialDump : la porte de derrière du bar est fermée sans contrat,
    /// ouverte une fois Q_Main_Act1 commencée ; l'extraction ramène devant elle. Un poste radio attend à l'arrivée.
    /// </summary>
    public sealed class DumpAccessPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string DumpPath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q_Main_Act1.asset";
        const string BarSpawnId = "Spawn_Player_Dump";
        const string DumpSpawnId = "S1_Entrance";
        const float Timeout = 20f;
        const float RadioReach = 4f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("DumpAccessTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator Door_IsClosedWithoutContract_ThenLeadsToDumpAndBack()
        {
            PlayerHealth player = Object.FindAnyObjectByType<PlayerHealth>();
            Transform front = FindSpawn(BarSpawnId);
            Place(player, front.position, front.rotation * Quaternion.Euler(0f, 180f, 0f));
            player.GetComponent<PlayerCameraController>().SnapBehindPlayer();
            yield return new WaitForSeconds(0.5f);

            var door = player.GetComponent<PlayerInteractor>().Current as SceneExit;
            Assert.IsNotNull(door, "Porte de la décharge non visée.");
            Assert.AreEqual("S1_IndustrialDump", door.TargetScene);
            string lockedPrompt = door.Prompt;
            Assert.IsTrue(door.IsLocked, "Sans contrat, la porte doit être fermée.");
            door.Interact(player.gameObject);
            Assert.IsFalse(door.Use(player));
            yield return new WaitForSeconds(0.2f);
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage lancé sans contrat.");
            Assert.AreEqual(BarPath, SceneManager.GetActiveScene().path);

            Assert.IsTrue(QuestManager.TryStart(AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath)));
            Assert.IsFalse(door.IsLocked, "Le contrat doit ouvrir la porte.");
            Assert.AreNotEqual(lockedPrompt, door.Prompt);
            door.Interact(player.gameObject);
            yield return Arrive(player, DumpPath, DumpSpawnId);

            // Lieu écrit sur la ligne d'une sauvegarde faite ici.
            var slots = Object.FindAnyObjectByType<SaveSlotUI>(FindObjectsInactive.Include);
            MethodInfo placeOf = typeof(SaveSlotUI).GetMethod("PlaceOf", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual("La décharge", placeOf.Invoke(slots, new object[] { DumpPath }), "Lieu sans nom dans les sauvegardes.");

            var radio = Object.FindAnyObjectByType<SaveTerminalInteractable>();
            Assert.IsNotNull(radio, "Poste radio absent de la décharge.");
            Assert.Less(Vector3.Distance(radio.transform.position, player.transform.position), RadioReach, "Poste loin de l'arrivée.");
            Vector3 facing = Quaternion.Euler(0f, radio.transform.eulerAngles.y, 0f) * Vector3.forward;
            Vector3 stand = radio.transform.position + facing * 1.1f;
            stand.y = player.transform.position.y;
            Place(player, stand, Quaternion.LookRotation(-facing));
            // Regard baissé vers le poste, comme le ferait le joueur à la souris.
            var view = player.GetComponent<PlayerCameraController>();
            view.SnapBehindPlayer();
            yield return new WaitForSeconds(0.3f);
            view.enabled = false;
            var target = (Transform)new SerializedObject(view).FindProperty("cameraTarget").objectReferenceValue;
            Vector3 center = radio.GetComponent<Collider>().bounds.center;
            for (float waited = 0f; waited < 0.8f; waited += Time.deltaTime)
            {
                target.rotation = Quaternion.LookRotation(center - Camera.main.transform.position);
                yield return null;
            }
            Assert.AreSame(radio, player.GetComponent<PlayerInteractor>().Current, "Poste non visé.");
            view.enabled = true;

            SceneExit back = Object.FindObjectsByType<SceneExit>().Single(e => e.TargetScene == "Hub_BarBorscht");
            Assert.IsFalse(back.IsLocked, "Le retour est toujours ouvert.");
            Place(player, back.transform.position, player.transform.rotation);
            float elapsed = 0f;
            while (!SceneTransitionManager.IsTransitioning && (elapsed += Time.unscaledDeltaTime) < 2f) yield return null;
            yield return Arrive(player, BarPath, BarSpawnId);
        }

        static IEnumerator Arrive(PlayerHealth player, string path, string spawnId)
        {
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Aucun passage lancé.");
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Renvoi à l'arrivée.");
            Assert.AreEqual(path, SceneManager.GetActiveScene().path);
            Assert.Less(Vector3.Distance(player.transform.position, FindSpawn(spawnId).position), 0.2f, $"Position à {spawnId}.");
        }

        static void Place(PlayerHealth player, Vector3 position, Quaternion rotation)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(position, rotation);
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        static Transform FindSpawn(string id)
        {
            SpawnPoint spawn = SpawnPoint.Find(SceneManager.GetActiveScene(), id);
            Assert.IsNotNull(spawn, $"SpawnPoint « {id} » absent.");
            return spawn.transform;
        }
    }
}
#endif
