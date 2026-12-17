using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>État d'une anomalie.</summary>
    public enum AnomalyState
    {
        Idle,
        Triggered,
        Recovering
    }

    /// <summary>
    /// Base des anomalies : volume trigger (BoxCollider ≥ 1 m, layer de <see cref="AnomalyConfig"/>)
    /// qui distingue les boulons (<see cref="BoltProjectile"/>) des corps (<see cref="IDamageable"/>).
    /// Un corps à plusieurs colliders n'est compté qu'une fois : <see cref="OnBodyEnter"/> à sa première entrée,
    /// <see cref="OnBodyStay"/> une fois par pas physique, <see cref="OnBodyExit"/> à sa sortie (ou désactivation).
    /// États Idle → Triggered (<see cref="Trigger"/>) → Recovering (<see cref="BeginRecovery"/> ou après
    /// triggeredDuration) → Idle après recoveryDuration.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public abstract class AnomalyBase : MonoBehaviour
    {
        [SerializeField] AnomalyConfig config;

        readonly Dictionary<IDamageable, int> _bodies = new();
        readonly List<IDamageable> _scratch = new();
        readonly List<Collider> _colliders = new();
        BoxCollider _volume;
        float _stateTime;

        public AnomalyConfig Config => config;
        public AnomalyState State { get; private set; } = AnomalyState.Idle;

        /// <summary>Corps (IDamageable) actuellement dans le volume.</summary>
        public IReadOnlyCollection<IDamageable> Bodies => _bodies.Keys;

        public event Action<AnomalyBase, AnomalyState> StateChanged;

        /// <summary>Assigne la configuration et réapplique le volume (création par script ou test).</summary>
        public void SetConfig(AnomalyConfig value)
        {
            config = value;
            ApplyConfig();
        }

        protected virtual void Awake() => ApplyConfig();

        protected virtual void OnEnable() => AnomalyRegistry.Register(this);

        protected virtual void OnDisable()
        {
            AnomalyRegistry.Unregister(this);
            _scratch.Clear();
            _scratch.AddRange(_bodies.Keys);
            _bodies.Clear();
            foreach (var body in _scratch) OnBodyExit(body);
            _scratch.Clear();
            SetState(AnomalyState.Idle);
        }

        void ApplyConfig()
        {
            if (_volume == null) _volume = GetComponent<BoxCollider>();
            _volume.isTrigger = true;
            if (config == null)
            {
                _volume.size = Vector3.Max(_volume.size, Vector3.one * AnomalyConfig.MinTriggerSize);
                return;
            }

            _volume.size = config.ClampedTriggerSize;
            _volume.center = config.triggerCenter;
            int layer = LayerMask.NameToLayer(config.layerName);
            if (layer >= 0) gameObject.layer = layer;
            else Debug.LogWarning($"[Harmont] {name} : layer {config.layerName} introuvable.", this);
        }

        protected virtual void Update()
        {
            if (config == null || State == AnomalyState.Idle) return;
            _stateTime += Time.deltaTime;
            if (State == AnomalyState.Triggered && config.triggeredDuration > 0f && _stateTime >= config.triggeredDuration)
                BeginRecovery();
            else if (State == AnomalyState.Recovering && _stateTime >= config.recoveryDuration)
                SetState(AnomalyState.Idle);
        }

        protected virtual void FixedUpdate()
        {
            if (_bodies.Count == 0) return;
            _scratch.Clear();
            _scratch.AddRange(_bodies.Keys);
            foreach (var body in _scratch)
            {
                if (body is Component c && (c == null || !c.gameObject.activeInHierarchy || !Overlaps(c)))
                {
                    _bodies.Remove(body);
                    OnBodyExit(body);
                }
                else OnBodyStay(body);
            }
            _scratch.Clear();
        }

        void OnTriggerEnter(Collider other)
        {
            var bolt = FindBolt(other);
            if (bolt != null)
            {
                OnBoltEnter(bolt);
                return;
            }

            var body = other.GetComponentInParent<IDamageable>();
            if (body == null) return;
            if (_bodies.TryGetValue(body, out int count))
            {
                _bodies[body] = count + 1;
                return;
            }
            _bodies[body] = 1;
            OnBodyEnter(body);
        }

        void OnTriggerExit(Collider other)
        {
            if (FindBolt(other) != null) return;
            var body = other.GetComponentInParent<IDamageable>();
            if (body == null || !_bodies.TryGetValue(body, out int count)) return;
            if (count > 1)
            {
                _bodies[body] = count - 1;
                return;
            }
            _bodies.Remove(body);
            OnBodyExit(body);
        }

        // Un corps téléporté (reprise au point de contrôle : CharacterController désactivé puis réactivé)
        // ne reçoit pas OnTriggerExit : sorti dès qu'aucun de ses colliders ne touche plus le volume.
        bool Overlaps(Component body)
        {
            body.GetComponentsInChildren(false, _colliders);
            Bounds volume = _volume.bounds;
            bool overlaps = false;
            foreach (var col in _colliders)
            {
                if (col.enabled && volume.Intersects(col.bounds))
                {
                    overlaps = true;
                    break;
                }
            }
            _colliders.Clear();
            return overlaps;
        }

        static BoltProjectile FindBolt(Collider other)
        {
            if (other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent(out BoltProjectile bolt))
                return bolt;
            return other.GetComponentInParent<BoltProjectile>();
        }

        /// <summary>Passe en Triggered (depuis Idle seulement). Renvoie vrai si l'état a changé.</summary>
        protected bool Trigger()
        {
            if (State != AnomalyState.Idle) return false;
            SetState(AnomalyState.Triggered);
            return true;
        }

        /// <summary>Passe en Recovering (depuis Triggered seulement).</summary>
        protected void BeginRecovery()
        {
            if (State == AnomalyState.Triggered) SetState(AnomalyState.Recovering);
        }

        void SetState(AnomalyState next)
        {
            if (State == next) return;
            State = next;
            _stateTime = 0f;
            OnStateChanged(next);
            StateChanged?.Invoke(this, next);
        }

        /// <summary>Un boulon entre dans le volume.</summary>
        protected virtual void OnBoltEnter(BoltProjectile bolt) { }

        /// <summary>Un corps (IDamageable) entre dans le volume.</summary>
        protected virtual void OnBodyEnter(IDamageable body) { }

        /// <summary>Un corps reste dans le volume ; appelé une fois par pas physique.</summary>
        protected virtual void OnBodyStay(IDamageable body) { }

        /// <summary>Un corps quitte le volume (ou est désactivé).</summary>
        protected virtual void OnBodyExit(IDamageable body) { }

        /// <summary>Appelé à chaque changement d'état.</summary>
        protected virtual void OnStateChanged(AnomalyState state) { }

        protected virtual void OnDrawGizmos()
        {
            if (!TryGetComponent(out BoxCollider box)) return;
            Color color = AnomalyRegistry.StateColor(State);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(color.r, color.g, color.b, 0.2f);
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = color;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
