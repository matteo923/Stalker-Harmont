using System;
using System.Collections.Generic;
using System.Linq;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.UI;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Harmont.Tests
{
    /// <summary>Format de sauvegarde : un aller-retour JSON rend le même contenu, et les systèmes le même état.</summary>
    public sealed class SaveDataTests
    {
        readonly List<Object> _created = new();
        Assets _assets;

        [SetUp]
        public void SetUp()
        {
            ClearStatics();
            _assets = new Assets();
        }

        [TearDown]
        public void TearDown()
        {
            ClearStatics();
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        static void ClearStatics()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            VisitedCells.Clear();
            MapMarker.Clear();
            WorldClock.Clear();
        }

        [Test]
        public void Json_RoundTrip_IsIdentical_EveryFieldFilled()
        {
            SaveData data = Full();
            string json = data.ToJson();
            SaveData read = SaveData.FromJson(json);
            Assert.AreEqual(json, read.ToJson());

            // Le texte seul ne verrait pas un champ que JsonUtility n'écrit pas.
            Assert.AreEqual(data.scene, read.scene);
            Assert.AreEqual(data.savedAt, read.savedAt);
            Assert.AreEqual(data.playTime, read.playTime, 1e-6);
            Assert.AreEqual(data.position.x, read.position.x, 0f);
            Assert.AreEqual(data.rotation.w, read.rotation.w, 0f);
            Assert.IsTrue(read.openWorld);
            Assert.AreEqual(data.cell, read.cell);
            Assert.AreEqual(data.health, read.health, 0f);
            Assert.AreEqual(int.MaxValue, read.money);
            CollectionAssert.AreEqual(data.inventory, read.inventory);
            CollectionAssert.AreEqual(data.charges, read.charges);
            CollectionAssert.AreEqual(data.quests, read.quests);
            CollectionAssert.AreEqual(data.flags, read.flags);
            CollectionAssert.AreEqual(data.visited, read.visited);
            Assert.IsTrue(read.hasMapMarker);
            Assert.AreEqual(data.mapMarker, read.mapMarker);
            Assert.AreEqual(data.worldHour, read.worldHour, 0d);
            CollectionAssert.AreEqual(data.moral.history, read.moral.history);
            SavedScene expected = data.world[0], actual = read.world[0];
            CollectionAssert.AreEqual(expected.seen, actual.seen);
            CollectionAssert.AreEqual(expected.taken, actual.taken);
            CollectionAssert.AreEqual(expected.containers[0].stacks, actual.containers[0].stacks);
            CollectionAssert.AreEqual(expected.doors, actual.doors);
            CollectionAssert.AreEqual(expected.corpses[0].bonePositions, actual.corpses[0].bonePositions);
            CollectionAssert.AreEqual(expected.corpses[0].boneRotations, actual.corpses[0].boneRotations);
            Assert.AreEqual(Faction.Neutral, actual.corpses[0].faction);
            Assert.IsTrue(actual.corpses[0].hasWeapon);
            CollectionAssert.AreEqual(expected.artifacts[0].taken, actual.artifacts[0].taken);
            CollectionAssert.AreEqual(expected.shops[0].stock, actual.shops[0].stock);
            CollectionAssert.AreEqual(expected.resolved, actual.resolved);
        }

        [Test]
        public void Json_RoundTrip_IsIdentical_Empty()
        {
            string json = new SaveData { scene = "Assets/A.unity" }.ToJson();
            Assert.AreEqual(json, SaveData.FromJson(json).ToJson());
        }

        [TestCase("")]
        [TestCase("pas du json")]
        [TestCase("{}")]
        [TestCase("{\"version\":999}")]
        public void FromJson_RefusesUnreadableOrUnknownVersion(string json) =>
            Assert.Throws<SaveFormatException>(() => SaveData.FromJson(json));

        [Test]
        public void Systems_RoundTrip_IntoFreshOnes_IsIdentical()
        {
            ItemData bandage = Item<ItemData>("bandage", 5);
            ArtifactData artifact = Item<ArtifactData>("art_test", 1);
            QuestData active = Quest("a"), done = Quest("b");
            var note = Create<NoteData>("Note_Test");
            _assets.notes.Add(note);

            GameObject player = Player();
            player.transform.SetPositionAndRotation(new Vector3(1.1f, 2.2f, -3.3f), Quaternion.Euler(0f, 33f, 0f));
            player.GetComponent<PlayerHealth>().Restore(37.7f);
            player.GetComponent<PlayerWallet>().Restore(1234);
            player.GetComponent<BoltPouch>().Restore(7);
            var inventory = player.GetComponent<InventoryManager>();
            Assert.IsTrue(inventory.TryAdd(bandage, 3) && inventory.TryAdd(artifact) && inventory.TryMove(0, 6));
            Assert.IsTrue(player.GetComponent<ArtifactEquip>().Equip(artifact));
            player.GetComponent<ArtifactRepulsor>().RestoreCharges(new Dictionary<ArtifactData, int> { [artifact] = 2 });
            MoralManager moral = Moral();
            moral.ModifyMoral(-12.3f, "vol \"à l'étalage\"");
            Assert.IsTrue(QuestManager.TryStart(active) && QuestManager.TryAdvance(active, "un"));
            Assert.IsTrue(QuestManager.TryStart(done) && QuestManager.TryAdvance(done, "un") && QuestManager.TryAdvance(done, "deux"));
            DialogueFlags.Set("vu_receleur");
            DialogueFlags.Set("autre");
            NoteArchive.Add(note);
            Assert.IsTrue(VisitedCells.Add(new Vector2Int(31, 0)) && VisitedCells.Add(new Vector2Int(3, 2)));
            Assert.IsFalse(VisitedCells.Add(new Vector2Int(3, 2)) || VisitedCells.Add(new Vector2Int(32, 0)));
            MapMarker.PlayerPosition = new Vector3(1500f, 0f, 900f);
            MapMarker.PlayerPosition = new Vector3(-1f, 0f, 900f); // hors du monde : refusé
            var clock = new GameObject("SaveTestClock").AddComponent<WorldClock>();
            _created.Add(clock.gameObject);
            clock.Config = Create<WorldClockConfig>("Clock");
            clock.Advance(4.7d);
            double hour = clock.Hour;
            string json = SaveAll(player, moral);

            Object.DestroyImmediate(player);
            Object.DestroyImmediate(moral.gameObject);
            ClearStatics();
            player = Player();
            moral = Moral();
            Assert.AreNotEqual(json, SaveAll(player, moral));
            LoadAll(SaveData.FromJson(json), player, moral);

            Assert.AreEqual(json, SaveAll(player, moral));
            inventory = player.GetComponent<InventoryManager>();
            Assert.AreEqual(3, inventory.GetStackAt(6).Amount);
            Assert.AreSame(artifact, player.GetComponent<ArtifactEquip>().Worn);
            Assert.AreEqual(37.7f, player.GetComponent<PlayerHealth>().Current, 0f);
            Assert.AreEqual(1.1f, player.transform.position.x, 0f);
            Assert.AreSame(active.steps[1], QuestManager.GetCurrentStep(active));
            Assert.AreEqual(QuestStatus.Completed, QuestManager.GetStatus(done));
            Assert.IsTrue(DialogueFlags.IsSet("vu_receleur"));
            CollectionAssert.AreEqual(new[] { note }, NoteArchive.Notes);
            CollectionAssert.AreEqual(new[] { new Vector2Int(31, 0), new Vector2Int(3, 2) }, VisitedCells.CaptureSnapshot());
            Assert.AreEqual(new Vector3(1500f, 0f, 900f), MapMarker.PlayerPosition);
            Assert.AreEqual(1, moral.History.Count);
            Assert.AreEqual(19.7d, hour, 1e-9);
            Assert.AreEqual(hour, clock.Hour, 0d);
        }

        [Test]
        public void Load_UnknownAssets_AreSkippedWithWarning()
        {
            GameObject player = Player();
            ItemData bandage = Item<ItemData>("bandage", 5);
            var data = new SaveData
            {
                inventory = new[] { new SavedStack { item = "disparu", amount = 1 }, new SavedStack { item = "bandage", slot = 1, amount = 2 } },
                quests = new[] { new SavedQuest { id = "disparue", status = QuestStatus.Active } },
            };
            LogAssert.Expect(LogType.Warning, "[Save] Objet « disparu » inconnu : ignoré.");
            LogAssert.Expect(LogType.Warning, "[Save] Quête « disparue » inconnue : ignorée.");
            LoadAll(data, player, Moral());
            Assert.AreEqual(2, player.GetComponent<InventoryManager>().Count(bandage));
            Assert.AreEqual(1, player.GetComponent<InventoryManager>().Stacks.Count);
        }

        static IEnumerable<ISaveable> Systems(GameObject player, MoralManager moral) => player.GetComponents<ISaveable>()
            .Concat(new[] { moral, QuestManager.Saveable, DialogueFlags.Saveable, NoteArchive.Saveable, VisitedCells.Saveable, MapMarker.Saveable, WorldClock.Saveable });

        static string SaveAll(GameObject player, MoralManager moral)
        {
            var data = new SaveData { scene = "Assets/A.unity" }; // relevée par le WorldState, absent ici
            foreach (ISaveable system in Systems(player, moral)) system.SaveTo(data);
            return data.ToJson();
        }

        void LoadAll(SaveData data, GameObject player, MoralManager moral)
        {
            foreach (ISaveable system in Systems(player, moral).OrderBy(s => s.LoadOrder)) system.LoadFrom(data, _assets);
        }

        // ArtifactEquip avant l'inventaire : seul LoadOrder les remet dans l'ordre.
        GameObject Player()
        {
            var player = new GameObject("SaveTestPlayer", typeof(ArtifactEquip), typeof(ArtifactRepulsor), typeof(PlayerHealth),
                typeof(CharacterController), typeof(PlayerMotor), typeof(BoltPouch), typeof(PlayerWallet), typeof(InventoryManager));
            _created.Add(player);
            player.GetComponent<InventoryManager>().Initialize(Create<InventoryConfig>("Inventory"));
            return player;
        }

        MoralManager Moral()
        {
            var go = new GameObject("SaveTestMoral");
            _created.Add(go);
            var moral = go.AddComponent<MoralManager>();
            moral.Initialize(Create<MoralConfig>("Moral"));
            return moral;
        }

        QuestData Quest(string id)
        {
            var quest = Create<QuestData>("Quest_" + id);
            quest.id = id;
            quest.steps = new[]
            {
                new QuestStep { id = "un", type = QuestStepType.Reach, targetId = "cave" },
                new QuestStep { id = "deux", type = QuestStepType.Reach, targetId = "toit" },
            };
            _assets.quests.Add(quest);
            return quest;
        }

        T Item<T>(string id, int maxStack) where T : ItemData
        {
            var item = Create<T>(id);
            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("maxStack").intValue = maxStack;
            so.ApplyModifiedPropertiesWithoutUndo();
            _assets.items.Add(item);
            return item;
        }

        T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            _created.Add(asset);
            return asset;
        }

        static SaveData Full() => new()
        {
            scene = "Assets/Scène \"é\".unity",
            savedAt = "2026-12-25T14:32:00.0000000Z",
            playTime = 360000.123,
            position = new Vector3(0.1f, -1f / 3f, 12345.678f),
            rotation = Quaternion.Euler(12.3f, 45.6f, 78.9f),
            openWorld = true,
            cell = new Vector2Int(3, 31),
            health = 0.1f + 0.2f,
            money = int.MaxValue,
            inventory = new[] { new SavedStack { item = "bandage", slot = 3, amount = 2 } },
            bolts = 12,
            worn = "art_braise",
            charges = new[] { new SavedCharges { artifact = "art_braise", used = 1 } },
            quests = new[] { new SavedQuest { id = "q", status = QuestStatus.Failed, step = 2 } },
            notes = new[] { "Note_A", "Note_B" },
            flags = new[] { "b", "a" },
            visited = new[] { new Vector2Int(0, 0), new Vector2Int(3, 31) },
            mapMarker = new Vector3(1f / 3f, 0f, 7999.9f),
            hasMapMarker = true,
            worldHour = 68d / 3d,
            moral = new SavedMoral { score = 1e-7f, history = new[] { new SavedMoralChange { reason = "ligne\nsuivante", delta = -5.55f } } },
            world = new[]
            {
                new SavedScene
                {
                    path = "Assets/A.unity",
                    seen = new[] { "Caisse/1", "Porte" },
                    taken = new[] { "Objet" },
                    containers = new[]
                    {
                        new SavedContainer { id = "Caisse/1", stacks = new[] { new SavedStack { item = "scrap", amount = 4 } } },
                        new SavedContainer { id = "Vide", stacks = Array.Empty<SavedStack>() },
                    },
                    doors = new[] { new SavedDoor { id = "Porte", open = true, locked = true, angle = -95.5f } },
                    corpses = new[]
                    {
                        new SavedCorpse
                        {
                            id = "PNJ", position = Vector3.one / 7f, rotation = Quaternion.Euler(1f, 2f, 3f), faction = Faction.Neutral,
                            penalized = true, bonePositions = new[] { Vector3.up / 3f }, boneRotations = new[] { Quaternion.Euler(4f, 5f, 6f) },
                            settled = true, hasWeapon = true, weaponPosition = Vector3.right / 9f, weaponRotation = Quaternion.Euler(7f, 8f, 9f),
                        },
                    },
                    artifacts = new[] { new SavedArtifacts { id = "Spawner", seed = int.MinValue, taken = new[] { true, false } } },
                    shops = new[] { new SavedShop { id = "Boutique", stock = new[] { 3, 0 } } },
                    resolved = new[] { "Anomalie" },
                },
            },
        };

        sealed class Assets : ISaveAssets
        {
            public readonly List<ItemData> items = new();
            public readonly List<QuestData> quests = new();
            public readonly List<NoteData> notes = new();

            public ItemData FindItem(string id) => items.Find(i => i.Id == id);
            public QuestData FindQuest(string id) => quests.Find(q => q.id == id);
            public NoteData FindNote(string assetName) => notes.Find(n => n.name == assetName);
        }
    }
}
