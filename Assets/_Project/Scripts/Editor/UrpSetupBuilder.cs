using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
#if HARMONT_URP
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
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
        const float ShadowDistance = 40f;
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
            EditorUtility.SetDirty(renderer);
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
