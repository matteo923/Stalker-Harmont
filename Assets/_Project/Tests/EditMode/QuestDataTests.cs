using System.Collections.Generic;
using Harmont.Items;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    public class QuestDataTests
    {
        readonly List<Object> created = new List<Object>();
        ItemData item;

        [SetUp]
        public void SetUp() => item = Create<ItemData>("Item_Test");

        [TearDown]
        public void TearDown()
        {
            foreach (Object asset in created) Object.DestroyImmediate(asset);
            created.Clear();
        }

        T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            created.Add(asset);
            return asset;
        }

        QuestData Quest(string name, string id)
        {
            var quest = Create<QuestData>(name);
            quest.id = id;
            quest.steps = new[]
            {
                new QuestStep { id = "parler", type = QuestStepType.Talk, targetId = "barman" },
                new QuestStep { id = "ramasser", type = QuestStepType.Collect, item = item, amount = 2 },
                new QuestStep { id = "atteindre", type = QuestStepType.Reach, targetId = "cave" },
                new QuestStep { id = "interagir", type = QuestStepType.Interact, targetId = "coffre" },
                new QuestStep { id = "drapeau", type = QuestStepType.Flag, flag = "coffre_ouvert" },
            };
            quest.endings = new[]
            {
                new QuestEnding { id = "rendre", moralDelta = 10f, items = new[] { new QuestItemReward { item = item } } },
                new QuestEnding { id = "garder", moralDelta = -10f, money = 500 },
            };
            return quest;
        }

        [Test]
        public void CompleteQuest_HasNoProblem() => CollectionAssert.IsEmpty(Quest("Quest_A", "a").FindProblems());

        [Test]
        public void DuplicateQuestId_IsReported()
        {
            QuestData a = Quest("Quest_A", "a"), b = Quest("Quest_B", "b"), copy = Quest("Quest_Copy", "a");

            CollectionAssert.IsEmpty(QuestData.FindDuplicateIds(new[] { a, b }));

            var problems = QuestData.FindDuplicateIds(new[] { a, b, copy });
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("Quest_Copy", problems[0]);
            StringAssert.Contains("Quest_A", problems[0]);
        }

        [Test]
        public void EmptyOrDuplicateInnerIds_AreReported()
        {
            QuestData quest = Quest("Quest_A", " ");
            quest.steps[1].id = "parler";
            quest.steps[2].id = "";
            quest.endings[1].id = "rendre";

            var problems = quest.FindProblems();

            Assert.AreEqual(4, problems.Count);
            StringAssert.Contains("quête sans id", problems[0]);
            StringAssert.Contains("en double 'parler'", problems[1]);
            StringAssert.Contains("étape 2 sans id", problems[2]);
            StringAssert.Contains("en double 'rendre'", problems[3]);
        }

        [Test]
        public void IncompleteStepsAndRewards_AreReported()
        {
            QuestData quest = Quest("Quest_A", "a");
            foreach (QuestStep step in quest.steps)
            {
                step.targetId = "";
                step.item = null;
                step.flag = "";
            }
            quest.endings[0].items[0].item = null;

            Assert.AreEqual(quest.steps.Length + 1, quest.FindProblems().Count);

            quest.steps = new QuestStep[0];
            StringAssert.Contains("sans étape", quest.FindProblems()[0]);
        }

        [Test]
        public void ProjectQuests_HaveUniqueIds_AndNoProblem()
        {
            var quests = new List<QuestData>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(QuestData)))
                quests.Add(AssetDatabase.LoadAssetAtPath<QuestData>(AssetDatabase.GUIDToAssetPath(guid)));

            var problems = QuestData.FindDuplicateIds(quests);
            foreach (QuestData quest in quests) problems.AddRange(quest.FindProblems());
            CollectionAssert.IsEmpty(problems);
        }
    }
}
