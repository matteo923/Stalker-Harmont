#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Harmont.Anomalies;
using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.UI;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Rue Harmont et décharge posées dans la grille (Build World Attach) : porte du monde fermée sans contrat, puis marche
    /// jusqu'à la décharge sans changement de scène ; décharge complète à sa place ; partie sauvegardée à son poste radio.
    /// </summary>
    public sealed class WorldAttachPlayModeTests
    {
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";
        const string QuestPath = "Assets/_Project/ScriptableObjects/Quests/Q_Main_Act1.asset";
        const float RoadZ = 875f;
        const float TimeScale = 12f; // 43 m/s au plus, l'ordre de CellStreamerPlayModeTests
        const float Timeout = 30f;
        static readonly Vector2Int StreetCell = new(0, 3), DumpCell = new(7, 3);

        PlayerHealth _player;
        Keyboard _keyboard;
        string _folder;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearStatics();
            PersistentRoot.Clear();
            _folder = Path.Combine(Application.temporaryCachePath, "WorldAttachTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(StreetPath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitForSeconds(0.3f);
            _player = Object.FindAnyObjectByType<PlayerHealth>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            for (float end = Time.realtimeSinceStartup + Timeout; SceneTransitionManager.IsTransitioning && Time.realtimeSinceStartup < end;)
                yield return null;
            InputSystem.RemoveDevice(_keyboard);
            foreach (CellStreamer streamer in Object.FindObjectsByType<CellStreamer>()) Object.DestroyImmediate(streamer.gameObject);
            PersistentRoot.Clear();
            ClearStatics();
            SceneManager.SetActiveScene(SceneManager.CreateScene($"WorldAttachTests_Empty_{Time.frameCount}"));
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.path != StreetPath && !scene.name.StartsWith("Cell_")) continue;
                while (!scene.isLoaded) yield return null;
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Gate_ClosedWithoutContract_ThenOnFootToTheDump()
        {
            Assert.AreEqual(StreetCell, WorldGrid.CellAt(_player.transform.position), "Rue hors de sa cellule.");
            var view = _player.transform.Find("CameraTarget");
            _player.GetComponent<PlayerCameraController>().enabled = false; // le regard est piloté par le test
            var gate = GameObject.Find("Gate_World").GetComponent<Door>();
            Vector3 leaf = gate.GetComponentInChildren<BoxCollider>().bounds.center;
            MovePlayer(new Vector3(leaf.x - 1.5f, 0.1f, RoadZ));
            view.rotation = Quaternion.LookRotation(Vector3.right);
            yield return new WaitForSeconds(0.5f);

            Assert.AreSame(gate, _player.GetComponent<PlayerInteractor>().Current, "Porte du monde non visée.");
            string locked = gate.Prompt;
            Assert.IsTrue(gate.IsLocked);
            yield return Press(Key.F);
            Hold(Key.W);
            yield return new WaitForSeconds(2f);
            Hold();
            Assert.IsFalse(gate.IsOpen, "Ouverte sans contrat.");
            Assert.Less(_player.transform.position.x, leaf.x, "Sorti sans contrat.");

            Assert.IsTrue(QuestManager.TryStart(AssetDatabase.LoadAssetAtPath<QuestData>(QuestPath)));
            Assert.IsFalse(gate.IsLocked, "Le contrat doit ouvrir la porte.");
            Assert.AreNotEqual(locked, gate.Prompt);
            MovePlayer(new Vector3(leaf.x - 1.5f, 0.1f, RoadZ));
            yield return new WaitForSeconds(0.3f);
            yield return Press(Key.F);
            Assert.IsTrue(gate.IsOpen);
            yield return new WaitForSeconds(1.2f);

            // À pied, tout droit, en temps accéléré.
            Transform entrance = null;
            var crossed = new List<Vector2Int>();
            Time.timeScale = TimeScale;
            float end = Time.realtimeSinceStartup + 150f, checkAt = 0f, lastX = _player.transform.position.x;
            while (entrance == null || _player.transform.position.x < entrance.position.x + 3f)
            {
                Vector3 p = _player.transform.position;
                Assert.Less(Time.realtimeSinceStartup, end, $"Trop long, joueur en {p}.");
                Assert.IsFalse(SceneTransitionManager.IsTransitioning, $"Écran de chargement en {p}.");
                Assert.Greater(p.y, -5f, $"Tombé en {p}.");
                Assert.AreEqual(StreetPath, SceneManager.GetActiveScene().path);
                if (Time.time > checkAt)
                {
                    Assert.IsTrue(checkAt == 0f || p.x > lastX + 1f, $"Bloqué en {p}.");
                    (checkAt, lastX) = (Time.time + 3f, p.x);
                }
                Vector2Int cell = WorldGrid.CellAt(p);
                if (crossed.Count == 0 || crossed[^1] != cell) crossed.Add(cell);
                if (entrance == null && cell == DumpCell) entrance = GameObject.Find("S1_Entrance")?.transform;
                // L'ouverture du mur sud, puis le portail, sont dans l'axe de l'arrivée.
                float z = entrance != null ? entrance.position.z : RoadZ;
                view.rotation = Quaternion.LookRotation(new Vector3(8f, 0f, z - p.z));
                Hold(Key.W, Key.LeftShift);
                yield return null;
            }
            Hold();
            Time.timeScale = 1f;
            CollectionAssert.AreEqual(Enumerable.Range(0, 8).Select(x => new Vector2Int(x, 3)), crossed);
            Assert.AreEqual(1, Object.FindObjectsByType<PlayerHealth>(FindObjectsInactive.Include).Length, "Joueur en double.");
            Assert.AreEqual(1, Object.FindObjectsByType<Light>().Count(l => l.type == LightType.Directional), "Lumières du jour.");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator Dump_IsCompleteInItsCell()
        {
            yield return GoToDump();
            foreach (Transform spawn in GameObject.Find("SpawnPoints").transform)
                Assert.AreEqual(DumpCell, WorldGrid.CellAt(spawn.position), $"{spawn.name} hors de la cellule.");
            Assert.AreEqual(9, Object.FindObjectsByType<AnomalyBase>().Length, "Anomalies.");
            Assert.IsNull(Object.FindAnyObjectByType<SafePath>().Verify(out Vector3 at), $"Chemin sûr coupé en {at}.");
            ArtifactPickup[] artifacts = Object.FindObjectsByType<ArtifactPickup>();
            Assert.AreEqual(3, artifacts.Length, "Artefacts.");
            foreach (ArtifactPickup artifact in artifacts)
                Assert.Less(artifact.transform.position.y, 1f, $"{artifact.name} n'est pas au sol.");

            var path = new NavMeshPath();
            Vector3 start = GameObject.Find("S1_Entrance").transform.position;
            foreach (Transform spawn in GameObject.Find("SpawnPoints").transform)
            {
                Assert.IsTrue(NavMesh.SamplePosition(spawn.position, out NavMeshHit hit, 0.5f, NavMesh.AllAreas), spawn.name);
                Assert.IsTrue(NavMesh.CalculatePath(start, hit.position, NavMesh.AllAreas, path), spawn.name);
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, spawn.name);
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator SaveAtDumpRadio_Load_ComesBackThere()
        {
            yield return GoToDump();
            var radio = Object.FindAnyObjectByType<SaveTerminalInteractable>();
            Assert.IsNotNull(radio, "Poste radio absent.");
            Assert.Less(Vector3.Distance(radio.transform.position, _player.transform.position), 4f, "Poste loin de l'arrivée.");
            Vector3 position = _player.transform.position;
            SaveManager manager = Manager();
            Assert.IsTrue(manager.Save(0));
            Assert.IsTrue(manager.TryRead(0, out SaveData saved));
            Assert.AreEqual(DumpCell, saved.cell);
            var slots = Object.FindAnyObjectByType<SaveSlotUI>(FindObjectsInactive.Include);
            MethodInfo placeOf = typeof(SaveSlotUI).GetMethod("PlaceOfSave", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual("La décharge", placeOf.Invoke(slots, new object[] { saved }));

            Assert.IsTrue(manager.Load(0));
            yield return WaitUntil(() => !SceneTransitionManager.IsTransitioning);
            yield return new WaitForSeconds(0.3f);
            _player = Object.FindAnyObjectByType<PlayerHealth>();
            Assert.AreEqual(StreetPath, SceneManager.GetActiveScene().path);
            Assert.Less(Vector3.Distance(position, _player.transform.position), 0.2f, "Position.");
            Assert.IsNotNull(GameObject.Find("S1_Entrance"), "Décharge absente.");
        }

        /// <summary>Pose le joueur à l'arrivée de la décharge, une fois sa cellule chargée.</summary>
        IEnumerator GoToDump()
        {
            var streamer = Object.FindAnyObjectByType<CellStreamer>();
            streamer.Focus = DumpCell;
            yield return WaitUntil(() => streamer.IsLoaded(DumpCell));
            yield return null;
            MovePlayer(GameObject.Find("S1_Entrance").transform.position + Vector3.up * 0.05f);
            streamer.Focus = null;
            yield return new WaitForSeconds(0.5f);
        }

        SaveManager Manager()
        {
            var manager = _player.GetComponent<SaveManager>();
            manager.Folder = _folder;
            return manager;
        }

        void MovePlayer(Vector3 position)
        {
            var controller = _player.GetComponent<CharacterController>();
            controller.enabled = false;
            _player.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        void Hold(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        IEnumerator Press(Key key)
        {
            Hold(key);
            yield return null;
            yield return null;
            Hold();
            yield return null;
            yield return null;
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

        static void ClearStatics()
        {
            QuestManager.Clear();
            DialogueFlags.Clear();
            NoteArchive.Clear();
            VisitedCells.Clear();
        }
    }
}
#endif
