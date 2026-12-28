#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Sauvegarde dans le monde ouvert, avec le vrai joueur, le vrai poste radio et les vraies cellules : la partie est
    /// quittée puis rechargée ; la cellule du joueur vient d'abord, le joueur ensuite, avec le même butin.
    /// Aucune scène du jeu ne porte encore le <see cref="CellStreamer"/> : le test le pose dans SceneExit_A à chaque
    /// chargement, comme s'il y était enregistré, et le butin dans la cellule.
    /// </summary>
    public sealed class WorldSavePlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string RadioPath = "Assets/_Project/Prefabs/SaveRadio.prefab";
        const string ItemPath = "Item_Bandage";
        const float Timeout = 30f;
        static readonly Vector2Int Home = new(3, 1);

        readonly List<Vector2Int> _loads = new();
        string _folder;
        ItemData _item;
        CellStreamer _streamer;
        /// <summary>Position du joueur à l'arrivée de sa cellule.</summary>
        Vector3 _playerAtCellLoad;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearStatics();
            PersistentRoot.Clear();
            _folder = Path.Combine(Application.temporaryCachePath, "WorldSaveTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            _item = AssetDatabase.FindAssets($"{ItemPath} t:ItemData").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<ItemData>).First(item => item.name == ItemPath);
            SceneManager.sceneLoaded += Populate; // avant l'abonnement du passage et du streamer
            yield return Open();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            float waited = 0f;
            while (SceneTransitionManager.IsTransitioning && (waited += Time.unscaledDeltaTime) < Timeout) yield return null;
            SceneManager.sceneLoaded -= Populate;
            yield return Quit();
            Time.timeScale = 1f;
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator SaveAtRadio_Quit_Load_GivesPlaceAndLootBack()
        {
            yield return GoHome();
            PlayerHealth player = Player;
            var inventory = player.GetComponent<InventoryManager>();
            Assert.AreEqual(PickupResult.PickedUp, Find("Taken").GetComponent<WorldItem>().TryPickup(inventory));
            Assert.IsTrue(Find("Crate").GetComponent<LootContainer>().Inventory.Remove(_item));
            yield return null;
            Vector3 position = player.transform.position;
            Quaternion rotation = player.transform.rotation;
            int units = inventory.Stacks.Sum(stack => stack.Amount);
            Assert.Greater(units, 0);

            SaveManager opened = null;
            void OnRequest(SaveSlotsRequested request) => opened = request.manager;
            EventBus.Subscribe<SaveSlotsRequested>(OnRequest);
            Object.FindAnyObjectByType<SaveTerminalInteractable>().Interact(player.gameObject);
            EventBus.Unsubscribe<SaveSlotsRequested>(OnRequest);
            Assert.IsNotNull(opened, "Poste radio muet.");
            opened.Folder = _folder;
            Assert.IsTrue(opened.Save(0));
            Assert.IsTrue(opened.TryRead(0, out SaveData saved));
            Assert.IsTrue(saved.openWorld);
            Assert.AreEqual(Home, saved.cell);

            yield return Quit();
            yield return Open();
            Assert.AreEqual(0, Player.GetComponent<InventoryManager>().Stacks.Count, "Partie non quittée.");

            yield return Load();
            Assert.AreEqual(Home, _loads[0], "La cellule du joueur vient en premier.");
            Assert.Greater(Vector3.Distance(position, _playerAtCellLoad), 100f, "Joueur posé avant sa cellule.");
            for (int i = 0; i < 30; i++) yield return null;
            player = Player;
            Assert.Less(Vector3.Distance(position, player.transform.position), 0.1f, "Position.");
            Assert.Less(Quaternion.Angle(rotation, player.transform.rotation), 1f, "Orientation.");
            Assert.IsTrue(player.GetComponent<PlayerMotor>().IsGrounded, "Pas de sol.");
            Assert.AreEqual(units, player.GetComponent<InventoryManager>().Stacks.Sum(stack => stack.Amount), "Inventaire.");
            Assert.IsNull(Find("Taken"), "Objet ramassé réapparu.");
            Assert.IsNotNull(Find("Left"), "Objet laissé perdu.");
            Assert.IsTrue(Find("Crate").GetComponent<LootContainer>().IsEmpty, "Caisse remplie.");
            Assert.IsNull(_streamer.Focus, "Le streamer ne suit plus le joueur.");
            Assert.Less(Vector3.Distance(position, Object.FindAnyObjectByType<CheckpointSystem>().SavedPosition), 0.1f,
                "Point de reprise.");
        }

        /// <summary>Position hors du monde : aucune cellule à attendre, le voile se lève quand même.</summary>
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator SaveOutsideTheWorld_StillLoads()
        {
            Move(new Vector3(-5f, Player.transform.position.y, -5f));
            Vector3 position = Player.transform.position;
            Manager().Save(0);
            yield return Load();
            Assert.Less(Vector3.Distance(position, Player.transform.position), 0.1f);
        }

        IEnumerator GoHome()
        {
            Vector3 center = WorldGrid.CenterOf(Home);
            _streamer.Focus = Home;
            yield return WaitUntil(() => _streamer.IsLoaded(Home));
            Assert.IsTrue(Physics.Raycast(center + Vector3.up * 200f, Vector3.down, out RaycastHit ground, 400f));
            Move(ground.point + Vector3.up * 0.1f);
            _streamer.Focus = null;
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null; // se pose
            Assert.IsTrue(Player.GetComponent<PlayerMotor>().IsGrounded);
        }

        IEnumerator Load()
        {
            Assert.IsTrue(Manager().Load(0));
            yield return WaitUntil(() => !SceneTransitionManager.IsTransitioning);
            yield return null;
        }

        SaveManager Manager()
        {
            var manager = Player.GetComponent<SaveManager>();
            manager.Folder = _folder;
            return manager;
        }

        static IEnumerator WaitUntil(System.Func<bool> done)
        {
            float end = Time.realtimeSinceStartup + Timeout;
            while (!done())
            {
                Assert.Less(Time.realtimeSinceStartup, end, "Trop long.");
                yield return null;
            }
        }

        static IEnumerator Open()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        /// <summary>Comme une fermeture du jeu : plus de scène, d'objet conservé ni d'état statique.</summary>
        IEnumerator Quit()
        {
            if (_streamer != null) Object.DestroyImmediate(_streamer.gameObject);
            PersistentRoot.Clear();
            ClearStatics();
            Scene empty = SceneManager.CreateScene($"WorldSaveTests_Empty_{Time.frameCount}");
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.path != ScenePath && !scene.name.StartsWith("Cell_")) continue;
                while (!scene.isLoaded) yield return null;
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
            WorldState.Clear();
        }

        static void ClearStatics()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
        }

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();

        static void Move(Vector3 position)
        {
            Transform player = Player.transform;
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.SetPositionAndRotation(position, Quaternion.Euler(0f, 77f, 0f));
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        void Populate(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == ScenePath)
            {
                _loads.Clear(); // l'ancien streamer peut finir une cellule pendant le fondu sortant
                var world = new GameObject("World");
                SceneManager.MoveGameObjectToScene(world, scene);
                _streamer = world.AddComponent<CellStreamer>();
                world.AddComponent<WorldSaveBridge>();
                _streamer.CellLoaded += cell =>
                {
                    _loads.Add(cell);
                    if (cell == Home) _playerAtCellLoad = Player.transform.position;
                };
                return;
            }
            if (scene.name != WorldGrid.SceneNameOf(Home)) return;

            Vector3 center = WorldGrid.CenterOf(Home);
            var radio = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RadioPath), center + new Vector3(3f, 20f, 0f),
                Quaternion.identity);
            SceneManager.MoveGameObjectToScene(radio, scene);
            Place(scene, "Taken", go => go.AddComponent<WorldItem>().Setup(_item, 1));
            Place(scene, "Left", go => go.AddComponent<WorldItem>().Setup(_item, 1));
            Place(scene, "Crate", go =>
            {
                var crate = go.AddComponent<LootContainer>();
                go.GetComponent<InventoryManager>().Initialize(Player.GetComponent<InventoryManager>().Config);
                crate.SetContents(new[] { new LootEntry(_item, 1) });
            });
        }

        /// <summary>Éteint jusqu'à ce que l'identifiant soit écrit : l'Awake l'enregistre.</summary>
        static void Place(Scene scene, string name, System.Action<GameObject> build)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = WorldGrid.CenterOf(Home) + Vector3.up * 20f;
            go.AddComponent<CellStateTag>();
            var so = new SerializedObject(go.GetComponent<UniqueId>());
            so.FindProperty("id").stringValue = name;
            so.ApplyModifiedPropertiesWithoutUndo();
            build(go);
            go.SetActive(true);
        }

        static GameObject Find(string name) => SceneManager.GetSceneByName(WorldGrid.SceneNameOf(Home))
            .GetRootGameObjects().FirstOrDefault(go => go.name == name);
    }
}
#endif
