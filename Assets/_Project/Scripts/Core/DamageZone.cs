using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Zone (trigger) qui inflige <see cref="damagePerSecond"/> à tout <see cref="IDamageable"/> présent,
    /// à chaque pas physique. Une cible à plusieurs colliders n'est touchée qu'une fois par pas.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class DamageZone : MonoBehaviour
    {
        [SerializeField, Min(0f)] float damagePerSecond = 20f;
        [SerializeField] DamageType damageType = DamageType.Chemical;

        readonly Dictionary<IDamageable, float> _lastHit = new();

        public float DamagePerSecond => damagePerSecond;

        void Reset() => GetComponent<Collider>().isTrigger = true;

        void Awake() => GetComponent<Collider>().isTrigger = true;

        void OnDisable() => _lastHit.Clear();

        void OnTriggerStay(Collider other)
        {
            var target = other.GetComponentInParent<IDamageable>();
            if (target == null) return;

            float now = Time.fixedTime;
            if (_lastHit.TryGetValue(target, out float last) && last >= now) return;
            _lastHit[target] = now;

            target.TakeDamage(new DamageInfo(damagePerSecond * Time.fixedDeltaTime, damageType, gameObject, other.transform.position));
        }

        void OnTriggerExit(Collider other)
        {
            var target = other.GetComponentInParent<IDamageable>();
            if (target != null) _lastHit.Remove(target);
        }

        void OnDrawGizmos()
        {
            if (!TryGetComponent(out BoxCollider box)) return;
            Gizmos.color = new Color(1f, 0f, 0f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(box.center, box.size);
        }
    }
}
