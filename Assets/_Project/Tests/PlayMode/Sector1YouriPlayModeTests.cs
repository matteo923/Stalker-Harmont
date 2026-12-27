#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Dialogue;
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
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Q04 dans S1_IndustrialDump (Build Sector 1), au clavier : corde prise dans la benne, boulons dissous dans les gelées et
    /// intacts sur le chemin, Youri rejoint, tiré au sec et quitté sans une égratignure, cache sous clé avant, fouillée après. Tout droit, on se brûle.
    /// </summary>
    public sealed class Sector1YouriPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q04_ManInSlime.asset";
        const string RopeChoice = "Attrape la corde !";
        const float WalkTimeout = 12f;

        /// <summary>De la cour au couloir devant Youri, entre sa gelée et celle du passage ouest.</summary>
        static readonly Vector3[] Way =
        {
            new(-19f, 0f, -11.3f), new(-22.6f, 0f, -11f), new(-23.8f, 0f, -9.7f), new(-25f, 0f, -9f), new(-27.2f, 0f, -9.1f),
        };

        Keyboard _keyboard;
        PlayerHealth _player;
        DialogueNPC _youri;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Sector 1).");
            while (!load.isDone) yield return null;
            yield return null;
            _player = Object.FindAnyObjectByType<PlayerHealth>();
            _player.GetComponent<PlayerCameraController>().enabled = false; // le regard est piloté par le test
            _youri = GameObject.Find("Youri").GetComponent<DialogueNPC>();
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
            SceneManager.SetActiveScene(SceneManager.CreateScene("Sector1YouriTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
        }

        [UnityTest]
        public IEnumerator PlayedWell_YouriIsSaved_Unhurt_AndCacheIsFound()
        {
            var quest = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            var inventory = _player.GetComponent<InventoryManager>();
            var interactor = _player.GetComponent<PlayerInteractor>();
            float health = _player.Current;

            yield return SearchCache(false);

            var rope = GameObject.Find("WorldItem_Rope").GetComponent<WorldItem>();
            ItemData ropeItem = rope.Item;
            Teleport(rope.transform.position + Vector3.left * 1.2f);
            yield return Aim(rope);
            Assert.AreSame(rope, interactor.Current, "Corde non visée.");
            yield return Press(Key.F);
            Assert.AreEqual(1, inventory.Count(ropeItem), "Corde non ramassée.");

            // Les boulons répondent : dissous dans la gelée, intacts là où il faut marcher.
            WitchJellyAnomaly trap = Object.FindObjectsByType<WitchJellyAnomaly>()
                .OrderBy(j => Vector3.Distance(j.transform.position, _youri.transform.position)).First();
            BoltProjectile lost = Drop(trap.transform.position);
            BoltProjectile[] marks = Way.Select(Drop).ToArray();
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(trap.IsDissolving(lost) || !lost.gameObject.activeInHierarchy, "Le boulon doit se dissoudre dans la gelée.");
            yield return new WaitForSeconds(1.5f);
            Assert.IsFalse(lost.gameObject.activeInHierarchy, "Boulon non dissous.");
            foreach (BoltProjectile mark in marks) Assert.IsTrue(mark.isActiveAndEnabled, "Boulon perdu sur le chemin sûr.");

            Teleport(Way[0]);
            for (int i = 1; i < Way.Length; i++)
            {
                yield return Aim(_youri, 5);
                Assert.IsNull(interactor.Current as DialogueNPC, $"Youri à portée avant la fin du chemin, au point {i - 1}.");
                yield return Walk(Way[i]);
            }
            Assert.AreEqual(health, _player.Current, 0.001f, "Le chemin des boulons doit être sans danger.");

            yield return Talk("Dial_Youri", "Tu es coincé ?", "Comment te sortir de là ?", "Ne bouge pas.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest));
            yield return Talk("Dial_Youri_Stuck", RopeChoice);
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
            Assert.AreEqual(0, inventory.Count(ropeItem), "La corde a servi.");

            yield return new WaitForSeconds(3f);
            Assert.IsTrue(_youri.GetComponent<RescuedNPC>().IsSafe, "Youri n'est pas au sec.");
            Assert.IsFalse(AnomalyRegistry.IsDangerous(_youri.transform.position + Vector3.up * 0.9f, 0.3f), "Youri est encore dans une anomalie.");
            Assert.AreEqual(0f, _youri.transform.position.y, 0.01f);
            yield return Walk(new Vector3(-28.2f, 0f, -10.1f));
            yield return Talk("Dial_Youri_Saved");
            yield return Walk(Way[^1]);
            for (int i = Way.Length - 2; i >= 0; i--) yield return Walk(Way[i]);
            Assert.AreEqual(health, _player.Current, 0.001f, "Sauvé en jouant bien : aucun dégât.");

            yield return SearchCache(true);
        }

        /// <summary>Va à la cache et appuie sur F : l'écran de transfert ne s'ouvre que si elle est déverrouillée.</summary>
        IEnumerator SearchCache(bool unlocked)
        {
            var cache = GameObject.Find("Cache_Youri").GetComponent<LootContainer>();
            Teleport(cache.transform.position + cache.transform.right * 1.3f);
            yield return Aim(cache);
            Assert.AreSame(cache, _player.GetComponent<PlayerInteractor>().Current, "Cache non visée.");
            Assert.IsFalse(cache.IsEmpty, "Cache vide.");
            Assert.AreEqual(unlocked ? "Fouiller Cache de Youri" : "Cache de Youri (sous clé)", cache.Prompt);

            LootContainer opened = null;
            void OnOpened(LootContainerOpened e) => opened = e.container;
            EventBus.Subscribe<LootContainerOpened>(OnOpened);
            yield return Press(Key.F);
            EventBus.Unsubscribe<LootContainerOpened>(OnOpened);
            Assert.AreSame(unlocked ? cache : null, opened, "La cache ne s'ouvre qu'une fois Youri sauvé.");
        }

        [UnityTest]
        public IEnumerator StraightAcross_Burns()
        {
            float health = _player.Current;
            Teleport(Way[0]);
            yield return Walk(new Vector3(-26f, 0f, -11.2f));
            Assert.Less(_player.Current, health, "Tout droit vers Youri, la gelée doit brûler.");
        }

        [UnityTest]
        public IEnumerator FlagWithdrawn_YouriIsStuckAgain()
        {
            Vector3 stuck = _youri.transform.position;
            var cache = GameObject.Find("Cache_Youri").GetComponent<LootContainer>();
            Assert.IsTrue(cache.IsLocked);
            DialogueFlags.Set("q04_youri_sauve");
            Assert.IsFalse(cache.IsLocked);
            yield return new WaitForSeconds(3f);
            Assert.IsTrue(_youri.GetComponent<RescuedNPC>().IsSafe);
            DialogueFlags.Clear(); // comme un retour au point de contrôle
            yield return null;
            yield return null;
            Assert.AreEqual(stuck, _youri.transform.position);
            Assert.IsTrue(cache.IsLocked, "Cache ouverte sans Youri sauvé.");
        }

        static BoltProjectile Drop(Vector3 at) =>
            Object.FindAnyObjectByType<BoltPool>().Launch(at + Vector3.up * 1.2f, Quaternion.identity, Vector3.down);

        IEnumerator Talk(string dialogueName, params string[] choices)
        {
            yield return Aim(_youri);
            Assert.AreSame(_youri, _player.GetComponent<PlayerInteractor>().Current, $"Youri non visé pour {dialogueName}.");
            Assert.AreEqual(dialogueName, _youri.SelectDialogue(_player.gameObject).name);
            yield return Press(Key.F);
            var dialogue = Object.FindAnyObjectByType<DialogueManager>();
            Assert.IsTrue(dialogue.IsOpen, "Dialogue refusé.");
            foreach (string text in choices)
            {
                dialogue.Advance();
                int index = Array.FindIndex(dialogue.Choices.ToArray(),
                    c => c.GetComponentInChildren<UnityEngine.UI.Text>().text == text);
                Assert.GreaterOrEqual(index, 0, $"« {text} » non proposé.");
                dialogue.Choose(index);
                yield return null;
            }
            for (int i = 0; i < 4 && dialogue.IsOpen; i++) dialogue.Advance();
            Assert.IsFalse(dialogue.IsOpen, "Le dialogue doit finir.");
            yield return null;
        }

        IEnumerator Walk(Vector3 goal)
        {
            Transform view = _player.transform.Find("CameraTarget");
            Vector3 left = Vector3.ProjectOnPlane(goal - _player.transform.position, Vector3.up);
            for (float waited = 0f; left.magnitude > 0.2f; waited += Time.deltaTime)
            {
                Assert.Less(waited, WalkTimeout, $"Joueur coincé en {_player.transform.position}, vers {goal}.");
                view.rotation = Quaternion.LookRotation(left);
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W));
                yield return null;
                left = Vector3.ProjectOnPlane(goal - _player.transform.position, Vector3.up);
            }
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        IEnumerator Aim(Component aimed, int frames = 40)
        {
            Transform view = _player.transform.Find("CameraTarget");
            for (int i = 0; i < frames; i++)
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
