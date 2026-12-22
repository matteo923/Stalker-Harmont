using System.Collections;
using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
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
    /// Alerte : bruit ou joueur détecté, recherche de 10 s puis reprise de la ronde.
    /// </summary>
    public sealed class HostileStalkerAIPlayModeTests
    {
        const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string PlayerPath = "Assets/_Project/Prefabs/Player.prefab";
        const float Pause = 0.6f;
        const float SearchDuration = 10f;
        const float SearchRadius = 3f;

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

        [UnityTest]
        public IEnumerator Alert_Noise_DrawsAway_ThenPatrolResumes()
        {
            var perception = _npc.GetComponent<NPCPerception>();
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _ai.SetPatrol(Point(0f, 0f), Point(0f, 4f));
            float limit = Time.time + 10f;
            while ((_ai.PatrolIndex != 1 || !_locomotion.IsMoving || _npc.transform.position.z < Origin.z + 0.5f)
                && Time.time < limit) yield return null;
            Vector3 passage = Origin + new Vector3(0f, 1.2f, 5.5f);
            Assert.IsTrue(perception.CanSee(passage), "le passage devrait être surveillé pendant la ronde");

            Vector3 noise = Origin + new Vector3(-1f, 0f, -4f);
            EventBus.Publish(new NoiseEmitted(noise + Vector3.up * 1.5f, 10f)); // choc contre un mur
            yield return null;
            yield return null;
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
            yield return WaitReached(noise, 10f);
            Assert.IsFalse(perception.CanSee(passage), "passage toujours surveillé : contournement impossible");

            float start = Time.time, travelled = 0f;
            Vector3 previous = _npc.transform.position;
            while (_ai.State == HostileStalkerState.Alert && Time.time < start + SearchDuration + 3f)
            {
                yield return null;
                travelled += Vector3.Distance(previous, _npc.transform.position);
                previous = _npc.transform.position;
                Assert.Less(Vector3.Distance(previous, noise), SearchRadius + 0.6f, "cherche trop loin");
            }
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "ronde jamais reprise");
            Assert.AreEqual(SearchDuration, Time.time - start, 0.6f);
            Assert.Greater(travelled, 1f, "ne fouille pas les alentours");
            Assert.AreEqual(1, _ai.PatrolIndex, "point de ronde interrompu perdu");
            yield return WaitReached(Origin + new Vector3(0f, 0f, 4f), 15f);
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "réalerté par un vieux bruit");
        }

        [UnityTest]
        public IEnumerator Alert_NewNoise_Redirects()
        {
            EventBus.Publish(new NoiseEmitted(Origin + new Vector3(-4f, 0f, 0f), 10f));
            yield return new WaitForSeconds(1f);
            Vector3 second = Origin + new Vector3(4f, 0f, 0f);
            EventBus.Publish(new NoiseEmitted(second, 10f));
            yield return WaitReached(second, 10f);
            Assert.AreEqual(second, _ai.AlertPosition);
        }

        [UnityTest]
        public IEnumerator Alert_UnreachableNoise_StillEnds()
        {
            _ai.SetPatrol(Point(0f, 2f));
            EventBus.Publish(new NoiseEmitted(Origin + new Vector3(20f, 0f, 0f), 30f));
            yield return null;
            yield return null;
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
            float limit = Time.time + 25f;
            while (_ai.State == HostileStalkerState.Alert && Time.time < limit) yield return null;
            Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "alerte sans fin");
        }

        [UnityTest]
        public IEnumerator Alert_OnlyWhenPlayerDetected_GoesToLastSeenPosition()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PlayerPath} introuvable.");
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Origin + Vector3.down * 0.5f;
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _objects.Add(floor);
            _npc.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var perception = _npc.GetComponent<NPCPerception>();
            GameObject player = Object.Instantiate(prefab, Origin + new Vector3(0f, 0f, 5f), Quaternion.identity);
            _objects.Add(player);
            player.GetComponentInChildren<Flashlight>().SetOn(true);

            float limit = Time.time + 5f;
            bool glimpsed = false;
            while (!perception.HasDetectedPlayer && Time.time < limit)
            {
                glimpsed |= perception.CanSeePlayer;
                Assert.AreEqual(HostileStalkerState.Patrol, _ai.State, "alerté avant la détection");
                yield return null;
            }
            Assert.IsTrue(glimpsed, "joueur jamais entrevu avant la détection");
            yield return null;
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
            Vector3 seen = perception.LastSeenPosition.Value;
            Object.Destroy(player);
            yield return WaitReached(seen, 10f);
            Assert.AreEqual(HostileStalkerState.Alert, _ai.State);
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
