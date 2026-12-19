using System;
using System.Collections.Generic;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Points de contrôle : enregistre position, orientation, PV, boulons et inventaire du joueur, ainsi que
    /// le contenu de chaque LootContainer de la scène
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
        [Tooltip("Cherché sur le joueur s'il est vide.")]
        [SerializeField] InventoryManager inventory;

        Vector3 _position;
        Quaternion _rotation = Quaternion.identity;
        float _health;
        int _bolts;
        InventorySnapshot _inventory;
        readonly Dictionary<LootContainer, InventorySnapshot> _containers = new();

        public bool HasSave { get; private set; }
        public Checkpoint Last { get; private set; }
        public Vector3 SavedPosition => _position;
        public float SavedHealth => _health;
        public int SavedBolts => _bolts;
        /// <summary>Inventaire du joueur enregistré (null sans inventaire).</summary>
        public InventorySnapshot SavedInventory => _inventory;

        /// <summary>Contenu enregistré de <paramref name="container"/> (null s'il n'a pas été enregistré).</summary>
        public InventorySnapshot SavedContainer(LootContainer container) =>
            container != null && _containers.TryGetValue(container, out var snapshot) ? snapshot : null;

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
            if (PlayerInventory != null && _inventory != null) PlayerInventory.RestoreSnapshot(_inventory);
            foreach (var pair in _containers)
                if (pair.Key != null) pair.Key.Inventory.RestoreSnapshot(pair.Value);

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
            _inventory = PlayerInventory != null ? PlayerInventory.CaptureSnapshot() : null;
            _containers.Clear();
            foreach (var container in FindObjectsByType<LootContainer>(FindObjectsInactive.Include))
                _containers[container] = container.Inventory.CaptureSnapshot();
            HasSave = true;
        }

        // Inventaire ajouté au joueur par le script de scène : recherche tardive.
        InventoryManager PlayerInventory
        {
            get
            {
                if (inventory == null && health != null) inventory = health.GetComponent<InventoryManager>();
                return inventory;
            }
        }

        void OnRetryRequested(RetryRequested _) => Restore();
    }
}
