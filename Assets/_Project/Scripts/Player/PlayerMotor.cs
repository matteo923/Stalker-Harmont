using System.Collections.Generic;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Déplacement au sol via CharacterController, relatif à la caméra (pas de saut).
    /// Course tant que Run est maintenu, que le joueur se déplace (toutes directions, il pivote vers sa course) et que l'endurance le permet ; publie alors NoiseEmitted à intervalle fixe.
    /// En visée (Aim maintenu) : vitesse aimSpeed, course impossible, le personnage fait face à la caméra.
    /// La vitesse de marche/course/visée est multipliée par des modificateurs nommés (ajout / retrait).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] PlayerMotorConfig config;
        [Tooltip("Référence de visée pour un déplacement relatif (caméra). Seul son yaw est utilisé.")]
        [SerializeField] Transform viewReference;
        [Tooltip("Endurance optionnelle : bloque la course quand elle est épuisée.")]
        [SerializeField] PlayerStamina stamina;

        readonly Dictionary<string, float> _speedModifiers = new Dictionary<string, float>();
        CharacterController _controller;
        Vector3 _horizontalVelocity;
        float _verticalVelocity;
        float _speedMultiplier = 1f;
        float _noiseTimer;

        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;
        public float HorizontalSpeed => _horizontalVelocity.magnitude;
        public bool IsRunning { get; private set; }
        public bool IsAiming { get; private set; }
        public float CurrentMaxSpeed => config != null ? BaseSpeed * _speedMultiplier : 0f;
        float BaseSpeed => IsAiming ? config.aimSpeed : IsRunning ? config.runSpeed : config.walkSpeed;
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
            Vector2 move = input.Move;
            Vector3 wishDir = CameraRelative(move);
            IsAiming = input.IsAiming;
            bool wantsRun = !IsAiming && input.IsRunning
                && move.sqrMagnitude > config.runInputThreshold * config.runInputThreshold;
            bool hasStamina = stamina != null;
            IsRunning = wantsRun && (!hasStamina || stamina.CanRun);
            if (hasStamina) stamina.Tick(IsRunning, dt);

            Vector3 targetVelocity = wishDir * CurrentMaxSpeed;
            float rate = wishDir.sqrMagnitude > 0f ? config.acceleration : config.deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, rate * dt);

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = config.groundedForce;
            else
                _verticalVelocity += config.gravity * dt;

            _controller.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * dt);
            UpdateRunNoise(dt);

            // En visée, le personnage fait face à la caméra ; sinon à sa direction de déplacement.
            Vector3 faceDir = IsAiming ? ViewForward() : wishDir;
            if (faceDir.sqrMagnitude > 0f)
            {
                Quaternion target = Quaternion.LookRotation(faceDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, config.rotationSpeed * dt);
            }
        }

        /// <summary>Publie NoiseEmitted dès le début de la course puis toutes les runNoiseInterval secondes.</summary>
        void UpdateRunNoise(float dt)
        {
            if (!IsRunning)
            {
                _noiseTimer = 0f;
                return;
            }

            _noiseTimer -= dt;
            if (_noiseTimer > 0f) return;

            _noiseTimer = Mathf.Max(_noiseTimer + config.runNoiseInterval, 0f);
            EventBus.Publish(new NoiseEmitted(transform.position, config.runNoiseRadius));
        }

        Vector3 CameraRelative(Vector2 move)
        {
            if (move.sqrMagnitude < 1e-4f) return Vector3.zero;

            Vector3 forward = ViewForward();
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            return Vector3.ClampMagnitude(forward * move.y + right * move.x, 1f);
        }

        /// <summary>Avant horizontal normalisé de la référence de visée (caméra).</summary>
        Vector3 ViewForward()
        {
            Vector3 forward = Vector3.ProjectOnPlane(viewReference.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(viewReference.up, Vector3.up);
            return forward.normalized;
        }
    }
}
