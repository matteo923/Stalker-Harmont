#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Quests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Q04_ManInSlime avec les prefabs Player et HUD et un Youri de fortune (Build Man In Slime) : appel, puis corde
    /// lancée (morale +15, cache indiquée) ou sac pris (morale -15, artefact et munitions), une seule fois.
    /// </summary>
    public sealed class ManInSlimePlayModeTests
    {
        const string Root = "Assets/_Project/";
        const string Data = Root + "ScriptableObjects/";
        const string SavedFlag = "q04_youri_sauve";
        const string RobbedFlag = "q04_youri_abandonne";
        const string RopeChoice = "Attrape la corde !";

        readonly List<Object> _created = new();
        GameObject _player;
        InventoryManager _inventory;
        DialogueManager _dialogue;
        DialogueNPC _youri;
        QuestData _quest;
        ItemData _rope;
        float _moral;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            _quest = Load<QuestData>(Data + "Quests/Q04_ManInSlime.asset");
            _rope = Load<ItemData>(Data + "Items/Item_Rope.asset");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            _created.Add(floor);
            var moral = new GameObject("Moral");
            _created.Add(moral);
            moral.AddComponent<MoralManager>().Initialize(Load<MoralConfig>(Data + "Morale/MoralConfig.asset"));
            _player = Object.Instantiate(Load<GameObject>(Root + "Prefabs/Player.prefab"));
            _created.Add(_player);
            // Le prefab n'en porte pas : les scènes l'ajoutent.
            if (!_player.TryGetComponent(out _inventory)) _inventory = _player.AddComponent<InventoryManager>();
            _inventory.Initialize(Load<InventoryConfig>(Data + "Items/InventoryConfig.asset"));
            _created.Add(new GameObject("GameState", typeof(GameStateController)));
            GameObject hud = Object.Instantiate(Load<GameObject>(Root + "Prefabs/HUD.prefab"));
            _created.Add(hud);
            _dialogue = hud.GetComponentInChildren<DialogueManager>(true);

            // Mêmes options que ManInSlimeBuilder.SaveYouri, hors de portée de cet assembly.
            GameObject youri = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            youri.transform.position = new Vector3(0f, 1f, 1.5f);
            _created.Add(youri);
            _youri = youri.AddComponent<DialogueNPC>();
            _youri.Setup(
                Option("Dial_Youri", State(DialogueQuestState.NotStarted)),
                Option("Dial_Youri_Stuck", State(DialogueQuestState.AwaitingEnding)),
                Option("Dial_Youri_Saved", Flag(SavedFlag)),
                Option("Dial_Youri_Robbed", Flag(RobbedFlag)));
            youri.AddComponent<QuestTrigger>().Setup(_quest, QuestStepType.Talk, "youri");
            yield return new WaitForSeconds(0.3f);
            _moral = MoralManager.Instance.Score;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Object o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
            QuestManager.Clear();
            DialogueFlags.Clear();
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator Helped_WithRope_RaisesMoral_AndRevealsCache()
        {
            yield return AnswerCall();
            yield return Talk("Dial_Youri_Stuck", "Tiens bon.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest));

            Assert.IsTrue(_inventory.TryAdd(_rope, 1));
            yield return Talk("Dial_Youri_Stuck", RopeChoice);
            StringAssert.Contains("cache", _lastLine);
            AssertEnded(15f, SavedFlag, RobbedFlag);
            Assert.AreEqual(0, _inventory.Count(_rope), "La corde a servi.");
            AssertBag(0, 0, 0);

            yield return Talk("Dial_Youri_Saved");
            StringAssert.Contains("cache", _lastLine);
            AssertEnded(15f, SavedFlag, RobbedFlag);
        }

        [UnityTest]
        public IEnumerator Robbed_LowersMoral_AndGivesBag([Values(false, true)] bool ropeOwned)
        {
            if (ropeOwned) Assert.IsTrue(_inventory.TryAdd(_rope, 1));
            yield return AnswerCall();
            yield return Talk("Dial_Youri_Stuck", "Qu'est-ce qu'il y a dans ton sac ?", "Pour rien. Tiens bon.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "Renoncer au sac ne termine rien.");

            yield return Talk("Dial_Youri_Stuck", "Qu'est-ce qu'il y a dans ton sac ?", "Parce que je le prends.");
            AssertEnded(-15f, RobbedFlag, SavedFlag);
            Assert.AreEqual(ropeOwned ? 1 : 0, _inventory.Count(_rope), "La corde reste au joueur.");
            AssertBag(1, 24, 20);

            yield return Talk("Dial_Youri_Robbed");
            AssertEnded(-15f, RobbedFlag, SavedFlag);
            AssertBag(1, 24, 20);
        }

        string _lastLine;
        int _pistolBefore, _rifleBefore;

        IEnumerator AnswerCall()
        {
            _pistolBefore = Count("Item_PistolAmmo");
            _rifleBefore = Count("Item_RifleAmmo");
            Assert.AreEqual(QuestStatus.NotStarted, QuestManager.GetStatus(_quest));
            yield return Talk("Dial_Youri", "Tu es coincé ?", "Donne-moi la main.", "Avec quoi ?", "Ne bouge pas.");
            Assert.IsTrue(QuestManager.IsAwaitingEnding(_quest), "L'appel entendu, il reste à choisir.");
        }

        void AssertBag(int artifacts, int pistol, int rifle)
        {
            Assert.AreEqual(artifacts, Count("Artifact_Braise"));
            Assert.AreEqual(_pistolBefore + pistol, Count("Item_PistolAmmo"));
            Assert.AreEqual(_rifleBefore + rifle, Count("Item_RifleAmmo"));
        }

        int Count(string file) => _inventory.Count(Load<ItemData>($"{Data}Items/{file}.asset"));

        void AssertEnded(float moral, string flag, string otherFlag)
        {
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(_quest));
            Assert.AreEqual(_moral + moral, MoralManager.Instance.Score, 0.001f);
            Assert.IsTrue(DialogueFlags.IsSet(flag));
            Assert.IsFalse(DialogueFlags.IsSet(otherFlag));
        }

        /// <summary>Parle à Youri, prend ces choix par leur texte, puis va au bout du dialogue.</summary>
        IEnumerator Talk(string dialogueName, params string[] choices)
        {
            Assert.AreEqual(dialogueName, _youri.SelectDialogue(_player).name);
            _youri.Interact(_player);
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
                if (_inventory.Count(_rope) == 0) CollectionAssert.DoesNotContain(offered, RopeChoice, "Sans corde, l'aide n'est pas proposée.");
                _dialogue.Choose(index);
            }
            if (_dialogue.IsOpen)
            {
                _lastLine = _dialogue.CurrentLine.text;
                _dialogue.Advance(); // complète la dernière réplique
                _dialogue.Advance();
            }
            Assert.IsFalse(_dialogue.IsOpen, "Le dialogue doit finir.");
            yield return null;
        }

        DialogueOption Option(string file, DialogueCondition condition) => new DialogueOption
        {
            dialogue = Load<DialogueData>($"{Data}Dialogues/{file}.asset"),
            conditions = new[] { condition },
        };

        DialogueCondition State(DialogueQuestState state) =>
            new DialogueCondition { type = DialogueConditionType.QuestState, quest = _quest, questState = state };

        static DialogueCondition Flag(string flag) => new DialogueCondition { type = DialogueConditionType.Flag, flag = flag };

        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"{path} introuvable (Tools/Harmont/Build Items puis Build Man In Slime).");
            return asset;
        }
    }
}
#endif
