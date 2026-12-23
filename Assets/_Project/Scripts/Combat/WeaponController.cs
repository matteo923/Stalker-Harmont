using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Tir de l'arme tenue : en visée seulement, un raycast par plomb depuis le centre de l'écran, dévié
    /// dans le cône de dispersion, inflige les dégâts de l'arme (équilibrés par CombatBalance) au premier IDamageable touché ;
    /// un <see cref="IBulletPermeable"/> (Visiteur) est touché sans impact et la balle continue derrière lui.
    /// La cadence de WeaponData est respectée. Chaque coup consomme une munition du chargeur (vide au départ) ;
    /// chargeur vide : clic sec (<see cref="DryFired"/>). Reload prend les munitions (<see cref="WeaponData.Ammo"/>)
    /// dans l'InventoryManager du joueur, à la fin de <see cref="WeaponData.ReloadTime"/> ; sans réserve, pas de rechargement.
    /// Chaque coup relève la caméra du recul de l'arme, résorbé ensuite progressivement (PlayerCameraController),
    /// et publie <see cref="GunshotFired"/> puis <see cref="NoiseEmitted"/> (<see cref="WeaponData.NoiseRadius"/>)
    /// à la bouche de l'arme ; chaque plomb qui touche une surface lève <see cref="Impact"/> (effets : ShotEffects).
    /// Weapon1/Weapon2 sortent l'arme de l'emplacement correspondant ; un second appui la range (aucune arme en main).
    /// Chaque arme garde son chargeur ; changer d'arme interrompt le rechargement. La lampe n'en dépend pas.
    /// Arme à sélecteur (<see cref="WeaponData.SupportsAutomatic"/>) : automatique au départ, FireMode bascule en coup par
    /// coup et retour ; chaque arme garde son mode. En automatique, détente tenue, les coups se suivent à la cadence jusqu'au
    /// chargeur vide ; relâcher la détente ou la visée, recharger ou changer d'arme arrête la rafale.
    /// Rechargement animé (<c>reloadOnAnimationEvent</c>) : le chargeur se remplit à l'Animation Event ReloadMagazine
    /// du clip de rechargement (relayé par PlayerAnimator, <see cref="OnReloadAnimationEvent"/>), ReloadTime
    /// devenant un délai de secours.
    /// Dans une <see cref="SafeZone"/>, l'arme est rangée, aucune ne peut être sortie et rien ne se tire.
    /// </summary>
    public sealed class WeaponController : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField, Tooltip("Arme en main au départ (vide : arme rangée).")]
        WeaponData weapon;
        [SerializeField, Tooltip("Emplacements des actions Weapon1, Weapon2.")]
        WeaponData[] slots = Array.Empty<WeaponData>();
        [SerializeField, Tooltip("Caméra dont le centre d'écran sert d'origine au tir.")]
        Camera viewCamera;
        [SerializeField, Tooltip("Couches touchées par le tir (exclure celle du joueur).")]
        LayerMask hitMask = ~0;
        [SerializeField, Tooltip("Inventaire d'où viennent les munitions (sinon celui du même objet).")]
        InventoryManager inventory;
        [SerializeField, Tooltip("Caméra du joueur qui reçoit le recul de chaque coup.")]
        PlayerCameraController cameraController;
        [SerializeField, Tooltip("Bouche de l'arme : origine du bruit, du flash et de GunshotFired (sinon ce transform).")]
        Transform muzzle;
        [SerializeField, Tooltip("Le chargeur se remplit à l'Animation Event du clip de rechargement ; ReloadTime sert de délai de secours.")]
        bool reloadOnAnimationEvent;

        const int MaxHitsPerPellet = 8;
        const float PassThroughStep = 0.01f;

        float _nextShotTime;
        int _ammoInMagazine;
        bool _reloading;
        float _reloadEndTime;
        readonly Dictionary<WeaponData, int> _storedMagazines = new();
        readonly HashSet<WeaponData> _semiAutomatic = new();
        bool _burst;

        /// <summary>Levé à chaque coup tiré.</summary>
        public event Action Fired;
        /// <summary>Levé pour chaque IDamageable touché (une fois par plomb).</summary>
        public event Action<IDamageable, DamageInfo> Hit;
        /// <summary>Levé pour chaque plomb arrêté par une surface, endommageable ou non (pas un IBulletPermeable).</summary>
        public event Action<RaycastHit> Impact;
        /// <summary>Levé quand la détente est pressée chargeur vide (clic sec).</summary>
        public event Action DryFired;
        /// <summary>Levé au début d'un rechargement.</summary>
        public event Action ReloadStarted;
        /// <summary>Levé quand les munitions sont passées de l'inventaire au chargeur.</summary>
        public event Action ReloadCompleted;
        /// <summary>Levé quand l'arme en main change (null : arme rangée).</summary>
        public event Action<WeaponData> WeaponChanged;
        /// <summary>Levé quand le mode de tir bascule (vrai : automatique).</summary>
        public event Action<bool> FireModeChanged;

        public WeaponData Weapon => weapon;
        /// <summary>Vrai si une arme est en main.</summary>
        public bool HasWeapon => weapon != null;
        public IReadOnlyList<WeaponData> Slots => slots;
        /// <summary>Emplacement de l'arme en main (-1 : rangée ou hors emplacements).</summary>
        public int CurrentSlot => weapon != null && slots != null ? Array.IndexOf(slots, weapon) : -1;
        /// <summary>Position de la bouche de l'arme (ce transform sans bouche assignée).</summary>
        public Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position;
        /// <summary>Bouche de l'arme (null : ce transform).</summary>
        public Transform Muzzle => muzzle != null ? muzzle : transform;
        /// <summary>Caméra dont le centre d'écran sert d'origine au tir.</summary>
        public Camera ViewCamera => viewCamera;
        /// <summary>Vrai si l'arme en main est réglée sur le tir automatique.</summary>
        public bool IsAutomatic => weapon != null && weapon.SupportsAutomatic && !_semiAutomatic.Contains(weapon);
        public bool IsAiming => input != null && input.IsAiming;
        public InventoryManager Inventory => inventory != null ? inventory : inventory = GetComponent<InventoryManager>();
        public int AmmoInMagazine => _ammoInMagazine;
        public bool IsReloading => _reloading;
        /// <summary>Vrai si le rechargement attend l'Animation Event du clip (ReloadTime : délai de secours).</summary>
        public bool ReloadOnAnimationEvent => reloadOnAnimationEvent;
        /// <summary>Munitions de l'arme disponibles dans l'inventaire.</summary>
        public int ReserveAmmo => weapon != null && weapon.Ammo != null && Inventory != null ? Inventory.Count(weapon.Ammo) : 0;
        /// <summary>Vrai si le joueur est dans une zone sûre : arme rangée, tir impossible.</summary>
        bool InSafeZone => SafeZone.Contains(transform.position);
        /// <summary>Vrai si la détente agit maintenant : hors zone sûre, arme assignée, visée tenue, pas de rechargement, cadence écoulée.</summary>
        bool TriggerReady => weapon != null && !InSafeZone && viewCamera != null && IsAiming && !_reloading && Time.time >= _nextShotTime;
        /// <summary>Vrai si l'arme peut tirer maintenant : détente prête et chargeur non vide.</summary>
        public bool CanFire => TriggerReady && _ammoInMagazine > 0;
        /// <summary>Vrai si un rechargement peut commencer : arme assignée, chargeur incomplet, réserve non vide.</summary>
        public bool CanReload => weapon != null && !_reloading && _ammoInMagazine < weapon.MagazineSize && ReserveAmmo > 0;

        void OnEnable()
        {
            if (input == null) return;
            input.FirePressed += OnFirePressed;
            input.ReloadPressed += OnReloadPressed;
            input.Weapon1Pressed += OnWeapon1Pressed;
            input.Weapon2Pressed += OnWeapon2Pressed;
            input.FireModePressed += OnFireModePressed;
        }

        void OnDisable()
        {
            _reloading = false;
            _burst = false;
            if (input == null) return;
            input.FirePressed -= OnFirePressed;
            input.ReloadPressed -= OnReloadPressed;
            input.Weapon1Pressed -= OnWeapon1Pressed;
            input.Weapon2Pressed -= OnWeapon2Pressed;
            input.FireModePressed -= OnFireModePressed;
        }

        void Update()
        {
            if (weapon != null && InSafeZone) Holster();
            if (_reloading && Time.time >= _reloadEndTime) CompleteReload();
            UpdateBurst();
        }

        void OnFirePressed()
        {
            TryFire();
            _burst = IsAutomatic && IsAiming && !_reloading;
        }

        /// <summary>Tir automatique : coups suivants tant que la détente et la visée sont tenues et le chargeur non vide.</summary>
        void UpdateBurst()
        {
            if (!_burst) return;
            _burst = IsAutomatic && IsAiming && !_reloading && _ammoInMagazine > 0 && input.IsFireHeld;
            if (!_burst || !CanFire) return;
            float due = _nextShotTime;
            if (!TryFire()) return;
            // Cadence tenue quelle que soit la fréquence d'images : le retard de moins d'une image est rattrapé.
            _nextShotTime -= Mathf.Min(Time.time - due, Time.deltaTime);
        }

        void OnFireModePressed() => ToggleFireMode();

        void OnReloadPressed() => TryReload();

        void OnWeapon1Pressed() => ToggleSlot(0);

        void OnWeapon2Pressed() => ToggleSlot(1);

        /// <summary>
        /// Sort l'arme de l'emplacement <paramref name="index"/>, ou la range si elle est déjà en main.
        /// Renvoie faux si l'emplacement est vide ou inexistant, ou dans une zone sûre.
        /// </summary>
        public bool ToggleSlot(int index)
        {
            if (slots == null || index < 0 || index >= slots.Length || slots[index] == null || InSafeZone) return false;
            Equip(weapon == slots[index] ? null : slots[index]);
            return true;
        }

        /// <summary>Bascule entre automatique et coup par coup ; faux si l'arme en main n'a pas de sélecteur.</summary>
        public bool ToggleFireMode()
        {
            if (weapon == null || !weapon.SupportsAutomatic) return false;
            if (!_semiAutomatic.Remove(weapon)) _semiAutomatic.Add(weapon);
            _burst = false;
            FireModeChanged?.Invoke(IsAutomatic);
            return true;
        }

        /// <summary>Range l'arme en main.</summary>
        public void Holster() => Equip(null);

        /// <summary>Met <paramref name="next"/> en main (null : range), chaque arme gardant son chargeur ; dans une zone sûre, ne fait que ranger.</summary>
        public void Equip(WeaponData next)
        {
            if (next == weapon || (next != null && InSafeZone)) return;
            if (weapon != null) _storedMagazines[weapon] = _ammoInMagazine;
            _reloading = false;
            _burst = false;
            weapon = next;
            _ammoInMagazine = next != null && _storedMagazines.TryGetValue(next, out int stored) ? stored : 0;
            WeaponChanged?.Invoke(weapon);
        }

        /// <summary>Tire un coup si <see cref="CanFire"/> ; chargeur vide, clic sec. Renvoie vrai si le coup est parti.</summary>
        public bool TryFire()
        {
            if (!TriggerReady) return false;

            _nextShotTime = Time.time + weapon.SecondsPerShotFor(CombatSide.Player);
            if (_ammoInMagazine <= 0)
            {
                DryFired?.Invoke();
                return false;
            }

            _ammoInMagazine--;
            Ray center = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            for (int i = 0; i < weapon.PelletsPerShot; i++)
                FirePellet(center);
            ApplyRecoil();
            Vector3 origin = MuzzlePosition;
            EventBus.Publish(new GunshotFired(origin));
            if (weapon.NoiseRadius > 0f) EventBus.Publish(new NoiseEmitted(origin, weapon.NoiseRadius));
            Fired?.Invoke();
            return true;
        }

        /// <summary>Commence un rechargement si <see cref="CanReload"/> ; renvoie vrai s'il a commencé.</summary>
        public bool TryReload()
        {
            if (!CanReload) return false;
            _reloading = true;
            _reloadEndTime = Time.time + weapon.ReloadTime;
            ReloadStarted?.Invoke();
            if (weapon.ReloadTime <= 0f) CompleteReload();
            return true;
        }

        /// <summary>Animation Event ReloadMagazine du clip de rechargement : l'arme est prête, le chargeur se remplit.</summary>
        public void OnReloadAnimationEvent()
        {
            if (_reloading && reloadOnAnimationEvent) CompleteReload();
        }

        /// <summary>Remplit le chargeur avec ce que l'inventaire contient encore (il a pu changer pendant le geste).</summary>
        void CompleteReload()
        {
            _reloading = false;
            int taken = Mathf.Min(weapon.MagazineSize - _ammoInMagazine, ReserveAmmo);
            if (taken <= 0 || !Inventory.Remove(weapon.Ammo, taken)) return;
            _ammoInMagazine += taken;
            ReloadCompleted?.Invoke();
        }

        /// <summary>Relève la caméra du recul de l'arme : vertical fixe, latéral au hasard des deux côtés.</summary>
        void ApplyRecoil()
        {
            if (cameraController == null) return;
            float side = UnityEngine.Random.Range(-weapon.RecoilHorizontal, weapon.RecoilHorizontal);
            cameraController.AddRecoil(weapon.RecoilVertical, side, weapon.RecoilRecoveryTime);
        }

        void FirePellet(Ray center)
        {
            Vector3 direction = Spread(center.direction, viewCamera.transform.up, weapon.SpreadDegrees);
            Vector3 origin = center.origin;
            float range = weapon.Range;
            for (int i = 0; i < MaxHitsPerPellet && range > 0f; i++)
            {
                if (!Physics.Raycast(origin, direction, out RaycastHit hit, range, hitMask,
                        QueryTriggerInteraction.Ignore))
                    return;

                var target = hit.collider.GetComponentInParent<IDamageable>();
                bool passes = target is IBulletPermeable;
                if (!passes) Impact?.Invoke(hit);
                if (target != null)
                {
                    var info = new DamageInfo(weapon.DamageFor(CombatSide.Player), DamageType.Physical, gameObject, hit.point);
                    target.TakeDamage(info);
                    Hit?.Invoke(target, info);
                }
                if (!passes) return;

                // Repart de l'intérieur du volume : un rayon ne touche pas le collider d'où il part.
                origin = hit.point + direction * PassThroughStep;
                range -= hit.distance + PassThroughStep;
            }
        }

        /// <summary>Direction tirée uniformément dans le cône de demi-angle <paramref name="halfAngle"/> (degrés).</summary>
        public static Vector3 Spread(Vector3 forward, Vector3 up, float halfAngle)
        {
            if (halfAngle <= 0f) return forward;
            Vector3 axis = Vector3.Cross(forward, up);
            if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(forward, Vector3.right);
            float angle = halfAngle * Mathf.Sqrt(UnityEngine.Random.value);
            Vector3 tilted = Quaternion.AngleAxis(angle, axis.normalized) * forward;
            return Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), forward) * tilted;
        }
    }
}
