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
    /// Q01_PriceOfMilk dans Hub_BarBorscht (Build Hub) : promesse à Tomas, boîte de médicaments ajoutée par code à
    /// l'inventaire, retour à sa table, puis boîte donnée (morale +15) ou vendue 200 (morale -10), une seule fois.
    /// Suites au bar : boîte donnée, Léna va mieux à la visite suivante ; vendue, Tomas sort et ne revient plus.
    /// </summary>
    public sealed class PriceOfMilkPlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q01_PriceOfMilk.asset";
        const string MedicinePath = "Assets/_Project/ScriptableObjects/Items/Item_MedicineBox.asset";

        GameObject _player;
        PlayerWallet _wallet;
        InventoryManager _inventory;
        DialogueManager _dialogue;
        DialogueNPC _tomas;
        QuestData _quest;
        ItemData _medicine;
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
            yield return new WaitForSeconds(0.3f);
            FindActors();
            _quest = AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath);
            _medicine = AssetDatabase.LoadAssetAtPath<ItemData>(MedicinePath);
            Assert.IsNotNull(_quest, "Q01_PriceOfMilk absente.");
            Assert.IsNotNull(_medicine, "Item_MedicineBox absent.");
            _money = _wallet.Balance;
            _moral = MoralManager.Instance.Score;
        }

        void FindActors()
        {
            _player = Object.FindAnyObjectByType<PlayerHealth>().gameObject;
            _wallet = _player.GetComponent<PlayerWallet>();
            _inventory = _player.GetComponent<InventoryManager>();
            _dialogue = Object.FindAnyObjectByType<DialogueManager>();
            GameObject tomas = GameObject.Find("Tomas");
            _tomas = tomas != null ? tomas.GetComponent<DialogueNPC>() : null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            QuestManager.Clear();
            DialogueFlags.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("PriceOfMilkTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
        }

        [UnityTest]
        public IEnumerator Given_RaisesMoral_WithoutMoney()
        {
            yield return AcceptAndReturn();
            yield return Talk("Dial_Tomas_Return", "Pas encore.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Remettre à plus tard ne termine rien.");

            yield return Talk("Dial_Tomas_Return", "Prends. C'est pour Léna.");
            AssertEnded(0, 15f);
            yield return Talk("Dial_Tomas_Thanks"); // le médicament n'a pas encore agi
            AssertEnded(0, 15f);

            yield return ComeBack();
            Assert.IsNotNull(_tomas, "Tomas attend pour donner des nouvelles.");
            DialogueData news = _tomas.SelectDialogue(_player);
            StringAssert.Contains("La fièvre est tombée", news.FirstLine.text);
            yield return Talk("Dial_Tomas_Given", "Prends soin d'elle.");
            AssertEnded(0, 15f);
        }

        [UnityTest]
        public IEnumerator Sold_Pays200_AndLowersMoral()
        {
            yield return AcceptAndReturn();
            yield return Talk("Dial_Tomas_Return", "Je l'ai. C'est 200.", "200, ou je la garde.");
            AssertEnded(200, -10f);

            var aftermath = _tomas.GetComponent<QuestAftermathNPC>();
            Vector3 door = GameObject.Find("Exit_Tomas").transform.position;
            Assert.IsTrue(aftermath.IsLeaving, "Tomas doit se lever.");
            Assert.IsFalse(_tomas.CanInteract(_player), "Il n'a plus rien à dire.");
            float nearest = float.MaxValue;
            for (float end = Time.time + 12f; _tomas.gameObject.activeSelf && Time.time < end;)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(_tomas.transform.position, door));
                yield return null;
            }
            Assert.IsFalse(_tomas.gameObject.activeSelf, "Tomas doit avoir quitté le bar.");
            Assert.Less(nearest, 0.3f, "Il sort par la porte.");

            yield return ComeBack();
            Assert.IsNull(_tomas, "Tomas ne revient plus.");
            AssertEnded(200, -10f);
        }

        [UnityTest]
        public IEnumerator PriceAsked_ThenGiven_CountsAsGift()
        {
            yield return AcceptAndReturn();
            yield return Talk("Dial_Tomas_Return", "Je l'ai. C'est 200.", "Garde ton argent. Prends-la.");
            AssertEnded(0, 15f);
        }

        /// <summary>Quitte le bar et y revient, l'état du joueur et des quêtes conservé.</summary>
        IEnumerator ComeBack()
        {
            Assert.IsTrue(SceneTransitionManager.Load(_player.GetComponent<PlayerHealth>(), BarPath, null, 0.05f, Color.black));
            for (float end = Time.realtimeSinceStartup + 20f; SceneTransitionManager.IsTransitioning && Time.realtimeSinceStartup < end;)
                yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            yield return new WaitForSeconds(0.2f);
            FindActors();
        }

        /// <summary>Refuse, accepte, reparle sans la boîte, l'obtient, puis revient à la table.</summary>
        IEnumerator AcceptAndReturn()
        {
            string[] toRequest = { "Tu es qui ?", "Qu'est-ce qu'elle a ?", "Et les médicaments ?", "Je peux t'en chercher un." };
            MovePlayer(8f);
            yield return Talk("Dial_Tomas", Append(toRequest, "Je ne promets rien."));
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest), "Refuser ne démarre rien.");
            yield return Talk("Dial_Tomas", Append(toRequest, "Je te la rapporte."));
            AssertStep("medicament");
            yield return Talk("Dial_Tomas_InProgress", "Je cherche encore.");
            AssertStep("medicament");

            Assert.IsTrue(_inventory.TryAdd(_medicine, 1));
            yield return new WaitForSeconds(0.2f);
            AssertStep("retour"); // le joueur est loin de la table
            MovePlayer(1.5f);
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Revenir à la table doit franchir l'étape « retour ».");
        }

        void AssertEnded(int money, float moral)
        {
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreEqual(_money + money, _wallet.Balance);
            Assert.AreEqual(_moral + moral, MoralManager.Instance.Score, 0.001f);
            Assert.AreEqual(0, _inventory.Count(_medicine), "La boîte est remise à Tomas.");
        }

        void AssertStep(string id)
        {
            Assert.AreEqual(QuestStatus.Active, QuestManager.GetStatus(_quest));
            Assert.AreEqual(id, QuestManager.GetCurrentStep(_quest)?.id);
        }

        /// <summary>Pose le joueur à cette distance de Tomas, vers le fond de la salle s'il est loin.</summary>
        void MovePlayer(float distance)
        {
            Vector3 toward = distance > 3f
                ? Vector3.ProjectOnPlane(GameObject.Find("Receleur").transform.position - _tomas.transform.position, Vector3.up).normalized
                : -_tomas.transform.forward;
            if (distance > 3f)
                distance = Mathf.Min(distance, Vector3.Distance(GameObject.Find("Receleur").transform.position, _tomas.transform.position) - 1f);
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = _tomas.transform.position + toward * distance;
            controller.enabled = true;
        }

        static string[] Append(string[] choices, string last)
        {
            var all = new string[choices.Length + 1];
            choices.CopyTo(all, 0);
            all[choices.Length] = last;
            return all;
        }

        /// <summary>Parle à Tomas, prend ces choix par leur texte, puis va au bout du dialogue.</summary>
        IEnumerator Talk(string dialogueName, params string[] choices)
        {
            Assert.AreEqual(dialogueName, _tomas.SelectDialogue(_player).name);
            _tomas.Interact(_player);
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
