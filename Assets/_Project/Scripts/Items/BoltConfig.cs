using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Réglages des boulons lancés : physique, modèle provisoire, taille du pool.</summary>
    [CreateAssetMenu(fileName = "BoltConfig", menuName = "Harmont/Items/Bolt Config")]
    public sealed class BoltConfig : ScriptableObject
    {
        [Header("Physique")]
        [Tooltip("Masse du boulon, en kg.")]
        [Min(0.001f)] public float mass = 0.05f;
        [Tooltip("Freinage linéaire de l'air.")]
        [Min(0f)] public float linearDamping = 0.05f;
        [Tooltip("Freinage angulaire.")]
        [Min(0f)] public float angularDamping = 0.5f;
        [Tooltip("Rebond (0 = mort, 1 = parfait).")]
        [Range(0f, 1f)] public float bounciness = 0.35f;
        [Tooltip("Frottement dynamique.")]
        [Range(0f, 1f)] public float dynamicFriction = 0.4f;
        [Tooltip("Frottement statique.")]
        [Range(0f, 1f)] public float staticFriction = 0.5f;
        [Tooltip("Layer des boulons.")]
        public string layerName = "Projectile";

        [Header("Impact (BoltImpact)")]
        [Tooltip("Rayon du bruit émis au premier choc d'un lancer, en m.")]
        [Min(0f)] public float impactNoiseRadius = 6f;
        [Tooltip("Vitesse d'impact minimale pour jouer un son, en m/s (en dessous : roulement silencieux).")]
        [Min(0f)] public float impactMinSpeed = 0.8f;
        [Tooltip("Vitesse d'impact donnant le volume et la hauteur maximaux, en m/s.")]
        [Min(0.01f)] public float impactFullSpeed = 12f;
        [Tooltip("Délai minimal entre deux sons d'un même boulon, en s (anti-rafale).")]
        [Min(0f)] public float impactSoundCooldown = 0.12f;
        [Tooltip("Volume à la vitesse minimale (x) et maximale (y).")]
        public Vector2 impactVolume = new Vector2(0.15f, 1f);
        [Tooltip("Hauteur à la vitesse minimale (x) et maximale (y).")]
        public Vector2 impactPitch = new Vector2(1.15f, 0.95f);
        [Tooltip("Variation aléatoire de hauteur (± fraction).")]
        [Range(0f, 0.5f)] public float impactPitchJitter = 0.06f;
        [Tooltip("Distance audio 3D sans atténuation, en m.")]
        [Min(0.01f)] public float impactAudioMinDistance = 1f;
        [Tooltip("Distance audio 3D maximale, en m.")]
        [Min(0.1f)] public float impactAudioMaxDistance = 25f;

        [Header("Modèle provisoire (cylindre)")]
        [Tooltip("Rayon du cylindre, en m.")]
        [Min(0.001f)] public float radius = 0.012f;
        [Tooltip("Longueur du cylindre, en m.")]
        [Min(0.002f)] public float length = 0.05f;

        [Header("Pool")]
        [Tooltip("Boulons actifs au maximum ; au-delà le plus ancien est recyclé.")]
        [Min(1)] public int maxActive = 40;

        [Header("Lancer chargé")]
        [Tooltip("Vitesse d'un appui bref, en m/s.")]
        [Min(0f)] public float minThrowSpeed = 7f;
        [Tooltip("Vitesse à charge complète, en m/s.")]
        [Min(0f)] public float maxThrowSpeed = 15f;
        [Tooltip("Durée de maintien pour atteindre la vitesse maximale, en s.")]
        [Min(0.01f)] public float chargeDuration = 1f;
        [Tooltip("Portée du rayon de visée depuis le centre de l'écran, en m.")]
        [Min(1f)] public float aimDistance = 100f;
        [Tooltip("Rotation aléatoire initiale maximale d'un lancer, en rad/s.")]
        [Min(0f)] public float throwSpin = 10f;
        [Tooltip("Lancer animé : délai maximal entre le relâchement et l'Animation Event du geste ; passé ce délai, "
            + "le boulon part quand même (Animator coupé), en s.")]
        [Min(0.05f)] public float throwReleaseTimeout = 1f;

        [Header("Ramassage au contact")]
        [Tooltip("Marge ajoutée au rayon de la capsule du joueur pour ramasser un boulon immobile en marchant dessus, en m.")]
        [Min(0f)] public float pickupMargin = 0.25f;

        [Header("Aperçu de trajectoire")]
        [Tooltip("Trace la trajectoire prévue pendant la charge (anomalies ignorées).")]
        public bool showPreview = true;
        [Tooltip("Durée simulée au maximum, en s.")]
        [Min(0.1f)] public float previewMaxTime = 2f;
        [Tooltip("Largeur du trait, en m.")]
        [Min(0.001f)] public float previewWidth = 0.02f;
        [Tooltip("Couleur du trait.")]
        public Color previewColor = new Color(1f, 0.85f, 0.4f, 0.6f);

        [Header("Test")]
        [Tooltip("Vitesse de lancement du menu de test, en m/s.")]
        [Min(0f)] public float testLaunchSpeed = 8f;
        [Tooltip("Angle de lancement au-dessus du regard caméra, en degrés.")]
        [Range(0f, 80f)] public float testLaunchPitch = 25f;
        [Tooltip("Rotation aléatoire initiale maximale, en rad/s.")]
        [Min(0f)] public float testSpin = 10f;
    }
}
