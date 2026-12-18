using System.Collections.Generic;
using System.Text.RegularExpressions;
using Harmont.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    public class ItemDatabaseTests
    {
        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        ItemData MakeItem(string id, ItemCategory category = ItemCategory.Divers, int size = 1, int maxStack = 1)
        {
            var item = ScriptableObject.CreateInstance<ItemData>();
            item.name = "Item_" + id;
            created.Add(item);
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("size").intValue = size;
            so.FindProperty("maxStack").intValue = maxStack;
            so.ApplyModifiedPropertiesWithoutUndo();
            return item;
        }

        ItemDatabase MakeDatabase(params ItemData[] items)
        {
            var db = ScriptableObject.CreateInstance<ItemDatabase>();
            db.name = "ItemDatabase_Test";
            created.Add(db);
            var so = new SerializedObject(db);
            var list = so.FindProperty("items");
            list.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return db;
        }

        [Test]
        public void Get_FindsItemById()
        {
            var bandage = MakeItem("bandage", ItemCategory.Soin, 1, 5);
            var ammo = MakeItem("ammo_9x18", ItemCategory.Munition, 1, 30);
            var db = MakeDatabase(bandage, ammo);

            Assert.AreSame(ammo, db.Get("ammo_9x18"));
            Assert.AreSame(bandage, db.Get("bandage"));
            Assert.IsTrue(db.TryGet("bandage", out var found));
            Assert.AreEqual(ItemCategory.Soin, found.Category);
            Assert.AreEqual(5, found.MaxStack);
        }

        [Test]
        public void Get_UnknownOrEmptyId_ReturnsNull()
        {
            var db = MakeDatabase(MakeItem("bandage"));
            Assert.IsNull(db.Get("medkit"));
            Assert.IsNull(db.Get(""));
            Assert.IsNull(db.Get(null));
            Assert.IsFalse(db.Contains("medkit"));
        }

        [Test]
        public void DuplicateIds_AreReported_AndFirstIsKept()
        {
            var first = MakeItem("artefact_medusa", ItemCategory.Artefact);
            var second = MakeItem("artefact_medusa", ItemCategory.Artefact);
            var db = MakeDatabase(first, second, MakeItem("bandage"));

            CollectionAssert.AreEqual(new[] { "artefact_medusa" }, db.FindDuplicateIds());
            LogAssert.Expect(LogType.Warning, new Regex("id en double 'artefact_medusa'"));
            Assert.AreSame(first, db.Get("artefact_medusa"));
        }
    }
}
