using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Transmet à l'Animator (AC_Player) la vitesse horizontale de PlayerMotor exprimée dans le repère du personnage :
    /// MoveX = droite, MoveY = avant, en m/s, amorties (PlayerMotorConfig.animationDampTime). Les clips du blend tree
    /// sont placés à leur vitesse naturelle, si bien que la foulée suit le déplacement réel. Sans root motion.
    /// </summary>
    [DefaultExecutionOrder(100)] // après PlayerMotor
    public sealed class PlayerAnimator : MonoBehaviour
    {
        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");

        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerMotorConfig config;
        [SerializeField] Animator animator;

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
            float dt = Time.deltaTime;
            animator.SetFloat(MoveX, local.x, config.animationDampTime, dt);
            animator.SetFloat(MoveY, local.z, config.animationDampTime, dt);
        }
    }
}
