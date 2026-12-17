using UnityEngine;

namespace Harmont.Core
{
    public enum DamageType
    {
        Physical,
        Anomaly,
        Radiation,
        Fall
    }

    /// <summary>Bruit émis dans le monde (pas, tir, boulon...) ; audible dans le rayon donné, en mètres.</summary>
    public readonly struct NoiseEmitted
    {
        public readonly Vector3 position;
        public readonly float radius;

        public NoiseEmitted(Vector3 position, float radius)
        {
            this.position = position;
            this.radius = radius;
        }
    }

    /// <summary>Dégâts subis par le joueur.</summary>
    public readonly struct DamageTaken
    {
        public readonly float amount;
        public readonly DamageType type;

        public DamageTaken(float amount, DamageType type)
        {
            this.amount = amount;
            this.type = type;
        }
    }

    /// <summary>Mort du joueur.</summary>
    public readonly struct PlayerDied
    {
    }
}
