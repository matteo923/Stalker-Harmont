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
    /// </summary>
    [DefaultExecutionOrder(100)] // après PlayerMotor
    public sealed class PlayerAnimator : MonoBehaviour
    {
        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");
        static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");

        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerMotorConfig config;
        [SerializeField] Animator animator;
        [Tooltip("Vitesses naturelles des clips de marche (m/s) : x droite, y gauche, z avant, w arrière. Écrites par Build Player depuis AC_Player.")]
        [SerializeField] Vector4 walkSpeeds = Vector4.one;
        [Tooltip("Vitesses naturelles des clips de course (m/s), même ordre. Écrites par Build Player depuis AC_Player.")]
        [SerializeField] Vector4 runSpeeds = Vector4.one * 3f;

        Vector2 _smoothed, _smoothVelocity;

        void Awake()
        {
            if (motor == null || config == null || animator == null)
            {
                Debug.LogError("[PlayerAnimator] Références manquantes.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
        }

        void Update()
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
