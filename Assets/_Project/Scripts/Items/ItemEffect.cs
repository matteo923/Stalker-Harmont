using Harmont.Core;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Demande d'arrêt des brûlures en cours sur ce corps (bandage) ; les anomalies qui brûlent l'écoutent.</summary>
    public readonly struct BurnCured
    {
        public readonly GameObject target;

        public BurnCured(GameObject target) => this.target = target;
    }

    /// <summary>
    /// Effet d'un objet utilisé depuis l'inventaire (porté par <see cref="ItemData.Effect"/>) : rend
    /// <see cref="HealAmount"/> PV, d'un coup ou étalés sur <see cref="HealDuration"/> s, et arrête la brûlure si
    /// <see cref="CuresBurn"/>. Impossible à PV pleins ou mort. Appliqué par <see cref="ItemEffectUser"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Item Effect", fileName = "ItemEffect")]
    public sealed class ItemEffect : ScriptableObject
    {
        [SerializeField, Min(0f), Tooltip("PV rendus au total.")]
        float healAmount = 20f;
        [SerializeField, Min(0f), Tooltip("Durée du soin, en s ; 0 = immédiat.")]
        float healDuration;
        [SerializeField, Tooltip("Arrête la brûlure en cours (gelée de sorcière).")]
        bool curesBurn;

        public float HealAmount => healAmount;
        public float HealDuration => healDuration;
        public bool CuresBurn => curesBurn;

        /// <summary>Vrai si l'effet peut s'appliquer : vivant et PV non pleins.</summary>
        public bool CanApply(PlayerHealth health) =>
            health != null && !health.IsDead && health.Current < health.Max;

        /// <summary>
        /// Applique l'effet : soin immédiat ou soin progressif confié à <paramref name="user"/>, puis arrêt de la
        /// brûlure. Renvoie faux (rien n'est fait) si <see cref="CanApply"/> est faux.
        /// </summary>
        public bool Apply(ItemEffectUser user)
        {
            if (user == null || !CanApply(user.Health)) return false;

            if (healAmount > 0f)
            {
                if (healDuration > 0f) user.AddHealOverTime(healAmount, healDuration);
                else user.Health.Heal(healAmount);
            }
            if (curesBurn) EventBus.Publish(new BurnCured(user.Health.gameObject));
            return true;
        }

        void OnValidate()
        {
            healAmount = Mathf.Max(0f, healAmount);
            healDuration = Mathf.Max(0f, healDuration);
        }
    }
}
