using System.Collections.Generic;
using System.Linq;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>Tables de butin : tirage reproductible, chances et quantités respectées, tables du projet valides.</summary>
    public sealed class LootTableTests
    {
        const string LootFolder = "Assets/_Project/ScriptableObjects/Items/Loot/";
        const int Rolls = 2000;

        readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        static LootTable Load(string file)
        {
            var table = AssetDatabase.LoadAssetAtPath<LootTable>(LootFolder + file + ".asset");
            Assert.IsNotNull(table, $"{file} absente : relancer Tools/Harmont/Build Loot Tables.");
            return table;
        }

        LootTable MakeTable(params (float chance, int min, int max)[] lines)
        {
            var table = ScriptableObject.CreateInstance<LootTable>();
            _created.Add(table);
            var so = new SerializedObject(table);
            SerializedProperty entries = so.FindProperty("entries");
            entries.arraySize = lines.Length;
            for (int i = 0; i < lines.Length; i++)
            {
                var item = ScriptableObject.CreateInstance<ItemData>();
                item.name = "Item_" + i;
                _created.Add(item);
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("item").objectReferenceValue = item;
                entry.FindPropertyRelative("chance").floatValue = lines[i].chance;
                entry.FindPropertyRelative("minAmount").intValue = lines[i].min;
                entry.FindPropertyRelative("maxAmount").intValue = lines[i].max;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return table;
        }

        static string Describe(IEnumerable<LootEntry> loot) => string.Join(", ", loot.Select(l => $"{l.item.name} x{l.amount}"));

        [TestCase("LootTable_Vautour")]
        [TestCase("LootTable_Civil")]
        [TestCase("LootTable_Caisse")]
        public void ProjectTable_SameSeed_GivesSameLoot(string file)
        {
            LootTable table = Load(file);
            Assert.AreEqual(Describe(table.Roll(table.Seed)), Describe(table.Roll()));
            for (int seed = 0; seed < 50; seed++)
                Assert.AreEqual(Describe(table.Roll(seed)), Describe(table.Roll(seed)), $"graine {seed}");

            int distinct = Enumerable.Range(0, 50).Select(seed => Describe(table.Roll(seed))).Distinct().Count();
            Assert.Greater(distinct, 1, "Le butin doit varier avec la graine.");
        }

        [TestCase("LootTable_Vautour")]
        [TestCase("LootTable_Civil")]
        [TestCase("LootTable_Caisse")]
        public void ProjectTable_FollowsChancesAndAmounts(string file)
        {
            LootTable table = Load(file);
            Assert.IsNotEmpty(table.Entries);
            Assert.IsTrue(table.Entries.All(e => e.item != null), "Ligne sans objet.");

            List<LootEntry> loot = Enumerable.Range(0, Rolls).SelectMany(seed => table.Roll(seed)).ToList();
            foreach (LootTableEntry entry in table.Entries)
            {
                List<int> amounts = loot.Where(l => l.item == entry.item).Select(l => l.amount).ToList();
                Assert.AreEqual(entry.chance, amounts.Count / (float)Rolls, 0.05f, entry.item.name);
                Assert.AreEqual(entry.minAmount, amounts.Min(), entry.item.name);
                Assert.AreEqual(entry.maxAmount, amounts.Max(), entry.item.name);
            }
        }

        [Test]
        public void Chance_ZeroNeverDrops_OneAlwaysDrops()
        {
            LootTable table = MakeTable((0f, 1, 1), (1f, 3, 3));
            for (int seed = 0; seed < 200; seed++)
                Assert.AreEqual("Item_1 x3", Describe(table.Roll(seed)));
        }

        [Test]
        public void ChangingOneChance_KeepsOtherLines()
        {
            LootTable without = MakeTable((0f, 1, 9), (0.5f, 1, 100));
            LootTable with = MakeTable((1f, 1, 9), (0.5f, 1, 100));
            for (int seed = 0; seed < 50; seed++)
                Assert.AreEqual(Describe(without.Roll(seed)), Describe(with.Roll(seed).Where(l => l.item.name == "Item_1")));
        }
    }
}
