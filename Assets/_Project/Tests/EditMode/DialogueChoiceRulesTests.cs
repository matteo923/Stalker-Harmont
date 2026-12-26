using System.Collections.Generic;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>Conditions et effets des choix de dialogue, sans fenêtre.</summary>
    public class DialogueChoiceRulesTests
    {
        readonly List<Object> created = new();
        InventoryManager inventory;
        MoralManager moral;
        ItemData can, medkit;

        [SetUp]
        public void SetUp()
        {
            DialogueFlags.Clear();
            QuestManager.Clear();
            var config = Create<InventoryConfig>();
            config.slotCount = 2;
            var go = new GameObject("DialogueRulesTest", typeof(PlayerHealth));
            created.Add(go);
            inventory = go.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            moral = go.AddComponent<MoralManager>();
            moral.Initialize(Create<MoralConfig>()); // départ 60 : Medium
            can = MakeItem("can");
            medkit = MakeItem("medkit");
        }

        [TearDown]
        public void TearDown()
        {
            DialogueFlags.Clear();
            QuestManager.Clear();
            foreach (var o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        T Create<T>() where T : ScriptableObject
        {
            var o = ScriptableObject.CreateInstance<T>();
            created.Add(o);
            return o;
        }

        ItemData MakeItem(string id)
        {
            var item = Create<ItemData>();
            item.name = "Item_" + id;
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("weightKg").floatValue = 0.1f;
            so.FindProperty("size").intValue = 1;
            so.FindProperty("maxStack").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        static DialogueEffect Give(ItemData item, int amount = 1) =>
            new DialogueEffect { type = DialogueEffectType.GiveItem, item = item, amount = amount };

        static DialogueEffect Take(ItemData item, int amount = 1) =>
            new DialogueEffect { type = DialogueEffectType.RemoveItem, item = item, amount = amount };

        [Test]
        public void MoralCondition_FollowsState()
        {
            var condition = new DialogueCondition { type = DialogueConditionType.MoralState, moralState = MoralState.High };
            Assert.IsFalse(condition.IsMet(moral, inventory));
            moral.ModifyMoral(30f, "test");
            Assert.IsTrue(condition.IsMet(moral, inventory));
            Assert.IsFalse(condition.IsMet(null, inventory));
        }

        [Test]
        public void ItemCondition_NeedsTheAmount()
        {
            var condition = new DialogueCondition { type = DialogueConditionType.HasItem, item = can, amount = 2 };
            inventory.TryAdd(can);
            Assert.IsFalse(condition.IsMet(moral, inventory));
            inventory.TryAdd(can);
            Assert.IsTrue(condition.IsMet(moral, inventory));
        }

        [Test]
        public void FlagCondition_AndNegation()
        {
            var condition = new DialogueCondition { type = DialogueConditionType.Flag, flag = "aide" };
            var negated = new DialogueCondition { type = DialogueConditionType.Flag, flag = "aide", negate = true };
            Assert.IsFalse(condition.IsMet(moral, inventory));
            Assert.IsTrue(negated.IsMet(moral, inventory));
            DialogueFlags.Set("aide");
            Assert.IsTrue(condition.IsMet(moral, inventory));
            Assert.IsFalse(negated.IsMet(moral, inventory));
        }

        [Test]
        public void GiveMoney_PaidToPlayerWallet_AmountRequired()
        {
            var wallet = inventory.gameObject.AddComponent<PlayerWallet>();
            var pay = new DialogueEffect { type = DialogueEffectType.GiveMoney, money = 100 };

            Assert.IsNull(pay.FindProblem());
            Assert.IsTrue(DialogueEffect.TryApplyAll(new[] { pay }, moral, inventory));
            Assert.AreEqual(100, wallet.Balance);
            Assert.IsNotNull(new DialogueEffect { type = DialogueEffectType.GiveMoney }.FindProblem());
        }

        [Test]
        public void Effects_AllApplied()
        {
            inventory.TryAdd(can, 2); // plein : la conserve retirée libère la place de la trousse
            var effects = new[]
            {
                Give(medkit), Take(can),
                new DialogueEffect { type = DialogueEffectType.Moral, moralDelta = 5f, moralReason = "Troc" },
                new DialogueEffect { type = DialogueEffectType.SetFlag, flag = "troc" },
            };

            Assert.IsTrue(DialogueEffect.TryApplyAll(effects, moral, inventory));

            Assert.AreEqual(1, inventory.Count(can));
            Assert.AreEqual(1, inventory.Count(medkit));
            Assert.AreEqual(65f, moral.Score);
            Assert.AreEqual("Troc", moral.History[0].reason);
            Assert.IsTrue(DialogueFlags.IsSet("troc"));
        }

        [Test]
        public void Effects_NoneApplied_WhenGiftDoesNotFit()
        {
            inventory.TryAdd(can, 2);
            var effects = new[] { Take(can), Give(medkit, 2), new DialogueEffect { type = DialogueEffectType.SetFlag, flag = "troc" } };

            Assert.IsFalse(DialogueEffect.TryApplyAll(effects, moral, inventory));

            Assert.AreEqual(2, inventory.Count(can));
            Assert.AreEqual(0, inventory.Count(medkit));
            Assert.IsFalse(DialogueFlags.IsSet("troc"));
        }

        [Test]
        public void CanApply_AddsUpRemovalsOfTheSameItem()
        {
            inventory.TryAdd(can);
            Assert.IsTrue(DialogueEffect.CanApply(new[] { Take(can) }, inventory));
            Assert.IsFalse(DialogueEffect.CanApply(new[] { Take(can), Take(can) }, inventory));
        }

        [Test]
        public void IncompleteConditionOrEffect_IsReported()
        {
            var dialogue = Create<DialogueData>();
            dialogue.lines = new[]
            {
                new DialogueLine
                {
                    id = "accueil",
                    choices = new[]
                    {
                        new DialogueChoice
                        {
                            text = "Tiens.",
                            conditions = new[] { new DialogueCondition { type = DialogueConditionType.Flag } },
                            effects = new[] { Take(null) },
                        },
                    },
                },
            };

            var problems = dialogue.FindBrokenLinks();

            Assert.AreEqual(2, problems.Count);
            StringAssert.Contains("condition sans drapeau", problems[0]);
            StringAssert.Contains("effet sans objet", problems[1]);
        }

        /// <summary>Quête à une étape « parler » et deux fins : rendre (+10, une trousse) ou garder (−10).</summary>
        QuestData MakeQuest()
        {
            var quest = Create<QuestData>();
            quest.name = "Quest_Test";
            quest.id = "test";
            quest.steps = new[] { new QuestStep { id = "parler", type = QuestStepType.Talk, targetId = "barman" } };
            quest.endings = new[]
            {
                new QuestEnding
                {
                    id = "rendre", moralDelta = 10f, moralReason = "rendu",
                    items = new[] { new QuestItemReward { item = medkit } },
                },
                new QuestEnding { id = "garder", moralDelta = -10f, moralReason = "gardé" },
            };
            return quest;
        }

        static DialogueEffect Begin(QuestData quest) =>
            new DialogueEffect { type = DialogueEffectType.StartQuest, quest = quest };

        static DialogueEffect Resolve(QuestData quest, string ending) =>
            new DialogueEffect { type = DialogueEffectType.ResolveQuest, quest = quest, questEndingId = ending };

        [Test]
        public void QuestCondition_FollowsEveryState()
        {
            QuestData quest = MakeQuest();
            AssertOnlyState(quest, DialogueQuestState.NotStarted);
            QuestManager.TryStart(quest);
            AssertOnlyState(quest, DialogueQuestState.InProgress);
            QuestManager.TryAdvance(quest, "parler");
            AssertOnlyState(quest, DialogueQuestState.AwaitingEnding);
            QuestManager.TryComplete(quest, "garder");
            AssertOnlyState(quest, DialogueQuestState.Completed);

            QuestManager.Clear();
            QuestManager.TryStart(quest);
            QuestManager.TryFail(quest);
            AssertOnlyState(quest, DialogueQuestState.Failed);
        }

        void AssertOnlyState(QuestData quest, DialogueQuestState expected)
        {
            foreach (DialogueQuestState state in System.Enum.GetValues(typeof(DialogueQuestState)))
            {
                var condition = new DialogueCondition { type = DialogueConditionType.QuestState, quest = quest, questState = state };
                Assert.AreEqual(state == expected, condition.IsMet(moral, inventory), $"{state}, attendu {expected}");
            }
        }

        [Test]
        public void QuestEffects_StartThenResolve_RewardOnce()
        {
            QuestData quest = MakeQuest();
            var resolve = new[] { Resolve(quest, "rendre") };
            Assert.IsFalse(DialogueEffect.TryApplyAll(resolve, moral, inventory), "quête non démarrée");

            Assert.IsTrue(DialogueEffect.TryApplyAll(new[] { Begin(quest) }, moral, inventory));
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(quest));
            Assert.IsFalse(DialogueEffect.CanApply(new[] { Begin(quest) }, inventory), "déjà démarrée");
            Assert.IsFalse(DialogueEffect.TryApplyAll(resolve, moral, inventory), "étape restante");

            QuestManager.TryAdvance(quest, "parler");
            Assert.IsTrue(DialogueEffect.TryApplyAll(resolve, moral, inventory));
            Assert.IsFalse(DialogueEffect.TryApplyAll(resolve, moral, inventory), "déjà résolue");
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
            Assert.AreEqual(70f, moral.Score);
            Assert.AreEqual("rendu", moral.History[0].reason);
            Assert.AreEqual(1, inventory.Count(medkit));
        }

        [Test]
        public void Resolve_AppliesNothing_WhenRewardDoesNotFit()
        {
            QuestData quest = MakeQuest();
            QuestManager.TryStart(quest);
            QuestManager.TryAdvance(quest, "parler");
            inventory.TryAdd(can, 2);
            var flag = new DialogueEffect { type = DialogueEffectType.SetFlag, flag = "rendu" };

            // La place rendue par la conserve retirée est reprise par la trousse donnée : pas de place pour la récompense.
            Assert.IsFalse(DialogueEffect.TryApplyAll(new[] { flag, Resolve(quest, "rendre"), Take(can), Give(medkit) }, moral, inventory));
            Assert.AreEqual(2, inventory.Count(can));
            Assert.AreEqual(0, inventory.Count(medkit));
            Assert.AreEqual(60f, moral.Score);
            Assert.IsFalse(DialogueFlags.IsSet("rendu"));
            Assert.IsTrue(QuestManager.IsAwaitingEnding(quest));

            Assert.IsTrue(DialogueEffect.TryApplyAll(new[] { flag, Resolve(quest, "rendre"), Take(can) }, moral, inventory));
            Assert.AreEqual(1, inventory.Count(can));
            Assert.AreEqual(1, inventory.Count(medkit));
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
        }

        [Test]
        public void IncompleteQuestData_IsReported()
        {
            QuestData quest = MakeQuest();
            Assert.IsNull(Begin(quest).FindProblem());
            Assert.IsNull(Resolve(quest, "garder").FindProblem());
            Assert.AreEqual("effet sans quête", Begin(null).FindProblem());
            Assert.AreEqual("effet sans quête", Resolve(null, "garder").FindProblem());
            StringAssert.Contains("'jeter' absent", Resolve(quest, "jeter").FindProblem());
            Assert.AreEqual("condition sans quête", new DialogueCondition { type = DialogueConditionType.QuestState }.FindProblem());

            var dialogue = Create<DialogueData>();
            dialogue.lines = new[]
            {
                new DialogueLine
                {
                    id = "accueil",
                    choices = new[] { new DialogueChoice { text = "Voilà.", effects = new[] { Resolve(quest, "rendre"), Resolve(quest, "garder") } } },
                },
            };
            var problems = dialogue.FindBrokenLinks();
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("plusieurs quêtes résolues", problems[0]);

            quest.id = null;
            StringAssert.Contains("invalide", Begin(quest).FindProblem());
            Assert.IsFalse(DialogueEffect.CanApply(new[] { Begin(quest) }, inventory));
        }
    }
}
