using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    public class QuestManagerTests
    {
        readonly List<Object> created = new List<Object>();
        readonly List<string> events = new List<string>();
        ItemData item, otherItem;
        InventoryManager inventory;
        MoralManager moral;
        QuestData quest;

        [SetUp]
        public void SetUp()
        {
            QuestManager.Clear();
            events.Clear();
            item = Create<ItemData>("Item_Test");
            otherItem = Create<ItemData>("Item_Other");

            var player = new GameObject("QuestPlayer", typeof(PlayerHealth), typeof(InventoryManager));
            created.Add(player);
            inventory = player.GetComponent<InventoryManager>();
            inventory.Initialize(Create<InventoryConfig>("Inventory"));

            var moralGo = new GameObject("QuestMoral");
            created.Add(moralGo);
            moral = moralGo.AddComponent<MoralManager>();
            moral.Initialize(Create<MoralConfig>("Moral")); // départ 60

            quest = Create<QuestData>("Quest_Test");
            quest.id = "test";
            quest.steps = new[]
            {
                new QuestStep { id = "parler", type = QuestStepType.Talk, targetId = "barman" },
                new QuestStep { id = "atteindre", type = QuestStepType.Reach, targetId = "cave" },
            };
            quest.endings = new[]
            {
                new QuestEnding
                {
                    id = "rendre", moralDelta = 10f, moralReason = "rendu",
                    items = new[] { new QuestItemReward { item = item, amount = 2 }, new QuestItemReward { item = otherItem } },
                },
                new QuestEnding { id = "garder", moralDelta = -10f, moralReason = "gardé" },
            };

            EventBus.Subscribe<QuestStarted>(OnStarted);
            EventBus.Subscribe<QuestAdvanced>(OnAdvanced);
            EventBus.Subscribe<QuestCompleted>(OnCompleted);
            EventBus.Subscribe<QuestFailed>(OnFailed);
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.Unsubscribe<QuestStarted>(OnStarted);
            EventBus.Unsubscribe<QuestAdvanced>(OnAdvanced);
            EventBus.Unsubscribe<QuestCompleted>(OnCompleted);
            EventBus.Unsubscribe<QuestFailed>(OnFailed);
            QuestManager.Clear();
            foreach (Object o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        void OnStarted(QuestStarted e) => events.Add($"started {e.quest.id}");
        void OnAdvanced(QuestAdvanced e) => events.Add($"advanced {e.completedStep.id}");
        void OnCompleted(QuestCompleted e) => events.Add($"completed {e.ending?.id}");
        void OnFailed(QuestFailed e) => events.Add($"failed {e.quest.id}");

        T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            created.Add(asset);
            return asset;
        }

        void PlayAllSteps()
        {
            Assert.IsTrue(QuestManager.TryStart(quest));
            foreach (QuestStep step in quest.steps) Assert.IsTrue(QuestManager.TryAdvance(quest, step.id));
        }

        [Test]
        public void FullCycle_GivesRewards_AndPublishesEventsInOrder()
        {
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(quest));

            Assert.IsTrue(QuestManager.TryStart(quest));
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest));
            Assert.AreSame(quest.steps[0], QuestManager.GetCurrentStep(quest));

            Assert.IsTrue(QuestManager.TryAdvance(quest, "parler"));
            Assert.AreSame(quest.steps[1], QuestManager.GetCurrentStep(quest));
            Assert.IsTrue(QuestManager.TryAdvance(quest, "atteindre"));
            Assert.IsNull(QuestManager.GetCurrentStep(quest));
            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest));

            Assert.IsTrue(QuestManager.TryComplete(quest, "rendre"));
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
            Assert.IsFalse(QuestManager.IsAwaitingEnding(quest));
            Assert.AreEqual(2, inventory.Count(item));
            Assert.AreEqual(1, inventory.Count(otherItem));
            Assert.AreEqual(70f, moral.Score);
            Assert.AreEqual("rendu", moral.History[0].reason);
            CollectionAssert.AreEqual(
                new[] { "started test", "advanced parler", "advanced atteindre", "completed rendre" }, events);
        }

        [Test]
        public void CompletedQuest_NeverRewardsTwice()
        {
            PlayAllSteps();
            Assert.IsTrue(QuestManager.TryComplete(quest, "rendre"));
            events.Clear();

            Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"));
            Assert.IsFalse(QuestManager.TryComplete(quest, "garder"));
            Assert.IsFalse(QuestManager.TryStart(quest));
            Assert.IsFalse(QuestManager.TryAdvance(quest, "atteindre"));
            Assert.IsFalse(QuestManager.TryFail(quest));

            Assert.AreEqual(2, inventory.Count(item));
            Assert.AreEqual(70f, moral.Score);
            CollectionAssert.IsEmpty(events);
        }

        [Test]
        public void CompletingAgainFromRewardCallbacks_DoesNotRewardTwice()
        {
            PlayAllSteps();
            int calls = 0;
            void Again()
            {
                calls++;
                Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"));
            }
            inventory.OnChanged += Again;
            moral.OnMoralChanged += (_, _) => Again();

            Assert.IsTrue(QuestManager.TryComplete(quest, "rendre"));

            Assert.AreEqual(3, calls); // deux objets, une morale
            Assert.AreEqual(2, inventory.Count(item));
            Assert.AreEqual(70f, moral.Score);
        }

        [Test]
        public void Start_IsRefused_WhenAlreadyActive_OrInvalid()
        {
            Assert.IsTrue(QuestManager.TryStart(quest));
            QuestManager.TryAdvance(quest, "parler");
            Assert.IsFalse(QuestManager.TryStart(quest));
            Assert.AreSame(quest.steps[1], QuestManager.GetCurrentStep(quest), "l'avancement est gardé");

            Assert.IsFalse(QuestManager.TryStart(null));
            QuestData invalid = Create<QuestData>("Quest_Invalid");
            LogAssert.Expect(LogType.Warning, new Regex("Quest_Invalid"));
            Assert.IsFalse(QuestManager.TryStart(invalid));
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(invalid));
        }

        [Test]
        public void Advance_OnlyAcceptsTheCurrentStep()
        {
            Assert.IsFalse(QuestManager.TryAdvance(quest, "parler"), "quête non démarrée");
            QuestManager.TryStart(quest);

            Assert.IsFalse(QuestManager.TryAdvance(quest, "atteindre"), "étape à venir");
            Assert.IsTrue(QuestManager.TryAdvance(quest, "parler"));
            Assert.IsFalse(QuestManager.TryAdvance(quest, "parler"), "signal répété");
            Assert.AreSame(quest.steps[1], QuestManager.GetCurrentStep(quest));
        }

        [Test]
        public void Complete_IsRefused_BeforeLastStep_OrWithUnknownEnding()
        {
            Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"), "quête non démarrée");
            QuestManager.TryStart(quest);
            Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"), "étapes restantes");
            QuestManager.TryAdvance(quest, "parler");
            QuestManager.TryAdvance(quest, "atteindre");
            Assert.IsFalse(QuestManager.TryComplete(quest, "inconnu"));

            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest));
            Assert.AreEqual(0, inventory.Count(item));
            Assert.AreEqual(60f, moral.Score);
        }

        [Test]
        public void QuestWithoutEnding_CompletesAfterLastStep()
        {
            quest.endings = Array.Empty<QuestEnding>();
            PlayAllSteps();

            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
            Assert.AreEqual("completed ", events[^1]);
        }

        [Test]
        public void FullInventory_GivesNothing_ThenCompletesOnceThereIsRoom()
        {
            ItemData filler = Create<ItemData>("Item_Filler");
            while (inventory.TryAdd(filler)) { }
            Assert.IsTrue(inventory.Remove(filler, 1));
            // Une seule place libre : la première récompense entre, pas la suite.
            quest.endings[0].items[0].amount = 1;
            Assert.IsTrue(inventory.CanFit(item));
            int fillers = inventory.Count(filler);
            PlayAllSteps();

            Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"));
            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest));
            Assert.AreEqual(0, inventory.Count(item));
            Assert.AreEqual(fillers, inventory.Count(filler));
            Assert.AreEqual(60f, moral.Score);
            Assert.AreEqual("advanced atteindre", events[^1]);

            Assert.IsTrue(inventory.Remove(filler, 1));
            Assert.IsTrue(QuestManager.TryComplete(quest, "rendre"));
            Assert.AreEqual(1, inventory.Count(item));
            Assert.AreEqual(1, inventory.Count(otherItem));
            Assert.AreEqual(70f, moral.Score);
        }

        [Test]
        public void FailedQuest_GivesNothing_AndIsOver()
        {
            Assert.IsFalse(QuestManager.TryFail(quest), "quête non démarrée");
            PlayAllSteps();
            Assert.IsTrue(QuestManager.TryFail(quest));

            Assert.AreEqual(QuestStatus.Failed, QuestManager.GetStatus(quest));
            Assert.AreEqual("failed test", events[^1]);
            Assert.IsFalse(QuestManager.TryFail(quest));
            Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"));
            Assert.IsFalse(QuestManager.TryStart(quest));
            Assert.AreEqual(0, inventory.Count(item));
            Assert.AreEqual(60f, moral.Score);
        }

        [Test]
        public void MoneyReward_IsReportedAsIgnored_WithoutWallet()
        {
            quest.endings[1].money = 500;
            PlayAllSteps();

            LogAssert.Expect(LogType.Warning, new Regex("argent ignoré \\(500\\)"));
            Assert.IsTrue(QuestManager.TryComplete(quest, "garder"));
        }

        [Test]
        public void MoneyReward_CreditsWallet_Once()
        {
            var wallet = inventory.gameObject.AddComponent<PlayerWallet>();
            quest.endings[1].money = 500;
            PlayAllSteps();

            Assert.IsTrue(QuestManager.TryComplete(quest, "garder"));
            Assert.IsFalse(QuestManager.TryComplete(quest, "garder"));
            Assert.AreEqual(500, wallet.Balance);
        }

        [Test]
        public void EndingWithCost_IsRefused_UntilWalletCanPay()
        {
            var wallet = inventory.gameObject.AddComponent<PlayerWallet>();
            wallet.Add(100);
            quest.endings[0].money = -150;
            PlayAllSteps();

            Assert.IsFalse(QuestManager.TryComplete(quest, "rendre"));
            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest));
            Assert.AreEqual(100, wallet.Balance);
            Assert.AreEqual(0, inventory.Count(item));
            Assert.AreEqual(60f, moral.Score);

            wallet.Add(100);
            Assert.IsTrue(QuestManager.TryComplete(quest, "rendre"));
            Assert.AreEqual(50, wallet.Balance);
            Assert.AreEqual(2, inventory.Count(item));
        }
    }
}
