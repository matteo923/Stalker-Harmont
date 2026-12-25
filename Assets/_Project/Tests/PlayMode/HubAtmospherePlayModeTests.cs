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
    /// chaleureuse à morale haute, transition progressive, musique et sons de la salle (murmures, verres, radio) en boucle
    /// sans claquement, absents de la rue. L'étalonnage est relu dans la pile de volumes de la caméra.
    /// </summary>
    public sealed class HubAtmospherePlayModeTests
    {
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            yield return Load(BarPath);
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
            yield break;
#endif
        }

#if UNITY_EDITOR
        static IEnumerator Load(string path)
        {
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!load.isDone) yield return null;
            yield return new WaitForSeconds(0.3f);
        }
#endif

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
            AssertLoops(Find().Music, 0.03f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RoomSounds_PlayInLoop_AndStopInStreet()
        {
            HubAtmosphereController atmosphere = Find();
            AssertLoops(atmosphere.Murmur, 0.03f);
            AssertLoops(atmosphere.Glasses, 0.01f); // tintements espacés : niveau moyen faible
            AssertLoops(atmosphere.Radio, 0.03f);
            Assert.AreNotEqual(atmosphere.Glasses.transform.position, atmosphere.Radio.transform.position);
            foreach (AudioSource source in new[] { atmosphere.Glasses, atmosphere.Radio })
            {
                Assert.AreEqual(1f, source.spatialBlend, "Les verres et la radio doivent être situés dans la salle.");
                Assert.Less(Vector3.Distance(source.transform.position, Camera.main.transform.position),
                    source.maxDistance, $"{source.clip.name} inaudible depuis l'entrée.");
            }

            var barClips = new[] { atmosphere.Music.clip, atmosphere.Murmur.clip, atmosphere.Glasses.clip, atmosphere.Radio.clip };
#if UNITY_EDITOR
            yield return Load(StreetPath);
#endif
            Assert.IsNull(Object.FindAnyObjectByType<HubAtmosphereController>(), "Atmosphère du bar dans la rue.");
            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>())
                if (source.isPlaying) CollectionAssert.DoesNotContain(barClips, source.clip, "Son du bar entendu dans la rue.");
            yield return null;
        }

        static void AssertLoops(AudioSource source, float minLevel)
        {
            Assert.IsNotNull(source, "Source absente du bar.");
            Assert.IsNotNull(source.clip, "Son absent du bar.");
            string name = source.clip.name;
            Assert.IsTrue(source.isPlaying, $"{name} ne joue pas.");
            Assert.IsTrue(source.loop);

            var samples = new float[source.clip.samples * source.clip.channels];
            Assert.IsTrue(source.clip.GetData(samples, 0));
            float peak = 0f, step = 0f, sum = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
                sum += samples[i] * samples[i];
                if (i > 0) step = Mathf.Max(step, Mathf.Abs(samples[i] - samples[i - 1]));
            }
            float level = Mathf.Sqrt(sum / samples.Length);
            TestContext.WriteLine($"{name} : crête {peak:F3}, niveau {level:F3}");
            Assert.That(peak, Is.InRange(0.2f, 1f), $"{name} muet ou saturé.");
            Assert.Greater(level, minLevel, $"{name} presque inaudible.");
            Assert.LessOrEqual(Mathf.Abs(samples[0] - samples[^1]), step, $"{name} : claquement à la reprise de la boucle.");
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
