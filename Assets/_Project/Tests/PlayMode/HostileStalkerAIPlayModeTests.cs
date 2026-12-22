using System.Collections;
using System.Collections.Generic;
using Harmont.AI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Ronde du prefab NPC_Stalker sur une NavMesh cuite à l'exécution : points atteints dans l'ordre, en boucle, avec
    /// leur pause ; point hors d'atteinte ou passage bloqué sauté ; aucun ordre sans point de ronde.
    /// </summary>
    public sealed class HostileStalkerAIPlayModeTests
    {
        const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const float Pause = 0.6f;

        // Loin de l'origine : à l'écart des NavMesh d'éventuelles scènes chargées.
        static readonly Vector3 Origin = new(-500f, 0f, 500f);

        readonly List<GameObject> _objects = new();
        NavMeshDataInstance _navMesh;
        GameObject _npc;
        HostileStalkerAI _ai;
        NPCLocomotion _locomotion;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PrefabPath} introuvable (Tools/Harmont/Build NPC Stalker).");
            var sources = new List<NavMeshBuildSource>
            {
                Floor(Vector3.zero, 12f),
                Floor(new Vector3(20f, 0f, 0f), 4f), // îlot séparé : hors d'atteinte
            };
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                new Bounds(Origin, new Vector3(60f, 10f, 60f)), Vector3.zero, Quaternion.identity);
            _navMesh = NavMesh.AddNavMeshData(data);

            _npc = Object.Instantiate(prefab, Origin, Quaternion.identity);
            _objects.Add(_npc);
            _ai = _npc.GetComponent<HostileStalkerAI>();
            _locomotion = _npc.GetComponent<NPCLocomotion>();
            Assert.IsNotNull(_ai, "HostileStalkerAI absent du prefab (Build NPC Stalker).");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject go in _objects) Object.Destroy(go);
            _objects.Clear();
            _navMesh.Remove();
            yield return null;
        }

        static NavMeshBuildSource Floor(Vector3 offset, float size) => new()
        {
            shape = NavMeshBuildSourceShape.Box, size = new Vector3(size, 1f, size),
            transform = Matrix4x4.TRS(Origin + offset + Vector3.down * 0.5f, Quaternion.identity, Vector3.one),
        };

        PatrolPoint Point(float x, float z, Transform parent = null)
        {
            var go = new GameObject("PatrolPoint");
            go.transform.position = Origin + new Vector3(x, 0f, z);
            go.transform.SetParent(parent, true);
            _objects.Add(go);
            return new PatrolPoint { point = go.transform, pause = Pause };
        }

        [UnityTest]
        public IEnumerator Patrol_LoopsThroughPointsWithPauses()
        {
            // Premier point enfant du PNJ : il ne doit pas se déplacer avec lui.
            PatrolPoint[] points = { Point(2f, 0f, _npc.transform), Point(2f, 2f), Point(0f, 2f) };
            var positions = System.Array.ConvertAll(points, p => p.point.position);
            _ai.SetPatrol(points);

            for (int step = 0; step < 2 * points.Length + 1; step++) // deux tours et retour au premier point
            {
                int index = step % points.Length;
                yield return WaitMoving(true, 2f);
                Assert.AreEqual(index, _ai.PatrolIndex, $"étape {step} : mauvais point visé");
                yield return WaitMoving(false, 10f);
                float arrival = Time.time;
                Assert.IsTrue(_locomotion.HasArrived, $"étape {step} : point non atteint");
                Assert.Less(Vector3.Distance(_npc.transform.position, positions[index]), 0.3f, $"étape {step} : loin du point");
                yield return WaitMoving(true, Pause + 1f);
                Assert.AreEqual(Pause, Time.time - arrival, 0.2f, $"étape {step} : pause non respectée");
            }
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State);
        }

        [UnityTest]
        public IEnumerator Patrol_UnreachablePoint_IsSkipped()
        {
            _ai.SetPatrol(Point(20f, 0f), Point(-2f, 0f));
            yield return WaitReached(Origin + new Vector3(-2f, 0f, 0f), 20f);
        }

        [UnityTest]
        public IEnumerator Patrol_BlockedPoint_IsSkipped()
        {
            // Un autre agent, prioritaire, occupe le premier point.
            var blocker = new GameObject("Blocker");
            _objects.Add(blocker);
            blocker.transform.position = Origin + new Vector3(2f, 0f, 0f);
            var agent = blocker.AddComponent<NavMeshAgent>();
            agent.radius = 0.6f;
            agent.avoidancePriority = 0;
            _ai.SetPatrol(Point(2f, 0f), Point(-2f, 0f));
            yield return WaitReached(Origin + new Vector3(-2f, 0f, 0f), 20f);
        }

        [UnityTest]
        public IEnumerator NoPoints_GivesNoOrder()
        {
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_locomotion.IsMoving);
            Assert.IsTrue(_locomotion.MoveTo(Origin + new Vector3(1.5f, 0f, 0f)));
            yield return WaitMoving(false, 5f);
            Assert.IsTrue(_locomotion.HasArrived, "trajet donné par un autre composant interrompu");
        }

        IEnumerator WaitMoving(bool moving, float timeout)
        {
            float limit = Time.time + timeout;
            while (_locomotion.IsMoving != moving && Time.time < limit) yield return null;
            Assert.AreEqual(moving, _locomotion.IsMoving, moving ? "ne repart pas" : "n'arrive pas");
        }

        IEnumerator WaitReached(Vector3 target, float timeout)
        {
            float limit = Time.time + timeout;
            while (Vector3.Distance(_npc.transform.position, target) > 0.3f && Time.time < limit) yield return null;
            Assert.Less(Vector3.Distance(_npc.transform.position, target), 0.3f, "point suivant jamais atteint");
        }
    }
}
