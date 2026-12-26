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
    /// Crée (ou met à jour) le profil de post-traitement de nuit Settings/Volume_Harmont_Night.asset :
    /// grain, ACES, couleurs froides et désaturées, vignette, bloom faible, aberration chromatique.
    /// Réexécutable sans changer de GUID.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class NightVolumeBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Night Volume";

#if HARMONT_URP
        const string ProfilePath = "Assets/_Project/Settings/Volume_Harmont_Night.asset";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            var grain = GetOrAdd<FilmGrain>(profile);
            grain.type.Override(FilmGrainLookup.Medium1);
            grain.intensity.Override(0.35f);
            grain.response.Override(0.8f);

            var tonemapping = GetOrAdd<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var color = GetOrAdd<ColorAdjustments>(profile);
            color.saturation.Override(-25f);
            color.contrast.Override(12f);

            var whiteBalance = GetOrAdd<WhiteBalance>(profile);
            whiteBalance.temperature.Override(-25f);
            whiteBalance.tint.Override(5f);

            var vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.25f);
            vignette.smoothness.Override(0.4f);

            var bloom = GetOrAdd<Bloom>(profile);
            bloom.intensity.Override(0.3f);
            bloom.threshold.Override(1.1f);
            bloom.scatter.Override(0.6f);

            var aberration = GetOrAdd<ChromaticAberration>(profile);
            aberration.intensity.Override(0.05f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Night Volume : {ProfilePath} ({profile.components.Count} effets).");
        }

        // Composant existant réutilisé, sinon ajouté comme sous-asset du profil.
        internal static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component))
            {
                component.active = true;
                EditorUtility.SetDirty(component);
                return component;
            }

            component = profile.Add<T>();
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
#else
        [MenuItem(MenuPath)]
        public static void Run()
        {
            Debug.LogError("[Harmont] Build Night Volume : le package com.unity.render-pipelines.universal est absent. Arrêt.");
        }
#endif
    }
}
