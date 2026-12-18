using UnityEngine;

namespace Harmont.Places
{
    /// <summary>
    /// Réglages d'une enseigne néon (NeonSign) : couleur et intensité des tubes, gabarit des lettres,
    /// lueur, lumières projetées sur la façade et la rue, grésillement et coupures.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Places/Neon Sign Config", fileName = "NeonSignConfig")]
    public sealed class NeonSignConfig : ScriptableObject
    {
        [Header("Tubes")]
        [Tooltip("Couleur du gaz (sRGB).")]
        public Color color = new Color(1f, 0.12f, 0.2f);
        [Tooltip("Multiplicateur HDR de l'émission des tubes (au-dessus de 1 : bloom).")]
        [Min(0f)] public float emissionIntensity = 6f;
        [Tooltip("Part de blanc au coeur du tube (la lueur garde la couleur pure).")]
        [Range(0f, 1f)] public float coreWhiteness = 0.35f;
        [Tooltip("Rayon d'un tube, en mètres.")]
        [Min(0.002f)] public float tubeRadius = 0.022f;
        [Tooltip("Faces autour d'un tube (rendu rétro : peu).")]
        [Range(3, 16)] public int tubeSides = 6;

        [Header("Lettres")]
        [Tooltip("Hauteur des capitales, en mètres.")]
        [Min(0.05f)] public float letterHeight = 0.7f;
        [Tooltip("Largeur maximale du texte, en mètres : au-delà les lettres sont réduites.")]
        [Min(0.1f)] public float maxWidth = 4.6f;
        [Tooltip("Espace entre deux lettres, en unités de grille (une lettre fait 4 x 6).")]
        [Min(0f)] public float letterSpacing = 1.4f;

        [Header("Lueur")]
        [Tooltip("Rayon de la gaine de lueur autour des tubes, en mètres.")]
        [Min(0.01f)] public float glowRadius = 0.12f;
        [Tooltip("Intensité HDR de la lueur (trame opaque adoucie par le bloom).")]
        [Min(0f)] public float glowIntensity = 3f;
        [Tooltip("Décroissance de la lueur vers ses bords (plus grand = plus serrée).")]
        [Min(0.1f)] public float glowFalloff = 1.5f;

        [Header("Lumières projetées")]
        [Min(0f)] public float lightIntensity = 2.5f;
        [Min(0.1f)] public float lightRange = 7f;
        [Tooltip("Distance des lumières devant les tubes, en mètres.")]
        public float lightForward = 0.3f;

        [Header("Grésillement et coupures (en jeu)")]
        [Tooltip("Variation permanente de l'intensité (0 = stable).")]
        [Range(0f, 0.5f)] public float buzzAmount = 0.04f;
        [Tooltip("Vitesse du grésillement (Hz).")]
        [Min(0f)] public float buzzSpeed = 17f;
        [Tooltip("Probabilité par seconde d'une coupure.")]
        [Min(0f)] public float flickerChancePerSecond = 0.08f;
        [Tooltip("Durée d'une coupure, en secondes.")]
        [Min(0.01f)] public float flickerDuration = 0.35f;
        [Tooltip("Intensité au plus bas d'une coupure (0 = éteint).")]
        [Range(0f, 1f)] public float flickerMinLevel = 0.08f;

        /// <summary>Change à chaque modification dans l'inspecteur : les enseignes se reconstruisent.</summary>
        public int Revision { get; private set; }

        /// <summary>Levé quand l'asset est modifié dans l'Editor (inspecteur, SerializedObject).</summary>
        public event System.Action Changed;

        void OnValidate()
        {
            Revision++;
            Changed?.Invoke();
        }
    }
}
