using Harmont.Core;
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
        Observing,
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
    /// Observing : il guette caché (nuage éteint) à distance de l'observateur, hors de son champ si possible,
    /// et se replace s'il en sort. Quand un <see cref="NoiseEmitted"/> lui parvient (boulon, course...), il
    /// apparaît au loin dans le champ, immobile, et fixe le joueur un moment, puis s'efface et reprend le guet.
    /// Il s'efface aussitôt si l'observateur s'approche trop.
    /// Changement de morale (<see cref="MoralManager.OnMoralChanged"/>) : le comportement suit le nouvel état.
    /// En guet caché, la bascule est immédiate ; pendant une apparition, elle attend qu'il se soit effacé ;
    /// pendant une traversée, elle attend la dissipation, après laquelle il reprend le guet au lieu de
    /// disparaître si la morale le demande.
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

        enum ObservePhase { Hidden, Staring, Fading }
        ObservePhase _observePhase;
        float _observeTimer;
        float _observeCooldownEnd;
        bool _listening;
        MoralManager _moral;

        /// <summary>État courant.</summary>
        public VisitorState State => _state;

        /// <summary>Réglages utilisés.</summary>
        public VisitorConfig Config => config;

        /// <summary>Début et fin de la traversée passive choisie (valides en état Passive et après).</summary>
        public Vector3 CrossingStart => _crossingStart;
        public Vector3 CrossingEnd => _crossingEnd;

        /// <summary>Vrai quand, en observation, il est apparu et fixe le joueur.</summary>
        public bool IsStaring => _state == VisitorState.Observing && _observePhase == ObservePhase.Staring;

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
            _moral = MoralManager.Instance;
            if (_moral != null) _moral.OnMoralChanged += HandleMoralChanged;
            EnterState(DesiredState());
        }

        /// <summary>Comportement voulu par la morale actuelle (passif sans MoralManager).</summary>
        VisitorState DesiredState() => StateFor(_moral != null ? _moral.State : MoralState.High);

        void HandleMoralChanged(float score, MoralState moralState)
        {
            // En guet caché, il change de comportement aussitôt ; sinon la bascule attend
            // la fin de l'apparition (TickObserving) ou de la traversée (TickDissipating).
            if (_state == VisitorState.Observing && _observePhase == ObservePhase.Hidden
                && StateFor(moralState) != VisitorState.Observing)
                EnterState(StateFor(moralState));
        }

        void Update()
        {
            switch (_state)
            {
                case VisitorState.Passive: TickPassive(); break;
                case VisitorState.Observing: TickObserving(); break;
                case VisitorState.Dissipating: TickDissipating(); break;
            }
        }

        /// <summary>Comportement associé à un état de morale.</summary>
        public static VisitorState StateFor(MoralState moralState)
        {
            switch (moralState)
            {
                case MoralState.High: return VisitorState.Passive;
                case MoralState.Medium: return VisitorState.Observing;
                // Morale basse : état propre à venir ; passif en attendant.
                default: return VisitorState.Passive;
            }
        }

        void OnDestroy()
        {
            StopListening();
            if (_moral != null) _moral.OnMoralChanged -= HandleMoralChanged;
            _moral = null;
        }

        void EnterState(VisitorState next)
        {
            if (next != VisitorState.Observing) StopListening();
            _state = next;
            switch (next)
            {
                case VisitorState.Observing:
                    if (!BeginObserving())
                        EnterState(VisitorState.Gone);
                    break;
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

        // ---------- Observing ----------

        bool BeginObserving()
        {
            Transform eye = ResolveViewer();
            if (eye == null)
            {
                Debug.LogWarning("[Visitors] Observing : aucun observateur (ni viewer ni caméra principale).", this);
                return false;
            }
            if (!TryFindLurkSpot(eye, out Vector3 spot))
            {
                Debug.LogWarning("[Visitors] Observing : aucun point de guet sur le NavMesh.", this);
                return false;
            }

            // Pas de déplacement visible en observation : l'agent reste éteint, il se replace caché.
            _agent.enabled = false;
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            PlaceFacing(spot, eye);
            _observePhase = ObservePhase.Hidden;
            _observeTimer = Time.time + config.observeRepositionInterval;
            _observeCooldownEnd = 0f;
            if (!_listening)
            {
                EventBus.Subscribe<NoiseEmitted>(OnNoise);
                _listening = true;
            }
            return true;
        }

        void StopListening()
        {
            if (!_listening) return;
            EventBus.Unsubscribe<NoiseEmitted>(OnNoise);
            _listening = false;
        }

        void TickObserving()
        {
            Transform eye = ResolveViewer();
            if (eye == null) return;

            switch (_observePhase)
            {
                case ObservePhase.Hidden:
                    if (DesiredState() != VisitorState.Observing)
                    {
                        EnterState(DesiredState());
                        return;
                    }
                    if (Time.time < _observeTimer) break;
                    _observeTimer = Time.time + config.observeRepositionInterval;
                    if (!IsGoodLurkSpot(eye, transform.position) && TryFindLurkSpot(eye, out Vector3 spot))
                        PlaceFacing(spot, eye);
                    break;

                case ObservePhase.Staring:
                    if (FlatDistance(eye.position, transform.position) < config.observeRetreatDistance
                        || Time.time >= _observeTimer)
                    {
                        BeginObserveFade();
                        break;
                    }
                    Vector3 toEye = Flat(eye.position - transform.position);
                    if (toEye.sqrMagnitude > 1e-4f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation,
                            Quaternion.LookRotation(toEye, Vector3.up), config.observeTurnSpeed * Time.deltaTime);
                    break;

                case ObservePhase.Fading:
                    if (_particles.particleCount > 0 && Time.time < _observeTimer) break;
                    _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    _observePhase = ObservePhase.Hidden;
                    _observeCooldownEnd = Time.time + config.observeCooldown;
                    _observeTimer = Time.time; // vérifie le guet tout de suite
                    break;
            }
        }

        void OnNoise(NoiseEmitted noise)
        {
            if (!isActiveAndEnabled || _state != VisitorState.Observing) return;
            if (_observePhase != ObservePhase.Hidden || Time.time < _observeCooldownEnd) return;
            float reach = Mathf.Max(noise.radius, config.observeHearingRange);
            if (FlatDistance(noise.position, transform.position) > reach) return;
            Transform eye = ResolveViewer();
            if (eye != null) Manifest(eye);
        }

        /// <summary>Apparaît au loin dans le champ de l'observateur et le fixe.</summary>
        void Manifest(Transform eye)
        {
            Vector3 spot = transform.position;
            bool visible = InDistanceRange(eye, spot)
                           && AngleFromView(eye, spot) <= config.observeAppearViewAngle;
            if (!visible && TrySampleSpot(eye, 0f, config.observeAppearViewAngle, out Vector3 inView))
                spot = inView;
            PlaceFacing(spot, eye);

            // Le nuage se forme sur place, immobile, tourné vers le joueur.
            var main = _particles.main;
            main.prewarm = false;
            _particles.Play(true);
            _observePhase = ObservePhase.Staring;
            _observeTimer = Time.time + config.observeStareDuration;
        }

        void BeginObserveFade()
        {
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            _observePhase = ObservePhase.Fading;
            _observeTimer = Time.time + config.dissipateTimeout;
        }

        bool IsGoodLurkSpot(Transform eye, Vector3 spot) =>
            InDistanceRange(eye, spot) && AngleFromView(eye, spot) > config.observeFieldHalfAngle;

        /// <summary>Point de guet hors du champ si possible, sinon n'importe où à bonne distance.</summary>
        bool TryFindLurkSpot(Transform eye, out Vector3 spot) =>
            TrySampleSpot(eye, config.observeFieldHalfAngle, 180f, out spot)
            || TrySampleSpot(eye, 0f, 180f, out spot);

        /// <summary>
        /// Tire sur le NavMesh un point à distance d'observation dont l'écart au regard (au sol) est compris
        /// entre <paramref name="minAngle"/> et <paramref name="maxAngle"/> degrés.
        /// </summary>
        bool TrySampleSpot(Transform eye, float minAngle, float maxAngle, out Vector3 spot)
        {
            spot = default;
            Vector3 forward = ViewForward(eye);
            for (int i = 0; i < config.observePlanAttempts; i++)
            {
                float angle = Random.Range(minAngle, maxAngle) * (Random.value < 0.5f ? -1f : 1f);
                float distance = Random.Range(config.observeDistanceMin, config.observeDistanceMax);
                Vector3 candidate = eye.position + Quaternion.Euler(0f, angle, 0f) * forward * distance;
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, config.navMeshSampleRadius,
                        NavMesh.AllAreas)) continue;
                if (!InDistanceRange(eye, hit.position)) continue;
                float actual = AngleFromView(eye, hit.position);
                if (actual < minAngle || actual > maxAngle) continue;
                spot = hit.position;
                return true;
            }
            return false;
        }

        bool InDistanceRange(Transform eye, Vector3 p)
        {
            float d = FlatDistance(eye.position, p);
            return d >= config.observeDistanceMin && d <= config.observeDistanceMax;
        }

        static float AngleFromView(Transform eye, Vector3 p) =>
            Vector3.Angle(ViewForward(eye), Flat(p - eye.position));

        static Vector3 ViewForward(Transform eye)
        {
            Vector3 forward = Flat(eye.forward);
            return forward.sqrMagnitude < 1e-4f ? Vector3.forward : forward.normalized;
        }

        void PlaceFacing(Vector3 spot, Transform eye)
        {
            Vector3 toEye = Flat(eye.position - spot);
            transform.SetPositionAndRotation(spot,
                toEye.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toEye, Vector3.up) : transform.rotation);
        }

        // ---------- Dissipating ----------

        void TickDissipating()
        {
            if (_particles.particleCount > 0 && Time.time < _dissipateEnd) return;
            // Après une traversée, la morale a pu passer en observation : il reprend le guet.
            EnterState(DesiredState() == VisitorState.Observing ? VisitorState.Observing : VisitorState.Gone);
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
