using Harmont.Core;
using Harmont.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Vérifie LightFlicker : vacillement discret (borné par l'amplitude, réellement présent), différent
    /// d'une graine et d'une position à l'autre ; et le prefab StreetLamp : modèle, spot ombré, flicker relié.
    /// </summary>
    public class LightFlickerTests
    {
        const float Duration = 30f;
        const float Step = 1f / 60f;

        static float[] Curve(int seed, LightFlickerConfig config)
        {
            var values = new float[Mathf.CeilToInt(Duration / Step)];
            for (int i = 0; i < values.Length; i++)
                values[i] = LightFlicker.Sample(seed, i * Step, config);
            return values;
        }

        static LightFlickerConfig DefaultConfig() => ScriptableObject.CreateInstance<LightFlickerConfig>();

        [Test]
        public void Flicker_StaysWithinAmplitudeAndMoves()
        {
            var config = DefaultConfig();
            float[] curve = Curve(1234, config);
            float min = float.MaxValue, max = float.MinValue, maxStep = 0f;
            for (int i = 0; i < curve.Length; i++)
            {
                min = Mathf.Min(min, curve[i]);
                max = Mathf.Max(max, curve[i]);
                if (i > 0) maxStep = Mathf.Max(maxStep, Mathf.Abs(curve[i] - curve[i - 1]));
            }
            Assert.LessOrEqual(max, 1f + config.amplitude + 1e-5f);
            Assert.GreaterOrEqual(min, 1f - config.amplitude - 1e-5f);
            Assert.LessOrEqual(config.amplitude, 0.1f, "Vacillement par défaut discret (≤ 10 %)");
            Assert.Greater(max - min, config.amplitude * 0.5f, "Le vacillement doit être perceptible");
            Assert.Less(maxStep, config.amplitude * 0.5f, "Pas de saut brutal d'une image à l'autre");
            Object.DestroyImmediate(config);
        }

        [Test]
        public void Flicker_DiffersBetweenLamps()
        {
            var config = DefaultConfig();
            int seedA = LightFlicker.CombineSeed(0, new Vector3(-6f, 0f, -1f));
            int seedB = LightFlicker.CombineSeed(0, new Vector3(6f, 0f, -1f));
            Assert.AreNotEqual(seedA, seedB);

            float[] a = Curve(seedA, config), b = Curve(seedB, config);
            float meanA = 0f, meanB = 0f;
            for (int i = 0; i < a.Length; i++) { meanA += a[i]; meanB += b[i]; }
            meanA /= a.Length; meanB /= b.Length;
            float cov = 0f, varA = 0f, varB = 0f, meanDiff = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                cov += (a[i] - meanA) * (b[i] - meanB);
                varA += (a[i] - meanA) * (a[i] - meanA);
                varB += (b[i] - meanB) * (b[i] - meanB);
                meanDiff += Mathf.Abs(a[i] - b[i]);
            }
            float correlation = cov / Mathf.Sqrt(varA * varB);
            Assert.Less(Mathf.Abs(correlation), 0.5f, "Deux lampadaires ne vacillent pas ensemble");
            Assert.Greater(meanDiff / a.Length, config.amplitude * 0.15f);

            Assert.AreEqual(LightFlicker.Sample(seedA, 3.7f, config), LightFlicker.Sample(seedA, 3.7f, config),
                "Même graine, même courbe");
            Object.DestroyImmediate(config);
        }

        [Test]
        public void Prefab_HasModelShadowedSpotAndFlicker()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StreetLampBuilder.PrefabPath);
            Assert.IsNotNull(prefab, "Lancer Tools/Harmont/Build Street Lamp");
            Assert.IsNotNull(prefab.transform.Find("SM_Prop_StreetLamp"), "Modèle de Art/Models");
            Assert.IsNotNull(prefab.GetComponentInChildren<MeshCollider>(true), "Colliders COL_ du modèle");

            var light = prefab.GetComponentInChildren<Light>(true);
            Assert.IsNotNull(light);
            Assert.AreEqual(LightType.Spot, light.type);
            Assert.AreNotEqual(LightShadows.None, light.shadows);
            Assert.Greater(Vector3.Dot(light.transform.forward, Vector3.down), 0.99f, "Spot vers le sol");

            var flicker = prefab.GetComponent<LightFlicker>();
            Assert.IsNotNull(flicker);
            var so = new SerializedObject(flicker);
            Assert.IsNotNull(so.FindProperty("config").objectReferenceValue);
            Assert.AreEqual(light, so.FindProperty("lights").GetArrayElementAtIndex(0).objectReferenceValue);
            Assert.IsTrue(so.FindProperty("seedFromPosition").boolValue);
        }
    }
}
