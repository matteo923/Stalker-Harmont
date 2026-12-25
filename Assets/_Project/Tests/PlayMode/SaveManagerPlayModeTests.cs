using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Harmont.AI;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// <see cref="SaveManager"/> sur le vrai joueur : charger rend la scène et l'état, depuis une autre scène, en pause
    /// ou mort ; emplacements indépendants ; fichier abîmé ou écriture interrompue sans dégât.
    /// </summary>
    public sealed class SaveManagerPlayModeTests
    {
        const string SceneAPath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string SceneBPath = "Assets/_Project/Scenes/SceneExit_B.unity";
        const float Timeout = 15f;

        string _folder;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearStatics();
            _folder = Path.Combine(Application.temporaryCachePath, "SaveManagerTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            yield return Open(SceneAPath);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            while (SceneTransitionManager.IsTransitioning) yield return null;
            PersistentRoot.Clear();
            ClearStatics();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("SaveManagerTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [UnityTest]
        public IEnumerator Load_FromAnotherScene_RestoresSceneAndState()
        {
            PlayerHealth player = Player;
            var inventory = player.GetComponent<InventoryManager>();
            Assert.AreEqual(PickupResult.PickedUp, Items()[0].TryPickup(inventory));
            Object.FindAnyObjectByType<Door>().Interact(player.gameObject);
            Npc().TakeDamage(new DamageInfo(1000f, DamageType.Physical));
            player.Restore(37f);
            player.GetComponent<PlayerWallet>().Restore(1234);
            player.GetComponent<BoltPouch>().Restore(7);
            MoralManager.Instance.ModifyMoral(-5f, "test");
            DialogueFlags.Set("vu");
            yield return new WaitForSeconds(1f);
            Move(player, new Vector3(1.5f, player.transform.position.y, -1f), 77f);

            Assert.IsFalse(Manager().HasSave(1));
            Assert.IsTrue(Manager().Save(1));
            Assert.IsTrue(Manager().HasSave(1));
            Assert.IsFalse(Manager().HasSave(0) || Manager().HasSave(2), "Un autre emplacement a été écrit.");
            Assert.IsTrue(Manager().TryRead(1, out SaveData saved));
            int units = inventory.Stacks.Sum(s => s.Amount);
            float moral = MoralManager.Instance.Score;
            Vector3 position = player.transform.position;

            // La partie continue ailleurs, et tout change.
            yield return Travel(SceneBPath);
            player.Restore(100f);
            inventory.RestoreSnapshot(null);
            player.GetComponent<PlayerWallet>().Restore(0);
            MoralManager.Instance.ModifyMoral(-20f, "après");
            DialogueFlags.Set("après");

            Assert.IsTrue(Manager().Load(1));
            Assert.IsFalse(Manager().Save(1) || Manager().Load(1), "Accepté pendant le chargement.");
            yield return WaitForLoad();

            Assert.AreEqual(SceneAPath, SceneManager.GetActiveScene().path);
            Assert.AreEqual(1, Object.FindObjectsByType<PlayerHealth>(FindObjectsInactive.Include).Length);
            Assert.AreEqual(1, Object.FindObjectsByType<MoralManager>(FindObjectsInactive.Include).Length);
            Assert.AreEqual(1, Object.FindObjectsByType<GameStateController>(FindObjectsInactive.Include).Length);
            player = Player;
            Assert.AreEqual(37f, player.Current, 1e-4f);
            Assert.AreEqual(1234, player.GetComponent<PlayerWallet>().Balance);
            Assert.AreEqual(7, player.GetComponent<BoltPouch>().Count);
            Assert.AreEqual(units, player.GetComponent<InventoryManager>().Stacks.Sum(s => s.Amount));
            Assert.AreEqual(moral, MoralManager.Instance.Score, 1e-4f);
            CollectionAssert.AreEqual(new[] { "vu" }, DialogueFlags.CaptureSnapshot());
            Assert.Less(Vector3.Distance(position, player.transform.position), 0.1f, "Position.");
            Assert.Less(Quaternion.Angle(saved.rotation, player.transform.rotation), 1f, "Orientation.");
            Assert.AreEqual(1, Items().Length, "Objet ramassé réapparu.");
            Assert.IsTrue(Object.FindAnyObjectByType<Door>().IsOpen, "Porte refermée.");
            Assert.IsTrue(Npc().IsDead, "PNJ ressuscité.");
            Assert.AreEqual(37f, Object.FindAnyObjectByType<CheckpointSystem>().SavedHealth, 1e-4f, "Point de contrôle.");
            Assert.IsTrue(InputSystem.actions.FindActionMap("Player").enabled, "Contrôles non rendus.");
        }

        /// <summary>Même scène : ce qui a été fait depuis la sauvegarde est annulé.</summary>
        [UnityTest]
        public IEnumerator Load_SameScene_WhilePaused_UndoesWhatFollowed()
        {
            Assert.IsTrue(Manager().Save(0));
            Items()[0].TryPickup(Player.GetComponent<InventoryManager>());
            Npc().TakeDamage(new DamageInfo(1000f, DamageType.Physical));
            yield return null;
            Object.FindAnyObjectByType<GameStateController>().SetState(GameState.Paused);

            Assert.IsTrue(Manager().Load(0));
            yield return WaitForLoad();
            Assert.AreEqual(2, Items().Length);
            Assert.IsFalse(Npc().IsDead);
            Assert.AreEqual(0, Player.GetComponent<InventoryManager>().Stacks.Count);
            Assert.AreEqual(GameState.Playing, Object.FindAnyObjectByType<GameStateController>().Current);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator Dead_CannotSave_ButCanLoad()
        {
            Assert.IsTrue(Manager().Save(2));
            string before = File.ReadAllText(PathOf(2));
            Player.TakeDamage(new DamageInfo(10000f, DamageType.Physical));
            yield return null;
            Assert.IsFalse(Manager().Save(2));
            Assert.AreEqual(before, File.ReadAllText(PathOf(2)));

            Assert.IsTrue(Manager().Load(2));
            yield return WaitForLoad();
            Assert.IsFalse(Player.IsDead);
            Assert.AreEqual(GameState.Playing, Object.FindAnyObjectByType<GameStateController>().Current);
        }

        [UnityTest]
        public IEnumerator Files_BrokenOrLocked_ChangeNothing()
        {
            Assert.IsFalse(Manager().Load(0), "Emplacement vide chargé.");
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Manager().Save(SaveManager.SlotCount));

            // Reste d'une écriture interrompue : ignoré, puis remplacé.
            Directory.CreateDirectory(_folder);
            File.WriteAllText(PathOf(0) + ".tmp", new string('x', 1000000));
            Assert.IsFalse(Manager().HasSave(0));
            Assert.IsTrue(Manager().Save(0));
            Assert.IsTrue(Manager().Save(0), "Remplacement refusé.");
            Assert.IsFalse(File.Exists(PathOf(0) + ".tmp"), "Fichier temporaire laissé.");
            string saved = File.ReadAllText(PathOf(0));

            // Temporaire impossible à écrire : l'ancienne sauvegarde reste.
            Player.GetComponent<PlayerWallet>().Add(500);
            Directory.CreateDirectory(PathOf(0) + ".tmp");
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Save\] Écriture de "));
            Assert.IsFalse(Manager().Save(0));
            Assert.AreEqual(saved, File.ReadAllText(PathOf(0)));

            File.WriteAllText(PathOf(1), saved.Substring(0, saved.Length / 2));
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Save\] Lecture de "));
            PlayerHealth player = Player;
            Assert.IsFalse(Manager().Load(1), "Fichier tronqué chargé.");
            Assert.IsFalse(SceneTransitionManager.IsTransitioning);
            yield return null;
            Assert.AreSame(player, Player);
        }

        /// <summary>Champs secondaires absents, pose de cadavre comprise : la partie se charge quand même.</summary>
        [UnityTest]
        public IEnumerator Load_WithoutSecondaryFields_StillWorks()
        {
            Npc().TakeDamage(new DamageInfo(1000f, DamageType.Physical));
            Player.GetComponent<PlayerWallet>().Restore(50);
            yield return null;
            Assert.IsTrue(Manager().Save(0));
            string json = File.ReadAllText(PathOf(0));
            string poor = json;
            foreach (string field in new[] { "inventory", "quests", "notes", "flags", "seen", "bonePositions", "boneRotations" })
            {
                string before = poor;
                poor = Regex.Replace(poor, $"\"{field}\":\\[[^\\]]*\\],", "");
                Assert.AreNotEqual(before, poor, field);
            }
            File.WriteAllText(PathOf(0), poor);

            Assert.IsTrue(Manager().Load(0));
            yield return WaitForLoad();
            Assert.IsTrue(Npc().IsDead);
            Assert.AreEqual(50, Player.GetComponent<PlayerWallet>().Balance);
            Assert.AreEqual(0, Player.GetComponent<InventoryManager>().Stacks.Count);
        }

#if UNITY_EDITOR
        /// <summary>Quête et note absentes du catalogue du joueur seraient perdues au chargement.</summary>
        [Test]
        public void PlayerCatalogs_ContainEveryQuestAndNote()
        {
            ISaveAssets assets = Player.GetComponent<SaveManager>();
            foreach (ItemData item in Find<ItemData>())
                Assert.AreSame(item, assets.FindItem(item.Id), $"{item.name} (Build Items).");
            foreach (QuestData quest in Find<QuestData>())
                Assert.AreSame(quest, assets.FindQuest(quest.id), $"{quest.name} (Build Player).");
            foreach (NoteData note in Find<NoteData>())
                Assert.AreSame(note, assets.FindNote(note.name), $"{note.name} (Build Player).");

            static T[] Find<T>() where T : ScriptableObject => AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { "Assets/_Project" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
        }
#endif

        string PathOf(int slot) => Path.Combine(_folder, $"save_{slot + 1}.json");

        SaveManager Manager()
        {
            var manager = Player.GetComponent<SaveManager>();
            Assert.IsNotNull(manager, "SaveManager absent du joueur (Tools/Harmont/Build Player).");
            manager.Folder = _folder;
            return manager;
        }

        static void ClearStatics()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
        }

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();
        static WorldItem[] Items() => Object.FindObjectsByType<WorldItem>().OrderBy(i => i.transform.position.z).ToArray();
        static NPCHealth Npc() => Object.FindAnyObjectByType<NPCHealth>();

        static void Move(PlayerHealth player, Vector3 position, float yaw)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        static IEnumerator Open(string path)
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(load, $"{path} introuvable.");
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
        }

        static IEnumerator Travel(string path)
        {
            Assert.IsTrue(SceneTransitionManager.Load(Player, path, null, 0.05f, Color.black), $"Passage vers {path} refusé.");
            yield return WaitForLoad();
            Assert.AreEqual(path, SceneManager.GetActiveScene().path);
        }

        static IEnumerator WaitForLoad()
        {
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            Assert.IsFalse(SceneTransitionManager.IsTransitioning, "Passage non terminé à temps.");
            yield return null;
        }
    }
}
