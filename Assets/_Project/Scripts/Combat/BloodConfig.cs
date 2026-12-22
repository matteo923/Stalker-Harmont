using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Réglages du sang (<see cref="BloodEffects"/>), communs au joueur et aux PNJ.</summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Blood Config", fileName = "BloodConfig")]
    public sealed class BloodConfig : ScriptableObject
    {
        [Header("Giclée à l'impact")]
        [Tooltip("Matériau des gouttes (particule éclairée par la scène).")]
        public Material sprayMaterial;
        [Min(0)] public int dropsPerHit = 45;
        [Tooltip("Vitesse des gouttes, en m/s (min, max).")]
        public Vector2 dropSpeed = new(1f, 5f);
        [Tooltip("Durée de vie d'une goutte, en secondes (min, max).")]
        public Vector2 dropLifetime = new(0.25f, 0.6f);
        [Tooltip("Taille d'une goutte, en mètres (min, max).")]
        public Vector2 dropSize = new(0.018f, 0.055f);
        [Range(0f, 1f), Tooltip("Part des gouttes qui repartent vers le tireur.")]
        public float backSpray = 0.25f;

        [Header("Éclaboussures au sol et aux murs")]
        [Tooltip("Matériaux de décalque, tirés au hasard.")]
        public Material[] splatMaterials = System.Array.Empty<Material>();
        [Min(0)] public int splatsPerHit = 5;
        [Tooltip("Taille d'une éclaboussure, en mètres (min, max).")]
        public Vector2 splatSize = new(0.25f, 0.9f);
        [Range(0f, 80f), Tooltip("Ouverture du cône derrière la blessure, en degrés.")]
        public float splatSpread = 35f;
        [Min(0.1f), Tooltip("Distance maximale (m) d'une éclaboussure derrière la victime.")]
        public float splatRange = 2.2f;
        [Min(1), Tooltip("Éclaboussures par personnage : la plus ancienne est reprise au-delà.")]
        public int splatPoolSize = 30;
        [Tooltip("Surfaces tachées.")]
        public LayerMask surfaces = 1;

        [Header("Taches sur le corps")]
        public Material stainMaterial;
        [Tooltip("Taille d'une tache, en mètres (min, max) : elle s'étend de l'une à l'autre.")]
        public Vector2 stainSize = new(0.18f, 0.48f);
        [Min(0.01f), Tooltip("Secondes pour imbiber le tissu.")]
        public float stainDuration = 4f;
        [Min(1), Tooltip("Taches par personnage : la plus ancienne est reprise au-delà.")]
        public int stainPoolSize = 8;

        [Header("Flaque sous le cadavre")]
        public Material poolMaterial;
        [Tooltip("Diamètre final, en mètres (min, max).")]
        public Vector2 poolSize = new(0.9f, 1.4f);
        [Min(0f), Tooltip("Secondes après la mort avant qu'elle apparaisse.")]
        public float poolDelay = 0.7f;
        [Min(0.01f), Tooltip("Secondes pour atteindre sa taille finale.")]
        public float poolDuration = 9f;

        [Min(1f), Tooltip("Distance (m) au-delà de laquelle le sang n'est plus dessiné.")]
        public float drawDistance = 40f;
    }
}
