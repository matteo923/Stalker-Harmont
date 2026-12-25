using System;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Trailer
{
    /// <summary>
    /// Marionnette d'un plan : suit <see cref="points"/> à la vitesse réglée, tournée vers sa direction, et s'arrête au
    /// dernier. Ni moteur, ni entrée, ni collision : la hauteur du sol est celle des points. AC_Player reçoit la vitesse
    /// réelle dans le repère du corps, amortie, avec la foulée du joueur (<see cref="PlayerAnimator.Cadence"/>) ; elle
    /// ralentit avant les virages et l'arrivée. À l'arrêt, le retour à l'idle ferait glisser les deux pieds : le pied
    /// d'appui reste verrouillé au sol, l'autre finit son pas, puis le premier le rejoint (IK des jambes).
    /// Le trajet part à l'activation de l'objet : une piste Activation le cale dans la Timeline.
    /// </summary>
    public sealed class TrailerPuppet : MonoBehaviour
    {
        const float ArrivalTolerance = 1e-3f; // m
        const float MinStepTime = 0.25f;      // s
        const float ClosingStepTime = 0.35f;  // s
        const float StepLift = 0.05f;         // m, hauteur d'un pas d'arrêt
        const float SettleSpeed = 0.2f;       // m/s, pose du pied d'appui
        const float MaxHeelRaise = 60f;       // degrés, talon levé autour de l'orteil quand la jambe d'appui est trop tendue
        const float StanceTolerance = 0.08f;  // m, écart à la pose d'idle laissé tel quel, sans pas

        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");
        static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");

        [SerializeField] Animator animator;
        [Tooltip("Amortissement de l'animation et limites de cadence du joueur.")]
        [SerializeField] PlayerMotorConfig config;

        [Header("Trajet")]
        [Tooltip("Points du trajet, en coordonnées du monde, posés au sol. Le premier est le départ.")]
        [SerializeField] Vector3[] points = Array.Empty<Vector3>();
        [Tooltip("Vitesse de croisière (m/s) : 1,6 à la marche, 3,6 à la course.")]
        [SerializeField, Min(0f)] float speed = 1.6f;
        [Tooltip("Accélération (m/s²).")]
        [SerializeField, Min(0.1f)] float acceleration = 4f;
        [Tooltip("Freinage (m/s²) avant un virage et à l'arrivée ; trop fort, les pieds glissent.")]
        [SerializeField, Min(0.1f)] float braking = 2.5f;
        [Tooltip("Vitesse de rotation (degrés/s).")]
        [SerializeField, Min(1f)] float turnSpeed = 240f;
        [Tooltip("Écart entre le corps et sa direction (degrés) : x pleine vitesse en dessous, y pivote sur place au-delà.")]
        [SerializeField] Vector2 turnAngles = new Vector2(15f, 120f);

        [Header("Lampe")]
        [SerializeField] Flashlight lamp;
        [Tooltip("Lampe allumée à la main ; sinon absente.")]
        [SerializeField] bool lampOn;

        [Header("Foulée")]
        [Tooltip("Vitesses naturelles des clips de marche (m/s) : x droite, y gauche, z avant, w arrière. Écrites par Build All depuis AC_Player.")]
        [SerializeField] Vector4 walkSpeeds = Vector4.one;
        [Tooltip("Vitesses naturelles des clips de course (m/s), même ordre. Écrites par Build All depuis AC_Player.")]
        [SerializeField] Vector4 runSpeeds = Vector4.one * 3f;

        int _next;
        float _speed;
        Vector2 _smoothed, _smoothVelocity;
        Leg[] _legs;
        Transform _hips;
        bool _halting;
        float _haltTime, _haltSink;

        /// <summary>Vrai du départ à l'arrivée au dernier point.</summary>
        public bool IsMoving => _next < points.Length;

        void Awake()
        {
            if (animator == null || config == null)
            {
                Debug.LogError("[TrailerPuppet] Animator ou PlayerMotorConfig manquant.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _legs = new[]
            {
                new Leg(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes),
                new Leg(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes),
            };
            if (lamp != null) lamp.gameObject.SetActive(lampOn);
        }

        void OnEnable() => Restart();

        /// <summary>Reprend le trajet à l'arrêt, au premier point, face au suivant.</summary>
        public void Restart()
        {
            _next = 1;
            _speed = 0f;
            _halting = false;
            _smoothed = _smoothVelocity = Vector2.zero;
            if (points.Length == 0) return;
            transform.position = points[0];
            if (points.Length > 1 && TryDirection(points[0], points[1], out Vector3 direction))
                transform.rotation = Quaternion.LookRotation(direction);
        }

        void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return;
            Vector3 start = transform.position;
            if (IsMoving) Advance(deltaTime);
            Animate((transform.position - start) / deltaTime, deltaTime);
        }

        /// <summary>Après l'Animator : bottes posées sur le sol (les clips de marche les enfoncent), puis pas d'arrêt.</summary>
        void LateUpdate()
        {
            float sink = 0f;
            foreach (Leg leg in _legs) sink = Mathf.Max(sink, leg.Sink(transform));
            // À l'arrêt, les pas posent les pieds : le bassin redescend vite, sinon les jambes seraient trop courtes.
            if (_halting) sink = Mathf.Min(sink, _haltSink * (1f - _haltTime / MinStepTime));
            _hips.position += Vector3.up * Mathf.Max(0f, sink);

            if (!_halting)
            {
                foreach (Leg leg in _legs) leg.Track(Time.deltaTime);
                if (!IsLastBraking()) return;
                BeginHalt(sink); // cette image garde la pose animée
            }
            else _haltTime += Time.deltaTime;
            foreach (Leg leg in _legs) leg.Plant(_haltTime, transform);
        }

        /// <summary>Vrai au freinage final, dès que la vitesse passe sous celle où le blend tree se mêle à l'idle.</summary>
        bool IsLastBraking() => _next == points.Length - 1
            && _speed <= walkSpeeds.z * config.animationMinCadence
            && Vector3.Distance(transform.position, points[_next]) <= _speed * _speed / (2f * braking) + ArrivalTolerance;

        void BeginHalt(float sink)
        {
            _haltSink = sink;
            _halting = true;
            _haltTime = 0f;
            Leg swing = _legs[0].Speed > _legs[1].Speed ? _legs[0] : _legs[1];
            Leg stance = swing == _legs[0] ? _legs[1] : _legs[0];
            float landing = Mathf.Max(MinStepTime, _speed / braking);
            Vector3 end = points[points.Length - 1];
            swing.StepTo(end, transform.rotation, 0f, landing);
            stance.StepTo(end, transform.rotation, landing, ClosingStepTime);
        }

        void Advance(float deltaTime)
        {
            float facing = 1f;
            if (TryDirection(transform.position, points[_next], out Vector3 direction))
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                    turnSpeed * deltaTime);
                facing = TurnFactor(Vector3.Angle(transform.forward, direction));
            }

            float target = speed * facing;
            _speed = Mathf.MoveTowards(_speed, target, (target > _speed ? acceleration : braking) * deltaTime);
            _speed = Mathf.Min(_speed, PathSpeedLimit());

            float travel = _speed * deltaTime;
            while (IsMoving)
            {
                float distance = Vector3.Distance(transform.position, points[_next]);
                if (distance > travel + ArrivalTolerance)
                {
                    transform.position = Vector3.MoveTowards(transform.position, points[_next], travel);
                    return;
                }
                transform.position = points[_next++];
                travel = Mathf.Max(0f, travel - distance);
            }
            _speed = 0f;
        }

        /// <summary>Vitesse la plus haute qui laisse freiner à temps pour chaque virage restant et pour l'arrivée.</summary>
        float PathSpeedLimit()
        {
            float limit = speed;
            float distance = 0f;
            Vector3 from = transform.position;
            for (int i = _next; i < points.Length; i++)
            {
                distance += Vector3.Distance(from, points[i]);
                float corner = 0f; // arrêt au dernier point
                if (i + 1 < points.Length)
                    corner = TryDirection(from, points[i], out Vector3 before) && TryDirection(points[i], points[i + 1], out Vector3 after)
                        ? speed * TurnFactor(Vector3.Angle(before, after)) : speed;
                limit = Mathf.Min(limit, Mathf.Sqrt(corner * corner + 2f * braking * distance));
                from = points[i];
            }
            return limit;
        }

        float TurnFactor(float angle) => 1f - Mathf.InverseLerp(turnAngles.x, turnAngles.y, angle);

        void Animate(Vector3 velocity, float deltaTime)
        {
            Vector3 local = transform.InverseTransformDirection(velocity);
            _smoothed = Vector2.SmoothDamp(_smoothed, new Vector2(local.x, local.z), ref _smoothVelocity,
                config.animationDampTime, Mathf.Infinity, deltaTime);

            Vector2 move = _smoothed;
            float cadence = 1f;
            float magnitude = _smoothed.magnitude;
            if (magnitude > 1e-4f)
            {
                Vector2 direction = _smoothed / magnitude;
                cadence = PlayerAnimator.Cadence(magnitude, PlayerAnimator.Natural(walkSpeeds, direction),
                    PlayerAnimator.Natural(runSpeeds, direction), config.animationMinCadence, config.animationMaxCadence);
                move = _smoothed / cadence;
            }
            animator.SetFloat(MoveX, move.x);
            animator.SetFloat(MoveY, move.y);
            animator.SetFloat(MoveSpeed, cadence);
        }

        /// <summary>Direction horizontale de <paramref name="from"/> à <paramref name="to"/> ; faux s'ils se superposent.</summary>
        static bool TryDirection(Vector3 from, Vector3 to, out Vector3 direction)
        {
            direction = to - from;
            direction.y = 0f;
            if (direction.sqrMagnitude < ArrivalTolerance * ArrivalTolerance) return false;
            direction.Normalize();
            return true;
        }

        /// <summary>Jambe : retient la pose d'idle du pied, puis le tient au sol et lui fait faire son pas d'arrêt.</summary>
        sealed class Leg
        {
            readonly Transform _upper, _lower, _foot, _toes;
            readonly float _reach;
            bool _idleKnown;
            Vector3 _idlePosition, _last, _velocity, _from, _to, _toe;
            Quaternion _idleRotation, _fromRotation, _toRotation;
            float _start, _duration, _lift, _heel, _idleToeHeight;

            /// <summary>Vitesse horizontale du pied animé (m/s) : la plus grande est celle du pied levé.</summary>
            public float Speed => new Vector2(_velocity.x, _velocity.z).magnitude;

            public Leg(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, HumanBodyBones toes)
            {
                _upper = animator.GetBoneTransform(upper);
                _lower = animator.GetBoneTransform(lower);
                _foot = animator.GetBoneTransform(foot);
                _toes = animator.GetBoneTransform(toes);
                _reach = 0.999f * (Vector3.Distance(_upper.position, _lower.position) + Vector3.Distance(_lower.position, _foot.position));
            }

            /// <summary>
            /// Enfoncement du pied animé (m) : cheville ou orteil sous sa hauteur d'idle. La première pose, avant le
            /// départ, est celle d'idle.
            /// </summary>
            public float Sink(Transform body)
            {
                if (!_idleKnown)
                {
                    _idleKnown = true;
                    _idlePosition = body.InverseTransformPoint(_foot.position);
                    _idleRotation = Quaternion.Inverse(body.rotation) * _foot.rotation;
                    _idleToeHeight = _toes.position.y - body.position.y;
                    _last = _foot.position;
                }
                return Mathf.Max(_idlePosition.y - (_foot.position.y - body.position.y),
                    _idleToeHeight - (_toes.position.y - body.position.y));
            }

            /// <summary>Relève la vitesse du pied animé.</summary>
            public void Track(float deltaTime)
            {
                if (deltaTime > 0f) _velocity = (_foot.position - _last) / deltaTime;
                _last = _foot.position;
            }

            /// <summary>Prévoit le pas vers la pose d'idle du corps arrêté ; un pied déjà proche se pose où il est.</summary>
            public void StepTo(Vector3 bodyPosition, Quaternion bodyRotation, float start, float duration)
            {
                _start = start;
                _heel = 0f;
                _duration = duration;
                _from = _foot.position;
                _fromRotation = _foot.rotation;
                _toe = _toes.position;
                _to = bodyPosition + bodyRotation * _idlePosition;
                _toRotation = bodyRotation * _idleRotation;
                float distance = Vector2.Distance(new Vector2(_from.x, _from.z), new Vector2(_to.x, _to.z));
                _lift = distance > StanceTolerance ? StepLift : 0f;
                if (_lift == 0f) _to = new Vector3(_from.x, _to.y, _from.z);
            }

            public void Plant(float time, Transform body)
            {
                float t = Mathf.Clamp01((time - _start) / _duration);
                float eased = Mathf.SmoothStep(0f, 1f, t);
                if (t <= 0f)
                {
                    Settle(body.position.y);
                    RaiseHeel(body.right);
                }
                Vector3 position = Vector3.Lerp(_from, _to, eased) + Vector3.up * (_lift * 4f * t * (1f - t));
                // Le pied déjà levé garde son élan (tangente de départ d'Hermite) ; l'autre part de l'arrêt.
                if (_start <= 0f && _lift > 0f) position += _velocity * (_duration * t * (1f - t) * (1f - t));
                TwoBoneIK.Solve(_upper, _lower, _foot, position, Quaternion.Slerp(_fromRotation, _toRotation, eased),
                    _lower.position + body.forward);
            }

            /// <summary>Descend jusqu'au sol le pied d'appui verrouillé un peu haut.</summary>
            void Settle(float ground)
            {
                float gap = Mathf.Min(_from.y - _idlePosition.y, _toe.y - _idleToeHeight) - ground;
                Vector3 drop = Vector3.down * Mathf.Clamp(gap, 0f, SettleSpeed * Time.deltaTime);
                _from += drop;
                _toe += drop;
            }

            /// <summary>Le corps avance sur le pied d'appui : dès que la jambe est tendue, le talon se lève, l'orteil reste au sol.</summary>
            void RaiseHeel(Vector3 right)
            {
                Quaternion raise = Quaternion.AngleAxis(1f, right);
                float distance = Vector3.Distance(_upper.position, _from);
                while (distance > _reach && _heel < MaxHeelRaise)
                {
                    Vector3 ankle = _toe + raise * (_from - _toe);
                    float raised = Vector3.Distance(_upper.position, ankle);
                    if (raised >= distance) return; // lever plus haut n'aide plus
                    distance = raised;
                    _from = ankle;
                    _fromRotation = raise * _fromRotation;
                    _heel++;
                }
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < points.Length; i++)
            {
                Gizmos.DrawWireSphere(points[i], 0.1f);
                if (i > 0) Gizmos.DrawLine(points[i - 1], points[i]);
            }
        }
    }
}
