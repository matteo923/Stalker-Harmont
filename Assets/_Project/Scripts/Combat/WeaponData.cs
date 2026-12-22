using Harmont.Items;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Jeu d'animations du haut du corps d'une arme (valeur du paramètre Weapon de AC_Player).</summary>
    public enum WeaponAnimationSet
    {
        None = 0,
        Pistol = 1,
        Rifle = 2,
    }

    /// <summary>Définition d'une arme à feu : dégâts, cadence, chargeur, rechargement, précision, recul, portée, bruit, munition et animations.</summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Weapon", fileName = "Weapon")]
    public class WeaponData : ScriptableObject
    {
        [SerializeField, Tooltip("Identifiant unique, stable (utilisé par les sauvegardes).")]
        string id;
        [SerializeField] string displayName;
        [SerializeField, TextArea(3, 10)] string description;

        [SerializeField, Tooltip("Équilibrage global du combat (vide : valeurs de l'arme telles quelles).")]
        CombatBalance balance;

        [Header("Tir")]
        [SerializeField, Min(0f), Tooltip("Dégâts d'un plomb (ou d'une balle) au contact, avant atténuation par la distance.")]
        float damage = 20f;
        [SerializeField, Min(1), Tooltip("Plombs tirés à chaque coup (1 pour une balle).")]
        int pelletsPerShot = 1;
        [SerializeField, Min(1f), Tooltip("Cadence de tir, en coups par minute.")]
        float fireRateRpm = 300f;
        [SerializeField, Tooltip("Sélecteur de tir : l'arme propose le tir automatique (détente tenue) en plus du coup par coup.")]
        bool automatic;
        [SerializeField, Min(0f), Tooltip("Portée utile, en mètres : au-delà, le tir ne touche plus.")]
        float range = 50f;
        [SerializeField, Min(0f), Tooltip("Rayon où le coup de feu s'entend (NoiseEmitted), en mètres.")]
        float noiseRadius = 40f;
        [SerializeField, Tooltip("Son d'un coup (vide : son provisoire).")]
        AudioClip shotClip;

        [Header("Chargeur")]
        [SerializeField, Min(1), Tooltip("Coups par chargeur.")]
        int magazineSize = 8;
        [SerializeField, Min(0f), Tooltip("Durée d'un rechargement complet, en secondes. Rechargement animé : délai de secours, "
            + "si l'Animation Event du clip n'arrive pas (le garder un peu au-delà de l'instant où l'arme est prête).")]
        float reloadTime = 2f;
        [SerializeField, Tooltip("Munition consommée (une unité par coup).")]
        ItemData ammo;

        [Header("Précision")]
        [SerializeField, Min(0f), Tooltip("Demi-angle du cône de dispersion, en degrés.")]
        float spreadDegrees = 1f;
        [SerializeField, Min(0f), Tooltip("Relèvement de la visée à chaque coup, en degrés.")]
        float recoilVertical = 1f;
        [SerializeField, Min(0f), Tooltip("Écart latéral maximal de la visée à chaque coup (tiré au hasard des deux côtés), en degrés.")]
        float recoilHorizontal = 0.3f;
        [SerializeField, Min(0.01f), Tooltip("Retour progressif de la visée après le recul : constante de temps, en secondes (≈ 63 % du recul résorbé).")]
        float recoilRecoveryTime = 0.15f;

        [Header("Animations")]
        [SerializeField, Tooltip("Visée, tir et rechargement joués par la couche haut du corps (AC_Player).")]
        WeaponAnimationSet animationSet = WeaponAnimationSet.Pistol;

        [Header("Tenue (WeaponAimRig)")]
        [SerializeField, Tooltip("Poignet gauche dans le repère de l'arme (origine à la poignée, avant = canon), en mètres.")]
        Vector3 supportHandPosition = new Vector3(-0.05f, -0.01f, -0.08f);
        [SerializeField, Tooltip("Orientation de la main gauche dans le repère de l'arme (avant = doigts, haut = pouce), en degrés.")]
        Vector3 supportHandEuler;
        [SerializeField, Tooltip("Place de l'arme en visée horizontale, depuis l'épaule droite (droite, haut, avant du personnage), en mètres.")]
        Vector3 aimPosition = new Vector3(-0.08f, 0.1f, 0.45f);
        [SerializeField, Min(0f), Tooltip("Recul de l'arme dans les mains à chaque coup, en mètres (résorbé avec recoilRecoveryTime).")]
        float recoilKick = 0.015f;
        [SerializeField, Tooltip("Chargeur retiré, rangé puis remplacé pendant le clip de rechargement (MagazineSwap).")]
        MagazineChange magazineChange;

        [Header("Douille (CasingEjector)")]
        [SerializeField, Tooltip("Fenêtre d'éjection dans le repère de l'arme, en mètres.")]
        Vector3 casingPort = new Vector3(0.015f, 0.05f, 0.05f);
        [SerializeField, Tooltip("Rayon et longueur de la douille, en mètres (rayon nul : pas de douille).")]
        Vector2 casingSize = new Vector2(0.005f, 0.018f);

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public CombatBalance Balance => balance;
        /// <summary>Dégâts d'un plomb, avant l'équilibrage (voir <see cref="DamageFor"/>).</summary>
        public float Damage => damage;
        /// <summary>Dégâts d'un plomb tiré par ce camp, multiplicateur de <see cref="CombatBalance"/> compris.</summary>
        public float DamageFor(CombatSide side) => balance != null ? damage * balance.DamageMultiplier(side) : damage;
        public int PelletsPerShot => pelletsPerShot;
        public float FireRateRpm => fireRateRpm;
        /// <summary>Délai minimal entre deux coups, en secondes, avant l'équilibrage.</summary>
        public float SecondsPerShot => 60f / fireRateRpm;
        /// <summary>Délai minimal entre deux coups de ce camp, multiplicateur de <see cref="CombatBalance"/> compris.</summary>
        public float SecondsPerShotFor(CombatSide side) =>
            balance != null ? SecondsPerShot / balance.FireRateMultiplier(side) : SecondsPerShot;
        /// <summary>Vrai si l'arme peut tirer en automatique (mode choisi dans WeaponController).</summary>
        public bool SupportsAutomatic => automatic;
        public float Range => range;
        /// <summary>Rayon où le coup de feu s'entend, en mètres.</summary>
        public float NoiseRadius => noiseRadius;
        /// <summary>Son d'un coup (null : provisoire, voir <see cref="ShotAudio"/>).</summary>
        public AudioClip ShotClip => shotClip;
        public int MagazineSize => magazineSize;
        public float ReloadTime => reloadTime;
        public ItemData Ammo => ammo;
        public float SpreadDegrees => spreadDegrees;
        public float RecoilVertical => recoilVertical;
        public float RecoilHorizontal => recoilHorizontal;
        public float RecoilRecoveryTime => recoilRecoveryTime;
        public WeaponAnimationSet AnimationSet => animationSet;
        public Vector3 SupportHandPosition => supportHandPosition;
        public Quaternion SupportHandRotation => Quaternion.Euler(supportHandEuler);
        public Vector3 AimPosition => aimPosition;
        public float RecoilKick => recoilKick;
        public MagazineChange MagazineChange => magazineChange;
        public Vector3 CasingPort => casingPort;
        public Vector2 CasingSize => casingSize;

        void OnValidate()
        {
            if (id != null) id = id.Trim();
            damage = Mathf.Max(0f, damage);
            pelletsPerShot = Mathf.Max(1, pelletsPerShot);
            fireRateRpm = Mathf.Max(1f, fireRateRpm);
            range = Mathf.Max(0f, range);
            noiseRadius = Mathf.Max(0f, noiseRadius);
            magazineSize = Mathf.Max(1, magazineSize);
            reloadTime = Mathf.Max(0f, reloadTime);
            spreadDegrees = Mathf.Max(0f, spreadDegrees);
            recoilVertical = Mathf.Max(0f, recoilVertical);
            recoilHorizontal = Mathf.Max(0f, recoilHorizontal);
            recoilRecoveryTime = Mathf.Max(0.01f, recoilRecoveryTime);
        }
    }
}
