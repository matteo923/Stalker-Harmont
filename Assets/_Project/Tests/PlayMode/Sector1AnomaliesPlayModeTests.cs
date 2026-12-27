using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Harmont.Anomalies;
using Harmont.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Tests PlayMode dans S1_IndustrialDump (générée par Build Sector 1) : 6 à 9 anomalies des trois types, et un chemin
    /// sûr sur la NavMesh (bande de 1,5 m, AnomalyRegistry.IsDangerous) de l'arrivée à l'extraction, à chaque point
    /// d'apparition et tout autour de chaque anomalie.
    /// </summary>
    public sealed class Sector1AnomaliesPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/S1_IndustrialDump.unity";
        const string EntranceName = "S1_Entrance";
        const string ExtractionName = "S1_Extraction";
        const float SafeRadius = 0.75f;
        const float CellSize = 0.25f;
        const float SnapTolerance = 0.05f;
        const float ReachTolerance = 0.5f;
        const float RingMargin = 1f;
        const int RingPoints = 16;

        Scene _scene;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(load, $"{ScenePath} introuvable (Tools/Harmont/Build Sector 1).");
            while (!load.isDone) yield return null;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
            yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
            yield break;
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear(); // joueur, HUD et morale ne partent pas avec la scène
            if (_scene.IsValid() && _scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                while (unload != null && !unload.isDone) yield return null;
            }
            Time.timeScale = 1f;
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("UI").Disable();
            UnityEngine.InputSystem.InputSystem.actions.FindActionMap("Player").Enable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Dump_HasSixToNineAnomalies_OfAllThreeTypes()
        {
            Assert.That(AnomalyRegistry.All.Count, Is.InRange(6, 9));
            Assert.IsTrue(AnomalyRegistry.All.Any(a => a is GravityAnomaly), "Aucune gravité.");
            Assert.IsTrue(AnomalyRegistry.All.Any(a => a is WitchJellyAnomaly), "Aucune gelée.");
            Assert.IsTrue(AnomalyRegistry.All.Any(a => a is AngelHairAnomaly), "Aucun cheveu d'ange.");
            yield break;
        }

        [UnityTest]
        public IEnumerator SafePath_ExistsOnNavMesh_FromEntranceToEveryPoint()
        {
            Transform spawns = SpawnPoints();
            Assert.IsNotNull(spawns.Find(ExtractionName), $"{ExtractionName} absent.");
            List<Vector3> safe = FloodSafe(spawns.Find(EntranceName).position);

            foreach (Transform spawn in spawns)
                Assert.IsTrue(IsReached(safe, spawn.position), $"Pas de chemin sûr de l'arrivée à {spawn.name}.");
            yield break;
        }

        [UnityTest]
        public IEnumerator EveryAnomaly_CanBeBypassed_OnNavMesh()
        {
            Vector3 entrance = SpawnPoints().Find(EntranceName).position;
            List<Vector3> safe = FloodSafe(entrance);
            var path = new NavMeshPath();
            Assert.IsNotEmpty(AnomalyRegistry.All);

            foreach (AnomalyBase anomaly in AnomalyRegistry.All)
            {
                Bounds volume = anomaly.GetComponent<BoxCollider>().bounds;
                float radius = new Vector2(volume.extents.x, volume.extents.z).magnitude + RingMargin;
                int around = 0;
                for (int i = 0; i < RingPoints; i++)
                {
                    float angle = i * Mathf.PI * 2f / RingPoints;
                    Vector3 p = anomaly.transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    if (!IsSafeGround(p, out Vector3 ground)) continue;
                    // Îlot de NavMesh (intérieur d'une benne) : coupé du reste par le décor, pas par l'anomalie.
                    if (!NavMesh.CalculatePath(entrance, ground, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    around++;
                    Assert.IsTrue(IsReached(safe, ground), $"{anomaly.name} : côté {ground} inaccessible sans la traverser.");
                }
                Assert.GreaterOrEqual(around, RingPoints / 4, $"{anomaly.name} : trop peu de sol sûr autour.");
            }
            yield break;
        }

        Transform SpawnPoints() => _scene.GetRootGameObjects().Single(go => go.name == "SpawnPoints").transform;

        /// <summary>Cases de NavMesh reliées à l'arrivée sans jamais approcher une anomalie à moins de SafeRadius.</summary>
        static List<Vector3> FloodSafe(Vector3 origin)
        {
            Assert.IsTrue(IsSafeGround(origin, out Vector3 start), "Arrivée hors de la NavMesh ou dans une anomalie.");
            var grounds = new Dictionary<Vector2Int, Vector3> { [Vector2Int.zero] = start };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(Vector2Int.zero);
            Vector2Int[] steps = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            while (queue.Count > 0)
            {
                Vector2Int cell = queue.Dequeue();
                foreach (Vector2Int step in steps)
                {
                    Vector2Int next = cell + step;
                    if (grounds.ContainsKey(next)) continue;
                    if (!IsSafeGround(origin + new Vector3(next.x, 0f, next.y) * CellSize, out Vector3 ground)) continue;
                    if (NavMesh.Raycast(grounds[cell], ground, out _, NavMesh.AllAreas)) continue;
                    grounds[next] = ground;
                    queue.Enqueue(next);
                }
            }
            return grounds.Values.ToList();
        }

        static bool IsSafeGround(Vector3 p, out Vector3 ground)
        {
            ground = p;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, ReachTolerance, NavMesh.AllAreas)) return false;
            ground = hit.position;
            if (new Vector2(ground.x - p.x, ground.z - p.z).magnitude > SnapTolerance) return false;
            return !AnomalyRegistry.IsDangerous(ground + Vector3.up * SafeRadius, SafeRadius);
        }

        static bool IsReached(List<Vector3> cells, Vector3 target) =>
            cells.Any(c => (c - target).sqrMagnitude <= ReachTolerance * ReachTolerance);
    }
}
