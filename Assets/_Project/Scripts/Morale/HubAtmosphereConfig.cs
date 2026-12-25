using UnityEngine;

namespace Harmont.Morale
{
    /// <summary>
    /// Réglages de l'atmosphère du bar selon la morale (HubAtmosphereController) : étalonnage chaleureux et terne,
    /// scores où chacun est complet, musique et sons de la salle. Entre les deux, à la morale de départ, l'image du bar est inchangée.
    /// </summary>
    [CreateAssetMenu(fileName = "HubAtmosphereConfig", menuName = "Harmont/Morale/Hub Atmosphere Config")]
    public sealed class HubAtmosphereConfig : ScriptableObject
    {
        [Header("Morale")]
        [Tooltip("Score où l'ambiance chaleureuse est complète ; elle commence au-dessus de la morale de départ.")]
        public float warmFullScore = 80f;
        [Tooltip("Score où l'ambiance terne est complète ; elle commence en dessous de la morale de départ.")]
        public float dullFullScore = 20f;
        [Tooltip("Vitesse de la transition, en unités par seconde (1 = de neutre à complet).")]
        [Min(0.01f)] public float fadeSpeed = 0.25f;

        [Header("Morale haute : chaleureux")]
        [Range(-100f, 100f)] public float warmTemperature = 12f;
        [Range(-100f, 100f)] public float warmSaturation = 6f;
        [Tooltip("Exposition ajoutée, en EV.")]
        public float warmExposure = 0.12f;

        [Header("Morale basse : terne")]
        [Range(-100f, 100f)] public float dullTemperature = -10f;
        [Range(-100f, 100f)] public float dullSaturation = -30f;
        [Tooltip("Exposition ajoutée, en EV.")]
        public float dullExposure = -0.2f;

        [Header("Musique")]
        [Tooltip("Musique du bar, en boucle ; vide : valse provisoire de PlaceholderAudio.")]
        public AudioClip music;
        [Range(0f, 1f)] public float musicVolume = 0.35f;
        [Tooltip("Hauteur de la musique à morale basse (1 = normale ; 0,92 = environ un demi-ton et demi plus grave).")]
        [Range(0.5f, 1f)] public float dullMusicPitch = 0.92f;

        [Header("Ambiance sonore (vide : son provisoire de PlaceholderAudio)")]
        [Tooltip("Murmures des clients, en boucle, dans toute la salle.")]
        public AudioClip murmur;
        [Range(0f, 1f)] public float murmurVolume = 0.35f;
        [Tooltip("Verres qui tintent, en boucle, au comptoir.")]
        public AudioClip glasses;
        [Range(0f, 1f)] public float glassesVolume = 0.25f;
        [Tooltip("Radio, en boucle, derrière le comptoir.")]
        public AudioClip radio;
        [Range(0f, 1f)] public float radioVolume = 0.3f;
        [Tooltip("Distance où les verres et la radio s'éteignent, en mètres.")]
        [Min(2f)] public float ambienceRange = 14f;

        [Header("Volume")]
        [Tooltip("Priorité du Volume dédié : au-dessus du bar (10), sous le retour des dégâts (100).")]
        public float volumePriority = 20f;
    }
}
