using Harmont.Combat;
using Harmont.Morale;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Compteur de munitions de combat, style PS1 (gros chiffres pleins, contour dur), en bas à droite :
    /// chargeur / réserve de l'arme en main (WeaponController.AmmoInMagazine, ReserveAmmo), affiché seulement
    /// en visée arme en main, comme le réticule (Crosshair). Arme à sélecteur : le mode de tir (AUTO, SEMI) précède
    /// les chiffres. Morale sous le seuil d'instabilité de MoralConfig
    /// (MoralManager.IsUnstable) : le compteur vacille parfois (opacité et position tremblées quelques instants),
    /// les chiffres restant justes.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class CombatHUD : MonoBehaviour
    {
        [Tooltip("Arme suivie ; cherchée dans la scène si vide.")]
        [SerializeField] WeaponController weapon;
        [Tooltip("Format du compteur : {0} = chargeur, {1} = réserve.")]
        [SerializeField] string ammoFormat = "{0:00}<size=30> / {1:000}</size>";
        [Tooltip("Mode de tir affiché devant le compteur, arme à sélecteur seulement : {0} = nom du mode, {1} = compteur.")]
        [SerializeField] string fireModeFormat = "<size=26>{0}</size>  {1}";
        [SerializeField] string automaticName = "AUTO";
        [SerializeField] string semiAutomaticName = "SEMI";
        [SerializeField] Color normalColor = new Color(0.86f, 0.80f, 0.58f, 1f);
        [Tooltip("Couleur chargeur vide.")]
        [SerializeField] Color emptyColor = new Color(0.85f, 0.22f, 0.16f, 1f);

        [Header("Vacillement (morale instable)")]
        [Tooltip("Intervalle moyen entre deux vacillements, en secondes.")]
        [SerializeField, Min(0.1f)] float flickerMeanInterval = 4f;
        [Tooltip("Durée d'un vacillement, en secondes.")]
        [SerializeField, Min(0.01f)] float flickerDuration = 0.35f;
        [Tooltip("Opacité minimale pendant un vacillement.")]
        [SerializeField, Range(0f, 1f)] float flickerMinAlpha = 0.1f;
        [Tooltip("Décalage maximal pendant un vacillement, en pixels de référence.")]
        [SerializeField, Min(0f)] float flickerJitter = 3f;

        const float SearchInterval = 1f;

        Text _label;
        RectTransform _rect;
        Vector2 _basePosition;
        int _shownMagazine = -1, _shownReserve = -1;
        string _shownMode;
        float _nextSearch;
        float _nextFlicker;
        float _flickerEnd;

        /// <summary>Vrai si le compteur est affiché (visée, arme en main).</summary>
        public bool IsShown => _label != null && _label.enabled;
        /// <summary>Chargeur affiché.</summary>
        public int ShownMagazine => _shownMagazine;
        /// <summary>Réserve affichée.</summary>
        public int ShownReserve => _shownReserve;
        /// <summary>Mode de tir affiché (null : arme sans sélecteur).</summary>
        public string ShownFireMode => _shownMode;
        /// <summary>Vrai pendant un vacillement.</summary>
        public bool IsFlickering => Time.unscaledTime < _flickerEnd;
        public string LabelText => _label != null ? _label.text : string.Empty;
        public string AmmoFormat => ammoFormat;

        void Awake()
        {
            _label = GetComponent<Text>();
            _label.enabled = false;
            _rect = (RectTransform)transform;
            _basePosition = _rect.anchoredPosition;
        }

        void Start()
        {
            if (weapon == null) weapon = FindAnyObjectByType<WeaponController>();
            ScheduleFlicker();
        }

        void OnDisable() => ResetFlicker();

        void LateUpdate()
        {
            if (weapon == null && Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + SearchInterval;
                weapon = FindAnyObjectByType<WeaponController>();
            }

            bool visible = weapon != null && weapon.isActiveAndEnabled && weapon.HasWeapon && weapon.IsAiming;
            if (_label.enabled != visible) _label.enabled = visible;
            if (!visible)
            {
                ResetFlicker();
                return;
            }

            string mode = !weapon.Weapon.SupportsAutomatic ? null : weapon.IsAutomatic ? automaticName : semiAutomaticName;
            Refresh(weapon.AmmoInMagazine, weapon.ReserveAmmo, mode);
            UpdateFlicker();
        }

        void Refresh(int magazine, int reserve, string mode)
        {
            if (magazine == _shownMagazine && reserve == _shownReserve && mode == _shownMode) return;
            _shownMagazine = magazine;
            _shownReserve = reserve;
            _shownMode = mode;
            string ammo = string.Format(ammoFormat, magazine, reserve);
            _label.text = mode == null ? ammo : string.Format(fireModeFormat, mode, ammo);
        }

        void UpdateFlicker()
        {
            MoralManager moral = MoralManager.Instance;
            if (moral == null || !moral.IsUnstable)
            {
                ResetFlicker();
                ScheduleFlicker();
                return;
            }

            float now = Time.unscaledTime;
            if (now >= _flickerEnd && now >= _nextFlicker)
            {
                _flickerEnd = now + flickerDuration;
                ScheduleFlicker();
            }

            Color color = _shownMagazine > 0 ? normalColor : emptyColor;
            if (IsFlickering)
            {
                color.a *= Random.value < 0.3f ? 0f : Random.Range(flickerMinAlpha, 1f);
                _rect.anchoredPosition = _basePosition + Random.insideUnitCircle * flickerJitter;
            }
            else
            {
                _rect.anchoredPosition = _basePosition;
            }
            _label.color = color;
        }

        /// <summary>Prochain vacillement tiré au hasard (intervalles exponentiels de moyenne flickerMeanInterval).</summary>
        void ScheduleFlicker() =>
            _nextFlicker = Time.unscaledTime + flickerDuration - flickerMeanInterval * Mathf.Log(1f - Random.value * 0.999f);

        void ResetFlicker()
        {
            _flickerEnd = 0f;
            if (_rect != null) _rect.anchoredPosition = _basePosition;
            if (_label != null) _label.color = _shownMagazine > 0 ? normalColor : emptyColor;
        }
    }
}
