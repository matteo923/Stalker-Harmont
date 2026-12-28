#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Harmont.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// CellStreamer sur les cellules de l'Acte I (Build World) : traversée de quatre cellules sans trou ni saccade,
    /// une cellule par image au plus, cellules lointaines libérées avec leur maillage ; cellule du joueur en premier.
    /// </summary>
    public sealed class CellStreamerPlayModeTests
    {
        const float RunSpeed = 3.6f; // PlayerMotorConfig.runSpeed
        /// <summary>Dix fois la course : mêmes chargements, dix fois plus rapprochés, en 28 s au lieu de 5 min.</summary>
        const float Speed = RunSpeed * 10f;
        const float MaxFrame = 0.05f;
        const float LoadTimeout = 20f;

        readonly List<(Vector2Int cell, int frame)> _loads = new();
        readonly List<(Vector2Int cell, int frame)> _unloads = new();
        Scene _scene;
        Transform _target;
        CellStreamer _streamer;

        [SetUp]
        public void SetUp()
        {
            _loads.Clear();
            _unloads.Clear();
            _scene = SceneManager.CreateScene("CellStreamerTests");
            SceneManager.SetActiveScene(_scene);
            _target = new GameObject("Target").transform;
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.farClipPlane = 1000f;
            camera.transform.SetParent(_target, false);
            camera.transform.localPosition = Vector3.up * 1.7f;
            new GameObject("Light").AddComponent<Light>().type = LightType.Directional;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.DestroyImmediate(_streamer.gameObject);
            yield return null;
            // Nom unique : la scène vide du test précédent est encore ouverte.
            Scene empty = SceneManager.CreateScene($"CellStreamerTests_Empty_{Time.frameCount}");
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene != _scene && !scene.name.StartsWith("Cell_")) continue;
                while (!scene.isLoaded) yield return null;
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator Run_AcrossFourCells_HasNoHoleAndNoHitch()
        {
            StartStreamer(new Vector2Int(3, 1));
            yield return WaitForCells();
            for (int i = 0; i < 30; i++) yield return null; // premiers rendus

            float end = _target.position.z + 4f * WorldGrid.CellSize;
            float worst = 0f, total = 0f;
            int frames = 0, slow = 0;
            var log = new StringBuilder();
            while (_target.position.z < end)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                frames++;
                total += dt;
                worst = Mathf.Max(worst, dt);
                if (dt > MaxFrame)
                {
                    slow++;
                    log.Append($" {dt * 1000f:F0} ms (z {_target.position.z:F0})");
                }
                _target.position += Vector3.forward * (Speed * dt);
                Assert.IsTrue(HasGround(_target.position), $"Pas de sol sous {_target.position}.");
                Assert.IsTrue(HasGround(_target.position + Vector3.forward * WorldGrid.CellSize), $"Trou devant {_target.position}.");
            }
            Debug.Log($"[CellStreamer] {frames} images, moyenne {total / frames * 1000f:F1} ms, pire {worst * 1000f:F1} ms, "
                + $"{slow} au-delà de 50 ms :{log}");

            yield return WaitForCells();
            var center = WorldGrid.CellAt(_target.position);
            Assert.AreEqual(new Vector2Int(3, 5), center);
            Assert.AreEqual(10, _unloads.Count, "Rangées 0 et 1 déchargées.");
            Assert.IsFalse(_streamer.IsLoaded(new Vector2Int(3, 1)), "À 4 cellules.");
            Assert.IsTrue(_streamer.IsLoaded(new Vector2Int(3, 2)), "À 3 cellules : conservée.");

            var used = new HashSet<int>();
            foreach (var (cell, frame) in _loads) Assert.IsTrue(used.Add(frame), $"{cell} : deux cellules sur la même image.");
            foreach (var (cell, frame) in _unloads) Assert.IsTrue(used.Add(frame), $"{cell} : deux cellules sur la même image.");

            int meshes = 0;
            foreach (Mesh mesh in Resources.FindObjectsOfTypeAll<Mesh>())
                if (mesh.name.StartsWith("Cell_")) meshes++;
            Assert.AreEqual(_loads.Count - _unloads.Count, meshes, "Maillages gardés en mémoire.");
            Assert.LessOrEqual(worst, MaxFrame, "Saccade.");
        }

        [UnityTest]
        public IEnumerator PlayerCell_AlwaysComesFirst()
        {
            var first = new Vector2Int(1, 1);
            var second = new Vector2Int(6, 6);
            StartStreamer(first);
            while (_loads.Count < 2) yield return null;
            Assert.AreEqual(first, _loads[0].cell);

            int before = _loads.Count;
            _target.position = WorldGrid.CenterOf(second);
            float timeout = Time.realtimeSinceStartup + LoadTimeout;
            while (!_streamer.IsLoaded(second) && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.IsTrue(_streamer.IsLoaded(second));
            Assert.LessOrEqual(_loads.Count - before, 2, "Seule la cellule déjà lancée peut précéder celle du joueur.");
        }

        void StartStreamer(Vector2Int cell)
        {
            _target.position = WorldGrid.CenterOf(cell);
            _streamer = new GameObject("CellStreamer").AddComponent<CellStreamer>();
            _streamer.Target = _target;
            _streamer.CellLoaded += c => _loads.Add((c, Time.frameCount));
            _streamer.CellUnloaded += c => _unloads.Add((c, Time.frameCount));
        }

        /// <summary>Attend que plus rien ne bouge pendant une seconde.</summary>
        IEnumerator WaitForCells()
        {
            float timeout = Time.realtimeSinceStartup + LoadTimeout, quiet = Time.realtimeSinceStartup;
            int count = -1;
            while (Time.realtimeSinceStartup - quiet < 1f)
            {
                Assert.Less(Time.realtimeSinceStartup, timeout, "Chargement trop long.");
                if (count != _loads.Count + _unloads.Count)
                {
                    count = _loads.Count + _unloads.Count;
                    quiet = Time.realtimeSinceStartup;
                }
                yield return null;
            }
        }

        static bool HasGround(Vector3 position) =>
            Physics.Raycast(new Vector3(position.x, 50f, position.z), Vector3.down, 100f);
    }
}
#endif
