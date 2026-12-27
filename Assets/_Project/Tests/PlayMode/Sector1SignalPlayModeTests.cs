#if UNITY_EDITOR
using System.Collections;
using Harmont.Audio;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Q02 dans S1_IndustrialDump (Build Sector 1) : le PDA visé et ramassé au pied du grillage démarre la quête et verse
    /// ses enregistrements ; le corps et la radio qui émet, sous le transformateur, franchissent l'étape « signal ».
    /// </summary>
    public sealed class Sector1SignalPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q02_LastFrequency.asset";

        Keyboard _keyboard;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            NoteArchive.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Sector 1).");
            while (!load.isDone) yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            PersistentRoot.Clear();
            QuestManager.Clear();
            NoteArchive.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("Sector1SignalTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator PdaPickedUp_StartsQ02_ThenSignalFoundUnderTransformer()
        {
            var quest = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            Assert.IsNotNull(quest, "Q02_LastFrequency absente.");
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            var pda = GameObject.Find("WorldItem_PDA_Marek").GetComponent<WorldItem>();
            ItemData item = pda.Item;
            player.GetComponent<PlayerCameraController>().enabled = false; // la visée est pilotée par le test

            Vector3 center = pda.GetComponent<Collider>().bounds.center;
            Teleport(player, pda.transform.position + Vector3.forward * 1.2f, Vector3.back);
            Transform target = player.transform.Find("CameraTarget");
            for (int i = 0; i < 40; i++)
            {
                target.rotation = Quaternion.LookRotation(center - Camera.main.transform.position);
                yield return null;
            }
            Assert.AreSame(pda, player.GetComponent<PlayerInteractor>().Current, "PDA non visé.");
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(quest));
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(1, player.GetComponent<InventoryManager>().Count(item));
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest), "Le ramassage doit démarrer la quête.");
            Assert.AreEqual("signal", QuestManager.GetCurrentStep(quest).id);
            Assert.AreEqual(3, NoteArchive.Notes.Count, "Le PDA verse ses trois enregistrements.");

            Vector3 transformer = GameObject.Find("Transformer").transform.position;
            GameObject body = GameObject.Find("Body_Marek");
            var radio = Object.FindAnyObjectByType<RadioSignal>();
            Assert.IsNotNull(body, "Corps absent.");
            Assert.IsNotNull(radio, "Radio absente.");
            Assert.IsTrue(radio.GetComponent<AudioSource>().isPlaying, "La radio doit émettre.");
            Assert.Less(Vector3.Distance(radio.transform.position, transformer), 1.5f);
            Bounds bounds = body.GetComponentInChildren<SkinnedMeshRenderer>().bounds;
            Assert.Less(Vector3.ProjectOnPlane(bounds.center - transformer, Vector3.up).magnitude, 1f, "Le corps est sous le transformateur.");

            Teleport(player, transformer + Vector3.forward * 1.6f, Vector3.back);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual("retour", QuestManager.GetCurrentStep(quest).id, "Trouver le signal doit franchir l'étape.");
        }

        static void Teleport(PlayerHealth player, Vector3 position, Vector3 facing)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
            controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}
#endif
