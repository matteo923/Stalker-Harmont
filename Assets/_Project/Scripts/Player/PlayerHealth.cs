using System;
using Harmont.Core;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Points de vie du joueur : départ et maximum à <see cref="Max"/>, aucune régénération.
    /// Publie <see cref="DamageTaken"/> à chaque coup encaissé et <see cref="PlayerDied"/> une seule fois à 0 PV.
    /// Mort : les dégâts et soins sont ignorés. Une résistance par type de dégâts (<see cref="SetResistance"/>,
    /// 0 à 1) retire sa part de chaque coup de ce type.
    /// </summary>
    public sealed class PlayerHealth : MonoBehaviour, IDamageable, ISaveable
    {
        [SerializeField, Min(1f)] float maxHealth = 100f;

        float current;
        bool initialized;
        readonly float[] resistances = new float[Enum.GetValues(typeof(DamageType)).Length];

        /// <summary>Nouvelle valeur de PV après un changement.</summary>
        public event Action<float> Changed;

        public float Current { get { EnsureInitialized(); return current; } }
        public float Max => maxHealth;
        public float Normalized => Current / maxHealth;
        public bool IsDead => Current <= 0f;
        /// <summary>Dernier coup encaissé ; à jour quand <see cref="Changed"/> est levé.</summary>
        public DamageInfo LastHit { get; private set; }

        /// <summary>Part (0 à 1) des dégâts de <paramref name="type"/> ignorée.</summary>
        public float GetResistance(DamageType type) => resistances[(int)type];

        /// <summary>Fixe la part (bornée à [0, 1]) des dégâts de <paramref name="type"/> ignorée ; 0 = aucune.</summary>
        public void SetResistance(DamageType type, float part) => resistances[(int)type] = Mathf.Clamp01(part);

        void Awake() => EnsureInitialized();

        public void TakeDamage(in DamageInfo info)
        {
            EnsureInitialized();
            if (current <= 0f || info.amount <= 0f) return;

            float amount = info.amount * (1f - resistances[(int)info.type]);
            if (amount <= 0f) return;
            float dealt = Mathf.Min(amount, current);
            LastHit = info;
            SetCurrent(current - dealt);
            EventBus.Publish(new DamageTaken(dealt, info.type));
            if (current <= 0f) EventBus.Publish(new PlayerDied());
        }

        /// <summary>Rend jusqu'à <paramref name="amount"/> PV dans la limite de Max ; renvoie les PV réellement rendus.</summary>
        public float Heal(float amount)
        {
            EnsureInitialized();
            if (current <= 0f || amount <= 0f) return 0f;
            float healed = Mathf.Min(amount, maxHealth - current);
            if (healed > 0f) SetCurrent(current + healed);
            return healed;
        }

        /// <summary>Fixe les PV (bornés à [0, Max]), même mort : reprise à un point de contrôle.</summary>
        public void Restore(float value)
        {
            EnsureInitialized();
            SetCurrent(Mathf.Clamp(value, 0f, maxHealth));
        }

        void ISaveable.SaveTo(SaveData data) => data.health = Current;

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets) => Restore(data.health);

        void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            current = maxHealth;
        }

        void SetCurrent(float value)
        {
            current = value;
            Changed?.Invoke(current);
        }
    }
}
