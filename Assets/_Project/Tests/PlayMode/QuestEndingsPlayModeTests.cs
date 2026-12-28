#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>
    /// Table des issues de l'acte I (quête principale et cinq quêtes secondaires) : morale, argent et objets attendus, remis une
    /// seule fois au vrai prefab Player. Les valeurs sont écrites ici, pas relues des données : un réglage modifié se voit.
    /// </summary>
    [NoAutoStaticsCleanup] // table constante : aucun état à réinitialiser
    public sealed class QuestEndingsPlayModeTests
    {
        const string Root = "Assets/_Project/";
        const string Data = Root + "ScriptableObjects/";
        const string QuestFolder = Data + "Quests";
        const string TestQuest = "Quest_TestRoom"; // quête d'essai, hors du jeu : TestQuestPlayModeTests

        /// <summary>Une issue et ses effets ; ToString nomme le cas dans le rapport.</summary>
        public sealed class Case
        {
            public readonly string quest, ending;
            public readonly float moral;
            public readonly int money;
            public readonly (string item, int amount)[] items;

            public Case(string quest, string ending, float moral, int money, params (string, int)[] items)
            {
                this.quest = quest;
                this.ending = ending;
                this.moral = moral;
                this.money = money;
                this.items = items;
            }

            public override string ToString() => $"{quest}.{ending}";
        }

        static readonly Case[] Cases =
        {
            new("Q_Main_Act1", "paye", 0f, 300),
            new("Q_Main_Act1", "solde", 0f, 200),
            new("Q01_PriceOfMilk", "donner", 15f, 0),
            new("Q01_PriceOfMilk", "vendre", -10f, 200),
            new("Q02_LastFrequency", "cacher", 10f, 0),
            new("Q02_LastFrequency", "reveler", -5f, 120),
            new("Q04_ManInSlime", "aider", 15f, 0),
            new("Q04_ManInSlime", "prendre_sac", -15f, 0,
                ("Artifact_Braise", 1), ("Item_PistolAmmo", 24), ("Item_RifleAmmo", 20)),
            new("Q09_TornPhoto", "dire_verite", 5f, 0),
            new("Q09_TornPhoto", "laisser_croire", -10f, 100),
            new("Q13_HangedStash", "tout_remettre", 10f, 0),
            new("Q13_HangedStash", "lettre_seule", -5f, 150),
            new("Q13_HangedStash", "tout_garder", -10f, 150),
        };

        readonly List<Object> _created = new();

        [SetUp]
        public void SetUp() => QuestManager.Clear();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (Object o in _created) if (o != null) Object.Destroy(o);
            _created.Clear();
            yield return null;
            QuestManager.Clear();
            Time.timeScale = 1f;
        }

        [Test]
        public void EveryEnding_IsInTheTable()
        {
            var written = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:QuestData", new[] { QuestFolder }))
            {
                var quest = AssetDatabase.LoadAssetAtPath<QuestData>(AssetDatabase.GUIDToAssetPath(guid));
                if (quest.name == TestQuest) continue;
                Assert.IsNotEmpty(quest.endings, $"{quest.name} sans issue.");
                written.AddRange(quest.endings.Select(e => $"{quest.name}.{e.id}"));
            }
            CollectionAssert.AreEquivalent(written, Cases.Select(c => c.ToString()));
        }

        [UnityTest]
        public IEnumerator Ending_GivesExpectedMoralMoneyAndItems_Once([ValueSource(nameof(Cases))] Case expected)
        {
            var quest = Load<QuestData>($"Quests/{expected.quest}");
            var moral = new GameObject("Moral");
            _created.Add(moral);
            moral.AddComponent<MoralManager>().Initialize(Load<MoralConfig>("Morale/MoralConfig"));
            var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Player.prefab"));
            _created.Add(player);
            // Le prefab n'en porte pas toujours : les scènes les ajoutent.
            if (!player.TryGetComponent(out InventoryManager inventory)) inventory = player.AddComponent<InventoryManager>();
            inventory.Initialize(Load<InventoryConfig>("Items/InventoryConfig"));
            if (!player.TryGetComponent(out PlayerWallet wallet)) wallet = player.AddComponent<PlayerWallet>();
            yield return null;

            float startMoral = MoralManager.Instance.Score;
            int startMoney = wallet.Balance;
            Dictionary<ItemData, int> stock = expected.items.ToDictionary(r => Load<ItemData>($"Items/{r.item}"), r => r.amount);
            Dictionary<ItemData, int> before = stock.Keys.ToDictionary(i => i, i => inventory.Count(i));
            int stacks = inventory.Stacks.Count;

            Assert.IsTrue(QuestManager.TryStart(quest));
            foreach (QuestStep step in quest.steps)
            {
                Assert.IsFalse(QuestManager.TryComplete(quest, expected.ending), $"Issue offerte avant l'étape « {step.id} ».");
                Assert.IsTrue(QuestManager.TryAdvance(quest, step.id));
            }
            Assert.IsTrue(QuestManager.TryComplete(quest, expected.ending));
            AssertEffects();

            foreach (QuestEnding other in quest.endings)
                Assert.IsFalse(QuestManager.TryComplete(quest, other.id), "Une quête ne se termine qu'une fois.");
            Assert.IsFalse(QuestManager.TryStart(quest));
            AssertEffects();

            void AssertEffects()
            {
                Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(quest));
                Assert.AreEqual(startMoral + expected.moral, MoralManager.Instance.Score, 0.001f, "Morale.");
                Assert.AreEqual(startMoney + expected.money, wallet.Balance, "Argent.");
                foreach (KeyValuePair<ItemData, int> reward in stock)
                    Assert.AreEqual(before[reward.Key] + reward.Value, inventory.Count(reward.Key), reward.Key.name);
                if (stock.Count == 0) Assert.AreEqual(stacks, inventory.Stacks.Count, "Aucun objet attendu.");
            }
        }

        static T Load<T>(string file) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>($"{Data}{file}.asset");
            Assert.IsNotNull(asset, $"{file} introuvable.");
            return asset;
        }
    }
}
#endif
