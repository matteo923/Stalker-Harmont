using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Réglages des effets de tir : flash de bouche, étincelles, marques et son d'impact (ShotEffects), douilles (CasingEjector).</summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Shot Effects", fileName = "ShotEffectsConfig")]
    public sealed class ShotEffectsConfig : ScriptableObject
    {
        [Header("Flash de bouche")]
        [Tooltip("Matériau du flash (particule additive).")]
        public Material flashMaterial;
        [Min(0.01f), Tooltip("Durée du flash (sprite et lumière), en secondes.")]
        public float flashDuration = 0.05f;
        [Min(0f), Tooltip("Taille du sprite de flash, en mètres.")]
        public float flashSize = 0.35f;
        [ColorUsage(false, true)] public Color flashColor = new Color(1f, 0.75f, 0.4f) * 2f;
        [Min(0f)] public float flashLightIntensity = 3f;
        [Range(0f, 1f), Tooltip("Part de cette intensité en tir automatique : une rafale ne doit pas aveugler ni faire stroboscope.")]
        public float automaticLightFactor = 0.15f;
        [Min(0f), Tooltip("Portée de la lumière du flash, en mètres.")]
        public float flashLightRange = 6f;

        [Header("Étincelles")]
        [Tooltip("Matériau des étincelles (particule additive étirée).")]
        public Material sparkMaterial;
        [Min(0)] public int sparksPerImpact = 8;
        [Min(0f), Tooltip("Vitesse initiale des étincelles, en m/s (min, max).")]
        public Vector2 sparkSpeed = new Vector2(2f, 6f);
        [Min(0.01f), Tooltip("Durée de vie d'une étincelle, en secondes (min, max).")]
        public Vector2 sparkLifetime = new Vector2(0.15f, 0.35f);
        [Min(0f)] public float sparkSize = 0.025f;
        [ColorUsage(false, true)] public Color sparkColor = new Color(1f, 0.6f, 0.25f) * 3f;
        [Min(0f), Tooltip("Gravité appliquée aux étincelles (multiplicateur).")]
        public float sparkGravity = 1f;
        [Min(1), Tooltip("Étincelles simultanées au plus (pool de particules).")]
        public int maxSparks = 256;

        [Header("Marques d'impact")]
        [Tooltip("Matériau des marques (quad transparent posé sur la surface).")]
        public Material decalMaterial;
        [Min(0.01f), Tooltip("Taille d'une marque, en mètres.")]
        public float decalSize = 0.08f;
        [Min(0f), Tooltip("Décalage le long de la normale, en mètres (évite le z-fighting).")]
        public float decalOffset = 0.004f;
        [Min(1), Tooltip("Marques en pool : la plus ancienne est reprise au-delà.")]
        public int decalPoolSize = 64;

        [Header("Son d'impact")]
        [Tooltip("Son d'une balle qui touche (vide : son provisoire).")]
        public AudioClip impactClip;
        [Range(0f, 1f)] public float impactVolume = 0.7f;
        [Range(0f, 0.5f), Tooltip("Variation au hasard de la hauteur d'un impact à l'autre.")]
        public float impactPitchJitter = 0.15f;
        [Min(0.1f), Tooltip("Distance de plein volume, en mètres.")]
        public float impactMinDistance = 2f;
        [Min(0.1f), Tooltip("Distance où l'atténuation s'arrête, en mètres.")]
        public float impactMaxDistance = 40f;
        [Min(1), Tooltip("Sources en pool : la plus ancienne est reprise au-delà.")]
        public int impactSourcePoolSize = 6;

        [Header("Douilles")]
        [Tooltip("Matériau des douilles (laiton).")]
        public Material casingMaterial;
        [Tooltip("Surfaces où elles rebondissent.")]
        public LayerMask casingSurfaces = 1;
        [Min(0.1f), Tooltip("Grossissement par rapport à la taille réelle, pour rester visible à la troisième personne.")]
        public float casingScale = 1.4f;
        [Tooltip("Vitesse d'éjection dans le repère de l'arme (droite, haut, avant), en m/s.")]
        public Vector3 casingVelocity = new Vector3(2f, 1.6f, 0.3f);
        [Tooltip("Variation au hasard de cette vitesse, en m/s.")]
        public Vector3 casingVelocityJitter = new Vector3(0.5f, 0.4f, 0.4f);
        [Min(0f), Tooltip("Rotation maximale en vol, en degrés par seconde.")]
        public float casingSpin = 1500f;
        [Range(0f, 0.9f), Tooltip("Part de la vitesse rendue par un rebond.")]
        public float casingBounce = 0.35f;
        [Min(1f), Tooltip("Douille retirée si elle tombe de plus que cela sous le tireur, en mètres.")]
        public float casingMaxFall = 30f;
        [Min(1), Tooltip("Douilles en pool : la plus ancienne est reprise au-delà.")]
        public int casingPoolSize = 40;
        [Tooltip("Son d'une douille qui touche le sol (vide : son provisoire).")]
        public AudioClip casingClip;
        [Range(0f, 1f)] public float casingVolume = 0.35f;
        [Range(0f, 0.5f), Tooltip("Variation au hasard de la hauteur d'une douille à l'autre.")]
        public float casingPitchJitter = 0.15f;
        [Min(0.1f), Tooltip("Distance où l'atténuation s'arrête, en mètres.")]
        public float casingMaxDistance = 15f;

        void OnValidate()
        {
            if (sparkSpeed.y < sparkSpeed.x) sparkSpeed.y = sparkSpeed.x;
            if (sparkLifetime.y < sparkLifetime.x) sparkLifetime.y = sparkLifetime.x;
        }
    }
}
