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
    /// L'action QuickHeal (H ; croix bas) utilise le meilleur soin de l'inventaire sans l'ouvrir.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class ItemEffectUser : MonoBehaviour, IItemUseHandler
    {
        struct HealOverTime
        {
            public float Rate;      // PV/s
            public float Remaining; // s
        }

        [SerializeField, Tooltip("Entrées du joueur (action QuickHeal) ; à défaut, celles de cet objet.")]
        PlayerInputReader input;
        [SerializeField, Tooltip("Inventaire où puiser le soin rapide ; à défaut, celui de cet objet.")]
        InventoryManager inventory;

        readonly List<HealOverTime> _heals = new();
        PlayerHealth _health;

        public PlayerHealth Health => _health != null ? _health : _health = GetComponent<PlayerHealth>();

        /// <summary>Inventaire du soin rapide (ajouté au joueur par la scène, d'où la recherche tardive).</summary>
        public InventoryManager Inventory => inventory != null ? inventory : inventory = GetComponent<InventoryManager>();

        /// <summary>Nombre de soins progressifs en cours.</summary>
        public int ActiveHealCount => _heals.Count;

        void OnEnable()
        {
            EventBus.Subscribe<PlayerDied>(OnPlayerDied);
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (input != null) input.QuickHealPressed += OnQuickHealPressed;
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
            if (input != null) input.QuickHealPressed -= OnQuickHealPressed;
            _heals.Clear();
        }

        void OnQuickHealPressed() => QuickHeal();

        public bool CanUse(ItemData item) => item != null && item.Effect != null;

        public bool Use(ItemData item) => CanUse(item) && item.Effect.Apply(this);

        /// <summary>
        /// Soin rapide (action QuickHeal) : utilise et consomme dans l'inventaire du joueur le meilleur soin
        /// disponible (<see cref="FindBestHeal"/>). Renvoie faux si aucun ne s'applique (PV pleins, mort, aucun soin).
        /// </summary>
        public bool QuickHeal()
        {
            ItemData best = FindBestHeal();
            if (best == null || !Use(best)) return false;
            Inventory.Remove(best, 1);
            return true;
        }

        /// <summary>
        /// Meilleur soin de l'inventaire : celui qui rend le plus des PV manquants ; à égalité, le plus petit (moins
        /// de gaspillage), puis celui qui arrête la brûlure. Nul si aucun soin ne peut s'appliquer.
        /// </summary>
        public ItemData FindBestHeal()
        {
            InventoryManager inventory = Inventory;
            if (inventory == null) return null;
            float missing = Health.Max - Health.Current;
            ItemData best = null;
            float bestUseful = 0f;
            foreach (var stack in inventory.Stacks)
            {
                ItemEffect effect = stack.Item.Effect;
                if (effect == null || effect.HealAmount <= 0f || !effect.CanApply(Health)) continue;
                float useful = Mathf.Min(effect.HealAmount, missing);
                if (best != null && !IsBetter(effect, useful, best.Effect, bestUseful)) continue;
                best = stack.Item;
                bestUseful = useful;
            }
            return best;
        }

        static bool IsBetter(ItemEffect candidate, float useful, ItemEffect current, float currentUseful)
        {
            if (!Mathf.Approximately(useful, currentUseful)) return useful > currentUseful;
            if (!Mathf.Approximately(candidate.HealAmount, current.HealAmount))
                return candidate.HealAmount < current.HealAmount;
            return candidate.CuresBurn && !current.CuresBurn;
        }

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
