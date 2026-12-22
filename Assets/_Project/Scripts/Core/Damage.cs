using UnityEngine;

namespace Harmont.Core
{
    /// <summary>Nature des dégâts.</summary>
    public enum DamageType
    {
        Physical,
        Gravity,
        Chemical,
        Web,
        /// <summary>Contact d'un Visiteur agressif.</summary>
        Void
    }

    /// <summary>Description d'un coup reçu : quantité, type, auteur (peut être null) et point d'impact.</summary>
    public readonly struct DamageInfo
    {
        public readonly float amount;
        public readonly DamageType type;
        public readonly GameObject source;
        public readonly Vector3 point;

        public DamageInfo(float amount, DamageType type, GameObject source = null, Vector3 point = default)
        {
            this.amount = amount;
            this.type = type;
            this.source = source;
            this.point = point;
        }
    }

    /// <summary>Tout ce qui peut subir des dégâts.</summary>
    public interface IDamageable
    {
        void TakeDamage(in DamageInfo info);
    }

    /// <summary>Cible sans matière (nuage) : la balle la touche, sans impact, et continue sa course.</summary>
    public interface IBulletPermeable : IDamageable
    {
    }
}
