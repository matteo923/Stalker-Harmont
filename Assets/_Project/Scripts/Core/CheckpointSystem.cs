using System;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Points de contrôle : enregistre position, orientation, PV et boulons du joueur
    /// (au départ, puis à chaque <see cref="Checkpoint"/> atteint). Sur RetryRequested,
    /// restaure cet état et repasse en Playing.
    /// </summary>
    public sealed class CheckpointSystem : MonoBehaviour
    {
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerHealth health;
        [Tooltip("Cherché sur le joueur s'il est vide.")]
        [SerializeField] BoltPouch bolts;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        Vector3 _position;
        Quaternion _rotation = Quaternion.identity;
        float _health;
        int _bolts;

        public bool HasSave { get; private set; }
        public Checkpoint Last { get; private set; }
        public Vector3 SavedPosition => _position;
        public float SavedHealth => _health;
        public int SavedBolts => _bolts;

        /// <summary>Levé après un enregistrement à un point de contrôle.</summary>
        public event Action<Checkpoint> Reached;
        /// <summary>Levé après une restauration.</summary>
        public event Action Restored;

        void Awake()
        {
            if (health == null) health = FindAnyObjectByType<PlayerHealth>();
            if (bolts == null && health != null) bolts = health.GetComponentInChildren<BoltPouch>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
        }

        void OnEnable() => EventBus.Subscribe<RetryRequested>(OnRetryRequested);
        void OnDisable() => EventBus.Unsubscribe<RetryRequested>(OnRetryRequested);

        // Point de départ : reprendre sans point atteint ramène au spawn.
        void Start()
        {
            if (!HasSave && health != null) Save(health.transform.position, health.transform.rotation);
        }

        /// <summary>Enregistre l'état du joueur au point de réapparition de <paramref name="checkpoint"/>.</summary>
        public void Reach(Checkpoint checkpoint)
        {
            if (checkpoint == null || health == null || health.IsDead) return;
            Last = checkpoint;
            Save(checkpoint.SpawnPosition, checkpoint.SpawnRotation);
            Reached?.Invoke(checkpoint);
        }

        /// <summary>Remet le joueur dans l'état enregistré et repasse en Playing.</summary>
        public void Restore()
        {
            if (!HasSave || health == null) return;

            health.Restore(_health);
            if (bolts != null) bolts.Restore(_bolts);

            Transform player = health.transform;
            var controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false; // sinon le CharacterController annule le déplacement
            player.SetPositionAndRotation(_position, _rotation);
            if (wasEnabled) controller.enabled = true;
            Physics.SyncTransforms();

            if (gameState != null) gameState.Revive();
            Restored?.Invoke();
        }

        void Save(Vector3 position, Quaternion rotation)
        {
            _position = position;
            _rotation = rotation;
            _health = health.Current;
            _bolts = bolts != null ? bolts.Count : 0;
            HasSave = true;
        }

        void OnRetryRequested(RetryRequested _) => Restore();
    }
}
