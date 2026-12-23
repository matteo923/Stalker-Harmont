using System.IO;
using System.Text.RegularExpressions;
using Harmont.Dialogue;
using Harmont.Editor;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>QuestBuilderUtil : création, relance sans écriture, mise à jour à GUID constant, données invalides refusées.</summary>
    public sealed class QuestBuilderUtilTests
    {
        const string Folder = "Assets/_Project/Tests/EditMode/QuestBuilderUtilTests_Generated";
        const string QuestPath = Folder + "/Quest_Util.asset";
        const string DialoguePath = Folder + "/Dialogue_Util.asset";

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(Folder);

        static QuestData SaveQuest(string title, string targetId = "cave") => QuestBuilderUtil.SaveQuest(QuestPath, q =>
        {
            q.id = "test_builder_util";
            q.title = title;
            q.steps = new[] { QuestBuilderUtil.Reach("aller", "Aller à la cave.", targetId) };
            q.endings = new[] { QuestBuilderUtil.Ending("fin", "Finir.", 5f, "test") };
        });

        static DialogueData SaveDialogue(QuestData quest, string next = null) => QuestBuilderUtil.SaveDialogue(DialoguePath, d =>
        {
            d.speakerName = "Test";
            d.lines = new[]
            {
                QuestBuilderUtil.Line("debut", "Alors ?", QuestBuilderUtil.Choice("Oui.", next, QuestBuilderUtil.StartQuest(quest))),
            };
        });

        [Test]
        public void Rerun_WritesNothing_AndUpdateKeepsGuid()
        {
            QuestData quest = SaveQuest("A");
            DialogueData dialogue = SaveDialogue(quest);
            Assert.IsNotNull(quest);
            Assert.IsNotNull(dialogue);
            AssetDatabase.SaveAssets();
            string guid = AssetDatabase.AssetPathToGUID(QuestPath);
            int questDirty = EditorUtility.GetDirtyCount(quest), dialogueDirty = EditorUtility.GetDirtyCount(dialogue);
            string file = File.ReadAllText(QuestPath);

            Assert.AreSame(quest, SaveQuest("A"));
            Assert.AreSame(dialogue, SaveDialogue(quest));
            Assert.AreEqual(questDirty, EditorUtility.GetDirtyCount(quest), "Relance identique : quête intacte.");
            Assert.AreEqual(dialogueDirty, EditorUtility.GetDirtyCount(dialogue), "Relance identique : dialogue intact.");
            Assert.AreEqual(file, File.ReadAllText(QuestPath));

            Assert.AreSame(quest, SaveQuest("B"));
            Assert.AreEqual("B", quest.title);
            Assert.AreEqual("Quest_Util", quest.name);
            Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(QuestPath));
            StringAssert.Contains("title: B", File.ReadAllText(QuestPath));
            Assert.AreSame(quest, dialogue.lines[0].choices[0].effects[0].quest);
        }

        [Test]
        public void InvalidData_IsRefused_AndAssetKept()
        {
            QuestData quest = SaveQuest("A");
            LogAssert.Expect(LogType.Error, new Regex("étape sans cible"));
            Assert.IsNull(SaveQuest("B", targetId: ""));
            Assert.AreEqual("A", quest.title);

            LogAssert.Expect(LogType.Error, new Regex("introuvable"));
            Assert.IsNull(SaveDialogue(quest, next: "absente"));
            Assert.IsNull(AssetDatabase.LoadAssetAtPath<DialogueData>(DialoguePath));
        }
    }
}
