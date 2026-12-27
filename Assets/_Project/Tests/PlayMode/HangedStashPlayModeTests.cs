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
    /// Q13_HangedStash dans Hub_BarBorscht (Build Hub) : clé et enveloppe ajoutées par code, lettre versée au PDA, puis un Ilya de
    /// fortune : tout remettre (morale +10), la lettre seule (150, morale -5) ou tout garder (150, morale -10), une seule fois.
    /// </summary>
    public sealed class HangedStashPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string Data = "Assets/_Project/ScriptableObjects/";
        const string GiveAllFlag = "q13_tout_remis";
        const string LetterOnlyFlag = "q13_lettre_seule";
        const string KeepAllFlag = "q13_tout_garde";

        GameObject _player;
        PlayerWallet _wallet;
        InventoryManager _inventory;
        DialogueManager _dialogue;
        DialogueNPC _ilya;
        QuestData _quest;
        ItemData _key, _envelope;
        int _money;
        float _moral;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
            _quest = Load<QuestData>("Quests/Q13_HangedStash");
            _key = Load<ItemData>("Items/Item_RustyKey");
            _envelope = Load<ItemData>("Items/Item_IlyaEnvelope");
            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _wallet = _player.GetComponent<PlayerWallet>();
            _inventory = _player.GetComponent<InventoryManager>();
            _dialogue = Object.FindAnyObjectByType<DialogueManager>();

            // Mêmes options que HangedStashBuilder.SaveIlya, hors de portée de cet assembly.
            _ilya = GameObject.CreatePrimitive(PrimitiveType.Capsule).AddComponent<DialogueNPC>();
            _ilya.transform.position = new Vector3(0f, 50f, 0f);
            _ilya.Setup(
                Option("Dial_Ilya", new DialogueCondition
                    { type = DialogueConditionType.QuestState, quest = _quest, questState = DialogueQuestState.AwaitingEnding }),
                Option("Dial_Ilya_Given", new DialogueCondition { type = DialogueConditionType.Flag, flag = GiveAllFlag }),
                Option("Dial_Ilya_Letter", new DialogueCondition { type = DialogueConditionType.Flag, flag = LetterOnlyFlag }),
                Option("Dial_Ilya_Robbed", new DialogueCondition { type = DialogueConditionType.Flag, flag = KeepAllFlag }));
            // Le pendu et sa cachette ne sont pas encore dans le monde : même déclencheur que celui de leur future scène.
            new GameObject("QuestCollect_HangedStash").AddComponent<QuestTrigger>().Setup(_quest, QuestStepType.Collect, newStartsQuest: true);
            yield return new WaitForSeconds(0.3f);
            _money = _wallet.Balance;
            _moral = MoralManager.Instance.Score;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("HangedStashTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator GiveAll_RaisesMoral_WithoutMoney()
        {
            yield return ReachIlya();
            yield return Talk(_ilya, "Dial_Ilya", "Il est mort. Je l'ai trouvé.", "Je repasserai.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Remettre à plus tard ne termine rien.");
            Assert.AreEqual(1, _inventory.Count(_envelope));
            yield return End("Une lettre et 150. Tout est à toi.", "Dial_Ilya_Given", 0, 10f, GiveAllFlag);
        }

        [UnityTest]
        public IEnumerator LetterOnly_Pays150_AndLowersMoral()
        {
            yield return ReachIlya();
            yield return End("Une lettre. Rien d'autre.", "Dial_Ilya_Letter", 150, -5f, LetterOnlyFlag);
        }

        [UnityTest]
        public IEnumerator KeepAll_Pays150_AndLowersMoralMore()
        {
            yield return ReachIlya();
            yield return End("Rien du tout.", "Dial_Ilya_Robbed", 150, -10f, KeepAllFlag);
        }

        /// <summary>La clé, l'enveloppe et sa lettre, puis Ilya ; la fiche du PDA suit.</summary>
        IEnumerator ReachIlya()
        {
            Assert.IsNull(_ilya.SelectDialogue(_player), "Ilya n'a rien à dire avant son étape.");
            Assert.IsTrue(_inventory.TryAdd(_key, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("enveloppe");
            yield return ReadPda(_quest.steps[1].objective);

            NoteData letter = _envelope.Notes[0];
            CollectionAssert.DoesNotContain(NoteArchive.Notes, letter);
            Assert.IsTrue(_inventory.TryAdd(_envelope, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("ilya");
            CollectionAssert.Contains(NoteArchive.Notes, letter, "La lettre doit se lire dans le PDA.");
            yield return ReadPda(_quest.steps[2].objective);

            Assert.IsTrue(QuestManager.TryAdvance(_quest, "ilya")); // sa porte n'est pas encore dans le monde
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest));
            yield return ReadPda("Prendre une décision.");
        }

        /// <summary>Choisit cette issue, en vérifie les effets, puis reparle à Ilya : rien ne se rejoue.</summary>
        IEnumerator End(string choice, string after, int money, float moral, string flag)
        {
            yield return Talk(_ilya, "Dial_Ilya", "Il est mort. Je l'ai trouvé.", choice);
            AssertEnded(money, moral, flag);
            yield return Talk(_ilya, after);
            AssertEnded(money, moral, flag);
            yield return ReadPda("Terminée");
        }

        /// <summary>Ouvre le PDA : titre, résumé et <paramref name="expected"/> y sont, en entier dans la fiche et à une taille lisible.</summary>
        IEnumerator ReadPda(string expected)
        {
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var pda = Object.FindAnyObjectByType<PDAUI>();
            gameState.SetState(GameState.Journal);
            yield return null;
            yield return null;
            Assert.AreSame(_quest, pda.SelectedQuest);
            StringAssert.Contains(_quest.title, pda.DetailsText);
            StringAssert.Contains(_quest.summary, pda.DetailsText);
            StringAssert.Contains(expected, pda.DetailsText);

            var details = (UnityEngine.UI.Text)new SerializedObject(pda).FindProperty("detailsLabel").objectReferenceValue;
            Canvas.ForceUpdateCanvases();
            TextGenerator shown = details.cachedTextGenerator;
            Assert.GreaterOrEqual(shown.characterCountVisible, details.text.Length, "Fiche coupée.");
            Assert.GreaterOrEqual(shown.fontSizeUsedForBestFit / details.pixelsPerUnit, 18f, "Fiche trop petite pour être lue.");
            gameState.SetState(GameState.Playing);
            yield return null;
        }

        void AssertStep(string id)
        {
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest));
            Assert.AreEqual(id, QuestManager.GetCurrentStep(_quest)?.id);
        }

        void AssertEnded(int money, float moral, string flag)
        {
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreEqual(_money + money, _wallet.Balance);
            Assert.AreEqual(_moral + moral, MoralManager.Instance.Score, 0.001f);
            Assert.AreEqual(0, _inventory.Count(_envelope));
            Assert.AreEqual(0, _inventory.Count(_key));
            foreach (string other in new[] { GiveAllFlag, LetterOnlyFlag, KeepAllFlag })
                Assert.AreEqual(other == flag, DialogueFlags.IsSet(other), other);
        }

        /// <summary>Parle au PNJ, prend ces choix par leur texte, puis va au bout du dialogue.</summary>
        IEnumerator Talk(DialogueNPC npc, string dialogueName, params string[] choices)
        {
            Assert.AreEqual(dialogueName, npc.SelectDialogue(_player).name);
            npc.Interact(_player);
            Assert.IsTrue(_dialogue.IsOpen, "Dialogue refusé.");
            yield return null;
            foreach (string text in choices)
            {
                _dialogue.Advance();
                string[] offered = new string[_dialogue.Choices.Count];
                for (int i = 0; i < offered.Length; i++)
                    offered[i] = _dialogue.Choices[i].GetComponentInChildren<UnityEngine.UI.Text>().text;
                int index = Array.IndexOf(offered, text);
                Assert.GreaterOrEqual(index, 0, $"« {text} » absent de : {string.Join(" / ", offered)}");
                _dialogue.Choose(index);
            }
            if (_dialogue.IsOpen)
            {
                _dialogue.Advance(); // complète la dernière réplique
                _dialogue.Advance();
            }
            Assert.IsFalse(_dialogue.IsOpen, "Le dialogue doit finir.");
            yield return null;
        }

        static DialogueOption Option(string file, DialogueCondition condition) => new DialogueOption
        {
            dialogue = Load<DialogueData>("Dialogues/" + file),
            conditions = new[] { condition },
        };

        static T Load<T>(string file) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>($"{Data}{file}.asset");
            Assert.IsNotNull(asset, $"{file} introuvable (Tools/Harmont/Build Items puis Build Hanged Stash).");
            return asset;
        }
    }
}
#endif
