#if UNITY_EDITOR
using System.Collections;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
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
    /// Q13 dans le monde, au clavier : dans S1_IndustrialDump (Build Sector 1), le casier refuse de s'ouvrir sans la clé de la
    /// cour, s'ouvre avec elle et le reste une fois la clé partie ; dans Hub_BarBorscht (Build Hub), Ilya parle à son étape.
    /// </summary>
    public sealed class HangedStashWorldPlayModeTests
    {
        const string DumpPath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string Data = "Assets/_Project/ScriptableObjects/";
        const string Closed = "Casier rouillé (sous clé)";
        const string Open = "Fouiller Casier rouillé";

        Keyboard _keyboard;
        PlayerHealth _player;
        QuestData _quest;
        ItemData _key, _envelope;

        [SetUp]
        public void SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(Data + "Quests/Q13_HangedStash.asset");
            _key = AssetDatabase.LoadAssetAtPath<ItemData>(Data + "Items/Item_RustyKey.asset");
            _envelope = AssetDatabase.LoadAssetAtPath<ItemData>(Data + "Items/Item_IlyaEnvelope.asset");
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
            NoteArchive.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("HangedStashWorldTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator Locker_OpensOnlyWithTheKey()
        {
            yield return LoadScene(DumpPath);
            var inventory = _player.GetComponent<InventoryManager>();
            var locker = GameObject.Find("Locker_HangedStash").GetComponent<LootContainer>();
            yield return UseLocker(locker, false);
            Assert.AreEqual(0, inventory.Count(_envelope));
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest));

            var key = GameObject.Find("WorldItem_RustyKey").GetComponent<WorldItem>();
            Teleport(key.transform.position + Vector3.back * 1.1f);
            yield return Aim(key);
            Assert.AreSame(key, _player.GetComponent<PlayerInteractor>().Current, "Clé non visée.");
            yield return Press(Key.F);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(1, inventory.Count(_key));
            Assert.AreEqual("enveloppe", QuestManager.GetCurrentStep(_quest)?.id, "La clé doit démarrer la quête.");
            Assert.IsTrue(locker.IsLocked, "Le casier attend qu'on l'ouvre.");

            yield return UseLocker(locker, true);
            Assert.AreEqual(1, inventory.Count(_key), "La clé n'est pas consommée.");
            var transfer = Object.FindAnyObjectByType<TransferUI>();
            Assert.IsTrue(transfer.TakeAll());
            transfer.Close();
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(1, inventory.Count(_envelope));
            Assert.AreEqual("ilya", QuestManager.GetCurrentStep(_quest)?.id);

            Assert.IsTrue(inventory.Remove(_key)); // comme au choix final
            Assert.IsFalse(locker.IsLocked, "Ouvert une fois, le casier le reste.");
        }

        [UnityTest]
        public IEnumerator Ilya_AtTheBar_SpeaksOnlyAtHisStep()
        {
            yield return LoadScene(BarPath);
            var ilya = GameObject.Find("Ilya").GetComponent<DialogueNPC>();
            Vector3 front = ilya.transform.position + ilya.transform.forward * 1.4f;
            Teleport(front);
            yield return Aim(ilya);
            Assert.IsNull(_player.GetComponent<PlayerInteractor>().Current, "Ilya n'a rien à dire avant son étape.");

            Assert.IsTrue(QuestManager.TryStart(_quest));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "cle"));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "enveloppe"));
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Près de lui, l'étape doit être franchie.");
            yield return Aim(ilya);
            Assert.AreSame(ilya, _player.GetComponent<PlayerInteractor>().Current, "Ilya non visé.");
            yield return Press(Key.F);
            Assert.IsTrue(Object.FindAnyObjectByType<DialogueManager>().IsOpen, "Dialogue refusé.");
        }

        /// <summary>Se place devant la porte, vise et appuie sur F : l'écran de transfert ne s'ouvre que si <paramref name="opens"/>.</summary>
        IEnumerator UseLocker(LootContainer locker, bool opens)
        {
            Teleport(locker.transform.position + locker.transform.forward * 1.1f);
            yield return Aim(locker);
            Assert.AreSame(locker, _player.GetComponent<PlayerInteractor>().Current, "Casier non visé.");
            Assert.AreEqual(opens ? Open : Closed, locker.Prompt);
            yield return Press(Key.F);
            Assert.AreEqual(opens, Object.FindAnyObjectByType<TransferUI>().IsOpen, "Le casier ne s'ouvre qu'avec la clé.");
            Assert.AreEqual(!opens, locker.IsLocked);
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
