using Harmont.Items;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Transmet à l'Animator (AC_Player) la vitesse horizontale de PlayerMotor dans le repère du personnage, amortie
    /// (PlayerMotorConfig.animationDampTime), sans root motion. Les clips du blend tree sont placés à leur vitesse
    /// naturelle (m/s) ; pour que la foulée suive le déplacement réel, la vitesse s est répartie entre une position
    /// dans le blend tree m (MoveX/MoveY, même direction) et une cadence k (MoveSpeed), avec s = k × m :
    /// <list type="bullet">
    /// <item>s ≤ kmin·marche : k = kmin, mélange avec la pose d'idle ;</item>
    /// <item>jusqu'à kmax·marche : clips de marche purs (m = marche), k = s / marche ;</item>
    /// <item>jusqu'à la course : m glisse de la marche à la course, k revient à 1 ;</item>
    /// <item>au-delà : m = s, k = 1.</item>
    /// </list>
    /// Marche et course de la direction : ellipse par quadrant entre les 4 vitesses naturelles (écrites par Build Player).
    /// <para>
    /// Haut du corps (couche UpperBody, masquée aux bras, au buste et à la tête) : Aim et Charge suivent la visée et
    /// la charge de BoltThrower, Throw démarre le geste (BoltThrower.ThrowStarted) dont l'Animation Event lâche le
    /// boulon (AnimatorEventRelay → BoltThrower.ReleaseBolt). Le poids de la couche monte pendant la visée, la charge
    /// et le geste ; il règle aussi l'orientation du buste et de la tête vers le point visé (OnAnimatorIK).
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(100)] // après PlayerMotor
    public sealed class PlayerAnimator : MonoBehaviour
    {
        public const string UpperBodyLayer = "UpperBody";
        public const string ThrowState = "Throw";

        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");
        static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
        static readonly int AimParam = Animator.StringToHash("Aim");
        static readonly int ChargeParam = Animator.StringToHash("Charge");
        static readonly int ThrowParam = Animator.StringToHash("Throw");
        static readonly int ThrowStateHash = Animator.StringToHash(ThrowState);

        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerMotorConfig config;
        [SerializeField] Animator animator;
        [Header("Haut du corps")]
        [SerializeField] PlayerInputReader input;
        [SerializeField] BoltThrower thrower;
        [Tooltip("Relais des Animation Events et d'OnAnimatorIK, sur l'objet de l'Animator.")]
        [SerializeField] AnimatorEventRelay relay;
        [Tooltip("Vitesses naturelles des clips de marche (m/s) : x droite, y gauche, z avant, w arrière. Écrites par Build Player depuis AC_Player.")]
        [SerializeField] Vector4 walkSpeeds = Vector4.one;
        [Tooltip("Vitesses naturelles des clips de course (m/s), même ordre. Écrites par Build Player depuis AC_Player.")]
        [SerializeField] Vector4 runSpeeds = Vector4.one * 3f;

        Vector2 _smoothed, _smoothVelocity;
        int _upperLayer = -1;
        float _upperWeight;

        /// <summary>Poids courant de la couche UpperBody (0 sans visée, charge ni geste).</summary>
        public float UpperBodyWeight => _upperWeight;

        void Awake()
        {
            if (motor == null || config == null || animator == null)
            {
                Debug.LogError("[PlayerAnimator] Références manquantes.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            _upperLayer = animator.GetLayerIndex(UpperBodyLayer);
            if (_upperLayer < 0 || input == null || thrower == null || relay == null)
            {
                Debug.LogError("[PlayerAnimator] Haut du corps inactif : couche UpperBody, PlayerInputReader, "
                    + "BoltThrower et AnimatorEventRelay requis.", this);
                _upperLayer = -1;
            }
        }

        void OnEnable()
        {
            if (_upperLayer < 0) return;
            thrower.ThrowStarted += OnThrowStarted;
            relay.BoltReleased += thrower.ReleaseBolt;
            relay.AnimatorIK += OnAnimatorIK;
        }

        void OnDisable()
        {
            if (_upperLayer < 0) return;
            thrower.ThrowStarted -= OnThrowStarted;
            relay.BoltReleased -= thrower.ReleaseBolt;
            relay.AnimatorIK -= OnAnimatorIK;
        }

        void OnThrowStarted() => animator.SetTrigger(ThrowParam);

        void Update()
        {
            UpdateLocomotion();
            if (_upperLayer >= 0)
                UpdateUpperBody();
        }

        void UpdateUpperBody()
        {
            bool aiming = input.IsAiming;
            bool charging = thrower.IsCharging;
            animator.SetBool(AimParam, aiming);
            animator.SetBool(ChargeParam, charging);

            bool throwing = thrower.IsThrowPending
                || animator.GetCurrentAnimatorStateInfo(_upperLayer).shortNameHash == ThrowStateHash
                || animator.GetNextAnimatorStateInfo(_upperLayer).shortNameHash == ThrowStateHash;
            float target = aiming || charging || throwing ? 1f : 0f;
            _upperWeight = Mathf.MoveTowards(_upperWeight, target, Time.deltaTime / config.upperBodyBlendTime);
            animator.SetLayerWeight(_upperLayer, _upperWeight);
        }

        /// <summary>Buste et tête tournés vers le point visé, dans la mesure du poids de la couche.</summary>
        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != _upperLayer) return;
            float weight = _upperWeight * config.lookAtWeight;
            if (weight <= 0f || !thrower.TryGetAimPoint(out Vector3 target))
            {
                animator.SetLookAtWeight(0f);
                return;
            }
            animator.SetLookAtWeight(weight, config.lookAtBodyWeight, config.lookAtHeadWeight, 0f, config.lookAtClamp);
            animator.SetLookAtPosition(target);
        }

        void UpdateLocomotion()
        {
            Vector3 velocity = motor.Velocity;
            velocity.y = 0f;
            Vector3 local = motor.transform.InverseTransformDirection(velocity);
            _smoothed = Vector2.SmoothDamp(_smoothed, new Vector2(local.x, local.z), ref _smoothVelocity,
                config.animationDampTime, Mathf.Infinity, Time.deltaTime);

            Vector2 move = _smoothed;
            float cadence = 1f;
            float speed = _smoothed.magnitude;
            if (speed > 1e-4f)
            {
                Vector2 dir = _smoothed / speed;
                cadence = Cadence(speed, Natural(walkSpeeds, dir), Natural(runSpeeds, dir));
                move = _smoothed / cadence;
            }
            animator.SetFloat(MoveX, move.x);
            animator.SetFloat(MoveY, move.y);
            animator.SetFloat(MoveSpeed, cadence);
        }

        /// <summary>Cadence k pour la vitesse <paramref name="speed"/> (position dans le blend tree = speed / k).</summary>
        float Cadence(float speed, float walk, float run)
        {
            float minCadence = config.animationMinCadence;
            float maxCadence = Mathf.Clamp(config.animationMaxCadence, 1f, run / walk);
            if (speed <= minCadence * walk)
                return minCadence;
            if (speed <= maxCadence * walk)
                return speed / walk;
            if (speed >= run)
                return 1f;
            float t = (speed - maxCadence * walk) / (run - maxCadence * walk);
            return speed / Mathf.Lerp(walk, run, t);
        }

        /// <summary>Vitesse naturelle dans la direction locale <paramref name="dir"/> (ellipse par quadrant).</summary>
        static float Natural(Vector4 speeds, Vector2 dir)
        {
            float rx = dir.x >= 0f ? speeds.x : speeds.y;
            float ry = dir.y >= 0f ? speeds.z : speeds.w;
            float a = dir.x / Mathf.Max(rx, 1e-3f);
            float b = dir.y / Mathf.Max(ry, 1e-3f);
            return 1f / Mathf.Sqrt(a * a + b * b);
        }
    }
}
