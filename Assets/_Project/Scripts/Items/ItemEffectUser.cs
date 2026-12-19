using System.Collections.Generic;
using Harmont.Core;
using Harmont.Player;
using Harmont.UI;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Utilisation des objets à <see cref="ItemEffect"/> depuis l'inventaire (<see cref="IItemUseHandler"/>, sur le
    /// joueur) : « Utiliser » apparaît pour tout objet qui porte un effet ; l'utilisation est refusée à PV pleins.
    /// Les soins progressifs se cumulent et s'arrêtent à la mort.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class ItemEffectUser : MonoBehaviour, IItemUseHandler
    {
        struct HealOverTime
        {
            public float Rate;      // PV/s
            public float Remaining; // s
        }

        readonly List<HealOverTime> _heals = new();
        PlayerHealth _health;

        public PlayerHealth Health => _health != null ? _health : _health = GetComponent<PlayerHealth>();

        /// <summary>Nombre de soins progressifs en cours.</summary>
        public int ActiveHealCount => _heals.Count;

        void OnEnable() => EventBus.Subscribe<PlayerDied>(OnPlayerDied);

        void OnDisable()
        {
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
            _heals.Clear();
        }

        public bool CanUse(ItemData item) => item != null && item.Effect != null;

        public bool Use(ItemData item) => CanUse(item) && item.Effect.Apply(this);

        /// <summary>Rend <paramref name="amount"/> PV régulièrement pendant <paramref name="duration"/> s.</summary>
        public void AddHealOverTime(float amount, float duration)
        {
            if (amount <= 0f || duration <= 0f) return;
            _heals.Add(new HealOverTime { Rate = amount / duration, Remaining = duration });
        }

        void Update()
        {
            if (_heals.Count == 0) return;
            float dt = Time.deltaTime;
            for (int i = _heals.Count - 1; i >= 0; i--)
            {
                var heal = _heals[i];
                float step = Mathf.Min(dt, heal.Remaining);
                Health.Heal(heal.Rate * step);
                heal.Remaining -= step;
                if (heal.Remaining <= 0f) _heals.RemoveAt(i);
                else _heals[i] = heal;
            }
        }

        void OnPlayerDied(PlayerDied _) => _heals.Clear();
    }
}
