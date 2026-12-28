#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Harmont.Core;
using Harmont.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// Horloge du monde avec la vraie caméra du joueur, dans SceneExit_A : l'heure suit le temps de jeu, et le ciel à
    /// l'image passe du gris pâle à la nuit en moins d'une demi-heure de jeu. Images dans temporaryCachePath/WorldClock.
    /// </summary>
    public sealed class WorldClockPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/SceneExit_A.unity";
        const string ConfigPath = "Assets/_Project/ScriptableObjects/Rendering/WorldClockConfig.asset";
        const string ViewPath = "Assets/_Project/ScriptableObjects/Rendering/WorldViewConfig.asset";
        const int Width = 320, Height = 180;

        WorldClock _clock;
        Camera _camera;
        Color _cameraColor;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            WorldClock.Clear();
            PersistentRoot.Clear();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _camera = Camera.main;
            _cameraColor = _camera.backgroundColor;
            var world = new GameObject("World");
            world.AddComponent<WorldViewDistance>().Config = AssetDatabase.LoadAssetAtPath<WorldViewConfig>(ViewPath);
            _clock = world.AddComponent<WorldClock>();
            _clock.Config = AssetDatabase.LoadAssetAtPath<WorldClockConfig>(ConfigPath);
            Assert.IsNotNull(_clock.Config, "Lancer Tools/Harmont/Build World View.");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_clock != null) Object.DestroyImmediate(_clock.gameObject);
            PersistentRoot.Clear();
            WorldState.Clear();
            WorldClock.Clear();
            Time.timeScale = 1f;
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene($"WorldClockTests_Empty_{Time.frameCount}"));
            yield return SceneManager.UnloadSceneAsync(loaded, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
        }

        [UnityTest]
        public IEnumerator Hour_FollowsGameTime_StopsInPause()
        {
            double hour = _clock.Hour;
            float played = 0f;
            while (played < 2f)
            {
                yield return null;
                played += Time.deltaTime;
            }
            Assert.AreEqual(played * 24d / 2400d, _clock.Hour - hour, 1e-4);

            Time.timeScale = 0f;
            yield return null;
            hour = _clock.Hour;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(hour, _clock.Hour, 0d);
        }

        [UnityTest]
        public IEnumerator Sky_GoesFromPaleGreyToNight_WithinHalfAnHour()
        {
            Quaternion before = RenderSettings.sun.transform.rotation;
            Color day = default, last = default;
            float nightMinute = -1f;
            for (int minute = 0; minute <= 30 && nightMinute < 0f; minute++)
            {
                for (int i = 0; i < 3; i++) yield return null;
                Color sky = Sky($"{minute:00}min");
                if (minute == 0) day = sky;
                else Assert.LessOrEqual(sky.grayscale, last.grayscale + 0.03f, $"Le ciel s'éclaircit à la minute {minute}.");
                last = sky;
                if (_clock.Phase == DayPhase.Night) nightMinute = minute;
                else _clock.Advance(24d / 40d);
            }
            Debug.Log($"[WorldClock] Ciel de jour {day}, de nuit {last}, nuit après {nightMinute} min.");
            Assert.Greater(nightMinute, 0f, "Pas de nuit en une demi-heure.");
            Assert.Greater(day.grayscale, 0.45f, "Le ciel de jour n'est pas pâle.");
            Assert.Less(Mathf.Max(day.r, day.g, day.b) - Mathf.Min(day.r, day.g, day.b), 0.1f, "Le ciel de jour n'est pas gris.");
            Assert.Less(last.grayscale, 0.12f, "La nuit est claire.");
            Assert.Greater(Quaternion.Angle(before, RenderSettings.sun.transform.rotation), 20f, "La lumière n'a pas tourné.");

            _clock.enabled = false;
            Assert.AreEqual(_cameraColor, _camera.backgroundColor, "La caméra garde le ciel.");
        }

        /// <summary>Couleur moyenne à l'image, caméra levée vers le ciel ; une vue à l'horizon est aussi enregistrée.</summary>
        Color Sky(string name)
        {
            Quaternion previous = _camera.transform.rotation;
            _camera.transform.rotation = Quaternion.Euler(-10f, 0f, 0f);
            Object.DestroyImmediate(Render(name + "_horizon"));
            _camera.transform.rotation = Quaternion.Euler(-60f, 0f, 0f);
            Texture2D image = Render(name + "_sky");
            _camera.transform.rotation = previous;
            Color sum = Color.clear;
            Color[] pixels = image.GetPixels();
            foreach (Color pixel in pixels) sum += pixel;
            Object.DestroyImmediate(image);
            return sum / pixels.Length;
        }

        Texture2D Render(string name)
        {
            RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousTarget = _camera.targetTexture, previousActive = RenderTexture.active;
            _camera.targetTexture = target;
            _camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            RenderTexture.active = previousActive;
            _camera.targetTexture = previousTarget;
            RenderTexture.ReleaseTemporary(target);
            string folder = Path.Combine(Application.temporaryCachePath, "WorldClock");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            return image;
        }
    }
}
#endif
