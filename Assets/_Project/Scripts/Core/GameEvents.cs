using UnityEngine;

namespace Harmont.Core
{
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

    /// <summary>Coup de feu tiré, à la position de la bouche de l'arme.</summary>
    public readonly struct GunshotFired
    {
        public readonly Vector3 position;

        public GunshotFired(Vector3 position)
        {
            this.position = position;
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

    /// <summary>Fin de l'animation de mort du joueur (PlayerAnimator) : l'écran de mort peut s'afficher.</summary>
    public readonly struct PlayerDeathAnimationEnded
    {
    }

    /// <summary>Le joueur demande à reprendre après sa mort (bouton « Reprendre » de l'écran de mort).</summary>
    public readonly struct RetryRequested
    {
    }

    /// <summary>Camp d'un PNJ vis-à-vis du joueur.</summary>
    public enum Faction
    {
        Hostile,
        Neutral,
        Friendly
    }

    /// <summary>Mort d'un PNJ : sa faction et l'auteur du coup fatal (null si inconnu).</summary>
    public readonly struct NPCDied
    {
        public readonly Faction faction;
        public readonly GameObject killer;

        public NPCDied(Faction faction, GameObject killer)
        {
            this.faction = faction;
            this.killer = killer;
        }
    }
}
