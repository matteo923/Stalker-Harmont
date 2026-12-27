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
    /// Q09_TornPhoto dans Hub_BarBorscht (Build Hub) : deux moitiés ajoutées par code, montrées au Barman, puis une Anya de
    /// fortune : vérité dite (morale +5) ou mensonge payé 100 (morale -10), une seule fois. La fiche du PDA est lue à chaque étape.
    /// </summary>
    public sealed class TornPhotoPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string Data = "Assets/_Project/ScriptableObjects/";
        const string TruthFlag = "q09_verite_dite";
        const string LieFlag = "q09_mensonge";

        GameObject _player;
        PlayerWallet _wallet;
        InventoryManager _inventory;
        DialogueManager _dialogue;
        DialogueNPC _barman, _anya;
        QuestData _quest;
        ItemData _photo;
        int _money;
        float _moral;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
            _quest = Load<QuestData>("Quests/Q09_TornPhoto");
            _photo = Load<ItemData>("Items/Item_TornPhoto");
            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _wallet = _player.GetComponent<PlayerWallet>();
            _inventory = _player.GetComponent<InventoryManager>();
            _dialogue = Object.FindAnyObjectByType<DialogueManager>();
            _barman = GameObject.Find("Barman").GetComponent<DialogueNPC>();

            // Mêmes options que TornPhotoBuilder.SaveAnya, hors de portée de cet assembly.
            _anya = GameObject.CreatePrimitive(PrimitiveType.Capsule).AddComponent<DialogueNPC>();
            _anya.transform.position = new Vector3(0f, 50f, 0f);
            _anya.Setup(
                Option("Dial_Anya", new DialogueCondition
                    { type = DialogueConditionType.QuestState, quest = _quest, questState = DialogueQuestState.AwaitingEnding }),
                Option("Dial_Anya_Told", new DialogueCondition { type = DialogueConditionType.Flag, flag = TruthFlag }),
                Option("Dial_Anya_Fooled", new DialogueCondition { type = DialogueConditionType.Flag, flag = LieFlag }));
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
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("TornPhotoTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator Truth_RaisesMoral_WithoutMoney([Values(false, true)] bool afterLie)
        {
            yield return ReachAnya();
            yield return Talk(_anya, "Dial_Anya", "J'ai une photo de toi.", "Je repasserai.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Remettre à plus tard ne termine rien.");

            if (afterLie) yield return Talk(_anya, "Dial_Anya", "J'ai une photo de toi.", "Il est vivant.", "Garde-les. Il est mort.");
            else yield return Talk(_anya, "Dial_Anya", "J'ai une photo de toi.", "Il est mort, Anya.");
            AssertEnded(0, 5f, TruthFlag, LieFlag);
            yield return Talk(_anya, "Dial_Anya_Told");
            AssertEnded(0, 5f, TruthFlag, LieFlag);
            yield return ReadPda("Terminée");
        }

        [UnityTest]
        public IEnumerator Lie_Pays100_AndLowersMoral()
        {
            yield return ReachAnya();
            yield return Talk(_anya, "Dial_Anya", "J'ai une photo de toi.", "Il est vivant.", "Donne les 100. Il les aura.");
            AssertEnded(100, -10f, LieFlag, TruthFlag);
            yield return Talk(_anya, "Dial_Anya_Fooled");
            AssertEnded(100, -10f, LieFlag, TruthFlag);
        }

        /// <summary>Une moitié, puis l'autre, le Barman et la porte d'Anya ; la fiche du PDA suit.</summary>
        IEnumerator ReachAnya()
        {
            Assert.AreEqual("Dial_Barman", _barman.SelectDialogue(_player).name);
            Assert.IsNull(_anya.SelectDialogue(_player), "Anya n'a rien à dire avant son étape.");
            Assert.IsTrue(_inventory.TryAdd(_photo, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("photo");
            Assert.AreEqual("Dial_Barman", _barman.SelectDialogue(_player).name, "Une moitié ne suffit pas.");
            yield return ReadPda(_quest.steps[1].objective);

            Assert.IsTrue(_inventory.TryAdd(_photo, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("barman");
            yield return ReadPda(_quest.steps[2].objective);

            yield return Talk(_barman, "Dial_Barman_Photo", "Une photo. Tu les connais ?", "Et lui ?", "Il est mort.", "J'irai la voir.");
            AssertStep("anya");
            Assert.AreEqual("Dial_Barman", _barman.SelectDialogue(_player).name, "Anya reconnue, le Barman reprend ses habitudes.");
            yield return ReadPda(_quest.steps[3].objective);

            Assert.IsTrue(QuestManager.TryAdvance(_quest, "anya")); // sa porte est dans la rue (TornPhotoWorldPlayModeTests)
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest));
            yield return ReadPda("Prendre une décision.");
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

        void AssertEnded(int money, float moral, string flag, string otherFlag)
        {
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreEqual(_money + money, _wallet.Balance);
            Assert.AreEqual(_moral + moral, MoralManager.Instance.Score, 0.001f);
            Assert.AreEqual(0, _inventory.Count(_photo), "La photo reste à Anya.");
            Assert.IsTrue(DialogueFlags.IsSet(flag));
            Assert.IsFalse(DialogueFlags.IsSet(otherFlag));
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
            Assert.IsNotNull(asset, $"{file} introuvable (Tools/Harmont/Build Items puis Build Torn Photo).");
            return asset;
        }
    }
}
#endif
