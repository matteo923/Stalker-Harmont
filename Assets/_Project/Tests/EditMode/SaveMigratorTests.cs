using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Harmont.Quests;
using Harmont.Save;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Sauvegardes abîmées : chaque texte irrécupérable est refusé avec sa raison, jamais une autre exception ;
    /// le reste est lu et réparé ; les versions anciennes passent par les conversions, dans l'ordre.
    /// </summary>
    public sealed class SaveMigratorTests
    {
        const string Minimal = "{\"version\":1,\"scene\":\"Assets/A.unity\",\"position\":{\"x\":1,\"y\":2,\"z\":3},\"health\":50}";

        [TestCase("")]
        [TestCase("pas du json")]
        [TestCase("\0\0\0\0")]
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"version\":-3}")]
        public void Damaged_IsRefused(string json) => AssertRefused(SaveProblem.Damaged, json);

        [Test]
        public void Truncated_Anywhere_IsRefused()
        {
            string json = Valid().ToJson();
            for (int length = 0; length < json.Length; length++) AssertRefused(SaveProblem.Damaged, json.Substring(0, length));
        }

        [TestCase("scene")]
        [TestCase("position")]
        [TestCase("health")]
        public void MissingEssentialField_IsRefused_AndNamed(string field)
        {
            string json = Regex.Replace(Minimal, $",\"{field}\":({{[^}}]*}}|[^,}}]*)", "");
            Assert.AreNotEqual(Minimal, json);
            StringAssert.Contains(field, AssertRefused(SaveProblem.Incomplete, json).Message);
        }

        [Test]
        public void MissingOtherFields_AreEmpty()
        {
            SaveData data = SaveMigrator.Read(Minimal);
            Assert.AreEqual(50f, data.health);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), data.position);
            string expected = new SaveData { scene = "Assets/A.unity", position = data.position, health = 50f }.ToJson();
            Assert.AreEqual(expected, data.ToJson());
        }

        [Test]
        public void OtherVersions_AreRefused_WithTheirReason()
        {
            AssertRefused(SaveProblem.TooOld, Minimal.Replace("\"version\":1", "\"version\":0"));
            AssertRefused(SaveProblem.TooRecent, Minimal.Replace("\"version\":1", "\"version\":999"));
        }

        [Test]
        public void OldVersion_GoesThroughEachStep_InOrder()
        {
            var steps = new Dictionary<int, SaveMigrator.Step>
            {
                [2] = (data, _) => data.money *= 2,
                [1] = (data, json) => data.money = JsonUtility.FromJson<Renamed>(json).roubles + 1,
            };
            string old = Minimal.Replace("\"health\"", "\"roubles\":10,\"health\"");
            SaveData read = SaveMigrator.Read(old, 3, steps);
            Assert.AreEqual(3, read.version);
            Assert.AreEqual(22, read.money);

            steps.Remove(2);
            Assert.AreEqual(SaveProblem.TooOld, Assert.Throws<SaveFormatException>(() => SaveMigrator.Read(old, 3, steps)).Problem);
        }

        /// <summary>Contenus lisibles mais faux, qui feraient échouer un système à la relecture.</summary>
        [Test]
        public void WrongContent_IsRepaired()
        {
            SaveData data = Valid();
            data.playTime = 1e300;
            data.rotation = default;
            data.quests = new[]
            {
                new SavedQuest { id = "a", status = QuestStatus.Active, step = 1 },
                new SavedQuest { id = "a", status = QuestStatus.Failed },
                new SavedQuest { id = "b", status = (QuestStatus)42 },
                new SavedQuest { id = "c", status = QuestStatus.Active, step = -1 },
            };
            data.world = new[]
            {
                new SavedScene
                {
                    path = "Assets/A.unity",
                    corpses = new[] { new SavedCorpse { id = "PNJ", boneRotations = new Quaternion[1] } },
                    doors = new[] { new SavedDoor { open = true } },
                },
                new SavedScene(),
            };
            SaveData read = SaveMigrator.Read(data.ToJson());

            Assert.AreEqual(0d, read.playTime);
            Assert.AreEqual(1f, read.rotation.w);
            Assert.AreEqual(1, read.quests.Length);
            Assert.AreEqual(QuestStatus.Active, read.quests[0].status);
            Assert.AreEqual(1, read.world.Length);
            Assert.AreEqual(0, read.world[0].doors.Length);
            Assert.AreEqual(1f, read.world[0].corpses[0].boneRotations[0].w);
        }

        [Test]
        public void MissingNestedLists_AreEmpty()
        {
            string json = Minimal.Substring(0, Minimal.Length - 1) + ",\"moral\":{},\"world\":[{\"path\":\"Assets/A.unity\","
                + "\"containers\":[{\"id\":\"c\"}],\"corpses\":[{\"id\":\"p\"}],\"artifacts\":[{\"id\":\"s\"}],\"shops\":[{\"id\":\"b\"}]}]}";
            SaveData data = SaveMigrator.Read(json);
            Assert.IsNotNull(data.moral.history);
            SavedScene scene = data.world[0];
            Assert.IsNotNull(scene.seen);
            Assert.IsNotNull(scene.containers[0].stacks);
            Assert.IsNotNull(scene.corpses[0].bonePositions);
            Assert.IsNotNull(scene.corpses[0].boneRotations);
            Assert.AreEqual(1f, scene.corpses[0].rotation.w);
            Assert.IsNotNull(scene.artifacts[0].taken);
            Assert.IsNotNull(scene.shops[0].stock);
        }

        static SaveFormatException AssertRefused(SaveProblem expected, string json)
        {
            var refused = Assert.Throws<SaveFormatException>(() => SaveMigrator.Read(json), json);
            Assert.AreEqual(expected, refused.Problem, json);
            return refused;
        }

        static SaveData Valid() => new()
        {
            scene = "Assets/A.unity",
            health = 50f,
            inventory = new[] { new SavedStack { item = "bandage", amount = 2 } },
            flags = new[] { "vu" },
        };

        [Serializable]
        sealed class Renamed
        {
            public int roubles;
        }
    }
}
