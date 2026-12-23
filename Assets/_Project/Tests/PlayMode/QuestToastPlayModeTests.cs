#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Quests;
using Harmont.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Notifications de quête du prefab HUD : les trois messages l'un après l'autre, sans morale ;
    /// dernière étape fondue dans la fin, attente quand le jeu est figé, oubli à l'échec et à la reprise.
    /// </summary>
    public sealed class QuestToastPlayModeTests
    {
        const string HudPrefabPath = "Assets/_Project/Prefabs/HUD.prefab";
        const float Timeout = 15f;

        readonly List<Object> _created = new();
        Text _text;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath));
            _created.Add(hud);
            var toast = hud.GetComponentInChildren<QuestToast>(true);
            Assert.IsNotNull(toast, "QuestToast absent du HUD (Tools/Harmont/Build HUD).");
            _text = toast.GetComponent<Text>();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            foreach (Object o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            QuestManager.Clear();
            yield return null;
        }

        QuestData Quest(string id, bool withEnding = false)
        {
            var quest = ScriptableObject.CreateInstance<QuestData>();
            _created.Add(quest);
            quest.name = "Quest_" + id;
            quest.id = id;
            quest.title = "Titre " + id;
            quest.summary = "Résumé " + id;
            quest.steps = new[]
            {
                new QuestStep { id = "un", objective = "Trouver la cave", type = QuestStepType.Reach, targetId = "cave" },
                new QuestStep { id = "deux", objective = "Monter sur le toit", type = QuestStepType.Reach, targetId = "toit" },
            };
            if (withEnding)
                quest.endings = new[] { new QuestEnding { id = "fin", text = "Fin", moralDelta = 17f, moralReason = "Raison cachée" } };
            return quest;
        }

        /// <summary>Relève chaque message affiché, dans l'ordre, jusqu'à ce que plus rien ne vienne.</summary>
        IEnumerator Collect(List<string> shown)
        {
            float quiet = 0f, start = Time.time;
            bool visible = false;
            while (quiet < 1f)
            {
                Assert.Less(Time.time - start, Timeout, "Les notifications ne s'arrêtent pas.");
                yield return null;
                if (_text.enabled && !visible) shown.Add(_text.text);
                else if (_text.enabled) Assert.AreEqual(shown[^1], _text.text, "Un message en a remplacé un autre encore affiché.");
                visible = _text.enabled;
                quiet = visible ? 0f : quiet + Time.deltaTime;
            }
        }

        [UnityTest]
        public IEnumerator ThreeMessages_ShownOneAfterAnother_WithoutMoral()
        {
            QuestData quest = Quest("a");
            QuestManager.TryStart(quest);
            EventBus.Publish(new QuestAdvanced(quest, quest.steps[0]));
            // Fin d'une autre quête, avec morale : publiée directement, aucun MoralManager dans la scène.
            QuestData other = Quest("b", withEnding: true);
            EventBus.Publish(new QuestCompleted(other, other.endings[0]));

            var shown = new List<string>();
            yield return Collect(shown);
            CollectionAssert.AreEqual(new[]
            {
                "Nouvelle quête\nTitre a",
                "Objectif mis à jour\nTitre a",
                "Quête terminée\nTitre b",
            }, shown);
        }

        [UnityTest]
        public IEnumerator LastStep_ShowsOnlyCompletion()
        {
            QuestData quest = Quest("a");
            QuestManager.TryStart(quest);
            QuestManager.TryAdvance(quest, "un");
            QuestManager.TryAdvance(quest, "deux");

            var shown = new List<string>();
            yield return Collect(shown);
            CollectionAssert.AreEqual(new[] { "Nouvelle quête\nTitre a", "Quête terminée\nTitre a" }, shown);
        }

        [UnityTest]
        public IEnumerator Frozen_WaitsForResume()
        {
            Time.timeScale = 0f;
            QuestManager.TryStart(Quest("a"));
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse(_text.enabled);
            Time.timeScale = 1f;
            yield return null;
            yield return null;
            Assert.IsTrue(_text.enabled);
        }

        [UnityTest]
        public IEnumerator Failure_DropsPending_AndRetryClearsAll()
        {
            QuestData kept = Quest("a"), failed = Quest("b");
            QuestManager.TryStart(kept);
            QuestManager.TryStart(failed);
            QuestManager.TryFail(failed);
            var shown = new List<string>();
            yield return Collect(shown);
            CollectionAssert.AreEqual(new[] { "Nouvelle quête\nTitre a" }, shown);

            QuestManager.TryStart(Quest("c"));
            QuestManager.TryStart(Quest("d"));
            yield return null;
            yield return null;
            Assert.IsTrue(_text.enabled);
            EventBus.Publish(new RetryRequested());
            Assert.IsFalse(_text.enabled);
            shown.Clear();
            yield return Collect(shown);
            Assert.IsEmpty(shown);
        }
    }
}
#endif
