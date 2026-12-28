#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Diagnostics;
using Harmont.Player;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Harmont.Tests
{
    /// <summary>
    /// Portée de la vue dans le monde ouvert, avec le vrai joueur, sa caméra et les vraies cellules : à la traversée,
    /// aucune cellule n'arrive, ne part ni ne manque à portée de vue, quelle que soit l'orientation ; le plan lointain ne
    /// se voit pas à l'image ; l'overlay F1 affiche les mesures.
    /// </summary>
    public sealed class WorldViewPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string ConfigPath = "Assets/_Project/ScriptableObjects/Rendering/WorldViewConfig.asset";
        const float Speed = 36f; // dix fois la course
        const float Timeout = 30f;
        const float PathZ = 875f; // route de l'Acte I
        /// <summary>Plans lointains au-delà de toute cellule chargée.</summary>
        const float UncutView = 1500f, FullView = 2000f;
        const int Width = 480, Height = 270;
        /// <summary>
        /// Point de vue des images, depuis le joueur : celui de sa caméra une fois posée. Pendant qu'elle se pose encore,
        /// certains points de vue font basculer des texels du terrain au moindre écart de précision de la profondeur.
        /// </summary>
        static readonly Vector3 EyeOffset = new(0.5f, 1.4f, -2.4f);

        readonly List<string> _seen = new();
        CellStreamer _streamer;
        WorldViewDistance _view;
        Transform _player;
        Camera _camera;
        int _moves;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _seen.Clear();
            _moves = 0;
            PersistentRoot.Clear();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var health = Object.FindAnyObjectByType<PlayerHealth>();
            health.GetComponent<PlayerMotor>().enabled = false;
            health.GetComponent<CharacterController>().enabled = false;
            _player = health.transform;
            _camera = Camera.main;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_streamer != null) Object.DestroyImmediate(_streamer.gameObject);
            PersistentRoot.Clear();
            WorldState.Clear();
            yield return null;
            SceneManager.SetActiveScene(SceneManager.CreateScene($"WorldViewTests_Empty_{Time.frameCount}"));
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.path != ScenePath && !scene.name.StartsWith("Cell_")) continue;
                while (!scene.isLoaded) yield return null;
                yield return SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Crossing_NoCellMovesNorMissesInSight()
        {
            yield return Enter(new Vector3(20f, 0f, PathZ));
            _streamer.CellLoaded += cell => CheckHidden(cell, "arrive");
            _streamer.CellUnloaded += cell => CheckHidden(cell, "part");

            float end = 8f * WorldGrid.CellSize - 20f;
            while (_player.position.x < end)
            {
                Place(_player.position + Vector3.right * (Speed * Mathf.Min(Time.unscaledDeltaTime, 0.1f)));
                yield return null;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        var cell = new Vector2Int(x, y);
                        if (!_streamer.IsLoaded(cell)) CheckHidden(cell, "manque");
                    }
            }
            Assert.AreEqual(_view.Config.farClip, _camera.farClipPlane, 0.01f, "Plan lointain non appliqué.");
            Assert.Greater(_moves, 0, "Aucune cellule n'a bougé.");
            Assert.IsEmpty(_seen, string.Join("\n", _seen));
        }

        /// <summary>Même instant, avec et sans terrain au-delà du plan lointain ; témoin sans brouillard.</summary>
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator FarClip_IsInvisible()
        {
            yield return Enter(new Vector3(875f, 0f, PathZ));
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
            // Animé et tout près, il ferait varier l'image d'un instant à l'autre ; le plan lointain ne le concerne pas.
            foreach (Renderer part in _player.GetComponentsInChildren<Renderer>()) part.enabled = false;
            // Le grain est retiré au hasard à chaque rendu : deux images du même instant différeraient.
            var volume = new GameObject("NoGrain").AddComponent<Volume>();
            volume.priority = 2000f;
            volume.profile.Add<FilmGrain>().intensity.Override(0f);
            for (int i = 0; i < 5; i++) yield return null;

            float far = _view.Config.farClip;
            // Changer de plan lointain change aussi la précision de la profondeur, donc un peu le décor proche.
            int noise = Worst(UncutView, FullView), worst = Worst(far, FullView);
            WorldViewConfig clear = Object.Instantiate(_view.Config);
            clear.fogDensity = 0f;
            _view.Config = clear;
            yield return null;
            int control = Worst(far, FullView);
            Object.Destroy(clear);
            Debug.Log($"[WorldView] Écart maximal au plan lointain : {worst}/255 ; sans rien couper : {noise}/255 ; "
                + $"sans brouillard : {control}/255.");
            Assert.LessOrEqual(noise, 4, "Rendu trop variable : la comparaison ne prouve rien.");
            Assert.LessOrEqual(worst, noise + 2, "Le plan lointain se voit.");
            Assert.Greater(control, 5 * (noise + 2), "Témoin muet : la comparaison ne prouve rien.");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator F1Overlay_ShowsMeasures()
        {
            yield return Enter(new Vector3(875f, 0f, PathZ));
            var overlay = Object.FindAnyObjectByType<Harmont.UI.DebugOverlay>();
            Assert.IsNotNull(overlay, "Overlay de debug absent du HUD.");
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F1));
                yield return null;
                yield return new WaitForSecondsRealtime(1.5f);
                string text = overlay.GetComponent<Text>().text;
                Debug.Log($"[WorldView] Overlay :\n{text}");
                StringAssert.IsMatch(@"FPS \d+ \(moyenne [1-9]\d*, 1 % bas [1-9]\d*\)", text);
                StringAssert.IsMatch(@"Mémoire [1-9]\d* Mo", text);
                StringAssert.Contains($"Cellules {_streamer.LoadedCount}\n", text);
                StringAssert.IsMatch(@"Dernier chargement \d+ ms", text);
                var corners = new Vector3[4];
                overlay.GetComponent<RectTransform>().GetWorldCorners(corners);
                float bottom = corners[0].y;
                ((RectTransform)overlay.GetComponentInChildren<Slider>().transform).GetWorldCorners(corners);
                Assert.LessOrEqual(corners[1].y, bottom, "Curseur de morale sur le texte.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [Test]
        public void Probe_AverageAndOnePercentLow()
        {
            var probe = new GameObject("Probe").AddComponent<WorldPerfProbe>();
            for (int i = 0; i < 198; i++) probe.Record(0.01f);
            probe.Record(0.05f);
            probe.Record(0.05f);
            Assert.AreEqual(200f / 2.08f, probe.AverageFps, 0.1f);
            Assert.AreEqual(20f, probe.OnePercentLowFps(), 0.1f);
            for (int i = 0; i < 1200; i++) probe.Record(0.01f); // les images lentes sortent de la fenêtre
            Assert.AreEqual(100f, probe.OnePercentLowFps(), 0.5f);
            Object.DestroyImmediate(probe.gameObject);
        }

        /// <summary>Pose le joueur, le streaming et la portée de vue, puis attend toutes les cellules proches.</summary>
        IEnumerator Enter(Vector3 position)
        {
            Place(position);
            var world = new GameObject("World");
            _streamer = world.AddComponent<CellStreamer>();
            _streamer.Target = _player;
            _view = world.AddComponent<WorldViewDistance>();
            _view.Config = AssetDatabase.LoadAssetAtPath<WorldViewConfig>(ConfigPath);
            Assert.IsNotNull(_view.Config, "Lancer Tools/Harmont/Build World View.");
            Vector2Int center = WorldGrid.CellAt(position);
            float limit = Time.realtimeSinceStartup + Timeout;
            for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                    while (_streamer.IsPending(center + new Vector2Int(x, y)))
                    {
                        Assert.Less(Time.realtimeSinceStartup, limit, "Chargement trop long.");
                        yield return null;
                    }
            Place(position);
            for (int i = 0; i < 10; i++) yield return null;
        }

        void Place(Vector3 position)
        {
            bool ground = Physics.Raycast(new Vector3(position.x, 50f, position.z), Vector3.down, out RaycastHit hit, 100f,
                LayerMask.GetMask("Environment"), QueryTriggerInteraction.Ignore);
            _player.position = new Vector3(position.x, ground ? hit.point.y : 0f, position.z);
        }

        /// <summary>Hors de portée : plus loin que les coins du plan lointain, donc invisible dans toutes les directions.</summary>
        void CheckHidden(Vector2Int cell, string what)
        {
            if (what != "manque") _moves++;
            float v = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad), h = v * _camera.aspect;
            float reach = _camera.farClipPlane * Mathf.Sqrt(1f + v * v + h * h);
            Vector3 origin = WorldGrid.OriginOf(cell), eye = _camera.transform.position;
            float dx = Mathf.Max(origin.x - eye.x, 0f, eye.x - origin.x - WorldGrid.CellSize);
            float dz = Mathf.Max(origin.z - eye.z, 0f, eye.z - origin.z - WorldGrid.CellSize);
            float distance = Mathf.Sqrt(dx * dx + dz * dz);
            if (distance <= reach && _seen.Count < 10) _seen.Add($"{cell} {what} à {distance:F0} m, vue jusqu'à {reach:F0} m.");
        }

        /// <summary>Plus grand écart de canal (0 à 255) entre deux plans lointains, tout autour de la caméra.</summary>
        int Worst(float farA, float farB)
        {
            int worst = 0;
            for (int yaw = 0; yaw < 360; yaw += 45)
            {
                _camera.transform.SetPositionAndRotation(_player.position + EyeOffset, Quaternion.Euler(0f, yaw, 0f));
                Color32[] a = Render(farA), b = Render(farB);
                for (int i = 0; i < a.Length; i++)
                    worst = Mathf.Max(worst, Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
            }
            return worst;
        }

        Color32[] Render(float far)
        {
            RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            float previousFar = _camera.farClipPlane;
            RenderTexture previousTarget = _camera.targetTexture, previousActive = RenderTexture.active;
            _camera.farClipPlane = far;
            _camera.targetTexture = target;
            _camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            Color32[] pixels = image.GetPixels32();
            Object.DestroyImmediate(image);
            RenderTexture.active = previousActive;
            _camera.targetTexture = previousTarget;
            _camera.farClipPlane = previousFar;
            RenderTexture.ReleaseTemporary(target);
            return pixels;
        }
    }
}
#endif
