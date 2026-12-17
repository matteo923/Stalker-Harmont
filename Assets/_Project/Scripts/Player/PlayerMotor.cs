using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Déplacement au sol via CharacterController, relatif à la caméra (pas de saut).
    /// La vitesse de marche est multipliée par des modificateurs nommés (ajout / retrait).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] PlayerMotorConfig config;
        [Tooltip("Référence de visée pour un déplacement relatif (caméra). Seul son yaw est utilisé.")]
        [SerializeField] Transform viewReference;

        readonly Dictionary<string, float> _speedModifiers = new Dictionary<string, float>();
        CharacterController _controller;
        Vector3 _horizontalVelocity;
        float _verticalVelocity;
        float _speedMultiplier = 1f;

        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;
        public float HorizontalSpeed => _horizontalVelocity.magnitude;
        public float CurrentMaxSpeed => config != null ? config.walkSpeed * _speedMultiplier : 0f;
        public bool IsGrounded => _controller != null && _controller.isGrounded;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (input == null || config == null || viewReference == null)
            {
                Debug.LogError("[PlayerMotor] Références manquantes.", this);
                enabled = false;
                return;
            }

            _controller.height = config.height;
            _controller.radius = config.radius;
            _controller.center = new Vector3(0f, config.height * 0.5f, 0f);
        }

        /// <summary>Ajoute ou remplace un multiplicateur de vitesse identifié par <paramref name="id"/>.</summary>
        public void AddSpeedModifier(string id, float multiplier)
        {
            _speedModifiers[id] = Mathf.Max(0f, multiplier);
            RecomputeMultiplier();
        }

        /// <summary>Retire le multiplicateur <paramref name="id"/>. Renvoie faux s'il n'existait pas.</summary>
        public bool RemoveSpeedModifier(string id)
        {
            bool removed = _speedModifiers.Remove(id);
            if (removed) RecomputeMultiplier();
            return removed;
        }

        public bool HasSpeedModifier(string id) => _speedModifiers.ContainsKey(id);

        void RecomputeMultiplier()
        {
            float m = 1f;
            foreach (float v in _speedModifiers.Values) m *= v;
            _speedMultiplier = m;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector3 wishDir = CameraRelative(input.Move);

            Vector3 targetVelocity = wishDir * CurrentMaxSpeed;
            float rate = wishDir.sqrMagnitude > 0f ? config.acceleration : config.deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, rate * dt);

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = config.groundedForce;
            else
                _verticalVelocity += config.gravity * dt;

            _controller.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * dt);

            if (wishDir.sqrMagnitude > 0f)
            {
                Quaternion target = Quaternion.LookRotation(wishDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, config.rotationSpeed * dt);
            }
        }

        Vector3 CameraRelative(Vector2 move)
        {
            if (move.sqrMagnitude < 1e-4f) return Vector3.zero;

            Vector3 forward = Vector3.ProjectOnPlane(viewReference.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(viewReference.up, Vector3.up);
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            return Vector3.ClampMagnitude(forward * move.y + right * move.x, 1f);
        }
    }
}
