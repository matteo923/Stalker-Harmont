using System.Collections.Generic;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Déplacement au sol via CharacterController, relatif à la caméra (pas de saut).
    /// Hors visée, le personnage avance toujours droit devant lui : il pivote vers la direction voulue et garde sa
    /// vitesse dans les virages (un demi-tour en courant est une courbe serrée, pas un arrêt) ; tant qu'il tourne
    /// le dos à la direction voulue, il n'accélère pas (demi-tour sur place à l'arrêt). Une direction relâchée moins
    /// de moveInputGrace secondes (changement de touche au clavier) est conservée.
    /// Course tant que Run est maintenu, que le joueur se déplace et que l'endurance le permet ; publie alors
    /// NoiseEmitted à intervalle fixe (rayon multiplié par NoiseMultiplier).
    /// En visée (Aim maintenu) : vitesse aimSpeed, course impossible, le personnage fait face à la caméra et se
    /// déplace dans toutes les directions (pas chassés, recul). Penché (LeanLeft, LeanRight ; <see cref="BodyLean"/>) :
    /// même allure, visée ou non.
    /// La vitesse de marche/course/visée est multipliée par des modificateurs nommés (ajout / retrait).
    /// Charge : au-delà de overloadThreshold du poids maximal de l'InventoryManager, modificateur de surcharge et
    /// icône discrète ; au poids maximal, course impossible. Réévalué à chaque changement de l'inventaire.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour, ISaveable
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] PlayerMotorConfig config;
        [Tooltip("Référence de visée pour un déplacement relatif (caméra). Seul son yaw est utilisé.")]
        [SerializeField] Transform viewReference;
        [Tooltip("Endurance optionnelle : bloque la course quand elle est épuisée.")]
        [SerializeField] PlayerStamina stamina;
        [Tooltip("Inventaire optionnel (sinon cherché sur le joueur) : sa charge ralentit et bloque la course.")]
        [SerializeField] InventoryManager inventory;
        [Tooltip("Icône discrète affichée en surcharge.")]
        [SerializeField] GameObject overloadIcon;
        [Tooltip("Buste penché, commandé par LeanLeft et LeanRight.")]
        [SerializeField] BodyLean lean;

        const string OverloadModifierId = "Overload";
        const float WeightEpsilon = 1e-4f;

        readonly Dictionary<string, float> _speedModifiers = new Dictionary<string, float>();
        CharacterController _controller;
        Vector3 _horizontalVelocity;
        float _verticalVelocity;
        float _speedMultiplier = 1f;
        float _noiseTimer;
        float _noiseMultiplier = 1f;
        Vector3 _lastWishDir;
        float _wishGraceTimer;

        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;
        public float HorizontalSpeed => _horizontalVelocity.magnitude;
        public bool IsRunning { get; private set; }
        public bool IsAiming { get; private set; }
        /// <summary>Vrai tant que le joueur demande à se pencher : face à la caméra, à la vitesse de visée.</summary>
        public bool IsLeaning { get; private set; }
        /// <summary>Vrai en visée ou penché : face à la caméra, pas chassés.</summary>
        public bool FacesView => IsAiming || IsLeaning;
        public float CurrentMaxSpeed => config != null ? BaseSpeed * _speedMultiplier : 0f;
        float BaseSpeed => FacesView ? config.aimSpeed : IsRunning ? config.runSpeed : config.walkSpeed;
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        /// <summary>Vrai au-delà de overloadThreshold du poids maximal : vitesse réduite.</summary>
        public bool IsOverloaded { get; private set; }
        /// <summary>Vrai au poids maximal : course impossible.</summary>
        public bool IsAtMaxWeight { get; private set; }
        /// <summary>Multiplicateur du rayon de bruit des pas (NoiseEmitted en course), 1 = neutre.</summary>
        public float NoiseMultiplier
        {
            get => _noiseMultiplier;
            set => _noiseMultiplier = Mathf.Max(0f, value);
        }
        /// <summary>Rayon du bruit de pas publié en course, multiplicateur compris.</summary>
        public float RunNoiseRadius => config != null ? config.runNoiseRadius * _noiseMultiplier : 0f;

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
            if (inventory == null) inventory = GetComponent<InventoryManager>();
        }

        void OnEnable()
        {
            if (inventory != null) inventory.OnChanged += RefreshLoad;
            RefreshLoad();
        }

        void OnDisable()
        {
            if (inventory != null) inventory.OnChanged -= RefreshLoad;
        }

        /// <summary>Relie un inventaire (remplace le précédent) et applique aussitôt sa charge.</summary>
        public void SetInventory(InventoryManager newInventory)
        {
            if (inventory == newInventory) return;
            if (inventory != null && isActiveAndEnabled) inventory.OnChanged -= RefreshLoad;
            inventory = newInventory;
            if (inventory != null && isActiveAndEnabled) inventory.OnChanged += RefreshLoad;
            RefreshLoad();
        }

        void ISaveable.SaveTo(SaveData data)
        {
            data.position = transform.position;
            data.rotation = transform.rotation;
        }

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets) => SpawnPoint.Place(transform, data.position, data.rotation);

        /// <summary>Surcharge (modificateur de vitesse + icône) et blocage de la course d'après le poids porté.</summary>
        void RefreshLoad()
        {
            if (config == null) return;
            float max = inventory != null ? inventory.MaxWeightKg : 0f;
            float weight = inventory != null ? inventory.TotalWeightKg : 0f;
            IsAtMaxWeight = max > 0f && weight >= max - WeightEpsilon;
            IsOverloaded = max > 0f && weight > max * config.overloadThreshold + WeightEpsilon;

            if (IsOverloaded) AddSpeedModifier(OverloadModifierId, config.overloadSpeedMultiplier);
            else RemoveSpeedModifier(OverloadModifierId);
            if (overloadIcon != null && overloadIcon.activeSelf != IsOverloaded) overloadIcon.SetActive(IsOverloaded);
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
            if (!_controller.enabled) // mort : le corps est au ragdoll
            {
                IsLeaning = false;
                if (lean != null) lean.Target = 0f;
                return;
            }
            float dt = Time.deltaTime;
            Vector3 wishDir = HeldWishDirection(CameraRelative(input.Move), dt);
            IsAiming = input.IsAiming;
            IsLeaning = lean != null && input.Lean != 0;
            if (lean != null)
            {
                lean.Target = input.Lean;
                lean.Facing = ViewForward();
            }
            bool wantsRun = !FacesView && !IsAtMaxWeight && input.IsRunning
                && wishDir.sqrMagnitude > config.runInputThreshold * config.runInputThreshold;
            bool hasStamina = stamina != null;
            IsRunning = wantsRun && (!hasStamina || stamina.CanRun);
            if (hasStamina) stamina.Tick(IsRunning, dt);

            // En visée ou penché, le personnage fait face à la caméra ; sinon à sa direction de déplacement.
            Vector3 faceDir = FacesView ? ViewForward() : wishDir;
            if (faceDir.sqrMagnitude > 0f)
            {
                Quaternion target = Quaternion.LookRotation(faceDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, config.rotationSpeed * dt);
            }

            if (FacesView)
                UpdateStrafeVelocity(wishDir, dt);
            else
                UpdateForwardVelocity(wishDir, dt);

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = config.groundedForce;
            else
                _verticalVelocity += config.gravity * dt;

            _controller.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * dt);
            UpdateRunNoise(dt);
        }

        /// <summary>Direction voulue ; une direction relâchée depuis moins de moveInputGrace secondes est conservée.</summary>
        Vector3 HeldWishDirection(Vector3 wishDir, float dt)
        {
            if (wishDir.sqrMagnitude > 0f)
            {
                _lastWishDir = wishDir;
                _wishGraceTimer = config.moveInputGrace;
                return wishDir;
            }
            _wishGraceTimer -= dt;
            return _wishGraceTimer > 0f ? _lastWishDir : Vector3.zero;
        }

        /// <summary>Visée : vitesse dans toutes les directions, sans pivoter vers le déplacement.</summary>
        void UpdateStrafeVelocity(Vector3 wishDir, float dt)
        {
            Vector3 targetVelocity = wishDir * CurrentMaxSpeed;
            float rate = wishDir.sqrMagnitude > 0f ? config.acceleration : config.deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, rate * dt);
        }

        /// <summary>
        /// Exploration : vitesse portée par l'avant du personnage ; elle se conserve dans les virages et n'augmente
        /// pas tant que le personnage tourne le dos à la direction voulue.
        /// </summary>
        void UpdateForwardVelocity(Vector3 wishDir, float dt)
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float speed = _horizontalVelocity.magnitude;
            float target = wishDir.magnitude * CurrentMaxSpeed;
            if (target > speed)
            {
                bool facing = wishDir.sqrMagnitude <= 0f
                    || Vector3.Dot(forward, wishDir.normalized) >= config.accelerateFacingDot;
                if (facing) speed = Mathf.MoveTowards(speed, target, config.acceleration * dt);
            }
            else
            {
                speed = Mathf.MoveTowards(speed, target, config.deceleration * dt);
            }
            _horizontalVelocity = forward * speed;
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
            EventBus.Publish(new NoiseEmitted(transform.position, RunNoiseRadius));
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
