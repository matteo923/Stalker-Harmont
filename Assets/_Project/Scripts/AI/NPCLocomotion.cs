using Harmont.Combat;
using Harmont.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.AI
{
    /// <summary>Allure d'un PNJ hors visée.</summary>
    public enum NPCGait
    {
        Walk,
        Run,
    }

    /// <summary>
    /// Déplacement d'un PNJ : le NavMeshAgent avance, ce composant oriente le corps et anime AC_Player avec la vitesse
    /// réelle de l'agent, sans root motion. La foulée suit le déplacement comme chez le joueur
    /// (<see cref="PlayerAnimator"/> : position dans le blend tree et cadence). Hors visée, le PNJ regarde son chemin et
    /// ralentit, voire pivote sur place, tant qu'il ne lui fait pas face. En visée, la couche UpperBody tient la pose de
    /// visée ; les jambes marchent droit devant, de côté ou à reculons, jamais en diagonale (le mélange des clips y fait
    /// glisser les pieds), et le buste pivote du reste vers le point visé, que la tête regarde. <see cref="Lean"/> penche
    /// le buste de côté (<see cref="BodyLean"/>). Une liaison de NavMesh (bord de cellule) est franchie à l'allure du
    /// trajet : l'agent, lui, la sauterait en une image.
    /// </summary>
    [DefaultExecutionOrder(-10)] // buste et tête en place avant que NPCPerception regarde
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class NPCLocomotion : MonoBehaviour
    {
        /// <summary>Vitesse (m/s) sous laquelle le PNJ est considéré à l'arrêt.</summary>
        const float StoppedSpeed = 0.05f;
        /// <summary>Torsion maximale du buste, en degrés.</summary>
        const float MaxTwist = 90f;

        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");
        static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
        static readonly int AimParam = Animator.StringToHash("Aim");
        static readonly int WeaponParam = Animator.StringToHash("Weapon");
        static readonly int FireParam = Animator.StringToHash("Fire");

        [SerializeField] NPCLocomotionConfig config;
        [SerializeField] Animator animator;
        [Tooltip("Vitesses naturelles des clips de marche (m/s) : x droite, y gauche, z avant, w arrière. Écrites par Build NPC Stalker depuis AC_Player.")]
        [SerializeField] Vector4 walkSpeeds = Vector4.one;
        [Tooltip("Vitesses naturelles des clips de course (m/s), même ordre. Écrites par Build NPC Stalker depuis AC_Player.")]
        [SerializeField] Vector4 runSpeeds = Vector4.one * 3f;
        [SerializeField] BodyLean lean;

        NavMeshAgent _agent;
        int _upperLayer;
        float _aimWeight, _layerWeight;
        Vector2 _smoothed, _smoothVelocity;
        Vector3 _aimPoint;
        Transform _rightHand, _leftHand;
        /// <summary>Dos et poitrine, qui se partagent la torsion, puis tête.</summary>
        readonly Transform[] _torso = new Transform[3];
        readonly Quaternion[] _torsoSource = new Quaternion[3], _torsoTwisted = new Quaternion[3];
        const int TwistedBones = 2, HeadIndex = 2;
        Vector3 _headForward; // direction du visage dans le repère de l'os de la tête
        float _twist;
        int _strafeQuarter; // sens de marche en visée : quarts de tour depuis le point visé
        bool _strafing;
        bool _onLink;
        Vector3 _linkVelocity;

        /// <summary>Allure du trajet en cours, modifiable en route.</summary>
        public NPCGait Gait { get; set; }
        /// <summary>Vrai de <see cref="MoveTo"/> à l'arrivée ou à <see cref="Stop"/>.</summary>
        public bool IsMoving { get; private set; }
        /// <summary>
        /// Vrai si le dernier trajet s'est achevé à la destination ; faux si elle est hors d'atteinte (le PNJ s'arrête
        /// alors au point accessible le plus proche).
        /// </summary>
        public bool HasArrived { get; private set; }
        public bool IsAiming { get; private set; }
        /// <summary>Point visé au dernier <see cref="AimAt"/>.</summary>
        public Vector3 AimPoint => _aimPoint;
        /// <summary>Part de la visée dans la pose, 0 à 1 (fondu à l'entrée et à la sortie).</summary>
        public float AimWeight => _aimWeight;
        /// <summary>Vrai si le PNJ a une arme en main (<see cref="NPCWeapon"/>) : hors visée, il la porte au lieu de laisser pendre les bras.</summary>
        public bool CarriesWeapon { get; set; }
        /// <summary>Buste penché, -1 à gauche du regard, 1 à droite, 0 debout ; suivi en douceur.</summary>
        public float Lean
        {
            get => lean != null ? lean.Target : 0f;
            set { if (lean != null) lean.Target = value; }
        }
        public Vector3 Velocity => _onLink ? _linkVelocity : _agent != null ? _agent.velocity : Vector3.zero;

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _upperLayer = animator != null ? animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer) : -1;
            if (config == null || _upperLayer < 0)
            {
                Debug.LogError("[NPCLocomotion] Réglages, Animator ou couche UpperBody manquants.", this);
                enabled = false;
                return;
            }
            _torso[0] = animator.GetBoneTransform(HumanBodyBones.Spine);
            _torso[1] = animator.GetBoneTransform(HumanBodyBones.Chest);
            _torso[HeadIndex] = animator.GetBoneTransform(HumanBodyBones.Head);
            // Au réveil, le modèle est en pose de liaison : le visage regarde droit devant.
            _headForward = _torso[HeadIndex].InverseTransformDirection(transform.forward);
            _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            animator.applyRootMotion = false;
            animator.SetInteger(WeaponParam, (int)WeaponAnimationSet.Rifle);
            _agent.updateRotation = false;
            _agent.acceleration = config.acceleration;
            _agent.stoppingDistance = 0f;
            _agent.autoBraking = true;
            _agent.autoTraverseOffMeshLink = false; // voir UpdateLink
        }

        void OnDisable()
        {
            _onLink = false;
            if (_agent != null) Stop();
        }

        /// <summary>Part vers <paramref name="destination"/>. Faux si le PNJ est hors NavMesh ou la destination trop loin d'elle.</summary>
        public bool MoveTo(Vector3 destination, NPCGait gait = NPCGait.Walk)
        {
            if (!isActiveAndEnabled || !_agent.isOnNavMesh || !_agent.SetDestination(destination))
                return false;
            _agent.isStopped = false;
            Gait = gait;
            IsMoving = true;
            HasArrived = false;
            return true;
        }

        /// <summary>Abandonne le trajet : le PNJ freine puis s'arrête.</summary>
        public void Stop()
        {
            IsMoving = false;
            if (_agent.isActiveAndEnabled && _agent.isOnNavMesh) _agent.ResetPath();
        }

        /// <summary>Vise un point du monde ; à rappeler pour suivre une cible mobile.</summary>
        public void AimAt(Vector3 point)
        {
            _aimPoint = point;
            IsAiming = true;
        }

        public void StopAiming() => IsAiming = false;

        /// <summary>Joue le geste de tir ; en visée seulement.</summary>
        public void PlayFire()
        {
            if (IsAiming) animator.SetTrigger(FireParam);
        }

        void Update()
        {
            UpdateLink();
            UpdateArrival();
            UpdateFacing();
            UpdateLocomotion();
            UpdateAim();
        }

        void LateUpdate() => TwistTorso();

        /// <summary>Franchit une liaison en ligne droite, en gardant la vitesse d'entrée, rendue à l'agent à la sortie.</summary>
        void UpdateLink()
        {
            if (!_agent.isOnOffMeshLink)
            {
                _onLink = false;
                _linkVelocity = _agent.velocity;
                return;
            }
            _onLink = true;
            Vector3 position = transform.position;
            Vector3 end = _agent.currentOffMeshLinkData.endPos + Vector3.up * _agent.baseOffset;
            float speed = Mathf.MoveTowards(_linkVelocity.magnitude, _agent.speed, _agent.acceleration * Time.deltaTime);
            _linkVelocity = (end - position).normalized * speed;
            transform.position = Vector3.MoveTowards(position, end, speed * Time.deltaTime);
            if (transform.position != end) return;
            _agent.CompleteOffMeshLink();
            _agent.velocity = _linkVelocity;
        }

        void UpdateArrival()
        {
            if (!IsMoving || _agent.pathPending || _agent.remainingDistance > config.arrivalTolerance) return;
            HasArrived = _agent.pathStatus == NavMeshPathStatus.PathComplete;
            Stop();
        }

        void UpdateFacing()
        {
            Vector3 path = _onLink ? Flat(_linkVelocity)
                : IsMoving && !_agent.pathPending ? Flat(_agent.steeringTarget - transform.position) : Vector3.zero;
            Vector3 aim = IsAiming ? Flat(_aimPoint - transform.position) : Vector3.zero;
            Vector3 direction = IsAiming ? StrafeFacing(aim, path) : path;

            float speed = IsAiming ? config.aimSpeed : Gait == NPCGait.Run ? config.runSpeed : config.walkSpeed;
            if (direction != Vector3.zero)
            {
                if (!IsAiming)
                    speed *= Mathf.InverseLerp(Mathf.Max(config.pivotAngle, config.fullSpeedAngle + 1f),
                        config.fullSpeedAngle, Vector3.Angle(transform.forward, direction));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                    config.turnSpeed * Time.deltaTime);
            }
            _agent.speed = speed;
        }

        /// <summary>
        /// Orientation des jambes en visée : le trajet est exactement devant, à droite, derrière ou à gauche d'elles,
        /// au plus près du point visé ; face à lui à l'arrêt.
        /// </summary>
        Vector3 StrafeFacing(Vector3 aim, Vector3 path)
        {
            if (aim == Vector3.zero || path == Vector3.zero)
            {
                _strafing = false;
                return aim;
            }
            float angle = Vector3.SignedAngle(aim, path, Vector3.up);
            if (!_strafing || Mathf.Abs(Mathf.DeltaAngle(angle, _strafeQuarter * 90f)) > 45f + config.strafeHysteresis)
                _strafeQuarter = Mathf.RoundToInt(angle / 90f);
            _strafing = true;
            return Quaternion.Euler(0f, -_strafeQuarter * 90f, 0f) * path;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v : Vector3.zero;
        }

        /// <summary>
        /// Après l'Animator : dos et poitrine tournés, à parts égales, pour que le fusil (main droite vers main gauche)
        /// soit dans la direction du point visé, quelle que soit l'orientation du bassin dans le clip de marche ; puis tête tournée vers ce point.
        /// </summary>
        void TwistTorso()
        {
            // Hors champ, l'Animator n'écrit pas les os : repartir de sa dernière pose, pas de la torsion précédente.
            for (int i = 0; i < _torso.Length; i++)
            {
                if (_torso[i].localRotation != _torsoTwisted[i]) _torsoSource[i] = _torso[i].localRotation;
                _torso[i].localRotation = _torsoSource[i];
            }

            Vector3 rifle = Flat(_leftHand.position - _rightHand.position);
            Vector3 aim = Flat(_aimPoint - transform.position);
            if (IsAiming && rifle != Vector3.zero && aim != Vector3.zero)
            {
                float twist = Mathf.Clamp(Vector3.SignedAngle(rifle, aim, Vector3.up), -MaxTwist, MaxTwist);
                _twist = Mathf.MoveTowards(_twist, twist, 2f * config.turnSpeed * Time.deltaTime);
            }
            Quaternion share = Quaternion.AngleAxis(_twist * _aimWeight / TwistedBones, Vector3.up);
            for (int i = 0; i < TwistedBones; i++)
                _torso[i].rotation = share * _torso[i].rotation;

            Transform head = _torso[HeadIndex];
            if (lean != null)
            {
                lean.Facing = IsAiming ? aim : transform.forward;
                lean.ApplyPose(_torso[0], _torso[1], head);
            }
            Vector3 gaze = _aimPoint - head.position;
            if (_aimWeight > 0f && gaze.sqrMagnitude > 0.01f)
                head.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(head.TransformDirection(_headForward), gaze), _aimWeight) * head.rotation;

            for (int i = 0; i < _torso.Length; i++) _torsoTwisted[i] = _torso[i].localRotation;
        }

        void UpdateLocomotion()
        {
            Vector3 local = transform.InverseTransformDirection(Velocity);
            var target = new Vector2(local.x, local.z);
            if (target.magnitude < StoppedSpeed) target = Vector2.zero;
            _smoothed = Vector2.SmoothDamp(_smoothed, target, ref _smoothVelocity, config.animationDampTime,
                Mathf.Infinity, Time.deltaTime);

            Vector2 move = _smoothed;
            float cadence = 1f;
            float speed = _smoothed.magnitude;
            if (speed > 1e-4f)
            {
                Vector2 dir = _smoothed / speed;
                cadence = PlayerAnimator.Cadence(speed, PlayerAnimator.Natural(walkSpeeds, dir),
                    PlayerAnimator.Natural(runSpeeds, dir), config.animationMinCadence, config.animationMaxCadence);
                move = _smoothed / cadence;
            }
            animator.SetFloat(MoveX, move.x);
            animator.SetFloat(MoveY, move.y);
            animator.SetFloat(MoveSpeed, cadence);
        }

        void UpdateAim()
        {
            animator.SetBool(AimParam, IsAiming);
            float step = Time.deltaTime / config.aimBlendTime;
            _aimWeight = Mathf.MoveTowards(_aimWeight, IsAiming ? 1f : 0f, step);
            _layerWeight = Mathf.MoveTowards(_layerWeight, IsAiming || CarriesWeapon ? 1f : 0f, step);
            animator.SetLayerWeight(_upperLayer, _layerWeight);
        }
    }
}
