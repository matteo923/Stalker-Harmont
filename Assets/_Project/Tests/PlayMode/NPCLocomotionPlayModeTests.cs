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
    /// Déplacement du prefab NPC_Stalker sur une NavMesh cuite à l'exécution : il rejoint un point (marche avec
    /// demi-tour, course en contournant un mur, visée de côté), y reste, et ses pieds d'appui glissent de moins de 20 %
    /// de sa vitesse en croisière. En visée, le fusil reste vers le point visé pendant le trajet, diagonale comprise.
    /// </summary>
    public sealed class NPCLocomotionPlayModeTests
    {
        const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const float StanceHeightTolerance = 0.03f;
        const float MaxSlideRatio = 0.2f;

        // Loin de l'origine : à l'écart des NavMesh d'éventuelles scènes chargées.
        static readonly Vector3 Origin = new(500f, 0f, 500f);

        GameObject _floor, _wall, _npc;
        NavMeshDataInstance _navMesh;
        NPCLocomotion _locomotion;
        Animator _animator;

        /// <summary>Relève les pieds et le corps après l'évaluation de l'Animator.</summary>
        [DefaultExecutionOrder(1000)] // après la torsion du buste
        sealed class FootRecorder : MonoBehaviour
        {
            public Transform[] feet;
            public readonly List<Vector3>[] positions = { new(), new() };
            public readonly List<Vector3> body = new();
            public readonly List<float> times = new();
            public Transform rightHand, leftHand;
            /// <summary>Écart horizontal (degrés) entre le fusil (main droite vers main gauche) et le point visé.</summary>
            public readonly List<float> aimErrors = new();
            public Vector3? aim;

            void LateUpdate()
            {
                times.Add(Time.time);
                body.Add(transform.position);
                if (aim.HasValue)
                {
                    Vector3 rifle = leftHand.position - rightHand.position, target = aim.Value - transform.position;
                    rifle.y = target.y = 0f;
                    aimErrors.Add(Vector3.Angle(rifle, target));
                }
                for (int f = 0; f < 2; f++)
                    positions[f].Add(feet[f].position);
            }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, $"{PrefabPath} introuvable (Tools/Harmont/Build NPC Stalker).");
            _floor = Box(new Vector3(0f, -0.5f, 0f), new Vector3(30f, 1f, 30f));
            _wall = Box(new Vector3(8f, 1f, 0f), new Vector3(0.5f, 2f, 6f));
            var sources = new List<NavMeshBuildSource>();
            foreach (GameObject box in new[] { _floor, _wall })
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, size = box.transform.localScale,
                    transform = Matrix4x4.TRS(box.transform.position, Quaternion.identity, Vector3.one),
                });
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                new Bounds(Origin, new Vector3(40f, 10f, 40f)), Vector3.zero, Quaternion.identity);
            _navMesh = NavMesh.AddNavMeshData(data);

            _npc = Object.Instantiate(prefab, Origin, Quaternion.identity);
            _locomotion = _npc.GetComponent<NPCLocomotion>();
            _animator = _npc.GetComponentInChildren<Animator>();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // pas de caméra dans le test
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_npc);
            Object.Destroy(_floor);
            Object.Destroy(_wall);
            _navMesh.Remove();
            yield return null;
        }

        static GameObject Box(Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.position = Origin + position;
            box.transform.localScale = size;
            return box;
        }

        [UnityTest]
        public IEnumerator Walk_BehindIt_ArrivesWithoutSliding() => Travel(new Vector3(0f, 0f, -6f), NPCGait.Walk, null);

        [UnityTest]
        public IEnumerator Run_AroundWall_ArrivesWithoutSliding() => Travel(new Vector3(12f, 0f, 0f), NPCGait.Run, null);

        [UnityTest]
        public IEnumerator Aim_Strafing_FacesTargetWithoutSliding() =>
            Travel(new Vector3(-4f, 0f, 0f), NPCGait.Walk, new Vector3(0f, 1.4f, 12f));

        [UnityTest]
        public IEnumerator Aim_Diagonal_FacesTargetWithoutSliding() =>
            Travel(new Vector3(-5f, 0f, 4f), NPCGait.Walk, new Vector3(0f, 1.4f, 12f));

        [UnityTest]
        public IEnumerator Aim_Backing_FacesTargetWithoutSliding() =>
            Travel(new Vector3(1f, 0f, -5f), NPCGait.Walk, new Vector3(0f, 1.4f, 12f));

        IEnumerator Travel(Vector3 offset, NPCGait gait, Vector3? aim)
        {
            Vector3 destination = Origin + offset;
            int upper = _animator.GetLayerIndex("UpperBody");
            if (aim.HasValue) _locomotion.AimAt(Origin + aim.Value);

            var recorder = _npc.AddComponent<FootRecorder>();
            recorder.feet = new[]
            {
                _animator.GetBoneTransform(HumanBodyBones.LeftFoot), _animator.GetBoneTransform(HumanBodyBones.RightFoot),
            };
            recorder.rightHand = _animator.GetBoneTransform(HumanBodyBones.RightHand);
            recorder.leftHand = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (aim.HasValue) recorder.aim = Origin + aim.Value;
            Assert.IsTrue(_locomotion.MoveTo(destination, gait), "trajet refusé");
            float limit = Time.time + 15f;
            while (_locomotion.IsMoving && Time.time < limit) yield return null;
            Assert.IsTrue(_locomotion.HasArrived, "destination non atteinte");

            if (aim.HasValue)
            {
                List<float> errors = recorder.aimErrors;
                errors.Sort();
                Debug.Log($"[NPCLocomotion] fusil à {errors[errors.Count / 2]:0.0}° du point visé (médiane)");
                Assert.Less(errors[errors.Count / 2], 12f, "le fusil ne suit pas le point visé pendant le trajet");
                Assert.AreEqual(1f, _animator.GetLayerWeight(upper), 0.01f, "pose de visée absente");
                Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(upper).IsName("RifleAim"), "état RifleAim attendu");
            }
            else Assert.AreEqual(0f, _animator.GetLayerWeight(upper), 0.01f, "haut du corps en visée sans viser");

            yield return new WaitForSeconds(0.5f);
            int arrived = recorder.times.Count;
            Vector3 rest = _npc.transform.position;
            yield return new WaitForSeconds(0.5f);
            Assert.Less(Vector3.Distance(rest, destination), 0.2f, "arrêté loin du point");
            Assert.Less(Vector3.Distance(rest, _npc.transform.position), 0.005f, "dérive une fois arrivé");
            Assert.IsTrue(_animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "pas revenu à l'idle");

            AssertFeetHold(recorder, arrived, aim.HasValue ? $"visée {offset}" : gait.ToString());
        }

        /// <summary>
        /// Glissement en croisière (plus de 90 % de la vitesse de pointe), pied à moins de 3 cm de son point le plus bas
        /// de la croisière : l'idle, plus bas ou plus haut que l'appui de course, n'entre pas dans la référence.
        /// </summary>
        static void AssertFeetHold(FootRecorder recorder, int count, string label)
        {
            var speeds = new float[count - 1];
            float topSpeed = 0f;
            for (int i = 0; i < speeds.Length; i++)
            {
                float dt = recorder.times[i + 1] - recorder.times[i];
                speeds[i] = dt > 0f ? Vector3.Distance(recorder.body[i], recorder.body[i + 1]) / dt : 0f;
                topSpeed = Mathf.Max(topSpeed, speeds[i]);
            }
            var ratios = new List<float>();
            for (int f = 0; f < 2; f++)
            {
                List<Vector3> p = recorder.positions[f];
                float minY = float.MaxValue;
                for (int i = 0; i < speeds.Length; i++)
                    if (speeds[i] > 0.9f * topSpeed) minY = Mathf.Min(minY, p[i].y);
                for (int i = 0; i < speeds.Length; i++)
                {
                    if (speeds[i] <= 0.9f * topSpeed || p[i].y > minY + StanceHeightTolerance
                        || p[i + 1].y > minY + StanceHeightTolerance)
                        continue;
                    Vector3 d = p[i + 1] - p[i];
                    d.y = 0f;
                    ratios.Add(d.magnitude / (recorder.times[i + 1] - recorder.times[i]) / speeds[i]);
                }
            }
            Assert.Greater(ratios.Count, 10, "aucun appui détecté");
            ratios.Sort();
            float ratio = ratios[ratios.Count / 2];
            Debug.Log($"[NPCLocomotion] {label} : {topSpeed:0.00} m/s, glissement à l'appui médian {ratio:P0}, "
                + $"9e décile {ratios[ratios.Count * 9 / 10]:P0}, {ratios.Count} mesures");
            Assert.Less(ratio, MaxSlideRatio, "les pieds glissent");
        }
    }
}
