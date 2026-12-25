using System.Collections;
using Harmont.Core;
using Harmont.Morale;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Harmont.Tests
{
    /// <summary>
    /// Atmosphère de Hub_BarBorscht selon la morale : inchangée au départ, terne et musique plus grave à 20,
    /// chaleureuse à morale haute, transition progressive, musique en boucle sans claquement. L'étalonnage est relu dans la pile de volumes de la caméra.
    /// </summary>
    public sealed class HubAtmospherePlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(BarPath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("HubAtmosphereTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
        }

        [UnityTest]
        public IEnumerator Grading_AndMusic_FollowMoral()
        {
            HubAtmosphereController atmosphere = Find();
            Assert.AreEqual(0f, atmosphere.Level, 0.001f, "Le bar doit rester inchangé à la morale de départ.");
            (float temperature, float saturation, float exposure) neutral = Grading();
            Assert.AreEqual(1f, atmosphere.Music.pitch, 0.001f);

            SetMoral(20f);
            atmosphere.SnapToTarget();
            yield return null;
            (float temperature, float saturation, float exposure) dull = Grading();
            Assert.Less(dull.temperature, neutral.temperature - 5f, "Teinte pas plus froide à 20.");
            Assert.Less(dull.saturation, neutral.saturation - 0.25f, "Couleurs pas plus ternes à 20.");
            Assert.Less(dull.exposure, neutral.exposure);
            Assert.That(atmosphere.Music.pitch, Is.InRange(0.85f, 0.97f), "Musique « un peu » plus grave attendue.");

            SetMoral(100f);
            atmosphere.SnapToTarget();
            yield return null;
            (float temperature, float saturation, float exposure) warm = Grading();
            Assert.Greater(warm.temperature, neutral.temperature + 5f, "Teinte pas plus chaude à morale haute.");
            Assert.Greater(warm.saturation, neutral.saturation);
            Assert.AreEqual(1f, atmosphere.Music.pitch, 0.001f);
        }

        [UnityTest]
        public IEnumerator Transition_IsGradual()
        {
            HubAtmosphereController atmosphere = Find();
            SetMoral(20f);
            yield return null;
            yield return null;
            Assert.That(atmosphere.Level, Is.InRange(-0.6f, -0.0001f), "La transition doit être progressive.");

            float previous = atmosphere.Level;
            float deadline = Time.realtimeSinceStartup + 15f;
            while (atmosphere.Level > -1f && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                Assert.LessOrEqual(atmosphere.Level, previous);
                previous = atmosphere.Level;
            }
            Assert.AreEqual(-1f, atmosphere.Level, 0.001f, "Ambiance terne incomplète à 20.");
        }

        [UnityTest]
        public IEnumerator Music_PlaysInLoop_WithoutSeam()
        {
            AudioSource music = Find().Music;
            Assert.IsNotNull(music.clip, "Aucune musique dans le bar.");
            Assert.IsTrue(music.isPlaying, "La musique ne joue pas.");
            Assert.IsTrue(music.loop);

            var samples = new float[music.clip.samples * music.clip.channels];
            Assert.IsTrue(music.clip.GetData(samples, 0));
            float peak = 0f, step = 0f, sum = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
                sum += samples[i] * samples[i];
                if (i > 0) step = Mathf.Max(step, Mathf.Abs(samples[i] - samples[i - 1]));
            }
            Assert.That(peak, Is.InRange(0.2f, 1f), "Musique muette ou saturée.");
            Assert.Greater(Mathf.Sqrt(sum / samples.Length), 0.03f, "Musique presque inaudible.");
            Assert.LessOrEqual(Mathf.Abs(samples[0] - samples[^1]), step, "Claquement à la reprise de la boucle.");
            yield return null;
        }

        static HubAtmosphereController Find()
        {
            var atmosphere = Object.FindAnyObjectByType<HubAtmosphereController>();
            Assert.IsNotNull(atmosphere, "HubAtmosphereController absent (Tools/Harmont/Build Hub).");
            return atmosphere;
        }

        static void SetMoral(float score) =>
            MoralManager.Instance.ModifyMoral(score - MoralManager.Instance.Score, "Test");

        static (float temperature, float saturation, float exposure) Grading()
        {
            VolumeStack stack = VolumeManager.instance.CreateStack();
            try
            {
                VolumeManager.instance.Update(stack, Camera.main.transform, ~0);
                var mixer = stack.GetComponent<ChannelMixer>();
                // Part de rouge gardée par le rouge moins celle qui passe au vert : 1 = couleurs intactes, 0 = gris.
                float saturation = (mixer.redOutRedIn.value - mixer.greenOutRedIn.value) * 0.01f;
                return (stack.GetComponent<WhiteBalance>().temperature.value, saturation,
                    stack.GetComponent<ColorAdjustments>().postExposure.value);
            }
            finally
            {
                VolumeManager.instance.DestroyStack(stack);
            }
        }
    }
}
