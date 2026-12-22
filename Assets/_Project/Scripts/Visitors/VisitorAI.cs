using Harmont.Core;
using Harmont.Morale;
using Harmont.Player;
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
        Aggressive,
        Dissipating,
        Repelled,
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
    /// Coup de feu (<see cref="InvestigateGunshot"/>, appelé par le <see cref="VisitorDirector"/>) : en guet caché, il
    /// se forme au loin hors du champ, marche en gardant ses distances jusqu'à un point du champ d'où il voit la
    /// scène, la fixe un moment, puis s'efface et reprend le guet.
    /// Aggressive (morale basse) : il se forme à quelque distance du joueur et le poursuit sur le NavMesh à
    /// <see cref="VisitorConfig.chaseSpeed"/> (plus vite que la marche, moins vite que la course), vers la
    /// dernière position où il l'a vu ; il le voit s'il est à portée et qu'aucun obstacle ne coupe la ligne.
    /// Sans le voir pendant <see cref="VisitorConfig.chaseLoseSightTime"/>, il est semé et se dissipe.
    /// Au contact, il s'arrête contre lui (<see cref="IsInReach"/>) : le joueur est ralenti, perd des PV
    /// (<see cref="DamageType.Void"/>) et le son s'assourdit, jusqu'à ce qu'il se dégage (à la course) ou meure.
    /// Barrage : en poursuite, tant qu'il voit le joueur, un tirage périodique (<see cref="VisitorConfig.blockChance"/>)
    /// l'envoie se placer sur le chemin du joueur vers la <see cref="SceneExit"/> la plus proche, quelques mètres
    /// devant lui, et y tenir la place un moment ; il n'y va que si un contournement praticable reste ouvert autour
    /// de la zone qu'il occupe, il ne supprime donc jamais toute issue. Le barrage cesse au bout du temps, si le
    /// joueur s'approche tout près ou s'il est déjà passé ; la poursuite reprend.
    /// Changement de morale (<see cref="MoralManager.OnMoralChanged"/>) : le comportement suit le nouvel état.
    /// En guet caché, la bascule est immédiate ; pendant une apparition, elle attend qu'il se soit effacé ;
    /// pendant une traversée, elle attend la dissipation, après laquelle il reprend le guet au lieu de
    /// disparaître si la morale le demande (ou reprend la poursuite, sauf s'il vient d'être semé) ; en
    /// poursuite, une morale remontée le fait se dissiper.
    /// Répulsion (<see cref="IRepellable"/>, décharge de l'Éclat) : s'il est visible, il recule loin du joueur à la
    /// force reçue (m/s, freinée en <see cref="VisitorConfig.repelRecoilTime"/>), ses poussières sont soufflées
    /// vers l'extérieur et cessent d'apparaître, puis il reste inactif le temps de la répulsion. Une poursuite
    /// prend fin (comme s'il avait été semé) : ensuite il reprend le guet si la morale le demande, sinon disparaît.
    /// Un déclencheur (couche Ignore Raycast) créé au réveil permet à la décharge de le toucher.
    /// Balles (<see cref="IBulletPermeable"/>, dégâts Physical) : elles le traversent sans le blesser ; visible, il se disperse
    /// <see cref="VisitorConfig.bulletDisperseTime"/> s (arrêté, contact rompu, balles suivantes sans effet), puis
    /// se reforme et reprend ce qu'il faisait. La zone touchée est un collider plein (couche Ignore Raycast) qui
    /// n'entre en collision avec rien.
    /// L'agent est désactivé dans le prefab et activé seulement une fois posé sur le NavMesh.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(ParticleSystem))]
    [DisallowMultipleComponent]
    public sealed class VisitorAI : MonoBehaviour, IRepellable, IBulletPermeable
    {
        [SerializeField] VisitorConfig config;

        [Tooltip("Observateur dont le Visiteur traverse le champ de vision (vide = caméra principale).")]
        [SerializeField] Transform viewer;

        [Tooltip("Cible poursuivie en morale basse (vide = joueur, PlayerMotor de la scène).")]
        [SerializeField] Transform chaseTarget;

        NavMeshAgent _agent;
        ParticleSystem _particles;
        VisitorState _state = VisitorState.Idle;
        Vector3 _crossingStart;
        Vector3 _crossingEnd;
        float _dissipateEnd;

        enum ObservePhase { Hidden, Approaching, Staring, Fading }
        ObservePhase _observePhase;
        float _observeTimer;
        float _observeCooldownEnd;
        bool _listening;
        bool _watchesScene;
        Vector3 _scene;
        MoralManager _moral;

        float _lastSeenTime;
        Vector3 _lastKnownTarget;
        float _repathTime;
        bool _inReach;
        bool _shaken;
        float _defaultStoppingDistance;

        bool _blocking;
        Vector3 _blockPoint;
        Vector3 _blockExit;
        float _blockEnd;
        float _nextBlockDecision;
        NavMeshPath _path;

        const string ContactModifier = "VisitorContact";
        const float OpenCutoff = 22000f;
        bool _contact;
        PlayerMotor _contactMotor;
        Transform _damageOwner;
        IDamageable _damageTarget;
        float _muffle;
        AudioLowPassFilter _muffleFilter;

        const int IgnoreRaycastLayer = 2;
        Vector3 _repelDirection;
        float _repelSpeed;
        float _repelStart;
        float _repelEnd;
        ParticleSystem.Particle[] _scatterBuffer;

        CapsuleCollider _bulletHitbox;
        VisitorVisualController _visual;
        bool _dispersed;
        float _disperseEnd;
        bool _reforming;
        float _spread;

        /// <summary>État courant.</summary>
        public VisitorState State => _state;

        /// <summary>Réglages utilisés.</summary>
        public VisitorConfig Config => config;

        /// <summary>Début et fin de la traversée passive choisie (valides en état Passive et après).</summary>
        public Vector3 CrossingStart => _crossingStart;
        public Vector3 CrossingEnd => _crossingEnd;

        /// <summary>Vrai quand, en observation, il est apparu et fixe le joueur.</summary>
        public bool IsStaring => _state == VisitorState.Observing && _observePhase == ObservePhase.Staring;

        /// <summary>Vrai quand, après un coup de feu, il marche vers le point d'où observer la scène.</summary>
        public bool IsApproachingScene => _state == VisitorState.Observing && _observePhase == ObservePhase.Approaching;

        /// <summary>Vrai s'il peut aller observer un coup de feu : en guet caché, délai d'apparition écoulé.</summary>
        public bool CanInvestigate => isActiveAndEnabled && _state == VisitorState.Observing
                                      && _observePhase == ObservePhase.Hidden && Time.time >= _observeCooldownEnd
                                      && DesiredState() == VisitorState.Observing;

        /// <summary>Vrai quand, en poursuite, il a rattrapé la cible.</summary>
        public bool IsInReach => _state == VisitorState.Aggressive && _inReach;

        /// <summary>Vrai si la dernière poursuite s'est terminée parce que la cible l'a semé.</summary>
        public bool WasShaken => _shaken;

        /// <summary>Secondes depuis qu'il a vu la cible pour la dernière fois (en poursuite).</summary>
        public float TimeSinceSeen => Time.time - _lastSeenTime;

        /// <summary>Vrai quand, en poursuite, il va barrer ou barre la route de la sortie la plus proche.</summary>
        public bool IsBlocking => _state == VisitorState.Aggressive && _blocking;

        /// <summary>Point où il barre la route (valide quand <see cref="IsBlocking"/>).</summary>
        public Vector3 BlockPoint => _blockPoint;

        /// <summary>Point du NavMesh de la sortie dont il barre la route (valide quand <see cref="IsBlocking"/>).</summary>
        public Vector3 BlockExitPoint => _blockExit;

        /// <summary>Vrai tant qu'il touche la cible : ralentie, blessée (Void) et son assourdi.</summary>
        public bool IsInContact => _contact;

        /// <summary>Niveau d'assourdissement du son, 0..1 (monte au contact, retombe une fois dégagé).</summary>
        public float MuffleLevel => _muffle;

        /// <summary>Vrai tant qu'il est repoussé par une décharge (recul puis inactivité).</summary>
        public bool IsRepelled => _state == VisitorState.Repelled;

        /// <summary>Vrai tant qu'une balle le tient dispersé (arrêté, sans contact).</summary>
        public bool IsDispersed => _dispersed;

        /// <summary>Identifiant du ralentissement posé sur le PlayerMotor au contact.</summary>
        public static string ContactModifierId => ContactModifier;

        /// <summary>Cible poursuivie ; vide = joueur de la scène.</summary>
        public Transform ChaseTarget
        {
            get => chaseTarget;
            set => chaseTarget = value;
        }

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
            _defaultStoppingDistance = _agent.stoppingDistance;
            _agent.enabled = false;
            _path = new NavMeshPath();
            _visual = GetComponent<VisitorVisualController>();
            CreateRepelHitbox();
            CreateBulletHitbox();
        }

        /// <summary>Déclencheur enfant que la décharge (OverlapSphere) touche ; hors des rayons par défaut.</summary>
        void CreateRepelHitbox()
        {
            var go = new GameObject("RepelHitbox") { layer = IgnoreRaycastLayer };
            go.transform.SetParent(transform, false);
            var hitbox = go.AddComponent<CapsuleCollider>();
            hitbox.isTrigger = true;
            hitbox.radius = config != null ? config.repelHitRadius : 0.6f;
            hitbox.height = config != null ? config.repelHitHeight : 1.9f;
            hitbox.center = Vector3.up * hitbox.height * 0.5f;
        }

        /// <summary>
        /// Collider plein que touchent les tirs (ils ignorent les déclencheurs) : actif seulement quand il est
        /// visible et formé, sans collision avec aucune couche (le joueur et les boulons le traversent).
        /// </summary>
        void CreateBulletHitbox()
        {
            var go = new GameObject("BulletHitbox") { layer = IgnoreRaycastLayer };
            go.transform.SetParent(transform, false);
            _bulletHitbox = go.AddComponent<CapsuleCollider>();
            _bulletHitbox.enabled = false;
            _bulletHitbox.excludeLayers = ~0;
            _bulletHitbox.radius = config != null ? config.bulletHitRadius : 0.4f;
            _bulletHitbox.height = config != null ? config.repelHitHeight : 1.9f;
            _bulletHitbox.center = Vector3.up * _bulletHitbox.height * 0.5f;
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
            // En poursuite, une morale remontée le fait se dissiper.
            else if (_state == VisitorState.Aggressive && StateFor(moralState) != VisitorState.Aggressive)
                EnterState(VisitorState.Dissipating);
        }

        void Update()
        {
            if (_dispersed && Time.time >= _disperseEnd) EndDispersion();
            // Dispersé, il ne fait rien : la balle ne fait que le retarder.
            if (!_dispersed) TickState();
            if (_dispersed || _reforming) TickSpread(Time.deltaTime);
            _bulletHitbox.enabled = CanBeDispersed;
            if (config != null) TickContact(Time.deltaTime);
        }

        void TickState()
        {
            switch (_state)
            {
                case VisitorState.Passive: TickPassive(); break;
                case VisitorState.Observing: TickObserving(); break;
                case VisitorState.Aggressive: TickAggressive(); break;
                case VisitorState.Dissipating: TickDissipating(); break;
                case VisitorState.Repelled: TickRepelled(); break;
            }
        }

        /// <summary>Comportement associé à un état de morale.</summary>
        public static VisitorState StateFor(MoralState moralState)
        {
            switch (moralState)
            {
                case MoralState.High: return VisitorState.Passive;
                case MoralState.Medium: return VisitorState.Observing;
                default: return VisitorState.Aggressive;
            }
        }

        void OnDestroy()
        {
            StopListening();
            SetContact(false);
            if (_muffle > 0f) ApplyMuffle(0f);
            if (_moral != null) _moral.OnMoralChanged -= HandleMoralChanged;
            _moral = null;
        }

        void OnDisable()
        {
            CancelDispersion();
            if (_bulletHitbox != null) _bulletHitbox.enabled = false;
            SetContact(false);
            if (_muffle > 0f) ApplyMuffle(0f);
        }

        // ---------- Contact ----------

        /// <summary>
        /// Au contact (<see cref="IsInReach"/>) : ralentissement de <see cref="VisitorConfig.contactSlowPercent"/> sur
        /// le PlayerMotor, <see cref="VisitorConfig.contactDamagePerSecond"/> PV/s de type <see cref="DamageType.Void"/>
        /// et son assourdi (passe-bas sur l'auditeur, en fondu). Dégagé ou hors poursuite, tout cesse.
        /// </summary>
        void TickContact(float dt)
        {
            SetContact(IsInReach);
            if (_contact && dt > 0f && config.contactDamagePerSecond > 0f)
            {
                IDamageable body = ResolveDamageTarget();
                body?.TakeDamage(new DamageInfo(config.contactDamagePerSecond * dt, DamageType.Void, gameObject,
                    chaseTarget.position));
            }

            float fade = _contact ? config.contactMuffleFadeIn : config.contactMuffleFadeOut;
            float muffle = Mathf.MoveTowards(_muffle, _contact ? 1f : 0f, dt / fade);
            if (muffle != _muffle) ApplyMuffle(muffle);
        }

        void SetContact(bool contact)
        {
            if (contact == _contact) return;
            _contact = contact;
            if (contact)
            {
                _contactMotor = chaseTarget != null ? chaseTarget.GetComponentInParent<PlayerMotor>() : null;
                if (_contactMotor != null)
                    _contactMotor.AddSpeedModifier(ContactModifier, 1f - config.contactSlowPercent / 100f);
            }
            else
            {
                if (_contactMotor != null) _contactMotor.RemoveSpeedModifier(ContactModifier);
                _contactMotor = null;
            }
        }

        IDamageable ResolveDamageTarget()
        {
            if (chaseTarget == null) return null;
            if (_damageOwner != chaseTarget)
            {
                _damageOwner = chaseTarget;
                _damageTarget = chaseTarget.GetComponentInParent<IDamageable>();
            }
            return _damageTarget;
        }

        /// <summary>Filtre passe-bas sur l'auditeur : coupure de 22 kHz (ouvert, éteint) à contactMuffleCutoff.</summary>
        void ApplyMuffle(float level)
        {
            _muffle = level;
            if (_muffleFilter == null)
            {
                if (level <= 0f) return;
                AudioListener listener = FindAnyObjectByType<AudioListener>();
                if (listener == null) return;
                _muffleFilter = listener.GetComponent<AudioLowPassFilter>();
                if (_muffleFilter == null) _muffleFilter = listener.gameObject.AddComponent<AudioLowPassFilter>();
            }
            float cutoff = config != null ? config.contactMuffleCutoff : OpenCutoff;
            // Interpolation logarithmique : la coupure perçue descend régulièrement.
            _muffleFilter.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(OpenCutoff), Mathf.Log(cutoff), level));
            _muffleFilter.enabled = level > 0f;
        }

        void EnterState(VisitorState next)
        {
            CancelDispersion();
            if (next != VisitorState.Observing) StopListening();
            _state = next;
            switch (next)
            {
                case VisitorState.Observing:
                    if (!BeginObserving())
                        EnterState(VisitorState.Gone);
                    break;
                case VisitorState.Aggressive:
                    if (!BeginAggressive())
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
            _agent.stoppingDistance = _defaultStoppingDistance;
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
            _watchesScene = false;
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

                case ObservePhase.Approaching:
                    if (FlatDistance(eye.position, transform.position) < config.observeRetreatDistance)
                    {
                        BeginObserveFade();
                        break;
                    }
                    if (Time.time < _observeTimer && (_agent.pathPending
                        || (_agent.hasPath && _agent.remainingDistance > config.arrivalTolerance))) break;
                    _agent.enabled = false;
                    _observePhase = ObservePhase.Staring;
                    _observeTimer = Time.time + config.observeStareDuration;
                    break;

                case ObservePhase.Staring:
                    if (FlatDistance(eye.position, transform.position) < config.observeRetreatDistance
                        || Time.time >= _observeTimer)
                    {
                        BeginObserveFade();
                        break;
                    }
                    Vector3 toEye = Flat((_watchesScene ? _scene : eye.position) - transform.position);
                    if (toEye.sqrMagnitude > 1e-4f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation,
                            Quaternion.LookRotation(toEye, Vector3.up), config.observeTurnSpeed * Time.deltaTime);
                    break;

                case ObservePhase.Fading:
                    if (_particles.particleCount > 0 && Time.time < _observeTimer) break;
                    _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    _observePhase = ObservePhase.Hidden;
                    _watchesScene = false;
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

        /// <summary>
        /// Coup de feu à <paramref name="scene"/> : en guet caché, il se forme hors du champ et va à pied observer la
        /// scène de loin. Sans trajet valable, il reste caché (et ignore les bruits le temps du délai d'apparition,
        /// pour ne pas surgir dans le champ). Vrai s'il se met en route.
        /// </summary>
        public bool InvestigateGunshot(Vector3 scene)
        {
            if (!CanInvestigate) return false;
            Transform eye = ResolveViewer();
            if (eye == null) return false;
            if (!TryPlanApproach(eye, scene, out Vector3 start, out Vector3 end, out float length))
            {
                _observeCooldownEnd = Time.time + config.observeCooldown;
                return false;
            }

            Vector3 heading = Flat(end - start);
            transform.SetPositionAndRotation(start,
                heading.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(heading, Vector3.up) : transform.rotation);
            _agent.enabled = true;
            _agent.stoppingDistance = _defaultStoppingDistance;
            _agent.speed = config.investigateSpeed;
            _agent.angularSpeed = config.passiveAngularSpeed;
            _agent.acceleration = config.passiveAcceleration;
            if ((!_agent.isOnNavMesh && !_agent.Warp(start)) || !_agent.SetDestination(end))
            {
                _agent.enabled = false;
                _observeCooldownEnd = Time.time + config.observeCooldown;
                return false;
            }
            _agent.isStopped = false;

            _scene = scene;
            _watchesScene = true;
            var main = _particles.main;
            main.prewarm = false;
            _particles.Play(true);
            _observePhase = ObservePhase.Approaching;
            // Bien plus que le trajet : bloqué en route, il observe d'où il est.
            _observeTimer = Time.time + 2f * length / config.investigateSpeed + 2f;
            return true;
        }

        /// <summary>
        /// Trajet le plus court parmi plusieurs tirages : départ hors du champ (sa place actuelle si elle convient),
        /// arrivée au loin dans le champ, de préférence en vue de la scène, chemin entier à distance de l'observateur.
        /// </summary>
        bool TryPlanApproach(Transform eye, Vector3 scene, out Vector3 start, out Vector3 end, out float length)
        {
            const float blindPenalty = 1000f;
            start = end = default;
            length = 0f;
            float best = float.MaxValue;
            bool keepPlace = IsApproachStart(eye, transform.position);
            for (int i = 0; i < config.observePlanAttempts; i++)
            {
                // Sa place d'abord ; si rien n'en part en vue de la scène (guet isolé, derrière un mur), un autre départ.
                bool fromPlace = keepPlace && i < config.observePlanAttempts / 2;
                if (keepPlace && !fromPlace && best < blindPenalty) break;
                Vector3 from = transform.position;
                if (!fromPlace && !TrySampleApproachStart(eye, out from)) continue;
                if (!TrySampleSpot(eye, 0f, config.observeAppearViewAngle, out Vector3 to)) return false;
                if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path)
                    || _path.status != NavMeshPathStatus.PathComplete) continue;
                Vector3[] corners = _path.corners;
                if (!StaysFar(corners, eye.position)) continue;
                float pathLength = PathLength(corners);
                float score = pathLength + (SeesScene(to, scene) ? 0f : blindPenalty);
                if (score >= best) continue;
                best = score;
                start = from;
                end = to;
                length = pathLength;
            }
            return best < float.MaxValue;
        }

        bool IsApproachStart(Transform eye, Vector3 p)
        {
            float d = FlatDistance(eye.position, p);
            return d >= config.passiveMinViewerDistance && d <= config.observeDistanceMax
                   && AngleFromView(eye, p) > config.observeFieldHalfAngle;
        }

        /// <summary>Tire un départ hors du champ, au loin ; dans un lieu clos, peu de tirages conviennent.</summary>
        bool TrySampleApproachStart(Transform eye, out Vector3 start)
        {
            start = default;
            for (int i = 0; i < config.observePlanAttempts; i++)
            {
                float angle = Random.Range(config.observeFieldHalfAngle, 180f) * (Random.value < 0.5f ? -1f : 1f);
                float distance = Random.Range(config.passiveMinViewerDistance, config.observeDistanceMax);
                Vector3 candidate = eye.position + Quaternion.Euler(0f, angle, 0f) * ViewForward(eye) * distance;
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, config.navMeshSampleRadius,
                        NavMesh.AllAreas) || !IsApproachStart(eye, hit.position)) continue;
                start = hit.position;
                return true;
            }
            return false;
        }

        bool StaysFar(Vector3[] corners, Vector3 eyePos)
        {
            for (int i = 1; i < corners.Length; i++)
                if (FlatSegmentDistance(eyePos, corners[i - 1], corners[i]) < config.passiveMinViewerDistance)
                    return false;
            return corners.Length > 1;
        }

        /// <summary>Rien ne masque la scène depuis ce point, hormis ce qui la touche (le tireur, son arme).</summary>
        bool SeesScene(Vector3 from, Vector3 scene)
        {
            const float sceneRadius = 1.5f;
            return !Physics.Linecast(from + Vector3.up * config.chaseEyeHeight, scene, out RaycastHit hit,
                       config.chaseSightMask, QueryTriggerInteraction.Ignore)
                   || FlatDistance(hit.point, scene) <= sceneRadius;
        }

        void BeginObserveFade()
        {
            CancelDispersion();
            _agent.enabled = false;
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

        // ---------- Aggressive ----------

        bool BeginAggressive()
        {
            Transform target = ResolveChaseTarget();
            if (target == null)
            {
                Debug.LogWarning("[Visitors] Aggressive : aucune cible (ni chaseTarget ni PlayerMotor).", this);
                return false;
            }
            if (!TryFindChaseSpawn(target.position, out Vector3 spawn))
            {
                Debug.LogWarning("[Visitors] Aggressive : aucun point de départ sur le NavMesh.", this);
                return false;
            }

            Vector3 toTarget = Flat(target.position - spawn);
            transform.SetPositionAndRotation(spawn,
                toTarget.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toTarget, Vector3.up) : transform.rotation);
            _agent.enabled = true;
            if (!_agent.isOnNavMesh && !_agent.Warp(spawn))
                return false;
            _agent.speed = config.chaseSpeed;
            _agent.angularSpeed = config.chaseAngularSpeed;
            _agent.acceleration = config.chaseAcceleration;
            // S'arrête un peu en deçà de la portée pour l'atteindre malgré le retard du chemin.
            _agent.stoppingDistance = config.chaseCatchDistance * 0.5f;
            _agent.isStopped = false;

            // Il sait où est la cible en se formant ; le décompte pour le semer part de là.
            _lastSeenTime = Time.time;
            _lastKnownTarget = target.position;
            _repathTime = 0f;
            _inReach = false;
            _shaken = false;
            _blocking = false;
            _nextBlockDecision = Time.time + config.blockDecisionInterval;

            var main = _particles.main;
            main.prewarm = false;
            _particles.Play(true);
            return true;
        }

        void TickAggressive()
        {
            Transform target = ResolveChaseTarget();
            if (target == null)
            {
                EnterState(VisitorState.Dissipating);
                return;
            }

            bool seen = CanSee(target);
            if (seen)
            {
                _lastSeenTime = Time.time;
                _lastKnownTarget = target.position;
            }
            else if (Time.time - _lastSeenTime >= config.chaseLoseSightTime)
            {
                // Semé : il a perdu la cible de vue trop longtemps.
                _shaken = true;
                _inReach = false;
                EnterState(VisitorState.Dissipating);
                return;
            }

            _inReach = seen && FlatDistance(target.position, transform.position) <= config.chaseCatchDistance;

            if (!_blocking && seen && Time.time >= _nextBlockDecision)
            {
                _nextBlockDecision = Time.time + config.blockDecisionInterval;
                if (Random.value < config.blockChance) TryBlockExit();
            }
            if (_blocking) FaceTargetWhileHolding(target);

            if (Time.time < _repathTime) return;
            _repathTime = Time.time + config.chaseRepathInterval;
            if (_blocking && ShouldEndBlock(target.position)) _blocking = false;
            Vector3 goal = _blocking ? _blockPoint : _lastKnownTarget;
            if (!_blocking
                && NavMesh.SamplePosition(goal, out NavMeshHit hit, config.navMeshSampleRadius, NavMesh.AllAreas))
                goal = hit.position;
            _agent.SetDestination(goal);
        }

        /// <summary>
        /// Tente aussitôt (sans tirage) d'aller barrer la route entre la cible et la sortie de scène
        /// (<see cref="SceneExit"/>) la plus proche par le NavMesh : il se place sur ce chemin, devant la cible,
        /// seulement si un contournement praticable reste ouvert autour de lui. Vrai si un barrage est lancé.
        /// </summary>
        public bool TryBlockExit()
        {
            if (_state != VisitorState.Aggressive || !_agent.enabled) return false;
            Transform target = ResolveChaseTarget();
            if (target == null || !TryPlanBlock(target.position, out Vector3 point, out Vector3 exit)) return false;
            if (!NavMesh.CalculatePath(transform.position, point, NavMesh.AllAreas, _path)
                || _path.status != NavMeshPathStatus.PathComplete) return false;

            _blocking = true;
            _blockPoint = point;
            _blockExit = exit;
            // Le temps d'y aller, puis le temps de tenir la place.
            _blockEnd = Time.time + PathLength(_path.corners) / config.chaseSpeed + config.blockHoldTime;
            _repathTime = 0f;
            _agent.SetDestination(point);
            return true;
        }

        /// <summary>Fin du barrage : temps écoulé, cible tout près de lui, ou déjà passée (plus près de la sortie).</summary>
        bool ShouldEndBlock(Vector3 targetPos)
        {
            if (Time.time >= _blockEnd) return true;
            if (FlatDistance(targetPos, transform.position) <= config.blockRadius) return true;
            if (!TryPathLength(targetPos, _blockExit, out float targetToExit)) return true;
            return !TryPathLength(_blockPoint, _blockExit, out float blockToExit) || targetToExit < blockToExit;
        }

        void FaceTargetWhileHolding(Transform target)
        {
            if (_agent.pathPending || _agent.remainingDistance > config.arrivalTolerance) return;
            Vector3 toTarget = Flat(target.position - transform.position);
            if (toTarget.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(toTarget, Vector3.up), config.chaseAngularSpeed * Time.deltaTime);
        }

        /// <summary>
        /// Point de barrage sur le chemin de la cible vers la sortie la plus proche : à
        /// <see cref="VisitorConfig.blockAheadDistance"/> devant elle, assez loin d'elle et de la sortie,
        /// et autour duquel un contournement reste possible.
        /// </summary>
        bool TryPlanBlock(Vector3 targetPos, out Vector3 point, out Vector3 exit)
        {
            point = exit = default;
            if (!NavMesh.SamplePosition(targetPos, out NavMeshHit onTarget, config.navMeshSampleRadius,
                    NavMesh.AllAreas)) return false;
            Vector3 from = onTarget.position;

            Vector3[] route = null;
            float routeLength = float.MaxValue;
            foreach (SceneExit sceneExit in FindObjectsByType<SceneExit>())
            {
                if (!sceneExit.isActiveAndEnabled || !TrySampleExit(sceneExit, out Vector3 e)) continue;
                if (!NavMesh.CalculatePath(from, e, NavMesh.AllAreas, _path)
                    || _path.status != NavMeshPathStatus.PathComplete) continue;
                Vector3[] corners = _path.corners;
                float length = PathLength(corners);
                if (length >= routeLength) continue;
                route = corners;
                routeLength = length;
                exit = e;
            }
            if (route == null) return false;

            float ahead = Mathf.Min(config.blockAheadDistance, routeLength - config.blockMinExitDistance);
            if (ahead < config.blockRadius + config.chaseCatchDistance) return false; // trop près de la sortie
            if (!NavMesh.SamplePosition(PointAlong(route, ahead), out NavMeshHit onRoute, config.blockBypassWidth,
                    NavMesh.AllAreas)) return false;
            point = onRoute.position;
            if (FlatDistance(point, from) < config.blockRadius || FlatDistance(point, exit) < config.blockRadius)
                return false;
            return HasBypass(from, point, exit);
        }

        bool TrySampleExit(SceneExit sceneExit, out Vector3 point)
        {
            point = default;
            if (NavMesh.SamplePosition(sceneExit.transform.position, out NavMeshHit hit, config.navMeshSampleRadius,
                    NavMesh.AllAreas)
                || NavMesh.SamplePosition(sceneExit.SpawnPosition, out hit, config.navMeshSampleRadius,
                    NavMesh.AllAreas))
            {
                point = hit.position;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Vrai s'il existe, autour de la zone barrée (rayon <see cref="VisitorConfig.blockRadius"/>), un point de
        /// passage du NavMesh par lequel la cible rejoint la sortie sans jamais entrer dans cette zone.
        /// </summary>
        bool HasBypass(Vector3 from, Vector3 block, Vector3 exit)
        {
            const int directions = 8;
            float r = config.blockRadius;
            float offset = r + config.blockBypassWidth;
            for (int i = 0; i < directions; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 360f / directions, 0f) * Vector3.forward;
                if (!NavMesh.SamplePosition(block + dir * offset, out NavMeshHit hit, config.blockBypassWidth * 0.5f,
                        NavMesh.AllAreas)) continue;
                if (FlatDistance(hit.position, block) < r) continue;
                if (PathAvoids(from, hit.position, block, r) && PathAvoids(hit.position, exit, block, r))
                    return true;
            }
            return false;
        }

        /// <summary>Chemin complet de <paramref name="a"/> à <paramref name="b"/> restant hors du disque donné.</summary>
        bool PathAvoids(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, _path)
                || _path.status != NavMeshPathStatus.PathComplete) return false;
            Vector3[] corners = _path.corners;
            if (corners.Length == 0) return false;
            if (corners.Length == 1) return FlatDistance(corners[0], center) >= radius;
            for (int i = 1; i < corners.Length; i++)
                if (FlatSegmentDistance(center, corners[i - 1], corners[i]) < radius) return false;
            return true;
        }

        bool TryPathLength(Vector3 a, Vector3 b, out float length)
        {
            length = 0f;
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, _path)
                || _path.status != NavMeshPathStatus.PathComplete) return false;
            length = PathLength(_path.corners);
            return true;
        }

        static float PathLength(Vector3[] corners)
        {
            float length = 0f;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        static Vector3 PointAlong(Vector3[] corners, float distance)
        {
            for (int i = 1; i < corners.Length; i++)
            {
                float segment = Vector3.Distance(corners[i - 1], corners[i]);
                if (distance <= segment)
                    return Vector3.Lerp(corners[i - 1], corners[i], segment > 1e-6f ? distance / segment : 0f);
                distance -= segment;
            }
            return corners[corners.Length - 1];
        }

        /// <summary>La cible est à portée et rien ne coupe la ligne entre son regard et elle.</summary>
        bool CanSee(Transform target)
        {
            Vector3 eye = transform.position + Vector3.up * config.chaseEyeHeight;
            Vector3 aim = target.position + Vector3.up * config.chaseTargetHeight;
            if ((aim - eye).sqrMagnitude > config.chaseSightRange * config.chaseSightRange) return false;
            if (!Physics.Linecast(eye, aim, out RaycastHit hit, config.chaseSightMask, QueryTriggerInteraction.Ignore))
                return true;
            return hit.transform == target || hit.transform.IsChildOf(target);
        }

        /// <summary>Point du NavMesh à distance de départ de la cible, d'où un chemin complet la rejoint.</summary>
        bool TryFindChaseSpawn(Vector3 targetPos, out Vector3 spawn)
        {
            spawn = default;
            if (!NavMesh.SamplePosition(targetPos, out NavMeshHit onTarget, config.navMeshSampleRadius,
                    NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            for (int i = 0; i < config.observePlanAttempts; i++)
            {
                float distance = Random.Range(config.chaseSpawnDistanceMin, config.chaseSpawnDistanceMax);
                Vector3 candidate = targetPos
                                    + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * distance;
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, config.navMeshSampleRadius,
                        NavMesh.AllAreas)) continue;
                float d = FlatDistance(targetPos, hit.position);
                if (d < config.chaseSpawnDistanceMin || d > config.chaseSpawnDistanceMax) continue;
                if (!NavMesh.CalculatePath(hit.position, onTarget.position, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete) continue;
                spawn = hit.position;
                return true;
            }
            return false;
        }

        Transform ResolveChaseTarget()
        {
            if (chaseTarget == null)
            {
                PlayerMotor player = FindAnyObjectByType<PlayerMotor>();
                if (player != null) chaseTarget = player.transform;
            }
            return chaseTarget;
        }

        // ---------- Repelled ----------

        /// <summary>
        /// Décharge de l'Éclat : visible (traversée, apparition, poursuite), il recule à <paramref name="force"/> m/s
        /// loin du joueur, se disperse et reste inactif <paramref name="duration"/> s ; une poursuite prend fin.
        /// Sans effet s'il est caché, déjà en train de se dissiper ou repoussé.
        /// </summary>
        public void RepelByArtifact(float force, float duration)
        {
            if (config == null) return;
            bool visible = _state == VisitorState.Passive || _state == VisitorState.Aggressive
                           || (_state == VisitorState.Observing && _observePhase != ObservePhase.Hidden);
            if (!visible) return;

            CancelDispersion();
            if (_state == VisitorState.Aggressive) _shaken = true; // la poursuite ne reprendra pas
            StopListening();
            _inReach = false;
            _blocking = false;
            SetContact(false);
            _state = VisitorState.Repelled;

            Transform source = ResolveChaseTarget();
            if (source == null) source = ResolveViewer();
            Vector3 away = source != null ? Flat(transform.position - source.position) : Vector3.zero;
            _repelDirection = away.sqrMagnitude > 1e-4f ? away.normalized : -ViewForward(transform);
            _repelSpeed = Mathf.Max(0f, force);
            _repelStart = Time.time;
            _repelEnd = Time.time + Mathf.Max(config.repelRecoilTime, duration);

            if (_agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
            Scatter(force);
        }

        /// <summary>Souffle les poussières vers l'extérieur et coupe l'émission : le nuage se défait.</summary>
        void Scatter(float force)
        {
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            int count = _particles.particleCount;
            if (count == 0) return;
            if (_scatterBuffer == null || _scatterBuffer.Length < count)
                _scatterBuffer = new ParticleSystem.Particle[count];
            count = _particles.GetParticles(_scatterBuffer, count);
            bool local = _particles.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            Vector3 middle = Vector3.up * config.repelHitHeight * 0.5f;
            Vector3 center = local ? middle : transform.position + middle;
            Vector3 push = local ? transform.InverseTransformDirection(_repelDirection) : _repelDirection;
            float speed = force * config.repelScatterPerForce;
            for (int i = 0; i < count; i++)
            {
                Vector3 outward = _scatterBuffer[i].position - center;
                outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Random.onUnitSphere;
                _scatterBuffer[i].velocity += (outward + push) * speed;
            }
            _particles.SetParticles(_scatterBuffer, count);
        }

        void TickRepelled()
        {
            float t = (Time.time - _repelStart) / config.repelRecoilTime;
            if (t < 1f && _repelSpeed > 0f)
            {
                // Recul freiné jusqu'à l'arrêt, contraint au NavMesh quand l'agent est actif.
                Vector3 step = _repelDirection * (_repelSpeed * (1f - t) * Time.deltaTime);
                if (_agent.enabled && _agent.isOnNavMesh) _agent.Move(step);
                else transform.position += step;
            }
            if (Time.time < _repelEnd) return;

            // Inactivité finie : guet si la morale le demande, sinon il disparaît (jamais de reprise de poursuite).
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            EnterState(DesiredState() == VisitorState.Observing ? VisitorState.Observing : VisitorState.Gone);
        }

        // ---------- Balles ----------

        /// <summary>Vrai si une balle peut le disperser : visible (traversée, apparition, poursuite) et formé.</summary>
        bool CanBeDispersed => config != null && !_dispersed
                               && (_state == VisitorState.Passive || _state == VisitorState.Aggressive
                                   || IsStaring || IsApproachingScene);

        /// <summary>
        /// Balle (dégâts Physical) : aucune blessure, il se disperse un instant puis se reforme et reprend son
        /// comportement. Les autres types de dégâts sont sans effet.
        /// </summary>
        public void TakeDamage(in DamageInfo info)
        {
            if (info.type != DamageType.Physical || !isActiveAndEnabled || !CanBeDispersed) return;
            _dispersed = true;
            _reforming = false;
            _disperseEnd = Time.time + config.bulletDisperseTime;
            _bulletHitbox.enabled = false;
            _inReach = false;
            SetContact(false);
            if (_agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
            }
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (_visual != null) _visual.CondensationPaused = true;
        }

        /// <summary>Fin de la dispersion : il reprend sa route, ses poussières reviennent en place.</summary>
        void EndDispersion()
        {
            _dispersed = false;
            _reforming = true;
            if (_agent.enabled && _agent.isOnNavMesh) _agent.isStopped = false;
        }

        /// <summary>
        /// Écarte les poussières du centre (vite puis tenues), ou les ramène d'autant ; une fois revenues,
        /// l'émission et l'attraction vers la silhouette reprennent.
        /// </summary>
        void TickSpread(float dt)
        {
            float goal = _dispersed ? 1f : 0f;
            float time = _dispersed ? config.bulletDisperseTime * 0.5f : config.bulletReformTime;
            float spread = Mathf.MoveTowards(_spread, goal, dt / time);
            MoveDust((spread - _spread) * config.bulletScatterDistance);
            _spread = spread;
            if (!_reforming || _spread > 0f) return;
            CancelDispersion();
            _particles.Play(true);
        }

        /// <summary>Déplace chaque poussière de <paramref name="offset"/> m en s'éloignant du centre du nuage.</summary>
        void MoveDust(float offset)
        {
            int count = _particles.particleCount;
            if (count == 0 || offset == 0f) return;
            if (_scatterBuffer == null || _scatterBuffer.Length < count)
                _scatterBuffer = new ParticleSystem.Particle[count];
            count = _particles.GetParticles(_scatterBuffer, count);
            Vector3 center = Vector3.up * config.repelHitHeight * 0.5f;
            if (_particles.main.simulationSpace != ParticleSystemSimulationSpace.Local) center += transform.position;
            for (int i = 0; i < count; i++)
            {
                Vector3 outward = _scatterBuffer[i].position - center;
                float distance = outward.magnitude;
                if (distance < 1e-3f) continue;
                // Au retour, jamais au-delà du centre.
                _scatterBuffer[i].position += outward * (Mathf.Max(offset, -distance) / distance);
            }
            _particles.SetParticles(_scatterBuffer, count);
        }

        /// <summary>Oublie la dispersion en cours sans relancer l'émission (l'appelant décide de la suite du nuage).</summary>
        void CancelDispersion()
        {
            _dispersed = false;
            _reforming = false;
            _spread = 0f;
            if (_visual != null) _visual.CondensationPaused = false;
        }

        // ---------- Dissipating ----------

        void TickDissipating()
        {
            if (_particles.particleCount > 0 && Time.time < _dissipateEnd) return;
            // La morale a pu changer pendant ce temps : il reprend le guet, ou la poursuite s'il n'a pas été semé.
            VisitorState next = DesiredState();
            bool resume = next == VisitorState.Observing || (next == VisitorState.Aggressive && !_shaken);
            EnterState(resume ? next : VisitorState.Gone);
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
