using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>Reprendre au point de contrôle restaure l'avancement des quêtes avec leurs récompenses.</summary>
    public sealed class QuestCheckpointPlayModeTests
    {
        readonly List<Object> _created = new List<Object>();
        InventoryManager _inventory;
        PlayerWallet _wallet;
        CheckpointSystem _checkpoints;
        Checkpoint _checkpoint;
        ItemData _reward;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            _reward = Create<ItemData>("Item_Reward");
            JsonUtility.FromJsonOverwrite("{\"id\":\"reward\"}", _reward); // sans id, un objet n'est pas enregistré
            var player = CreateObject("TestPlayer", typeof(PlayerHealth), typeof(InventoryManager), typeof(PlayerWallet));
            _inventory = player.GetComponent<InventoryManager>();
            _wallet = player.GetComponent<PlayerWallet>();
            _inventory.Initialize(Create<InventoryConfig>("Inventory"));
            _checkpoints = CreateObject("TestSystems", typeof(GameStateController), typeof(CheckpointSystem))
                .GetComponent<CheckpointSystem>();
            var zone = CreateObject("TestCheckpoint", typeof(BoxCollider));
            zone.GetComponent<BoxCollider>().isTrigger = true;
            zone.transform.position = new Vector3(0f, 0f, 20f); // hors de portée du joueur
            _checkpoint = zone.AddComponent<Checkpoint>();
            yield return null;
            Assert.IsTrue(_checkpoints.HasSave, "Le départ doit être enregistré.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Object o in _created) Object.Destroy(o);
            _created.Clear();
            yield return null;
            QuestManager.Clear();
            Time.timeScale = 1f;
        }

        GameObject CreateObject(string name, params System.Type[] components)
        {
            var go = new GameObject(name, components);
            _created.Add(go);
            return go;
        }

        T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            _created.Add(asset);
            return asset;
        }

        QuestData Quest(string id)
        {
            var quest = Create<QuestData>("Quest_" + id);
            quest.id = id;
            quest.steps = new[]
            {
                new QuestStep { id = "un", type = QuestStepType.Reach, targetId = "cave" },
                new QuestStep { id = "deux", type = QuestStepType.Reach, targetId = "toit" },
            };
            quest.endings = new[]
            {
                new QuestEnding { id = "fin", money = 500, items = new[] { new QuestItemReward { item = _reward } } },
            };
            return quest;
        }

        [UnityTest]
        public IEnumerator Retry_AfterCompletion_RewindsQuest_AndRewardCanBeEarnedAgain()
        {
            QuestData quest = Quest("a"), later = Quest("b");
            QuestManager.TryStart(quest);
            QuestManager.TryAdvance(quest, "un");
            _checkpoints.Reach(_checkpoint);

            QuestManager.TryStart(later);
            QuestManager.TryAdvance(quest, "deux");
            Assert.IsTrue(QuestManager.TryComplete(quest, "fin"));
            Assert.AreEqual(1, _inventory.Count(_reward));

            EventBus.Publish(new RetryRequested());
            yield return null;

            Assert.AreEqual(0, _inventory.Count(_reward));
            Assert.AreEqual(0, _wallet.Balance, "L'argent gagné après le point est repris.");
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest));
            Assert.AreSame(quest.steps[1], QuestManager.GetCurrentStep(quest), "Étape du point de contrôle.");
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(later), "Quête prise après le point.");

            QuestManager.TryAdvance(quest, "deux");
            Assert.IsTrue(QuestManager.TryComplete(quest, "fin"));
            Assert.AreEqual(1, _inventory.Count(_reward));
            Assert.AreEqual(500, _wallet.Balance);

            EventBus.Publish(new RetryRequested());
            yield return null;
            Assert.AreSame(quest.steps[1], QuestManager.GetCurrentStep(quest), "Une seconde reprise revient au même point.");
        }

        [UnityTest]
        public IEnumerator Retry_KeepsQuestCompletedBeforeCheckpoint_WithoutSecondReward()
        {
            QuestData quest = Quest("a");
            QuestManager.TryStart(quest);
            QuestManager.TryAdvance(quest, "un");
            QuestManager.TryAdvance(quest, "deux");
            Assert.IsTrue(QuestManager.TryComplete(quest, "fin"));
            _checkpoints.Reach(_checkpoint);

            EventBus.Publish(new RetryRequested());
            yield return null;

            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
            Assert.IsFalse(QuestManager.TryComplete(quest, "fin"));
            Assert.AreEqual(1, _inventory.Count(_reward));
            Assert.AreEqual(500, _wallet.Balance);
        }
    }
}
