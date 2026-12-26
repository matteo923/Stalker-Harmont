#if UNITY_EDITOR
using System;
using System.Collections;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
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
    /// Quête principale Q_Main_Act1 dans Hub_BarBorscht (Build Hub) : prise par l'option « Contrat » du Receleur, avec ou
    /// sans avance, puis payée 300 en tout quand le carnet est rendu à sa table, ce qui pose le drapeau Act2Unlocked. Les étapes de la décharge sont franchies par code.
    /// </summary>
    public sealed class ContractQuestPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q_Main_Act1.asset";
        const string LogPath = "Assets/_Project/ScriptableObjects/Items/Item_KowalskiLog.asset";
        const string Act2Flag = "Act2Unlocked";
        const int Reward = 300;
        const float AdvanceMoral = -3f;

        GameObject _player;
        PlayerWallet _wallet;
        DialogueManager _dialogue;
        DialogueNPC _fence;
        QuestData _quest;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{BarPath} introuvable (Tools/Harmont/Build Hub).");
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);

            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _wallet = _player.GetComponent<PlayerWallet>();
            _dialogue = Object.FindAnyObjectByType<DialogueManager>();
            _fence = GameObject.Find("Receleur").GetComponent<DialogueNPC>();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            Assert.IsNotNull(_quest, "Q_Main_Act1 absente.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("ContractQuestTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator Contract_Refused_ThenAccepted_PaysFullReward()
        {
            int money = _wallet.Balance;
            float moral = MoralManager.Instance.Score;

            yield return Talk("Dial_Fence", "Contrat", "Pas maintenant.", "Rien. Je repars.");
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest), "Refuser ne démarre rien.");

            yield return Talk("Dial_Fence", "Contrat", "J'accepte.");
            AssertStep("campement");
            Assert.AreEqual(money, _wallet.Balance, "Rien n'est versé sans avance.");
            yield return Talk("Dial_Fence_InProgress", "Contrat", "J'y vais.");
            AssertStep("campement");

            yield return ReturnAndReport();
            Assert.AreEqual(money + Reward, _wallet.Balance);
            Assert.AreEqual(moral, MoralManager.Instance.Score, 0.001f, "Sans avance, la morale ne bouge pas.");
        }

        [UnityTest]
        public IEnumerator Advance_CostsMoral_AndIsDeductedFromReward()
        {
            int money = _wallet.Balance;
            float moral = MoralManager.Instance.Score;

            yield return Talk("Dial_Fence", "Contrat", "Je veux une avance.", "Donne les 100.");
            AssertStep("campement");
            Assert.AreEqual(money + 100, _wallet.Balance);
            Assert.AreEqual(moral + AdvanceMoral, MoralManager.Instance.Score, 0.001f);

            yield return ReturnAndReport();
            Assert.AreEqual(money + Reward, _wallet.Balance, "Avance et solde font le prix convenu.");
            Assert.AreEqual(moral + AdvanceMoral, MoralManager.Instance.Score, 0.001f);
        }

        /// <summary>Franchit les étapes de la décharge, revient à la table et rend compte ; la quête finit une seule fois.</summary>
        IEnumerator ReturnAndReport()
        {
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "campement"));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "indice"));
            Assert.IsTrue(QuestManager.TryAdvance(_quest, "carnet"));
            var log = AssetDatabase.LoadAssetAtPath<ItemData>(LogPath);
            var inventory = _player.GetComponent<InventoryManager>();
            Assert.IsTrue(inventory.TryAdd(log, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("retour"); // le joueur est resté à l'entrée

            Transform body = _fence.transform;
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = body.position - body.forward * 1.5f;
            controller.enabled = true;
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Revenir à la table doit franchir l'étape « retour ».");

            yield return Talk("Dial_Fence_Return", "Contrat", "Plus tard.", "Rien. Je repars.");
            Assert.IsFalse(DialogueFlags.IsSet(Act2Flag), "L'acte 2 attend que le carnet soit rendu.");
            yield return Talk("Dial_Fence_Return", "Contrat", "Campement vide. Voilà son carnet.");
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.IsTrue(DialogueFlags.IsSet(Act2Flag), "Rendre le carnet ouvre l'acte 2.");
            Assert.AreEqual(0, inventory.Count(log), "Le carnet est remis au Receleur.");
            yield return Talk("Dial_Fence_Done", "Contrat", "Je repasserai.");
        }

        void AssertStep(string id)
        {
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest));
            Assert.AreEqual(id, QuestManager.GetCurrentStep(_quest)?.id);
        }

        /// <summary>Parle au Receleur, prend ces choix par leur texte (un seul de chaque affiché), puis va au bout du dialogue.</summary>
        IEnumerator Talk(string dialogueName, params string[] choices)
        {
            Assert.AreEqual(dialogueName, _fence.SelectDialogue(_player).name);
            _fence.Interact(_player);
            Assert.IsTrue(_dialogue.IsOpen, "Dialogue refusé.");
            yield return null;
            foreach (string text in choices)
            {
                _dialogue.Advance();
                string[] offered = new string[_dialogue.Choices.Count];
                for (int i = 0; i < offered.Length; i++)
                    offered[i] = _dialogue.Choices[i].GetComponentInChildren<UnityEngine.UI.Text>().text;
                Assert.AreEqual(1, Array.FindAll(offered, o => o == text).Length, $"« {text} » parmi : {string.Join(" / ", offered)}");
                _dialogue.Choose(Array.IndexOf(offered, text));
            }
            _dialogue.Advance(); // complète la dernière réplique
            _dialogue.Advance();
            Assert.IsFalse(_dialogue.IsOpen, "Le dialogue doit finir.");
            yield return null;
        }
    }
}
#endif
