using System.Collections;
using Harmont.Core;
using Harmont.Player;
using Harmont.UI;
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
    /// Retour des dégâts et étalonnage des scènes, relus dans la pile de volumes de la caméra : profil de la scène
    /// intact à pleine santé, effet PV bas progressif et complet à 0 PV, impulsion de coup, retour à l'étalonnage après soin.
    /// Valeurs attendues : Volume_Harmont_Night, Volume_Harmont_Bar et réglages par défaut de FeedbackConfig.
    /// </summary>
    public sealed class DamageFeedbackPlayModeTests
    {
        const string StreetPath = "Assets/_Project/Scenes/Harmont_Street.unity";
        const string BarPath = "Assets/_Project/Scenes/Hub_BarBorscht.unity";

        const float SceneVignette = 0.25f;
        const float FullSaturation = -70f;
        const float FullLowVignette = 0.3f;
        const float FullHitVignette = 0.45f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PersistentRoot.Clear();
            Scene loaded = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("DamageFeedbackTests_Empty"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
            while (unload != null && !unload.isDone) yield return null;
        }

        [UnityTest]
        public IEnumerator Street_KeepsNightGrading_UntilHealthIsLow() => CheckScene(StreetPath, -25f);

        [UnityTest]
        public IEnumerator Bar_KeepsItsGrading_UntilHealthIsLow() => CheckScene(BarPath, -8f);

        [UnityTest]
        public IEnumerator Hit_BlendsRedVignette_AndLeavesSaturation()
        {
            yield return Load(StreetPath);
            var feedback = Object.FindAnyObjectByType<DamageFeedback>();
            Object.FindAnyObjectByType<PlayerHealth>().TakeDamage(new DamageInfo(20f, DamageType.Physical));
            Assert.AreEqual(1f, feedback.HitLevel, 0.001f);
            yield return null;

            float previous = float.MaxValue;
            float deadline = Time.realtimeSinceStartup + 10f;
            while (feedback.HitLevel > 0f && Time.realtimeSinceStartup < deadline)
            {
                (float saturation, float vignette, float red) hit = Grading();
                Assert.AreEqual(Mathf.Lerp(SceneVignette, FullHitVignette, feedback.HitLevel), hit.vignette, 0.005f);
                Assert.AreEqual(0.45f * feedback.HitLevel, hit.red, 0.005f, "Rouge non proportionnel à l'impulsion.");
                Assert.LessOrEqual(hit.vignette, previous);
                Assert.AreEqual(-25f, hit.saturation, 0.01f, "Un coup sans PV bas ne doit pas toucher la saturation.");
                previous = hit.vignette;
                yield return null;
            }
            AssertSceneGrading(-25f, "après l'impulsion");
        }

        static IEnumerator CheckScene(string path, float sceneSaturation)
        {
            yield return Load(path);
            var health = Object.FindAnyObjectByType<PlayerHealth>();
            var feedback = Object.FindAnyObjectByType<DamageFeedback>();
            AssertSceneGrading(sceneSaturation, "à pleine santé");

            // Restore fixe les PV sans coup : seul l'effet PV bas joue.
            health.Restore(17.5f);
            yield return Settle(feedback, 0.5f);
            (float saturation, float vignette, float red) half = Grading();
            Assert.AreEqual((sceneSaturation + FullSaturation) * 0.5f, half.saturation, 0.1f, "Mi-effet attendu à mi-seuil.");
            Assert.AreEqual((SceneVignette + FullLowVignette) * 0.5f, half.vignette, 0.005f);

            health.Restore(0f);
            yield return Settle(feedback, 1f);
            (float saturation, float vignette, float red) full = Grading();
            Assert.AreEqual(FullSaturation, full.saturation, 0.01f, "Plein effet modifié.");
            Assert.AreEqual(FullLowVignette, full.vignette, 0.001f, "Plein effet modifié.");
            Assert.AreEqual(0.45f, full.red, 0.001f, "Vignette pas rouge à plein effet.");

            health.Restore(health.Max);
            yield return Settle(feedback, 0f);
            AssertSceneGrading(sceneSaturation, "après soin");
        }

        static void AssertSceneGrading(float saturation, string when)
        {
            (float saturation, float vignette, float red) scene = Grading();
            Assert.AreEqual(saturation, scene.saturation, 0.01f, $"Saturation de la scène altérée {when}.");
            Assert.AreEqual(SceneVignette, scene.vignette, 0.001f, $"Vignette de la scène altérée {when}.");
            Assert.AreEqual(0f, scene.red, 0.001f, $"Vignette teintée {when}.");
        }

        static IEnumerator Settle(DamageFeedback feedback, float level)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!Mathf.Approximately(feedback.LowHealthLevel, level) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(level, feedback.LowHealthLevel, 0.001f, "Effet PV bas non établi.");
        }

        static IEnumerator Load(string path)
        {
#if UNITY_EDITOR
            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!load.isDone) yield return null;
#else
            Assert.Ignore("Chargement de scène par chemin réservé à l'éditeur.");
#endif
            yield return new WaitForSeconds(0.3f);
        }

        static (float saturation, float vignette, float red) Grading()
        {
            VolumeStack stack = VolumeManager.instance.CreateStack();
            try
            {
                VolumeManager.instance.Update(stack, Camera.main.transform, ~0);
                var vignette = stack.GetComponent<Vignette>();
                return (stack.GetComponent<ColorAdjustments>().saturation.value, vignette.intensity.value,
                    vignette.color.value.r);
            }
            finally
            {
                VolumeManager.instance.DestroyStack(stack);
            }
        }
    }
}
