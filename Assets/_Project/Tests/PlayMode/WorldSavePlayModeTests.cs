#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Harmont.AI;
using Harmont.Combat;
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
        const string NpcPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string ItemPath = "Item_Bandage";
        const string ClockPath = "Assets/_Project/ScriptableObjects/Rendering/WorldClockConfig.asset";
        const float Timeout = 30f;
        static readonly Vector2Int Home = new(3, 1);
        static readonly Vector2Int Far = new(3, 6);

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
            yield return GoTo(Home);
            PlayerHealth player = Player;
            var inventory = player.GetComponent<InventoryManager>();
            Assert.AreEqual(PickupResult.PickedUp, Find("Taken").GetComponent<WorldItem>().TryPickup(inventory));
            Assert.IsTrue(Find("Crate").GetComponent<LootContainer>().Inventory.Remove(_item));
            yield return null;
            Vector3 position = player.transform.position;
            Quaternion rotation = player.transform.rotation;
            int units = inventory.Stacks.Sum(stack => stack.Amount);
            Assert.Greater(units, 0);

            WorldClock clock = Object.FindAnyObjectByType<WorldClock>();
            clock.Advance(7d);
            Assert.AreEqual(DayPhase.Night, clock.Phase);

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
            Assert.AreEqual(clock.Hour, saved.worldHour, 1e-6);

            Vector2Int[] visited = VisitedCells.CaptureSnapshot();
            CollectionAssert.Contains(visited, Home);

            yield return Quit();
            VisitedCells.Add(Far); // partie à oublier
            yield return Open();
            Assert.AreEqual(0, Player.GetComponent<InventoryManager>().Stacks.Count, "Partie non quittée.");
            Assert.AreEqual(DayPhase.Day, Object.FindAnyObjectByType<WorldClock>().Phase, "Heure non oubliée.");

            Assert.IsTrue(Manager().Load(0));
            yield return WaitUntil(() => Player != null && Vector3.Distance(position, Player.transform.position) < 0.1f);
            Assert.IsTrue(SceneTransitionManager.IsTransitioning, "Joueur posé après le voile.");
            AssertSurrounded(Home);
            yield return WaitUntil(() => !SceneTransitionManager.IsTransitioning);
            yield return null;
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
            CollectionAssert.AreEqual(visited, VisitedCells.CaptureSnapshot(), "Carte.");
            clock = Object.FindAnyObjectByType<WorldClock>();
            Assert.AreEqual(DayPhase.Night, clock.Phase, "Nuit perdue.");
            Assert.GreaterOrEqual(clock.Hour, saved.worldHour, "Heure.");
            Assert.Less(clock.Hour, saved.worldHour + 0.2d, "Heure."); // 20 s réelles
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

        /// <summary>
        /// Mort à 5 cellules du point de contrôle, déchargé depuis : la cellule revient avant le joueur, et les caisses
        /// du point comme d'une cellule vue seulement après lui retrouvent leur contenu d'alors.
        /// </summary>
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Retry_CheckpointCellUnloaded_WaitsForItsGround()
        {
            yield return GoTo(Home);
            yield return SettleCells();
            PlayerHealth player = Player;
            var inventory = player.GetComponent<InventoryManager>();
            Vector3 position = player.transform.position;
            Reach();

            Assert.IsTrue(Find("Crate").GetComponent<LootContainer>().Inventory.Remove(_item));
            Assert.IsTrue(inventory.TryAdd(_item, 1));
            Assert.AreEqual(PickupResult.PickedUp, Find("Taken").GetComponent<WorldItem>().TryPickup(inventory));
            OpenAndKill(Home);
            yield return GoTo(Far);
            Assert.AreEqual(PickupResult.PickedUp, Find("Taken", Far).GetComponent<WorldItem>().TryPickup(inventory));
            OpenAndKill(Far);
            Assert.IsTrue(Find("Crate", Far).GetComponent<LootContainer>().Inventory.Remove(_item));
            Assert.IsTrue(inventory.TryAdd(_item, 1));
            yield return WaitUntil(() => !_streamer.IsLoaded(Home));

            player.TakeDamage(new DamageInfo(10000f, DamageType.Physical));
            yield return null;
            var state = Object.FindAnyObjectByType<GameStateController>();
            Assert.AreEqual(GameState.Dead, state.Current);
            EventBus.Publish(new RetryRequested());
            EventBus.Publish(new RetryRequested()); // double clic
            Assert.AreEqual(GameState.Dead, state.Current, "Reprise sans sol.");
            yield return WaitUntil(() => state.Current == GameState.Playing);
            Assert.IsTrue(_streamer.IsLoaded(Home));
            AssertSurrounded(Home);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;

            Assert.Less(Vector3.Distance(position, player.transform.position), 0.1f, "Position.");
            Assert.IsTrue(player.GetComponent<PlayerMotor>().IsGrounded, "Pas de sol.");
            Assert.IsNull(_streamer.Focus);
            Assert.AreEqual(0, inventory.Stacks.Count, "Butin gardé.");
            Assert.IsFalse(Find("Crate").GetComponent<LootContainer>().IsEmpty, "Butin perdu.");
            Assert.IsTrue(Find("Taken").activeInHierarchy, "Objet au sol perdu.");
            AssertClosedAndAlive(Home);
            yield return GoTo(Far);
            AssertClosedAndAlive(Far);
            Assert.IsFalse(Find("Crate", Far).GetComponent<LootContainer>().IsEmpty, "Butin perdu au loin.");
            Assert.IsTrue(Find("Taken", Far).activeInHierarchy, "Objet au sol perdu au loin.");
        }

        /// <summary>
        /// Sans changer de cellule : l'objet ramassé revient, celui jeté après le point disparaît ; au point suivant, le
        /// ramassage devient définitif, dans la sauvegarde aussi.
        /// </summary>
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Retry_GroundItem_ComesBack_UntilNextCheckpoint()
        {
            yield return GoTo(Home);
            yield return SettleCells();
            var inventory = Player.GetComponent<InventoryManager>();
            Reach();

            var item = Find("Taken").GetComponent<WorldItem>();
            Assert.AreEqual(PickupResult.PickedUp, item.TryPickup(inventory));
            OpenAndKill(Home);
            Assert.IsTrue(Manager().Save(0));
            Assert.IsTrue(Manager().TryRead(0, out SaveData saved));
            CollectionAssert.Contains(saved.world.First(s => s.path == item.gameObject.scene.path).taken, "Taken");
            var ui = Object.FindAnyObjectByType<Harmont.UI.InventoryUI>(FindObjectsInactive.Include);
            Assert.IsNotNull(ui, "InventoryUI absent.");
            WorldItem dropped = ui.DropStack(inventory.Stacks[0]);
            Assert.IsNotNull(dropped);
            Object.FindAnyObjectByType<CheckpointSystem>().Restore();
            yield return null;
            Assert.IsTrue(item != null && item.gameObject.activeInHierarchy, "Objet au sol perdu.");
            Assert.IsTrue(dropped == null, "Objet dupliqué.");
            AssertClosedAndAlive(Home);
            Assert.AreEqual(0, inventory.Stacks.Count);

            Assert.AreEqual(PickupResult.PickedUp, item.TryPickup(inventory));
            Reach();
            yield return null;
            Assert.IsTrue(item == null, "Objet gardé après le point suivant.");
            Object.FindAnyObjectByType<CheckpointSystem>().Restore();
            Assert.IsNull(Find("Taken"));
            Assert.AreEqual(1, inventory.Stacks.Sum(stack => stack.Amount));
        }

        /// <summary>Mort à 3 cellules du point : la sienne est restée, une rangée de voisines est partie.</summary>
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Retry_OnlyNeighboursUnloaded_WaitsForThem()
        {
            yield return GoTo(Home);
            yield return SettleCells();
            Vector3 position = Player.transform.position;
            Reach();
            yield return GoTo(Home + new Vector2Int(0, 3));
            yield return SettleCells();
            Assert.IsTrue(_streamer.IsLoaded(Home));
            Assert.IsFalse(_streamer.IsLoaded(Home + Vector2Int.down), "Voisine encore là : le test ne prouve rien.");

            Player.TakeDamage(new DamageInfo(10000f, DamageType.Physical));
            yield return null;
            var state = Object.FindAnyObjectByType<GameStateController>();
            EventBus.Publish(new RetryRequested());
            Assert.AreEqual(GameState.Dead, state.Current, "Reprise sans ses voisines.");
            yield return WaitUntil(() => state.Current == GameState.Playing);
            AssertSurrounded(Home);
            Assert.Less(Vector3.Distance(position, Player.transform.position), 0.1f, "Position.");
            Assert.IsNull(_streamer.Focus);
        }

        /// <summary>Aucune voisine à venir : rien n'apparaîtra à vue.</summary>
        void AssertSurrounded(Vector2Int cell)
        {
            var neighbours = new List<Vector2Int>();
            WorldGrid.GetNeighbours(cell, neighbours);
            foreach (Vector2Int neighbour in neighbours)
                Assert.IsTrue(_streamer.IsLoaded(neighbour), $"{neighbour} apparaîtrait à vue.");
        }

        static void OpenAndKill(Vector2Int cell)
        {
            Find("Door", cell).GetComponent<Door>().Open();
            Find("Npc", cell).GetComponent<NPCHealth>().TakeDamage(new DamageInfo(10000f, DamageType.Chemical));
            Assert.IsTrue(Find("Npc", cell).GetComponent<NPCHealth>().IsDead);
        }

        static void AssertClosedAndAlive(Vector2Int cell)
        {
            Assert.IsFalse(Find("Door", cell).GetComponent<Door>().IsOpen, $"{cell} : porte ouverte.");
            Assert.IsFalse(Find("Npc", cell).GetComponent<NPCHealth>().IsDead, $"{cell} : PNJ mort.");
            Assert.IsFalse(Find("Npc", cell).GetComponent<Ragdoll>().IsActive, $"{cell} : PNJ au sol.");
        }

        /// <summary>Atteint un point de contrôle posé sous le joueur.</summary>
        static void Reach()
        {
            Transform player = Player.transform;
            var point = new GameObject("Checkpoint", typeof(BoxCollider), typeof(Checkpoint));
            point.GetComponent<Collider>().enabled = false; // atteint à la main
            point.transform.SetPositionAndRotation(player.position, player.rotation);
            Object.FindAnyObjectByType<CheckpointSystem>().Reach(point.GetComponent<Checkpoint>());
        }

        /// <summary>Attend une seconde sans nouvelle cellule.</summary>
        IEnumerator SettleCells()
        {
            int count = -1;
            float quiet = Time.realtimeSinceStartup;
            yield return WaitUntil(() =>
            {
                if (count != _loads.Count) (count, quiet) = (_loads.Count, Time.realtimeSinceStartup);
                return Time.realtimeSinceStartup - quiet > 1f;
            });
        }

        IEnumerator GoTo(Vector2Int cell)
        {
            Vector3 center = WorldGrid.CenterOf(cell);
            _streamer.Focus = cell;
            yield return WaitUntil(() => _streamer.IsLoaded(cell));
            Assert.IsTrue(Physics.Raycast(center + Vector3.up * 200f, Vector3.down, out RaycastHit ground, 400f));
            Move(ground.point + Vector3.up * 0.1f);
            _streamer.Focus = null;
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null; // se pose
            Assert.IsTrue(Player.GetComponent<PlayerMotor>().IsGrounded, $"{cell} : joueur à {Player.transform.position}, "
                + $"sol {ground.point} ({ground.collider}), état {Object.FindAnyObjectByType<GameStateController>().Current}, "
                + $"contrôleur {Player.GetComponent<CharacterController>().enabled}, vitesse {Player.GetComponent<PlayerMotor>().Velocity}.");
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
            VisitedCells.Clear();
            WorldClock.Clear();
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
                world.AddComponent<WorldClock>().Config = AssetDatabase.LoadAssetAtPath<WorldClockConfig>(ClockPath);
                _streamer.CellLoaded += cell =>
                {
                    _loads.Add(cell);
                    if (cell == Home) _playerAtCellLoad = Player.transform.position;
                };
                return;
            }
            Vector2Int cell = scene.name == WorldGrid.SceneNameOf(Far) ? Far : Home;
            if (scene.name != WorldGrid.SceneNameOf(cell)) return;

            Vector3 center = WorldGrid.CenterOf(cell);
            var radio = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RadioPath), center + new Vector3(3f, 20f, 0f),
                Quaternion.identity);
            SceneManager.MoveGameObjectToScene(radio, scene);
            Place(scene, "Taken", go => go.AddComponent<WorldItem>().Setup(_item, 1));
            Place(scene, "Left", go => go.AddComponent<WorldItem>().Setup(_item, 1));
            Place(scene, "Door", go => go.AddComponent<Door>());
            PlaceNpc(scene, center + new Vector3(-6f, 0f, 0f));
            Place(scene, "Crate", go =>
            {
                var crate = go.AddComponent<LootContainer>();
                go.GetComponent<InventoryManager>().Initialize(Player.GetComponent<InventoryManager>().Config);
                crate.SetContents(new[] { new LootEntry(_item, 1) });
            });
        }

        /// <summary>Stalker du jeu, IA coupée : ni ronde ni tir.</summary>
        static void PlaceNpc(Scene scene, Vector3 position)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(position + Vector3.up * 200f, Vector3.down, out RaycastHit ground, 400f)) position = ground.point;
            var holder = new GameObject("NpcHolder");
            holder.SetActive(false);
            SceneManager.MoveGameObjectToScene(holder, scene);
            GameObject npc = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(NpcPath), position, Quaternion.identity,
                holder.transform);
            npc.name = "Npc";
            npc.GetComponent<HostileStalkerAI>().enabled = false;
            if (!npc.TryGetComponent(out UniqueId id)) id = npc.AddComponent<UniqueId>();
            SetId(id, "Npc");
            npc.transform.SetParent(null, true); // s'éveille ici
            SceneManager.MoveGameObjectToScene(npc, scene);
            Object.Destroy(holder);
        }

        static void SetId(UniqueId identity, string id)
        {
            var so = new SerializedObject(identity);
            so.FindProperty("id").stringValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Éteint jusqu'à ce que l'identifiant soit écrit : l'Awake l'enregistre.</summary>
        static void Place(Scene scene, string name, System.Action<GameObject> build)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = WorldGrid.CenterOf(scene.name == WorldGrid.SceneNameOf(Far) ? Far : Home) + Vector3.up * 20f;
            go.AddComponent<CellStateTag>();
            SetId(go.GetComponent<UniqueId>(), name);
            build(go);
            go.SetActive(true);
        }

        static GameObject Find(string name, Vector2Int? cell = null) => SceneManager.GetSceneByName(WorldGrid.SceneNameOf(cell ?? Home))
            .GetRootGameObjects().FirstOrDefault(go => go.name == name);
    }
}
#endif
