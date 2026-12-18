using UnityEngine;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Préréglage graphique appliqué par GraphicsQuality : échelle de rendu (RetroResolution),
    /// pas et résolution du brouillard volumétrique, ombres de l'asset URP actif.
    /// </summary>
    [CreateAssetMenu(fileName = "QualityPreset", menuName = "Harmont/Rendering/Quality Preset")]
    public sealed class QualityPreset : ScriptableObject
    {
        [Tooltip("Identifiant du préréglage (argument -quality, sauvegarde du choix), ex. Low, High.")]
        public string id = "High";

        [Header("Échelle de rendu")]
        [Tooltip("Échelle de rendu de la 3D, agrandie au plus proche voisin.")]
        public RetroScale renderScale = RetroScale.TwoThirds;

        [Header("Brouillard volumétrique")]
        [Tooltip("Pas de raymarching par pixel (remplace la valeur des Volumes de la scène).")]
        [Range(4, 128)] public int fogSteps = 32;
        [Tooltip("Résolution du raymarching.")]
        public FogResolution fogResolution = FogResolution.Half;

        [Header("Ombres")]
        [Tooltip("Distance d'affichage des ombres, en mètres.")]
        [Min(0f)] public float shadowDistance = 40f;
        [Tooltip("Nombre de cascades de la lumière principale (1 à 4).")]
        [Range(1, 4)] public int shadowCascades = 2;
        [Tooltip("Résolution de la carte d'ombres de la lumière principale (256 à 4096).")]
        public int mainLightShadowResolution = 2048;
        [Tooltip("Résolution de l'atlas d'ombres des lumières locales (256 à 4096).")]
        public int additionalLightsShadowResolution = 2048;
    }
}
