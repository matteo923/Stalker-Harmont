using System;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>États d'un Stalker hostile.</summary>
    public enum HostileStalkerState
    {
        Patrol,
    }

    /// <summary>Étape d'une ronde : où aller, et combien de temps y rester.</summary>
    [Serializable]
    public struct PatrolPoint
    {
        public Transform point;
        [Tooltip("Secondes d'arrêt une fois sur place.")]
        [Min(0f)] public float pause;
    }

    /// <summary>
    /// Machine à états d'un Stalker hostile, déplacé par <see cref="NPCLocomotion"/>. Patrol : il marche d'un point de
    /// ronde au suivant, marque la pause de chacun, puis repart du premier après le dernier. Un point hors d'atteinte ou
    /// un passage bloqué ne l'arrête pas : il passe au suivant. Sans point de ronde, il ne donne aucun ordre.
    /// </summary>
    [RequireComponent(typeof(NPCLocomotion))]
    public sealed class HostileStalkerAI : MonoBehaviour
    {
        /// <summary>Attente minimale (s) après un trajet manqué, pour ne pas chercher un chemin à chaque image.</summary>
        const float RetryDelay = 1f;
        /// <summary>Un PNJ en trajet qui avance de moins de <see cref="StuckDistance"/> m en ce temps (s) est bloqué.</summary>
        const float StuckTime = 3f;
        const float StuckDistance = 0.3f;

        [Tooltip("Points de la ronde, dans l'ordre. Positions relevées au réveil.")]
        [SerializeField] PatrolPoint[] patrolPoints = Array.Empty<PatrolPoint>();

        NPCLocomotion _locomotion;
        Vector3[] _positions = Array.Empty<Vector3>(); // relevées : des points enfants du PNJ ne le suivent pas
        float[] _pauses = Array.Empty<float>();
        bool _travelling;
        float _resumeTime, _progressTime;
        Vector3 _progressPosition;

        public HostileStalkerState State { get; private set; } = HostileStalkerState.Patrol;
        /// <summary>Indice du point de ronde visé, ou du prochain pendant une pause.</summary>
        public int PatrolIndex { get; private set; }

        void Awake()
        {
            _locomotion = GetComponent<NPCLocomotion>();
            SetPatrol(patrolPoints);
        }

        void OnDisable()
        {
            if (_travelling) _locomotion.Stop();
            _travelling = false;
            _resumeTime = 0f;
        }

        /// <summary>Remplace la ronde et la commence à son premier point ; les points vides sont ignorés.</summary>
        public void SetPatrol(params PatrolPoint[] points)
        {
            patrolPoints = points ?? Array.Empty<PatrolPoint>();
            PatrolPoint[] valid = Array.FindAll(patrolPoints, p => p.point != null);
            _positions = Array.ConvertAll(valid, p => p.point.position);
            _pauses = Array.ConvertAll(valid, p => p.pause);
            if (_travelling) _locomotion.Stop();
            _travelling = false;
            _resumeTime = 0f;
            PatrolIndex = 0;
        }

        void Update()
        {
            switch (State)
            {
                case HostileStalkerState.Patrol:
                    UpdatePatrol();
                    break;
            }
        }

        void UpdatePatrol()
        {
            if (_positions.Length == 0) return;
            if (_travelling)
            {
                if (_locomotion.IsMoving && !IsStuck()) return;
                if (_locomotion.IsMoving) _locomotion.Stop();
                EndTravel(_locomotion.HasArrived);
            }
            if (Time.time < _resumeTime) return;

            _travelling = _locomotion.MoveTo(_positions[PatrolIndex]);
            _progressTime = Time.time;
            _progressPosition = transform.position;
            if (!_travelling) EndTravel(false);
        }

        void EndTravel(bool arrived)
        {
            _travelling = false;
            float pause = _pauses[PatrolIndex];
            _resumeTime = Time.time + (arrived ? pause : Mathf.Max(pause, RetryDelay));
            PatrolIndex = (PatrolIndex + 1) % _positions.Length;
        }

        bool IsStuck()
        {
            if ((transform.position - _progressPosition).sqrMagnitude > StuckDistance * StuckDistance)
            {
                _progressPosition = transform.position;
                _progressTime = Time.time;
            }
            return Time.time - _progressTime > StuckTime;
        }

#if UNITY_EDITOR
        /// <summary>Ronde du PNJ sélectionné : points reliés dans l'ordre, point visé en jaune.</summary>
        void OnDrawGizmosSelected()
        {
            Vector3[] route = Application.isPlaying
                ? _positions
                : Array.ConvertAll(Array.FindAll(patrolPoints, p => p.point != null), p => p.point.position);
            for (int i = 0; i < route.Length; i++)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(route[i], route[(i + 1) % route.Length]);
                if (Application.isPlaying && i == PatrolIndex) Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(route[i], 0.25f);
            }
        }
#endif
    }
}
