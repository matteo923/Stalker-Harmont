using System.Collections;
using System.Reflection;
using Harmont.Core.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Harmont.Tests
{
    /// <summary>
    /// GraphicsQuality en jeu : le préréglage choisi règle l'échelle de rendu, les ombres de l'asset URP et
    /// les pas du brouillard (Volume prioritaire) ; tout est restauré à la destruction.
    /// </summary>
    public class GraphicsQualityPlayModeTests
    {
        static QualityPreset Preset(string id, RetroScale scale, int steps, FogResolution resolution, float distance, int cascades, int shadowRes)
        {
            var preset = ScriptableObject.CreateInstance<QualityPreset>();
            preset.id = id;
            preset.renderScale = scale;
            preset.fogSteps = steps;
            preset.fogResolution = resolution;
            preset.shadowDistance = distance;
            preset.shadowCascades = cascades;
            preset.mainLightShadowResolution = shadowRes;
            preset.additionalLightsShadowResolution = shadowRes;
            return preset;
        }

        static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        static VolumetricFogVolume FogStack()
        {
            VolumeStack stack = VolumeManager.instance.stack;
            VolumeManager.instance.Update(stack, null, ~0);
            return stack.GetComponent<VolumetricFogVolume>();
        }

        [UnityTest]
        public IEnumerator SelectingPresets_AppliesAndRestores()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Assert.IsNotNull(asset, "Asset URP actif requis.");
            float savedDistance = asset.shadowDistance;
            float savedScale = asset.renderScale;
            int savedCascades = asset.shadowCascadeCount;

            QualityPreset low = Preset("Low", RetroScale.Half, 16, FogResolution.Quarter, 13f, 1, 1024);
            QualityPreset high = Preset("High", RetroScale.TwoThirds, 32, FogResolution.Half, 37f, 2, 2048);

            var go = new GameObject("GraphicsQualityTest");
            go.SetActive(false);
            var retro = go.AddComponent<RetroResolution>();
            var quality = go.AddComponent<GraphicsQuality>();
            SetField(quality, "presets", new[] { low, high });
            SetField(quality, "defaultPreset", 1);
            SetField(quality, "retroResolution", retro);
            go.SetActive(true);
            yield return null;

            Assert.AreEqual("High", quality.Current.id);
            Assert.AreEqual(37f, asset.shadowDistance, 1e-4f);
            Assert.AreEqual(0.66f, asset.renderScale, 1e-4f);
            Assert.AreEqual(32, FogStack().steps.value);

            quality.Select(quality.IndexOf("low"), false);
            yield return null;

            Assert.AreEqual(13f, asset.shadowDistance, 1e-4f);
            Assert.AreEqual(1, asset.shadowCascadeCount);
            Assert.AreEqual(1024, asset.mainLightShadowmapResolution);
            Assert.AreEqual(0.5f, asset.renderScale, 1e-4f);
            VolumetricFogVolume fog = FogStack();
            Assert.AreEqual(16, fog.steps.value);
            Assert.AreEqual(FogResolution.Quarter, fog.resolution.value);

            Object.Destroy(go);
            yield return null;

            Assert.AreEqual(savedDistance, asset.shadowDistance, 1e-4f);
            Assert.AreEqual(savedScale, asset.renderScale, 1e-4f);
            Assert.AreEqual(savedCascades, asset.shadowCascadeCount);
            Object.Destroy(low);
            Object.Destroy(high);
        }
    }
}
