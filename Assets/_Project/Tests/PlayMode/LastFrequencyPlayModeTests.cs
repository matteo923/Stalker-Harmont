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
    /// Q02_LastFrequency dans Hub_BarBorscht (Build Hub) : promesse à Irina, PDA de Marek ajouté par code à l'inventaire,
    /// ses trois enregistrements écoutés dans le PDA du joueur, retour au comptoir, puis trahison cachée (morale +10) ou
    /// révélée contre 120 (morale -5), une seule fois.
    /// </summary>
    public sealed class LastFrequencyPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q02_LastFrequency.asset";
        const string PdaPath = "Assets/_Project/ScriptableObjects/Items/Item_PDA_Marek.asset";

        GameObject _player;
        PlayerWallet _wallet;
        InventoryManager _inventory;
        DialogueManager _dialogue;
        DialogueNPC _irina;
        QuestData _quest;
        ItemData _pda;
        int _money;
        float _moral;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            NoteArchive.Clear();
            DialogueFlags.Clear();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);
            FindActors();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            _pda = AssetDatabase.LoadAssetAtPath<ItemData>(PdaPath);
            Assert.IsNotNull(_quest, "Q02_LastFrequency absente.");
            Assert.IsNotNull(_pda, "Item_PDA_Marek absent.");
            _money = _wallet.Balance;
            _moral = MoralManager.Instance.Score;
        }

        void FindActors()
        {
            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _wallet = _player.GetComponent<PlayerWallet>();
            _inventory = _player.GetComponent<InventoryManager>();
            _dialogue = Object.FindAnyObjectByType<DialogueManager>();
            GameObject irina = GameObject.Find("Irina");
            _irina = irina != null ? irina.GetComponent<DialogueNPC>() : null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            QuestManager.Clear();
            NoteArchive.Clear();
            DialogueFlags.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("LastFrequencyTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator Hidden_RaisesMoral_WithoutMoney()
        {
            yield return AcceptAndReturn();
            yield return Talk("Dial_Irina_Return", "Laisse-moi encore un peu de temps.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Remettre à plus tard ne termine rien.");

            yield return Talk("Dial_Irina_Return", "Plus rien. Il est mort à son poste.");
            AssertEnded(0, 10f);
            yield return Talk("Dial_Irina_Spared");
            AssertEnded(0, 10f);
        }

        [UnityTest]
        public IEnumerator Revealed_Pays120_AndLowersMoral()
        {
            yield return AcceptAndReturn();
            yield return Talk("Dial_Irina_Return", "La vérité. Elle coûte 120.", "120, et tu sauras tout.");
            AssertEnded(120, -5f);
            yield return Talk("Dial_Irina_Told");
            AssertEnded(120, -5f);
        }

        [UnityTest]
        public IEnumerator PriceAsked_ThenHidden_CountsAsMercy()
        {
            yield return AcceptAndReturn();
            yield return Talk("Dial_Irina_Return", "La vérité. Elle coûte 120.", "Garde-les. Il est mort à son poste.");
            AssertEnded(0, 10f);
        }

        [UnityTest]
        public IEnumerator PdaOwned_WithoutMeetingIrina_StartsQuest()
        {
            MovePlayer(near: false);
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest));
            Assert.IsTrue(_inventory.TryAdd(_pda, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("signal");
            yield return Talk("Dial_Irina_Found", "Plus tard.");
        }

        /// <summary>Refuse, accepte, reparle sans le PDA, l'obtient, écoute ses enregistrements, puis revient au comptoir.</summary>
        IEnumerator AcceptAndReturn()
        {
            string[] toRequest = { "Quelle voix ?", "Quelqu'un les a cherchés ?" };
            MovePlayer(near: false);
            yield return Talk("Dial_Irina", Append(toRequest, "Je ne promets rien."));
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest), "Refuser ne démarre rien.");
            yield return Talk("Dial_Irina", Append(toRequest, "Je le chercherai."));
            AssertStep("pda");
            yield return Talk("Dial_Irina_InProgress", "Je cherche encore.");
            AssertStep("pda");

            Assert.IsEmpty(NoteArchive.Notes);
            Assert.IsTrue(_inventory.TryAdd(_pda, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("signal"); // à la décharge : voir Sector1SignalPlayModeTests
            yield return Talk("Dial_Irina_Found", "Au pied d'un grillage, à la décharge.", "J'y vais.");
            AssertStep("signal");
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "signal"));
            yield return new WaitForSeconds(0.2f);
            AssertStep("retour"); // le joueur est loin du comptoir
            yield return ListenToRecordings();
            MovePlayer(near: true);
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Revenir au comptoir doit franchir l'étape « retour ».");
        }

        /// <summary>Lance chaque enregistrement depuis l'onglet Notes et le suit, en accéléré, jusqu'à sa dernière réplique.</summary>
        IEnumerator ListenToRecordings()
        {
            Assert.AreEqual(3, NoteArchive.Notes.Count, "Le PDA ramassé doit verser ses trois enregistrements.");
            var gameState = Object.FindAnyObjectByType<GameStateController>();
            var pda = Object.FindAnyObjectByType<PDAUI>();
            gameState.SetState(GameState.Journal);
            yield return null;
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(NotesTab(pda));
            yield return null;
            Assert.AreEqual(3, pda.DisplayedNotes.Count);

            string heard = string.Empty;
            Time.timeScale = 20f;
            for (int i = 2; i >= 0; i--) // la dernière archivée est en tête
            {
                AudioLog log = pda.DisplayedNotes[i].Recording;
                Assert.IsNotNull(log, $"{pda.DisplayedNotes[i].name} sans enregistrement.");
                pda.Rows[i].onClick.Invoke();
                Assert.AreSame(log, pda.Recorder.Current);
                for (float end = Time.realtimeSinceStartup + 10f; pda.Recorder.Current != null && Time.realtimeSinceStartup < end;)
                {
                    string line = pda.Recorder.CurrentLine;
                    if (line != null && !heard.EndsWith(line)) heard += line;
                    yield return null;
                }
                Assert.IsNull(pda.Recorder.Current, "L'enregistrement doit finir.");
                StringAssert.EndsWith(log.lines[^1].text, heard);
            }
            Time.timeScale = 1f;
            StringAssert.Contains("Syndicat", heard);
            StringAssert.Contains("vendu la route", heard);
            gameState.SetState(GameState.Playing);
            yield return null;
        }

        static GameObject NotesTab(PDAUI pda) =>
            ((UnityEngine.UI.Button)new SerializedObject(pda).FindProperty("noteTab").objectReferenceValue).gameObject;

        void AssertEnded(int money, float moral)
        {
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreEqual(_money + money, _wallet.Balance);
            Assert.AreEqual(_moral + moral, MoralManager.Instance.Score, 0.001f);
            Assert.AreEqual(0, _inventory.Count(_pda), "Le PDA est remis à Irina.");
            Assert.AreEqual(3, NoteArchive.Notes.Count, "Les enregistrements restent dans le PDA du joueur.");
        }

        void AssertStep(string id)
        {
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest));
            Assert.AreEqual(id, QuestManager.GetCurrentStep(_quest)?.id);
        }

        /// <summary>Pose le joueur à l'entrée, loin d'Irina, ou juste derrière elle.</summary>
        void MovePlayer(bool near)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = near
                ? _irina.transform.position - _irina.transform.forward * 1f
                : GameObject.Find("Spawn_Player_Entrance").transform.position;
            controller.enabled = true;
        }

        static string[] Append(string[] choices, string last)
        {
            var all = new string[choices.Length + 1];
            choices.CopyTo(all, 0);
            all[choices.Length] = last;
            return all;
        }

        /// <summary>Parle à Irina, prend ces choix par leur texte, puis va au bout du dialogue.</summary>
        IEnumerator Talk(string dialogueName, params string[] choices)
        {
            Assert.AreEqual(dialogueName, _irina.SelectDialogue(_player).name);
            _irina.Interact(_player);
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
    }
}
#endif
