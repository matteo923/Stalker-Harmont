using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Escouade de Stalkers hostiles, à poser dans la scène. L'alerte d'un membre (bruit, joueur détecté, coup tiré)
    /// envoie les autres au même endroit, sauf ceux qui combattent ou fuient déjà. En combat, seuls quelques membres
    /// tirent à la fois (<see cref="HostileStalkerConfig.squadMaxShooters"/>) : un tireur garde sa place tant qu'il peut
    /// tirer, et la rend dès qu'il s'abrite, perd le joueur de vue, quitte le combat ou meurt.
    /// </summary>
    public sealed class Squad : MonoBehaviour
    {
        [SerializeField] HostileStalkerAI[] members = Array.Empty<HostileStalkerAI>();

        readonly List<HostileStalkerAI> _shooters = new();

        public IReadOnlyList<HostileStalkerAI> Members => members;

        /// <summary>Nombre de membres qui occupent une place de tireur.</summary>
        public int ShooterCount
        {
            get
            {
                ReleaseInactive();
                return _shooters.Count;
            }
        }

        void OnEnable() => Attach();

        void OnDisable() => Detach();

        /// <summary>Remplace les membres.</summary>
        public void SetMembers(params HostileStalkerAI[] newMembers)
        {
            Detach();
            members = newMembers ?? Array.Empty<HostileStalkerAI>();
            if (isActiveAndEnabled) Attach();
        }

        void Attach()
        {
            foreach (HostileStalkerAI member in members)
                if (member != null) member.Squad = this;
        }

        void Detach()
        {
            _shooters.Clear();
            foreach (HostileStalkerAI member in members)
                if (member != null && member.Squad == this) member.Squad = null;
        }

        /// <summary>Transmet aux autres membres l'endroit qui inquiète <paramref name="source"/>.</summary>
        public void ShareAlert(HostileStalkerAI source, Vector3 position)
        {
            foreach (HostileStalkerAI member in members)
                if (member != null && member != source) member.ReceiveAlert(position);
        }

        /// <summary>Prend, ou garde, une place de tireur ; faux si <paramref name="max"/> autres membres tirent déjà.</summary>
        public bool TryClaimFire(HostileStalkerAI member, int max)
        {
            ReleaseInactive();
            if (_shooters.Contains(member)) return true;
            if (_shooters.Count >= max) return false;
            _shooters.Add(member);
            return true;
        }

        public void ReleaseFire(HostileStalkerAI member) => _shooters.Remove(member);

        /// <summary>Libère les places des membres morts, détruits ou sortis du combat.</summary>
        void ReleaseInactive()
        {
            for (int i = _shooters.Count - 1; i >= 0; i--)
            {
                HostileStalkerAI shooter = _shooters[i];
                if (shooter == null || !shooter.isActiveAndEnabled || shooter.State != HostileStalkerState.Combat)
                    _shooters.RemoveAt(i);
            }
        }

#if UNITY_EDITOR
        /// <summary>Membres reliés à l'escouade ; tireurs en rouge.</summary>
        void OnDrawGizmosSelected()
        {
            foreach (HostileStalkerAI member in members)
            {
                if (member == null) continue;
                Gizmos.color = _shooters.Contains(member) ? Color.red : Color.yellow;
                Gizmos.DrawLine(transform.position, member.transform.position);
            }
        }
#endif
    }
}
