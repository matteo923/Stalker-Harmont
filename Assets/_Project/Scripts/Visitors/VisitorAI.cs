using Harmont.Morale;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.Visitors
{
    /// <summary>États de comportement d'un Visiteur.</summary>
    public enum VisitorState
    {
        Idle,
        Passive,
        Dissipating,
        Gone
    }

    /// <summary>
    /// Comportement d'un Visiteur : machine à états choisie d'après la morale (<see cref="MoralManager.State"/>),
    /// réglages dans <see cref="VisitorConfig"/>.
    /// Passive : choisit sur le NavMesh une traversée au loin, perpendiculaire au regard de l'observateur
    /// (caméra principale par défaut), dont tout le chemin reste hors de la distance minimale ; le nuage s'y
    /// forme, marche lentement d'un bout à l'autre puis se dissipe (émission arrêtée, poussières éteintes,
    /// objet détruit). Si l'observateur s'approche trop, il se dissipe aussitôt. Sans traversée valide, il
    /// disparaît sans paraître.
    /// L'agent est désactivé dans le prefab et activé seulement une fois posé sur le NavMesh.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(ParticleSystem))]
    [DisallowMultipleComponent]
    public sealed class VisitorAI : MonoBehaviour
    {
        [SerializeField] VisitorConfig config;

        [Tooltip("Observateur dont le Visiteur traverse le champ de vision (vide = caméra principale).")]
        [SerializeField] Transform viewer;

        NavMeshAgent _agent;
        ParticleSystem _particles;
        VisitorState _state = VisitorState.Idle;
        Vector3 _crossingStart;
        Vector3 _crossingEnd;
        float _dissipateEnd;

        /// <summary>État courant.</summary>
        public VisitorState State => _state;

        /// <summary>Réglages utilisés.</summary>
        public VisitorConfig Config => config;

        /// <summary>Début et fin de la traversée passive choisie (valides en état Passive et après).</summary>
        public Vector3 CrossingStart => _crossingStart;
        public Vector3 CrossingEnd => _crossingEnd;

        /// <summary>Observateur ; vide = caméra principale.</summary>
        public Transform Viewer
        {
            get => viewer;
            set => viewer = value;
        }

        /// <summary>Remplace les réglages (avant Start).</summary>
        public void Initialize(VisitorConfig visitorConfig) => config = visitorConfig;

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _particles = GetComponent<ParticleSystem>();
            _agent.enabled = false;
        }

        void Start()
        {
            // Rien n'est montré avant qu'une traversée soit choisie.
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (config == null)
            {
                Debug.LogError("[Visitors] VisitorAI sans VisitorConfig.", this);
                EnterState(VisitorState.Gone);
                return;
            }
            MoralManager moral = MoralManager.Instance;
            EnterState(StateFor(moral != null ? moral.State : MoralState.High));
        }

        void Update()
        {
            switch (_state)
            {
                case VisitorState.Passive: TickPassive(); break;
                case VisitorState.Dissipating: TickDissipating(); break;
            }
        }

        /// <summary>Comportement associé à un état de morale.</summary>
        public static VisitorState StateFor(MoralState moralState)
        {
            switch (moralState)
            {
                case MoralState.High: return VisitorState.Passive;
                // Morale moyenne et basse : états propres à venir ; passif en attendant.
                default: return VisitorState.Passive;
            }
        }

        void EnterState(VisitorState next)
        {
            _state = next;
            switch (next)
            {
                case VisitorState.Passive:
                    if (!BeginPassive())
                        EnterState(VisitorState.Gone);
                    break;
                case VisitorState.Dissipating:
                    if (_agent.enabled)
                    {
                        _agent.isStopped = true;
                        _agent.ResetPath();
                    }
                    _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    _dissipateEnd = Time.time + (config != null ? config.dissipateTimeout : 0f);
                    break;
                case VisitorState.Gone:
                    Destroy(gameObject);
                    break;
            }
        }

        // ---------- Passive ----------

        bool BeginPassive()
        {
            Transform eye = ResolveViewer();
            if (eye == null)
            {
                Debug.LogWarning("[Visitors] Passive : aucun observateur (ni viewer ni caméra principale).", this);
                return false;
            }
            if (!TryPlanCrossing(eye, out _crossingStart, out _crossingEnd))
            {
                Debug.LogWarning("[Visitors] Passive : aucune traversée valide sur le NavMesh.", this);
                return false;
            }

            transform.SetPositionAndRotation(_crossingStart,
                Quaternion.LookRotation(Flat(_crossingEnd - _crossingStart), Vector3.up));
            _agent.enabled = true;
            if (!_agent.isOnNavMesh && !_agent.Warp(_crossingStart))
                return false;
            _agent.speed = config.passiveSpeed;
            _agent.angularSpeed = config.passiveAngularSpeed;
            _agent.acceleration = config.passiveAcceleration;
            _agent.isStopped = false;
            if (!_agent.SetDestination(_crossingEnd))
                return false;

            // Le nuage se forme sur place plutôt que d'apparaître déjà dense.
            var main = _particles.main;
            main.prewarm = false;
            _particles.Play(true);
            return true;
        }

        void TickPassive()
        {
            Transform eye = ResolveViewer();
            if (eye != null && FlatDistance(eye.position, transform.position) < config.passiveRetreatDistance)
            {
                EnterState(VisitorState.Dissipating);
                return;
            }
            if (_agent.pathPending) return;
            if (!_agent.hasPath || _agent.remainingDistance <= config.arrivalTolerance)
                EnterState(VisitorState.Dissipating);
        }

        /// <summary>
        /// Tire des traversées perpendiculaires au regard et garde la première dont les deux bouts sont sur
        /// le NavMesh, le chemin complet, sans grand détour et toujours hors de la distance minimale.
        /// </summary>
        bool TryPlanCrossing(Transform eye, out Vector3 start, out Vector3 end)
        {
            start = end = default;
            Vector3 eyePos = eye.position;
            Vector3 forward = Flat(eye.forward);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            var path = new NavMeshPath();

            for (int i = 0; i < config.passivePlanAttempts; i++)
            {
                float distance = Random.Range(config.passiveDistanceMin, config.passiveDistanceMax);
                float angle = Random.Range(-config.passiveViewAngle, config.passiveViewAngle);
                Vector3 axis = Quaternion.Euler(0f, angle, 0f) * forward;
                Vector3 center = eyePos + axis * distance;
                Vector3 side = Vector3.Cross(Vector3.up, axis) * (Random.value < 0.5f ? -1f : 1f);

                if (!NavMesh.SamplePosition(center - side * config.passiveHalfLength, out NavMeshHit a,
                        config.navMeshSampleRadius, NavMesh.AllAreas)) continue;
                if (!NavMesh.SamplePosition(center + side * config.passiveHalfLength, out NavMeshHit b,
                        config.navMeshSampleRadius, NavMesh.AllAreas)) continue;
                if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete) continue;
                if (!IsFarCrossing(path.corners, eyePos)) continue;

                start = a.position;
                end = b.position;
                return true;
            }
            return false;
        }

        bool IsFarCrossing(Vector3[] corners, Vector3 eyePos)
        {
            if (corners.Length < 2) return false;
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
            {
                length += Vector3.Distance(corners[i - 1], corners[i]);
                if (FlatSegmentDistance(eyePos, corners[i - 1], corners[i]) < config.passiveMinViewerDistance)
                    return false;
            }
            float straight = Vector3.Distance(corners[0], corners[corners.Length - 1]);
            return straight >= config.passiveHalfLength && length <= straight * config.passiveMaxPathStretch;
        }

        // ---------- Dissipating ----------

        void TickDissipating()
        {
            if (_particles.particleCount == 0 || Time.time >= _dissipateEnd)
                EnterState(VisitorState.Gone);
        }

        // ---------- Outils ----------

        Transform ResolveViewer()
        {
            if (viewer != null) return viewer;
            Camera main = Camera.main;
            return main != null ? main.transform : null;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static float FlatDistance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;

        static float FlatSegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = Flat(b - a);
            Vector3 ap = Flat(p - a);
            float sq = ab.sqrMagnitude;
            float t = sq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / sq) : 0f;
            return (ap - ab * t).magnitude;
        }
    }
}
