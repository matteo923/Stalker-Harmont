using System;
using Harmont.Core;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Tir de l'arme tenue : en visée seulement, un raycast par plomb depuis le centre de l'écran, dévié
    /// dans le cône de dispersion, inflige les dégâts de l'arme au premier IDamageable touché.
    /// La cadence de WeaponData est respectée. Munitions illimitées (le chargeur viendra plus tard).
    /// </summary>
    public sealed class WeaponController : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] WeaponData weapon;
        [SerializeField, Tooltip("Caméra dont le centre d'écran sert d'origine au tir.")]
        Camera viewCamera;
        [SerializeField, Tooltip("Couches touchées par le tir (exclure celle du joueur).")]
        LayerMask hitMask = ~0;

        float _nextShotTime;

        /// <summary>Levé à chaque coup tiré.</summary>
        public event Action Fired;
        /// <summary>Levé pour chaque IDamageable touché (une fois par plomb).</summary>
        public event Action<IDamageable, DamageInfo> Hit;

        public WeaponData Weapon => weapon;
        public bool IsAiming => input != null && input.IsAiming;
        /// <summary>Vrai si l'arme peut tirer maintenant : arme assignée, visée tenue, cadence écoulée.</summary>
        public bool CanFire => weapon != null && viewCamera != null && IsAiming && Time.time >= _nextShotTime;

        void OnEnable()
        {
            if (input != null) input.FirePressed += OnFirePressed;
        }

        void OnDisable()
        {
            if (input != null) input.FirePressed -= OnFirePressed;
        }

        void OnFirePressed() => TryFire();

        /// <summary>Tire un coup si <see cref="CanFire"/> ; renvoie vrai si le coup est parti.</summary>
        public bool TryFire()
        {
            if (!CanFire) return false;

            _nextShotTime = Time.time + weapon.SecondsPerShot;
            Ray center = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            for (int i = 0; i < weapon.PelletsPerShot; i++)
                FirePellet(center);
            Fired?.Invoke();
            return true;
        }

        void FirePellet(Ray center)
        {
            Vector3 direction = Spread(center.direction, viewCamera.transform.up, weapon.SpreadDegrees);
            if (!Physics.Raycast(center.origin, direction, out RaycastHit hit, weapon.Range, hitMask,
                    QueryTriggerInteraction.Ignore))
                return;

            var target = hit.collider.GetComponentInParent<IDamageable>();
            if (target == null) return;

            var info = new DamageInfo(weapon.Damage, DamageType.Physical, gameObject, hit.point);
            target.TakeDamage(info);
            Hit?.Invoke(target, info);
        }

        /// <summary>Direction tirée uniformément dans le cône de demi-angle <paramref name="halfAngle"/> (degrés).</summary>
        static Vector3 Spread(Vector3 forward, Vector3 up, float halfAngle)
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
