using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
#if HARMONT_URP
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Harmont.Core.Rendering;
#endif

namespace Harmont.Editor
{
    /// <summary>
    /// Crée (ou met à jour) l'asset URP du projet et son Renderer, puis l'assigne
    /// dans Graphics et dans tous les niveaux de Quality. Réexécutable.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class UrpSetupBuilder
    {
        const string MenuPath = "Tools/Harmont/Setup URP";

#if HARMONT_URP
        const string SettingsFolder = "Assets/_Project/Settings";
        const string AssetPath = SettingsFolder + "/Harmont_URP.asset";
        const string RendererPath = SettingsFolder + "/Harmont_URP_Renderer.asset";
        const string VolumetricFogShaderPath = "Assets/_Project/Shaders/VolumetricFog.shader";
        const float ShadowDistance = 40f;
        const float DecalDistance = 60f;
        static readonly string PostProcessDataPath =
            UniversalRenderPipelineAsset.packagePath + "/Runtime/Data/PostProcessData.asset";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            UniversalRendererData renderer = LoadOrCreateRenderer();
            UniversalRenderPipelineAsset asset = LoadOrCreateAsset(renderer);

            ConfigureRenderer(renderer);
            ConfigureAsset(asset, renderer);
            AssignGraphics(asset);
            AssignQualityLevels(asset);

            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Setup URP : {AssetPath} assigné (Graphics + {QualitySettings.count} niveau(x) de Quality).");
        }

        static UniversalRendererData LoadOrCreateRenderer()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer != null)
                return renderer;

            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, RendererPath);
            return renderer;
        }

        static UniversalRenderPipelineAsset LoadOrCreateAsset(UniversalRendererData renderer)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
            if (asset != null)
                return asset;

            asset = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(asset, AssetPath);
            return asset;
        }

        static void ConfigureRenderer(UniversalRendererData renderer)
        {
            renderer.renderingMode = RenderingMode.ForwardPlus;
            if (renderer.postProcessData == null)
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            AddVolumetricFog(renderer);
            AddDecals(renderer);
            EditorUtility.SetDirty(renderer);
        }

        // Brouillard volumétrique : une seule instance, sous-asset du Renderer, shader référencé.
        static void AddVolumetricFog(UniversalRendererData renderer)
        {
            var fog = renderer.rendererFeatures.Find(f => f is VolumetricFogFeature) as VolumetricFogFeature;
            if (fog == null)
            {
                fog = ScriptableObject.CreateInstance<VolumetricFogFeature>();
                fog.name = "VolumetricFog";
                AssetDatabase.AddObjectToAsset(fog, renderer);
                renderer.rendererFeatures.Add(fog);
            }

            fog.shader = AssetDatabase.LoadAssetAtPath<Shader>(VolumetricFogShaderPath);
            fog.SetActive(true);
            EditorUtility.SetDirty(fog);

            UpdateFeatureMap(renderer);
        }

        // Décalques (sang) : dessinés après l’opaque, sans prépasse de normales.
        static void AddDecals(UniversalRendererData renderer)
        {
            var decals = renderer.rendererFeatures.Find(f => f is DecalRendererFeature) as DecalRendererFeature;
            if (decals == null)
            {
                decals = ScriptableObject.CreateInstance<DecalRendererFeature>();
                decals.name = "Decals";
                AssetDatabase.AddObjectToAsset(decals, renderer);
                renderer.rendererFeatures.Add(decals);
            }

            var so = new SerializedObject(decals);
            so.FindProperty("m_Settings.technique").intValue = 2; // ScreenSpace (énumération interne à URP)
            so.FindProperty("m_Settings.maxDrawDistance").floatValue = DecalDistance;
            so.ApplyModifiedPropertiesWithoutUndo();
            decals.SetActive(true);
            EditorUtility.SetDirty(decals);
            UpdateFeatureMap(renderer);
        }

        // Table des identifiants locaux tenue par URP pour retrouver chaque feature.
        static void UpdateFeatureMap(UniversalRendererData renderer)
        {
            var so = new SerializedObject(renderer);
            SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
            map.arraySize = renderer.rendererFeatures.Count;
            for (int i = 0; i < renderer.rendererFeatures.Count; i++)
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i], out _, out long localId);
                map.GetArrayElementAtIndex(i).longValue = localId;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            renderer.SetDirty();
        }

        static void ConfigureAsset(UniversalRenderPipelineAsset asset, UniversalRendererData renderer)
        {
            asset.supportsHDR = true;
            asset.shadowDistance = ShadowDistance;

            // Setters internes côté URP : passage par les propriétés sérialisées.
            var so = new SerializedObject(asset);
            SerializedProperty list = so.FindProperty("m_RendererDataList");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            so.FindProperty("m_DefaultRendererIndex").intValue = 0;
            so.FindProperty("m_MainLightRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
            so.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            so.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
            so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = true;
            so.FindProperty("m_SoftShadowsSupported").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(asset);
        }

        static void AssignGraphics(UniversalRenderPipelineAsset asset)
        {
            if (GraphicsSettings.defaultRenderPipeline != asset)
                GraphicsSettings.defaultRenderPipeline = asset;
        }

        static void AssignQualityLevels(UniversalRenderPipelineAsset asset)
        {
            var quality = new SerializedObject(
                AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            SerializedProperty levels = quality.FindProperty("m_QualitySettings");

            for (int i = 0; i < levels.arraySize; i++)
                levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline")
                    .objectReferenceValue = asset;

            quality.ApplyModifiedPropertiesWithoutUndo();
        }
#else
        [MenuItem(MenuPath)]
        public static void Run()
        {
            Debug.LogError("[Harmont] Setup URP : le package com.unity.render-pipelines.universal est absent. Arrêt.");
        }
#endif
    }
}
