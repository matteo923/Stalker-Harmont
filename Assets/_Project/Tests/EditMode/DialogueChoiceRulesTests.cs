using System.Collections.Generic;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>Conditions et effets des choix de dialogue, sans fenêtre.</summary>
    public class DialogueChoiceRulesTests
    {
        readonly List<Object> created = new();
        InventoryManager inventory;
        MoralManager moral;
        ItemData can, medkit;

        [SetUp]
        public void SetUp()
        {
            DialogueFlags.Clear();
            var config = Create<InventoryConfig>();
            config.slotCount = 2;
            var go = new GameObject("DialogueRulesTest");
            created.Add(go);
            inventory = go.AddComponent<InventoryManager>();
            inventory.Initialize(config);
            moral = go.AddComponent<MoralManager>();
            moral.Initialize(Create<MoralConfig>()); // départ 60 : Medium
            can = MakeItem("can");
            medkit = MakeItem("medkit");
        }

        [TearDown]
        public void TearDown()
        {
            DialogueFlags.Clear();
            foreach (var o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        T Create<T>() where T : ScriptableObject
        {
            var o = ScriptableObject.CreateInstance<T>();
            created.Add(o);
            return o;
        }

        ItemData MakeItem(string id)
        {
            var item = Create<ItemData>();
            item.name = "Item_" + id;
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("weightKg").floatValue = 0.1f;
            so.FindProperty("size").intValue = 1;
            so.FindProperty("maxStack").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        static DialogueEffect Give(ItemData item, int amount = 1) =>
            new DialogueEffect { type = DialogueEffectType.GiveItem, item = item, amount = amount };

        static DialogueEffect Take(ItemData item, int amount = 1) =>
            new DialogueEffect { type = DialogueEffectType.RemoveItem, item = item, amount = amount };

        [Test]
        public void MoralCondition_FollowsState()
        {
            var condition = new DialogueCondition { type = DialogueConditionType.MoralState, moralState = MoralState.High };
            Assert.IsFalse(condition.IsMet(moral, inventory));
            moral.ModifyMoral(30f, "test");
            Assert.IsTrue(condition.IsMet(moral, inventory));
            Assert.IsFalse(condition.IsMet(null, inventory));
        }

        [Test]
        public void ItemCondition_NeedsTheAmount()
        {
            var condition = new DialogueCondition { type = DialogueConditionType.HasItem, item = can, amount = 2 };
            inventory.TryAdd(can);
            Assert.IsFalse(condition.IsMet(moral, inventory));
            inventory.TryAdd(can);
            Assert.IsTrue(condition.IsMet(moral, inventory));
        }

        [Test]
        public void FlagCondition_AndNegation()
        {
            var condition = new DialogueCondition { type = DialogueConditionType.Flag, flag = "aide" };
            var negated = new DialogueCondition { type = DialogueConditionType.Flag, flag = "aide", negate = true };
            Assert.IsFalse(condition.IsMet(moral, inventory));
            Assert.IsTrue(negated.IsMet(moral, inventory));
            DialogueFlags.Set("aide");
            Assert.IsTrue(condition.IsMet(moral, inventory));
            Assert.IsFalse(negated.IsMet(moral, inventory));
        }

        [Test]
        public void Effects_AllApplied()
        {
            inventory.TryAdd(can, 2); // plein : la conserve retirée libère la place de la trousse
            var effects = new[]
            {
                Give(medkit), Take(can),
                new DialogueEffect { type = DialogueEffectType.Moral, moralDelta = 5f, moralReason = "Troc" },
                new DialogueEffect { type = DialogueEffectType.SetFlag, flag = "troc" },
            };

            Assert.IsTrue(DialogueEffect.TryApplyAll(effects, moral, inventory));

            Assert.AreEqual(1, inventory.Count(can));
            Assert.AreEqual(1, inventory.Count(medkit));
            Assert.AreEqual(65f, moral.Score);
            Assert.AreEqual("Troc", moral.History[0].reason);
            Assert.IsTrue(DialogueFlags.IsSet("troc"));
        }

        [Test]
        public void Effects_NoneApplied_WhenGiftDoesNotFit()
        {
            inventory.TryAdd(can, 2);
            var effects = new[] { Take(can), Give(medkit, 2), new DialogueEffect { type = DialogueEffectType.SetFlag, flag = "troc" } };

            Assert.IsFalse(DialogueEffect.TryApplyAll(effects, moral, inventory));

            Assert.AreEqual(2, inventory.Count(can));
            Assert.AreEqual(0, inventory.Count(medkit));
            Assert.IsFalse(DialogueFlags.IsSet("troc"));
        }

        [Test]
        public void CanPay_AddsUpRemovalsOfTheSameItem()
        {
            inventory.TryAdd(can);
            Assert.IsTrue(DialogueEffect.CanPay(new[] { Take(can) }, inventory));
            Assert.IsFalse(DialogueEffect.CanPay(new[] { Take(can), Take(can) }, inventory));
        }

        [Test]
        public void IncompleteConditionOrEffect_IsReported()
        {
            var dialogue = Create<DialogueData>();
            dialogue.lines = new[]
            {
                new DialogueLine
                {
                    id = "accueil",
                    choices = new[]
                    {
                        new DialogueChoice
                        {
                            text = "Tiens.",
                            conditions = new[] { new DialogueCondition { type = DialogueConditionType.Flag } },
                            effects = new[] { Take(null) },
                        },
                    },
                },
            };

            var problems = dialogue.FindBrokenLinks();

            Assert.AreEqual(2, problems.Count);
            StringAssert.Contains("condition sans drapeau", problems[0]);
            StringAssert.Contains("effet sans objet", problems[1]);
        }
    }
}
