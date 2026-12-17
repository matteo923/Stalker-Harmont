using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Réglages du brouillard volumétrique (VolumetricFogFeature), mélangés par le système de Volumes.
    /// Densité décroissante avec la hauteur, bruit animé, éclairage par les lumières de la scène.
    /// Les valeurs par défaut s'appliquent même sans Volume dans la scène.
    /// </summary>
    [Serializable]
    [VolumeComponentMenu("Harmont/Volumetric Fog")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class VolumetricFogVolume : VolumeComponent
    {
        [Tooltip("Coefficient d'extinction par mètre (0 = brouillard désactivé).")]
        public ClampedFloatParameter density = new ClampedFloatParameter(0.03f, 0f, 1f);

        [Tooltip("Couleur du brouillard (lumière diffusée vers la caméra).")]
        public ColorParameter color = new ColorParameter(new Color(0.42f, 0.45f, 0.44f), false, false, true);

        [Tooltip("Distance maximale parcourue par les rayons, en mètres (le ciel est placé à cette distance).")]
        public MinFloatParameter maxDistance = new MinFloatParameter(60f, 1f);

        [Tooltip("Nombre de pas de raymarching par pixel (départ décalé aléatoirement).")]
        public ClampedIntParameter steps = new ClampedIntParameter(32, 4, 128);

        [Tooltip("Résolution du raymarching, suréchantillonné ensuite selon la profondeur.")]
        public FogResolutionParameter resolution = new FogResolutionParameter(FogResolution.Half);

        [Tooltip("Hauteur (m) sous laquelle la densité est pleine.")]
        public FloatParameter baseHeight = new FloatParameter(0f);

        [Tooltip("Décroissance exponentielle de la densité au-dessus de la hauteur de base (1/m, 0 = uniforme).")]
        public MinFloatParameter heightFalloff = new MinFloatParameter(0.15f, 0f);

        [Tooltip("Échelle du bruit de densité (1/m : plus grand = volutes plus petites).")]
        public MinFloatParameter noiseScale = new MinFloatParameter(0.2f, 0f);

        [Tooltip("Intensité du bruit de densité (0 = densité lisse).")]
        public ClampedFloatParameter noiseStrength = new ClampedFloatParameter(0.6f, 0f, 1f);

        [Tooltip("Vitesse de défilement du bruit (m/s).")]
        public Vector3Parameter noiseWind = new Vector3Parameter(new Vector3(0.4f, 0.05f, 0.25f));

        [Tooltip("Intensité de la lumière principale diffusée par le brouillard.")]
        public MinFloatParameter mainLightScattering = new MinFloatParameter(1f, 0f);

        [Tooltip("Intensité des lumières locales (lampadaires, lampe torche) diffusée par le brouillard.")]
        public MinFloatParameter additionalLightsScattering = new MinFloatParameter(6f, 0f);

        [Tooltip("Anisotropie de Henyey-Greenstein (0 = isotrope, > 0 = vers l'avant, halo autour des sources).")]
        public ClampedFloatParameter anisotropy = new ClampedFloatParameter(0.3f, -0.9f, 0.9f);

        public bool IsActive() => active && density.value > 0f && steps.value > 0;
    }

    /// <summary>Réduction de la résolution du raymarching (diviseur de la taille de l'écran).</summary>
    public enum FogResolution
    {
        Full = 1,
        Half = 2,
        Quarter = 4,
    }

    [Serializable]
    public sealed class FogResolutionParameter : VolumeParameter<FogResolution>
    {
        public FogResolutionParameter(FogResolution value, bool overrideState = false)
            : base(value, overrideState) { }
    }
}
