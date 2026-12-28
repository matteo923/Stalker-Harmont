#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.AI;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// WorldNavMesh sur les cellules de l'Acte I (Build World) : le prefab NPC_Stalker passe d'une cellule à sa voisine
    /// et arrive, sans à-coup ni glissement des pieds au bord ; il ne planifie que dans les cellules chargées.
    /// </summary>
    public sealed class WorldNavMeshPlayModeTests
    {
        const string PrefabPath = "Assets/_Project/Prefabs/NPC_Stalker.prefab";
        const string SceneFolder = "Assets/_Project/Scenes/World";
        const float StanceHeightTolerance = 0.03f;
        const float MaxSlideRatio = 0.2f;
        /// <summary>Distance au bord sous laquelle le passage est contrôlé, en mètres.</summary>
        const float CrossingHalf = 2f;

        static readonly Vector2Int Home = new(3, 3);
        static readonly Vector2Int East = new(4, 3);
        static readonly Vector2Int North = new(3, 4);

        GameObject _npc;
        NPCLocomotion _locomotion;
        NavMeshAgent _agent;

        /// <summary>Relève le corps et les pieds après l'évaluation de l'Animator.</summary>
        [DefaultExecutionOrder(1000)]
        sealed class Recorder : MonoBehaviour
        {
            public readonly Transform[] feet = new Transform[2];
            public readonly List<Vector3>[] positions = { new(), new() };
            public readonly List<Vector3> body = new();
            public readonly List<float> times = new();

            void LateUpdate()
            {
                times.Add(Time.time);
                body.Add(transform.position);
                for (int f = 0; f < 2; f++) positions[f].Add(feet[f].position);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_npc != null) Object.Destroy(_npc);
            yield return null;
            foreach (Vector2Int cell in new[] { Home, East, North }) yield return Unload(cell);
        }

        [UnityTest]
        public IEnumerator Walk_ToEastCell_ArrivesWithoutSliding() =>
            Cross(East, new Vector3(1000f, 0f, 876f), Vector3.right, 0f, NPCGait.Walk);

        [UnityTest]
        public IEnumerator Walk_ToNorthCell_ArrivesWithoutSliding() =>
            Cross(North, new Vector3(903f, 0f, 1000f), Vector3.forward, 0f, NPCGait.Walk);

        [UnityTest]
        public IEnumerator Walk_Diagonally_ArrivesWithoutSliding() =>
            Cross(East, new Vector3(1000f, 0f, 840f), Vector3.right, 40f, NPCGait.Walk);

        [UnityTest]
        public IEnumerator Run_ToEastCell_ArrivesWithoutSliding() =>
            Cross(East, new Vector3(1000f, 0f, 812f), Vector3.right, 0f, NPCGait.Run);

        [UnityTest]
        public IEnumerator Plan_OnlyInLoadedCells()
        {
            yield return Load(Home);
            Vector3 start = OnGround(new Vector3(990f, 0f, 876f));
            Vector3 beyond = new(1010f, start.y, 876f);
            Spawn(start);
            yield return null;

            // Voisine absente : le trajet est refusé, ou s'arrête au bord sans aboutir.
            _locomotion.MoveTo(beyond);
            float limit = Time.time + 15f;
            while (_locomotion.IsMoving && Time.time < limit) yield return null;
            Assert.IsFalse(_locomotion.IsMoving, "trajet sans fin");
            Assert.IsFalse(_locomotion.HasArrived, "arrivé dans une cellule absente");
            Assert.AreEqual(Home, WorldGrid.CellAt(_npc.transform.position), "sorti des cellules chargées");

            yield return Load(East);
            beyond = OnGround(beyond);
            var path = new NavMeshPath();
            _agent.CalculatePath(beyond, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "voisine chargée, bord non franchi");

            yield return Unload(East);
            _agent.CalculatePath(beyond, path);
            Assert.AreNotEqual(NavMeshPathStatus.PathComplete, path.status, "trajet dans une cellule déchargée");

            yield return Load(East);
            _agent.CalculatePath(beyond, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "voisine rechargée, bord non franchi");
        }

        IEnumerator Cross(Vector2Int neighbour, Vector3 border, Vector3 across, float angle, NPCGait gait)
        {
            yield return Load(Home);
            yield return Load(neighbour);
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * across;
            Vector3 destination = OnGround(border + direction * 7f);
            Spawn(OnGround(border - direction * 7f));
            _npc.transform.rotation = Quaternion.LookRotation(direction);
            yield return new WaitForSeconds(0.2f);

            var animator = _npc.GetComponentInChildren<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // pas de caméra dans le test
            var recorder = _npc.AddComponent<Recorder>();
            recorder.feet[0] = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            recorder.feet[1] = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            yield return null;

            Assert.IsTrue(_locomotion.MoveTo(destination, gait), "trajet refusé");
            float limit = Time.time + 20f, reported = float.MaxValue;
            while (_locomotion.IsMoving && Time.time < limit)
            {
                if (Mathf.Abs(Vector3.Dot(_npc.transform.position - border, across)) < CrossingHalf)
                    reported = Mathf.Min(reported, _locomotion.Velocity.magnitude);
                yield return null;
            }
            Assert.IsTrue(_locomotion.HasArrived, $"destination non atteinte, arrêté en {_npc.transform.position}");
            Assert.AreEqual(neighbour, WorldGrid.CellAt(_npc.transform.position));
            int count = recorder.times.Count;
            yield return new WaitForSeconds(0.5f);
            Assert.Less(Vector3.Distance(_npc.transform.position, destination), 0.3f, "arrêté loin du point");

            AssertCrossing(recorder, count, border, across, reported, $"{gait} vers {neighbour}, {angle}°");
        }

        /// <summary>Au bord : allure constante et pieds d'appui qui tiennent, hauteur prise depuis le corps (sol en pente).</summary>
        static void AssertCrossing(Recorder recorder, int count, Vector3 border, Vector3 across, float reported, string label)
        {
            var crossing = new List<int>();
            for (int i = 0; i < count - 1; i++)
                if (Mathf.Abs(Vector3.Dot(recorder.body[i] - border, across)) < CrossingHalf
                    && recorder.times[i + 1] > recorder.times[i]) crossing.Add(i);
            Assert.Greater(crossing.Count, 10, "bord non franchi");

            // Vitesse sur 0,1 s : lisse le bruit d'une image à l'autre.
            float slowest = float.MaxValue, fastest = 0f;
            foreach (int i in crossing)
            {
                int end = i + 1;
                while (end < count - 1 && recorder.times[end] - recorder.times[i] < 0.1f) end++;
                float speed = Vector3.Distance(recorder.body[i], recorder.body[end]) / (recorder.times[end] - recorder.times[i]);
                slowest = Mathf.Min(slowest, speed);
                fastest = Mathf.Max(fastest, speed);
            }

            var ratios = new List<float>();
            for (int f = 0; f < 2; f++)
            {
                List<Vector3> p = recorder.positions[f];
                float lowest = float.MaxValue;
                foreach (int i in crossing) lowest = Mathf.Min(lowest, p[i].y - recorder.body[i].y);
                foreach (int i in crossing)
                {
                    if (p[i].y - recorder.body[i].y > lowest + StanceHeightTolerance
                        || p[i + 1].y - recorder.body[i + 1].y > lowest + StanceHeightTolerance) continue;
                    Vector3 d = p[i + 1] - p[i];
                    d.y = 0f;
                    ratios.Add(d.magnitude / (recorder.times[i + 1] - recorder.times[i]) / fastest);
                }
            }
            Assert.Greater(ratios.Count, 10, "aucun appui détecté");
            ratios.Sort();
            float ratio = ratios[ratios.Count / 2];
            Debug.Log($"[WorldNavMesh] {label} : au bord {slowest:0.00} à {fastest:0.00} m/s, vitesse annoncée ≥ {reported:0.00}, "
                + $"glissement à l'appui médian {ratio:P0}, {ratios.Count} mesures");
            Assert.Greater(slowest, 0.8f * fastest, "à-coup au bord");
            Assert.Greater(reported, 0.8f * fastest, "l'animation s'arrête au bord");
            Assert.Less(ratio, MaxSlideRatio, "les pieds glissent");
        }

        void Spawn(Vector3 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, $"{PrefabPath} introuvable (Tools/Harmont/Build NPC Stalker).");
            _npc = Object.Instantiate(prefab, position, Quaternion.identity);
            _locomotion = _npc.GetComponent<NPCLocomotion>();
            _agent = _npc.GetComponent<NavMeshAgent>();
        }

        static Vector3 OnGround(Vector3 position)
        {
            position.y = 50f;
            Assert.IsTrue(Physics.Raycast(position, Vector3.down, out RaycastHit hit, 100f), $"Pas de sol sous {position}.");
            return hit.point;
        }

        static IEnumerator Load(Vector2Int cell)
        {
            string path = $"{SceneFolder}/{WorldGrid.SceneNameOf(cell)}.unity";
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
        }

        static IEnumerator Unload(Vector2Int cell)
        {
            Scene scene = SceneManager.GetSceneByName(WorldGrid.SceneNameOf(cell));
            if (scene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
        }
    }
}
#endif
