#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Harmont.AI;
using Harmont.Core;
using Harmont.Diagnostics;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Banc d'essai Test_World (Build World Test) : traversée de bout en bout, joueur et PNJ ; partie sauvegardée au milieu
    /// de la friche puis rechargée ; chemin de NavMesh à travers plusieurs cellules.
    /// </summary>
    public sealed class WorldTestPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Test_World.unity";
        const float RoadZ = 875f;
        const float TimeScale = 12f; // comme WorldAttachPlayModeTests
        const float Timeout = 30f;
        static readonly Vector2Int Middle = new(3, 3);

        CellStreamer _streamer;
        string _folder;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ClearStatics();
            PersistentRoot.Clear();
            _folder = Path.Combine(Application.temporaryCachePath, "WorldTestTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            _streamer = Object.FindAnyObjectByType<CellStreamer>();
            yield return Surrounded(new Vector2Int(0, 3));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            for (float end = Time.realtimeSinceStartup + Timeout; SceneTransitionManager.IsTransitioning && Time.realtimeSinceStartup < end;)
                yield return null;
            foreach (CellStreamer streamer in Object.FindObjectsByType<CellStreamer>()) Object.DestroyImmediate(streamer.gameObject);
            PersistentRoot.Clear();
            ClearStatics();
            SceneManager.SetActiveScene(SceneManager.CreateScene($"WorldTestTests_Empty_{Time.frameCount}"));
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.path != ScenePath && !scene.name.StartsWith("Cell_")) continue;
                while (!scene.isLoaded) yield return null;
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
            InputSystem.actions.FindActionMap("UI").Disable();
            InputSystem.actions.FindActionMap("Player").Enable();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Crossing_EndToEnd_PlayerAndNpc()
        {
            var crossing = Object.FindAnyObjectByType<WorldCrossing>();
            Transform npc = Object.FindAnyObjectByType<WorldTraveler>().transform;
            float npcEast = npc.position.x;
            Time.timeScale = TimeScale;
            Coroutine run = crossing.StartCoroutine(Watch());
            yield return run;
            Time.timeScale = 1f;

            Assert.IsNull(crossing.Failure, crossing.Failure);
            CollectionAssert.AreEqual(Enumerable.Range(0, 8).Select(x => new Vector2Int(x, 3)), crossing.Crossed);
            Assert.IsNotNull(GameObject.Find("S1_Entrance"), "Décharge absente à l'arrivée.");
            Debug.Log($"[WorldTest] PNJ allé jusqu'à x {npcEast:F0}.");
            Assert.Greater(npcEast, 4f * WorldGrid.CellSize, "Le PNJ n'a pas traversé avec le joueur.");

            IEnumerator Watch()
            {
                IEnumerator cross = crossing.Cross(true);
                while (cross.MoveNext())
                {
                    npcEast = Mathf.Max(npcEast, npc.position.x);
                    Assert.Greater(npc.position.y, -5f, "PNJ tombé.");
                    yield return cross.Current;
                }
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator SaveInTheWasteland_Load_ComesBackThere()
        {
            yield return GoTo(Middle);
            PlayerHealth player = Player;
            Vector3 position = player.transform.position;
            SaveManager manager = Manager();
            Assert.IsTrue(manager.Save(0));
            Assert.IsTrue(manager.TryRead(0, out SaveData saved));
            Assert.IsTrue(saved.openWorld);
            Assert.AreEqual(Middle, saved.cell);
            yield return GoTo(new Vector2Int(6, 3));

            Assert.IsTrue(Manager().Load(0));
            yield return WaitUntil(() => !SceneTransitionManager.IsTransitioning);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(ScenePath, SceneManager.GetActiveScene().path);
            Assert.Less(Vector3.Distance(position, Player.transform.position), 0.2f, "Position.");
            Assert.IsTrue(Player.GetComponent<PlayerMotor>().IsGrounded, "Pas de sol.");
            Assert.AreEqual(1, Object.FindObjectsByType<PlayerHealth>(FindObjectsInactive.Include).Length, "Joueur en double.");
            Assert.AreEqual(1, Object.FindObjectsByType<WorldTraveler>(FindObjectsInactive.Include).Length, "PNJ en double.");
        }

        /// <summary>Du milieu d'une cellule au milieu de chaque voisine, par les vrais agents des PNJ, sans trou au bord.</summary>
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator NavMeshPath_FromCellToCell()
        {
            yield return GoTo(Middle);
            yield return Surrounded(Middle);
            int type = Object.FindAnyObjectByType<WorldTraveler>().GetComponent<NavMeshAgent>().agentTypeID;
            var filter = new NavMeshQueryFilter { agentTypeID = type, areaMask = NavMesh.AllAreas };
            Vector3 start = OnNavMesh(WorldGrid.CenterOf(Middle), filter);
            var path = new NavMeshPath();
            foreach (Vector2Int side in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
            {
                Vector3 end = OnNavMesh(WorldGrid.CenterOf(Middle + side), filter);
                Assert.IsTrue(NavMesh.CalculatePath(start, end, filter, path), $"{side} : aucun chemin.");
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, $"{side} : chemin coupé.");
                float length = 0f;
                for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                Assert.Less(length, 1.3f * Vector3.Distance(start, end), $"{side} : détour.");
            }
        }

        static Vector3 OnNavMesh(Vector3 position, NavMeshQueryFilter filter)
        {
            Assert.IsTrue(NavMesh.SamplePosition(position, out NavMeshHit hit, 10f, filter), $"Pas de NavMesh en {position}.");
            return hit.position;
        }

        /// <summary>Attend la cellule et ses voisines.</summary>
        IEnumerator Surrounded(Vector2Int cell)
        {
            var cells = new List<Vector2Int>();
            WorldGrid.GetNeighbours(cell, cells);
            cells.Add(cell);
            yield return WaitUntil(() => cells.All(c => !_streamer.IsPending(c)));
        }

        IEnumerator GoTo(Vector2Int cell)
        {
            _streamer = Object.FindAnyObjectByType<CellStreamer>();
            _streamer.Focus = cell;
            yield return WaitUntil(() => _streamer.IsLoaded(cell));
            yield return null;
            Vector3 center = WorldGrid.CenterOf(cell);
            Assert.IsTrue(Physics.Raycast(new Vector3(center.x, 50f, RoadZ), Vector3.down, out RaycastHit ground, 100f));
            var controller = Player.GetComponent<CharacterController>();
            controller.enabled = false;
            Player.transform.position = ground.point + Vector3.up * 0.05f;
            controller.enabled = true;
            Physics.SyncTransforms();
            _streamer.Focus = null;
            yield return new WaitForSeconds(0.5f);
        }

        SaveManager Manager()
        {
            var manager = Player.GetComponent<SaveManager>();
            manager.Folder = _folder;
            return manager;
        }

        static PlayerHealth Player => Object.FindAnyObjectByType<PlayerHealth>();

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
            WorldClock.Clear();
            WorldState.Clear();
        }
    }
}
#endif
