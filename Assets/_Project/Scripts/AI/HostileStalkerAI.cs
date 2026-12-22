using System;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Harmont.AI
{
    /// <summary>États d'un Stalker hostile.</summary>
    public enum HostileStalkerState
    {
        Patrol,
        Alert,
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
    /// Alert : un bruit entendu ou le joueur détecté (<see cref="NPCPerception"/>) l'attire à la dernière position
    /// connue ; il fouille les alentours, puis reprend sa ronde au point interrompu. Tout nouvel indice le redirige.
    /// </summary>
    [RequireComponent(typeof(NPCLocomotion), typeof(NPCPerception))]
    public sealed class HostileStalkerAI : MonoBehaviour
    {
        /// <summary>Attente minimale (s) après un trajet manqué, pour ne pas chercher un chemin à chaque image.</summary>
        const float RetryDelay = 1f;
        /// <summary>Un PNJ en trajet qui avance de moins de <see cref="StuckDistance"/> m en ce temps (s) est bloqué.</summary>
        const float StuckTime = 3f;
        const float StuckDistance = 0.3f;
        /// <summary>Un indice à moins de cette distance (m) du précédent prolonge la recherche sans nouveau trajet.</summary>
        const float SameSpotDistance = 0.5f;
        /// <summary>Écart (m) toléré entre un indice (bruit contre un mur, tir à hauteur d'épaule) et la NavMesh.</summary>
        const float NavMeshReach = 4f;

        [SerializeField] HostileStalkerConfig config;
        [Tooltip("Points de la ronde, dans l'ordre. Positions relevées au réveil.")]
        [SerializeField] PatrolPoint[] patrolPoints = Array.Empty<PatrolPoint>();

        NPCLocomotion _locomotion;
        NPCPerception _perception;
        Vector3[] _positions = Array.Empty<Vector3>(); // relevées : des points enfants du PNJ ne le suivent pas
        float[] _pauses = Array.Empty<float>();
        bool _travelling;
        float _resumeTime, _progressTime;
        Vector3 _progressPosition;
        float _clueTime = float.NegativeInfinity; // instant du dernier indice suivi : les plus anciens sont ignorés
        bool _searching;
        float _searchEnd;
        Vector3 _searchCenter;

        public HostileStalkerState State { get; private set; } = HostileStalkerState.Patrol;
        /// <summary>Indice du point de ronde visé, ou du prochain pendant une pause.</summary>
        public int PatrolIndex { get; private set; }
        /// <summary>Position de l'indice suivi en Alert.</summary>
        public Vector3 AlertPosition { get; private set; }

        void Awake()
        {
            _locomotion = GetComponent<NPCLocomotion>();
            _perception = GetComponent<NPCPerception>();
            SetPatrol(patrolPoints);
            if (config != null) return;
            Debug.LogError("[HostileStalkerAI] Réglages manquants.", this);
            enabled = false;
        }

        void OnDisable() => ResumePatrol();

        /// <summary>
        /// Remplace la ronde et la commence à son premier point, après l'alerte en cours s'il y en a une ; les points
        /// vides sont ignorés.
        /// </summary>
        public void SetPatrol(params PatrolPoint[] points)
        {
            patrolPoints = points ?? Array.Empty<PatrolPoint>();
            PatrolPoint[] valid = Array.FindAll(patrolPoints, p => p.point != null);
            _positions = Array.ConvertAll(valid, p => p.point.position);
            _pauses = Array.ConvertAll(valid, p => p.pause);
            PatrolIndex = 0;
            if (State == HostileStalkerState.Patrol) ResumePatrol();
        }

        /// <summary>Abandonne le trajet en cours et repart vers le point de ronde visé.</summary>
        void ResumePatrol()
        {
            if (_travelling) _locomotion.Stop();
            _travelling = false;
            _resumeTime = 0f;
            State = HostileStalkerState.Patrol;
        }

        void Update()
        {
            if (TryGetClue(out Vector3 clue)) Investigate(clue);
            switch (State)
            {
                case HostileStalkerState.Patrol:
                    UpdatePatrol();
                    break;
                case HostileStalkerState.Alert:
                    UpdateAlert();
                    break;
            }
        }

        void UpdatePatrol()
        {
            if (_positions.Length == 0) return;
            if (_travelling)
            {
                if (IsEnRoute()) return;
                EndTravel(_locomotion.HasArrived);
            }
            if (Time.time < _resumeTime) return;

            if (!Travel(_positions[PatrolIndex])) EndTravel(false);
        }

        void EndTravel(bool arrived)
        {
            float pause = _pauses[PatrolIndex];
            _resumeTime = Time.time + (arrived ? pause : Mathf.Max(pause, RetryDelay));
            PatrolIndex = (PatrolIndex + 1) % _positions.Length;
        }

        /// <summary>
        /// Indice plus récent que le dernier suivi : bruit entendu, ou joueur détecté. Un joueur seulement entrevu ne
        /// compte pas ; en vue et détecté, il prime sur les bruits.
        /// </summary>
        bool TryGetClue(out Vector3 position)
        {
            bool detected = _perception.HasDetectedPlayer && _perception.LastSeenPosition.HasValue;
            bool seen = detected && _perception.LastSeenTime > _clueTime;
            bool heard = _perception.LastHeardPosition.HasValue && _perception.LastHeardTime > _clueTime
                && !(detected && _perception.CanSeePlayer);
            position = default;
            if (!seen && !heard) return false;

            bool useSight = seen && (!heard || _perception.LastSeenTime >= _perception.LastHeardTime);
            position = useSight ? _perception.LastSeenPosition.Value : _perception.LastHeardPosition.Value;
            _clueTime = useSight ? _perception.LastSeenTime : _perception.LastHeardTime;
            return true;
        }

        void Investigate(Vector3 clue)
        {
            if (State == HostileStalkerState.Alert
                && (clue - AlertPosition).sqrMagnitude < SameSpotDistance * SameSpotDistance)
            {
                _searchEnd = Time.time + config.searchDuration;
                return;
            }
            State = HostileStalkerState.Alert;
            AlertPosition = clue;
            _searching = false;
            if (_travelling) _locomotion.Stop();
            Travel(NavMesh.SamplePosition(clue, out NavMeshHit hit, NavMeshReach, NavMesh.AllAreas) ? hit.position : clue);
        }

        void UpdateAlert()
        {
            if (!_searching)
            {
                // Arrivé, bloqué ou position hors d'atteinte : il cherche là où il est.
                if (IsEnRoute()) return;
                _searching = true;
                _searchCenter = transform.position;
                _searchEnd = Time.time + config.searchDuration;
                _resumeTime = Time.time + config.searchPause;
            }
            if (Time.time >= _searchEnd)
            {
                ResumePatrol();
                return;
            }
            if (_travelling)
            {
                if (IsEnRoute()) return;
                _resumeTime = Time.time + config.searchPause;
            }
            if (Time.time < _resumeTime) return;

            // Endroit au hasard en ligne droite depuis le centre : jamais de détour derrière un mur.
            Vector2 offset = Random.insideUnitCircle.normalized * (config.searchRadius * Random.Range(0.5f, 1f));
            NavMesh.Raycast(_searchCenter, _searchCenter + new Vector3(offset.x, 0f, offset.y), out NavMeshHit edge,
                NavMesh.AllAreas);
            if (!Travel(edge.position)) _resumeTime = Time.time + RetryDelay;
        }

        /// <summary>Part à pied ; faux si le trajet est impossible.</summary>
        bool Travel(Vector3 destination)
        {
            _travelling = _locomotion.MoveTo(destination);
            _progressTime = Time.time;
            _progressPosition = transform.position;
            return _travelling;
        }

        /// <summary>Vrai tant que le trajet avance ; sinon il est clos, un passage bloqué étant abandonné.</summary>
        bool IsEnRoute()
        {
            if (!_travelling) return false;
            if (_locomotion.IsMoving && !IsStuck()) return true;
            if (_locomotion.IsMoving) _locomotion.Stop();
            _travelling = false;
            return false;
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
        /// <summary>Ronde du PNJ sélectionné : points reliés dans l'ordre, point visé en jaune ; en alerte, indice suivi en magenta.</summary>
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
            if (State != HostileStalkerState.Alert) return;
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(transform.position, AlertPosition);
            Gizmos.DrawWireSphere(AlertPosition, 0.35f);
        }
#endif
    }
}
