#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Q09 dans le monde, au clavier : les deux moitiés de S1_IndustrialDump (Build Sector 1) ramassées dans un ordre puis dans
    /// l'autre, et Anya à sa porte dans Harmont_Street (Build Harmont Street), muette avant son étape.
    /// </summary>
    public sealed class TornPhotoWorldPlayModeTests
    {
        const string DumpPath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q09_TornPhoto.asset";
        const string PhotoPath = "Assets/_Project/ScriptableObjects/Items/Item_TornPhoto.asset";
        const string Wreck = "WorldItem_TornPhoto_Wreck";
        const string Camp = "WorldItem_TornPhoto_Camp";

        Keyboard _keyboard;
        PlayerHealth _player;
        QuestData _quest;
        ItemData _photo;

        [SetUp]
        public void SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            _photo = AssetDatabase.LoadAssetAtPath<ItemData>(PhotoPath);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(_keyboard);
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("TornPhotoWorldTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator Halves_AreCollected_InAnyOrder([Values(false, true)] bool campFirst)
        {
            yield return LoadScene(DumpPath);
            var inventory = _player.GetComponent<InventoryManager>();
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest));
            GameObject body = GameObject.Find("Body_Micha");
            Assert.IsNotNull(body, "Corps de Micha absent.");
            Vector3 toBody = body.GetComponentInChildren<SkinnedMeshRenderer>().bounds.center - GameObject.Find(Wreck).transform.position;
            Assert.Less(Vector3.ProjectOnPlane(toBody, Vector3.up).magnitude, 3f, "Le corps doit être près de la moitié de photo.");

            yield return PickUp(campFirst ? Camp : Wreck);
            Assert.AreEqual(1, inventory.Count(_photo));
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest), "La première moitié doit démarrer la quête.");
            Assert.AreEqual("photo", QuestManager.GetCurrentStep(_quest).id);

            yield return PickUp(campFirst ? Wreck : Camp);
            Assert.AreEqual(2, inventory.Count(_photo));
            Assert.AreEqual("barman", QuestManager.GetCurrentStep(_quest).id, "La seconde moitié doit mener au Barman.");
        }

        [UnityTest]
        public IEnumerator Anya_AtHerDoor_HearsTheTruth()
        {
            yield return LoadScene(StreetPath);
            var anya = GameObject.Find("Anya").GetComponent<DialogueNPC>();
            Vector3 front = anya.transform.position + anya.transform.forward * 1.5f;
            Assert.IsTrue(_player.GetComponent<InventoryManager>().TryAdd(_photo, 2));
            Assert.IsTrue(QuestManager.TryStart(_quest));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "moitie"));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "photo"));

            Teleport(front);
            yield return Aim(anya);
            Assert.AreEqual("barman", QuestManager.GetCurrentStep(_quest).id, "Le Barman d'abord.");
            Assert.IsNull(_player.GetComponent<PlayerInteractor>().Current, "Anya n'a rien à dire avant son étape.");

            Assert.IsTrue(QuestManager.TryAdvance(_quest, "barman"));
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Devant sa porte, l'étape doit être franchie.");
            yield return Aim(anya);
            Assert.AreSame(anya, _player.GetComponent<PlayerInteractor>().Current, "Anya non visée.");
            float moral = MoralManager.Instance.Score;
            yield return Press(Key.F);
            var dialogue = Object.FindAnyObjectByType<DialogueManager>();
            Assert.IsTrue(dialogue.IsOpen, "Dialogue refusé.");
            foreach (string text in new[] { "J'ai une photo de toi.", "Il est mort, Anya." })
            {
                dialogue.Advance();
                int index = Array.FindIndex(dialogue.Choices.ToArray(),
                    c => c.GetComponentInChildren<UnityEngine.UI.Text>().text == text);
                Assert.GreaterOrEqual(index, 0, $"« {text} » non proposé.");
                dialogue.Choose(index);
                yield return null;
            }
            for (int i = 0; i < 4 && dialogue.IsOpen; i++) dialogue.Advance();
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreEqual(moral + 5f, MoralManager.Instance.Score, 0.001f);
            Assert.AreEqual("Dial_Anya_Told", anya.SelectDialogue(_player.gameObject).name);
        }

        IEnumerator LoadScene(string path)
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{path} introuvable.");
            while (!load.isDone) yield return null;
            yield return null;
            _player = Object.FindAnyObjectByType<PlayerHealth>();
            _player.GetComponent<PlayerCameraController>().enabled = false; // le regard est piloté par le test
        }

        /// <summary>Se place du côté ouvert (portes absentes, ou devant le banc), vise et appuie sur F.</summary>
        IEnumerator PickUp(string name)
        {
            var half = GameObject.Find(name).GetComponent<WorldItem>();
            Vector3 at = half.transform.position + (name == Wreck ? half.transform.right * 0.9f : Vector3.left * 1.1f);
            at.y = 0f;
            Teleport(at);
            yield return Aim(half);
            Assert.AreSame(half, _player.GetComponent<PlayerInteractor>().Current, $"{name} non visé.");
            yield return Press(Key.F);
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(half == null || half.IsTaken, $"{name} non ramassé.");
        }

        IEnumerator Aim(Component aimed)
        {
            Transform view = _player.transform.Find("CameraTarget");
            for (int i = 0; i < 40; i++)
            {
                Vector3 center = aimed.GetComponentInChildren<Collider>().bounds.center;
                view.rotation = Quaternion.LookRotation(center - Camera.main.transform.position);
                yield return null;
            }
        }

        void Teleport(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }
    }
}
#endif
