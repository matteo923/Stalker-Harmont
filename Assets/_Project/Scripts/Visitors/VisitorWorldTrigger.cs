using Harmont.Items;
using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Effets d'un Visiteur sur le monde. En état Passive ou Observing (<see cref="VisitorAI.State"/>),
    /// il ferme la porte ouverte la plus proche à moins de <see cref="VisitorConfig.doorCloseRadius"/>,
    /// puis attend <see cref="VisitorConfig.doorCloseCooldown"/> avant d'en fermer une autre.
    /// Réglages lus dans le <see cref="VisitorConfig"/> du <see cref="VisitorAI"/>.
    /// </summary>
    [RequireComponent(typeof(VisitorAI))]
    [DisallowMultipleComponent]
    public sealed class VisitorWorldTrigger : MonoBehaviour
    {
        readonly Collider[] _overlap = new Collider[32];

        VisitorAI _ai;
        float _nextScan;
        float _cooldownEnd;

        /// <summary>Dernière porte fermée par ce Visiteur (vide si aucune).</summary>
        public Door LastClosedDoor { get; private set; }

        /// <summary>Vrai tant que le temps de recharge court.</summary>
        public bool OnCooldown => Time.time < _cooldownEnd;

        void Awake() => _ai = GetComponent<VisitorAI>();

        void Update()
        {
            VisitorConfig config = _ai.Config;
            if (config == null || Time.time < _nextScan) return;
            _nextScan = Time.time + config.worldScanInterval;

            if (OnCooldown) return;
            if (_ai.State != VisitorState.Passive && _ai.State != VisitorState.Observing) return;

            Door door = FindNearestOpenDoor(config.doorCloseRadius);
            if (door == null) return;
            door.Close();
            LastClosedDoor = door;
            _cooldownEnd = Time.time + config.doorCloseCooldown;
        }

        /// <summary>Porte ouverte dont un collider est le plus proche, dans le rayon donné.</summary>
        Door FindNearestOpenDoor(float radius)
        {
            Vector3 origin = transform.position;
            int count = Physics.OverlapSphereNonAlloc(origin, radius, _overlap, ~0, QueryTriggerInteraction.Collide);
            Door best = null;
            float bestSq = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Door door = _overlap[i].GetComponentInParent<Door>();
                if (door == null || !door.isActiveAndEnabled || !door.IsOpen) continue;
                float sq = (_overlap[i].ClosestPoint(origin) - origin).sqrMagnitude;
                if (sq >= bestSq) continue;
                best = door;
                bestSq = sq;
            }
            return best;
        }
    }
}
