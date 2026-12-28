using Harmont.Core.Rendering;
using Harmont.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Vérifie les préréglages Low et High (Low plus léger sur chaque réglage), leur liaison dans le HUD
    /// (GraphicsQuality, High par défaut, RetroResolution reliée) et l'ordre des scènes du build (rue en premier).
    /// </summary>
    public class GraphicsQualityTests
    {
        static QualityPreset Load(string path)
        {
            var preset = AssetDatabase.LoadAssetAtPath<QualityPreset>(path);
            Assert.IsNotNull(preset, $"{path} absent : relancer Tools/Harmont/Build HUD.");
            return preset;
        }

        [Test]
        public void LowIsLighterThanHigh()
        {
            QualityPreset low = Load(HudBuilder.LowPresetPath);
            QualityPreset high = Load(HudBuilder.HighPresetPath);

            Assert.AreEqual("Low", low.id);
            Assert.AreEqual("High", high.id);
            Assert.Less(RetroResolution.ScaleOf(low.renderScale), RetroResolution.ScaleOf(high.renderScale));
            Assert.Less(low.fogSteps, high.fogSteps);
            Assert.Greater((int)low.fogResolution, (int)high.fogResolution, "Diviseur de résolution du brouillard plus grand en Low.");
            Assert.Less(low.shadowDistance, high.shadowDistance);
            Assert.LessOrEqual(low.shadowCascades, high.shadowCascades);
            Assert.Less(low.mainLightShadowResolution, high.mainLightShadowResolution);
            Assert.Less(low.additionalLightsShadowResolution, high.additionalLightsShadowResolution);
        }

        [Test]
        public void HudPrefab_WiresGraphicsQualityWithHighByDefault()
        {
            var hud = AssetDatabase.LoadAssetAtPath<GameObject>(HudBuilder.PrefabPath);
            Assert.IsNotNull(hud, "HUD.prefab absent.");
            var quality = hud.GetComponentInChildren<GraphicsQuality>(true);
            Assert.IsNotNull(quality, "GraphicsQuality absent du HUD.");

            var so = new SerializedObject(quality);
            SerializedProperty presets = so.FindProperty("presets");
            Assert.AreEqual(2, presets.arraySize);
            Assert.AreEqual(Load(HudBuilder.LowPresetPath), presets.GetArrayElementAtIndex(0).objectReferenceValue);
            Assert.AreEqual(Load(HudBuilder.HighPresetPath), presets.GetArrayElementAtIndex(1).objectReferenceValue);
            Assert.AreEqual(1, so.FindProperty("defaultPreset").intValue, "High par défaut.");
            Assert.AreEqual(quality.GetComponent<RetroResolution>(), so.FindProperty("retroResolution").objectReferenceValue);
        }

        [Test]
        public void Build_StartsInHarmontStreet_WithDumpAndWithoutTestField()
        {
            Assert.AreEqual("Assets/_Project/Scenes/Harmont_Street.unity", BuildScript.SceneList[0]);
            CollectionAssert.Contains(BuildScript.SceneList, "Assets/_Project/Scenes/S1_IndustrialDump.unity");
            CollectionAssert.Contains(BuildScript.SceneList, "Assets/_Project/Scenes/World/Cell_7_3.unity");
            CollectionAssert.DoesNotContain(BuildScript.SceneList, "Assets/_Project/Scenes/AnomalyField.unity");
        }
    }
}
