using System.Collections.Generic;
using Harmont.Dialogue;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    public class DialogueDataTests
    {
        DialogueData dialogue;

        [SetUp]
        public void SetUp()
        {
            dialogue = ScriptableObject.CreateInstance<DialogueData>();
            dialogue.name = "Dialogue_Test";
            dialogue.speakerName = "Barman";
            dialogue.lines = new[]
            {
                Line("accueil", "Qu'est-ce que je te sers ?", Choice("Des nouvelles.", "nouvelles"), Choice("Rien.", "")),
                Line("nouvelles", "Le calme, pour une fois.", Choice("Autre chose ?", "accueil")),
            };
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(dialogue);

        static DialogueLine Line(string id, string text, params DialogueChoice[] choices) =>
            new DialogueLine { id = id, text = text, choices = choices };

        static DialogueChoice Choice(string text, string next) =>
            new DialogueChoice { text = text, nextLineId = next };

        [Test]
        public void ValidDialogue_HasNoBrokenLink_AndChoicesLeadToTheirLine()
        {
            CollectionAssert.IsEmpty(dialogue.FindBrokenLinks());

            var choices = dialogue.FirstLine.choices;
            Assert.AreSame(dialogue.lines[1], dialogue.GetLine(choices[0].nextLineId));
            Assert.IsTrue(choices[1].EndsDialogue);
            Assert.IsNull(dialogue.GetLine(choices[1].nextLineId));
        }

        [Test]
        public void ChoiceToMissingLine_IsReported()
        {
            dialogue.lines[1].choices[0].nextLineId = "acceuil";

            var problems = dialogue.FindBrokenLinks();

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("'nouvelles'", problems[0]);
            StringAssert.Contains("'acceuil'", problems[0]);
        }

        [Test]
        public void OpeningShop_MustEndDialogue()
        {
            var effects = new[] { new DialogueEffect { type = DialogueEffectType.OpenShop } };
            dialogue.lines[0].choices[1].effects = effects;
            CollectionAssert.IsEmpty(dialogue.FindBrokenLinks());

            dialogue.lines[0].choices[0].effects = effects;
            var problems = dialogue.FindBrokenLinks();

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("boutique", problems[0]);
        }

        [Test]
        public void EmptyOrDuplicateLineId_IsReported()
        {
            dialogue.lines = new[] { Line("accueil", "Salut."), Line("accueil", "Encore toi."), Line("", "Hm.") };

            var problems = dialogue.FindBrokenLinks();

            Assert.AreEqual(2, problems.Count);
            StringAssert.Contains("en double 'accueil'", problems[0]);
            StringAssert.Contains("sans id", problems[1]);
        }

        [Test]
        public void ProjectDialogues_HaveNoBrokenLink()
        {
            var problems = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(DialogueData)))
                problems.AddRange(AssetDatabase.LoadAssetAtPath<DialogueData>(AssetDatabase.GUIDToAssetPath(guid)).FindBrokenLinks());
            CollectionAssert.IsEmpty(problems);
        }
    }
}
