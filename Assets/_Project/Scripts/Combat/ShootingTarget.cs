using System;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>
    /// Cible de stand de tir : encaisse les dégâts, tombe en arrière à zéro PV (elle n'en reçoit plus),
    /// puis se relève intacte après <see cref="ShootingTargetConfig.resetDelay"/>.
    /// </summary>
    public sealed class ShootingTarget : MonoBehaviour, IDamageable
    {
        [SerializeField] ShootingTargetConfig config;
        [SerializeField, Tooltip("Partie qui bascule, pivot au sol.")]
        Transform hinge;

        float _health;
        float _tilt; // 0 : debout, 1 : au sol
        float _riseTime;

        /// <summary>Levé à chaque coup encaissé.</summary>
        public event Action<DamageInfo> Damaged;

        public ShootingTargetConfig Config => config;
        public float Health => _health;
        /// <summary>Vrai de la chute au relèvement.</summary>
        public bool IsDown { get; private set; }

        void Awake()
        {
            if (config == null || hinge == null)
            {
                Debug.LogError("[ShootingTarget] Références manquantes.", this);
                enabled = false;
                return;
            }
            _health = config.health;
        }

        public void TakeDamage(in DamageInfo info)
        {
            if (!enabled || IsDown || info.amount <= 0f) return;
            _health = Mathf.Max(0f, _health - info.amount);
            Damaged?.Invoke(info);
            if (_health > 0f) return;
            IsDown = true;
            _riseTime = Time.time + config.fallDuration + config.resetDelay;
        }

        void Update()
        {
            if (IsDown && Time.time >= _riseTime)
            {
                IsDown = false;
                _health = config.health;
            }

            float goal = IsDown ? 1f : 0f;
            if (Mathf.Approximately(_tilt, goal)) return;
            _tilt = Mathf.MoveTowards(_tilt, goal, Time.deltaTime / config.fallDuration);
            hinge.localRotation = Quaternion.Euler(config.fallAngle * _tilt, 0f, 0f);
        }
    }
}
