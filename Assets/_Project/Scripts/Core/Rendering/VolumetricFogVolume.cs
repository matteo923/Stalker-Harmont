using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Réglages du brouillard volumétrique (VolumetricFogFeature), mélangés par le système de Volumes.
    /// Base : densité uniforme. Les valeurs par défaut s'appliquent même sans Volume dans la scène.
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

        [Tooltip("Nombre de pas de raymarching par pixel.")]
        public ClampedIntParameter steps = new ClampedIntParameter(32, 4, 128);

        public bool IsActive() => active && density.value > 0f && steps.value > 0;
    }
}
