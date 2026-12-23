#if UNITY_EDITOR
using System;
using System.Collections;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Quête témoin de la vraie scène TestRoom (Build Test Room), jouée du début à la fin : acceptée auprès du PNJ, entrée
    /// dans la pièce, conserve prise dans la caisse, puis rendue ou gardée. Une reprise après la prise la laisse faisable.
    /// </summary>
    public sealed class TestQuestPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/TestRoom.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Quest_TestRoom.asset";
        const float NpcDistance = 1.5f;

        Scene _scene;
        GameObject _player;
        InventoryManager _inventory;
        DialogueManager _dialogue;
        DialogueNPC _npc;
        LootContainer _crate;
        QuestData _quest;
        QuestEnding _ending;
        int _completions;
        Action<QuestCompleted> _onCompleted;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            _ending = null;
            _completions = 0;
            _onCompleted = evt =>
            {
                _ending = evt.ending;
                _completions++;
            };
            EventBus.Subscribe(_onCompleted);

            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Test Room).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);

            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _player.GetComponent<PlayerCameraController>().enabled = false; // le cap reste celui du spawn (+Z)
            _inventory = _player.GetComponent<InventoryManager>();
            _dialogue = Object.FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);
            _npc = Object.FindAnyObjectByType<DialogueNPC>();
            _crate = GameObject.Find("LootCrate_Quest").GetComponent<LootContainer>();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            Assert.IsNotNull(_npc, "PNJ de la quête témoin absent de TestRoom.");
            Assert.IsNotNull(_quest, "Quête témoin absente.");
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            EventBus.Unsubscribe(_onCompleted);
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            if (MoralManager.Instance != null) Object.Destroy(MoralManager.Instance.gameObject); // persistant
            QuestManager.Clear();
            DialogueFlags.Clear();
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator GiveBack_CompletesQuest_WithRewardAndMoralGain()
        {
            QuestEnding ending = Ending("rendre");
            ItemData item = _quest.steps[1].item, reward = ending.items[0].item;
            Assert.Greater(ending.moralDelta, 0f);
            yield return PlayUntilReturn();
            int rewardsBefore = _inventory.Count(reward);
            float moral = MoralManager.Instance.Score;

            yield return Talk(2);
            _dialogue.Choose(0);

            AssertCompleted(ending, moral);
            Assert.AreEqual(0, _inventory.Count(item), "La conserve est rendue.");
            Assert.AreEqual(rewardsBefore + ending.items[0].amount, _inventory.Count(reward));
            yield return CheckNothingLeft();
        }

        [UnityTest]
        public IEnumerator Keep_CompletesQuest_WithItemKeptAndMoralLoss()
        {
            QuestEnding ending = Ending("garder");
            ItemData item = _quest.steps[1].item;
            Assert.Less(ending.moralDelta, 0f);
            yield return PlayUntilReturn();
            float moral = MoralManager.Instance.Score;

            yield return Talk(2);
            _dialogue.Choose(1);

            AssertCompleted(ending, moral);
            Assert.AreEqual(1, _inventory.Count(item), "La conserve est gardée.");
            yield return CheckNothingLeft();
        }

        [UnityTest]
        public IEnumerator Retry_AfterTakingItem_LeavesQuestPlayable()
        {
            yield return PlayUntilReturn();
            EventBus.Publish(new RetryRequested()); // aucun point atteint : retour au départ
            yield return null;
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest));
            Assert.IsFalse(_crate.IsEmpty, "La caisse retrouve la conserve.");

            yield return PlayUntilReturn();
            yield return Talk(2);
            _dialogue.Choose(0);
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
        }

        /// <summary>Accepte la quête, entre dans la pièce et vide la caisse : il ne reste que le choix final.</summary>
        IEnumerator PlayUntilReturn()
        {
            yield return Talk(2);
            _dialogue.Choose(0);
            Assert.IsFalse(_dialogue.IsOpen);
            Assert.AreSame(_quest.steps[0], QuestManager.GetCurrentStep(_quest));

            yield return Talk(0); // réplique d'attente
            _dialogue.Advance();
            Assert.IsFalse(_dialogue.IsOpen);

            Teleport(GameObject.Find("QuestZone_Test").transform.position);
            yield return new WaitForSeconds(0.2f);
            Assert.AreSame(_quest.steps[1], QuestManager.GetCurrentStep(_quest), "Entrer dans la pièce.");

            _crate.Interact(_player);
            yield return null;
            var ui = Object.FindAnyObjectByType<TransferUI>(FindObjectsInactive.Include);
            Assert.IsTrue(ui.TakeAll());
            ui.Close();
            yield return null;
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Prendre la conserve franchit la dernière étape.");
        }

        /// <summary>Se place devant le PNJ, le vise, lui parle et affiche toute la réplique.</summary>
        IEnumerator Talk(int expectedChoices)
        {
            Vector3 position = _npc.transform.position;
            Teleport(new Vector3(position.x, 0f, position.z - NpcDistance));
            yield return new WaitForSeconds(0.5f);
            IInteractable aimed = _player.GetComponent<PlayerInteractor>().Current;
            Assert.AreSame(_npc, aimed, "Le PNJ devant le joueur doit être visé.");
            aimed.Interact(_player);
            Assert.IsTrue(_dialogue.IsOpen);
            yield return null;
            if (_dialogue.IsTyping) _dialogue.Advance();
            Assert.AreEqual(expectedChoices, _dialogue.Choices.Count);
        }

        void AssertCompleted(QuestEnding ending, float moralBefore)
        {
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreSame(ending, _ending);
            Assert.AreEqual(1, _completions);
            Assert.AreEqual(moralBefore + ending.moralDelta, MoralManager.Instance.Score, 0.001f);
        }

        /// <summary>Referme la réplique finale, puis vérifie que le PNJ n'a plus que sa réplique de fin.</summary>
        IEnumerator CheckNothingLeft()
        {
            yield return null;
            if (_dialogue.IsTyping) _dialogue.Advance();
            _dialogue.Advance();
            Assert.IsFalse(_dialogue.IsOpen);
            yield return Talk(0);
            _dialogue.Advance();
            Assert.IsFalse(_dialogue.IsOpen);
            Assert.AreEqual(1, _completions);
        }

        QuestEnding Ending(string id)
        {
            QuestEnding ending = Array.Find(_quest.endings, e => e.id == id);
            Assert.IsNotNull(ending, $"Choix final '{id}' absent.");
            return ending;
        }

        void Teleport(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.SetPositionAndRotation(position, Quaternion.identity);
            controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}
#endif
