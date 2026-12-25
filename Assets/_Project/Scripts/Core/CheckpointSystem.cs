using System;
using System.Collections.Generic;
using Harmont.Anomalies;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Points de contrôle : enregistre position, orientation, PV, boulons, inventaire et argent du joueur, l'artefact porté
    /// et les charges des répulsifs, ainsi que le contenu de chaque LootContainer et les artefacts déjà pris de chaque
    /// ArtifactSpawner et le stock de chaque ShopManager de la scène, ainsi que le score et l'historique de la morale (MoralManager),
    /// les drapeaux de dialogue (DialogueFlags), l'avancement des quêtes (QuestManager) et les notes lues (NoteArchive)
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
        [Tooltip("Cherché sur le joueur s'il est vide.")]
        [SerializeField] ArtifactEquip equip;
        [Tooltip("Cherché sur le joueur s'il est vide.")]
        [SerializeField] ArtifactRepulsor repulsor;
        [Tooltip("Cherché sur le joueur s'il est vide.")]
        [SerializeField] PlayerWallet wallet;

        Vector3 _position;
        Quaternion _rotation = Quaternion.identity;
        float _health;
        int _bolts;
        int _money;
        InventorySnapshot _inventory;
        readonly Dictionary<LootContainer, InventorySnapshot> _containers = new();
        ArtifactData _worn;
        Dictionary<ArtifactData, int> _charges;
        readonly Dictionary<ArtifactSpawner, bool[]> _artifactsTaken = new();
        readonly Dictionary<ShopManager, int[]> _shopStocks = new();
        MoralSnapshot _moral;
        string[] _flags = Array.Empty<string>();
        QuestSnapshot _quests;
        NoteData[] _notes = Array.Empty<NoteData>();

        public bool HasSave { get; private set; }
        public Checkpoint Last { get; private set; }
        public Vector3 SavedPosition => _position;
        public float SavedHealth => _health;
        public int SavedBolts => _bolts;
        /// <summary>Inventaire du joueur enregistré (null sans inventaire).</summary>
        public InventorySnapshot SavedInventory => _inventory;
        /// <summary>Artefact porté enregistré (null si aucun).</summary>
        public ArtifactData SavedWorn => _worn;
        /// <summary>Morale enregistrée (null sans MoralManager).</summary>
        public MoralSnapshot SavedMoral => _moral;

        /// <summary>Charges restantes enregistrées de <paramref name="artifact"/> (0 sans répulsif sur le joueur).</summary>
        public int SavedChargesLeft(ArtifactData artifact)
        {
            if (artifact == null || !artifact.Repulse.IsRepulsor || Repulsor == null) return 0;
            int used = _charges != null && _charges.TryGetValue(artifact, out int u) ? u : 0;
            return Mathf.Max(0, artifact.Repulse.charges - used);
        }

        /// <summary>Artefacts pris enregistrés de <paramref name="spawner"/> (null s'il n'a pas été enregistré).</summary>
        public IReadOnlyList<bool> SavedArtifactsTaken(ArtifactSpawner spawner) =>
            spawner != null && _artifactsTaken.TryGetValue(spawner, out var taken) ? taken : null;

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
        void Start() => SaveStart();

        /// <summary>Oublie l'enregistrement : ses conteneurs et son point appartiennent à la scène quittée.</summary>
        internal void Forget()
        {
            HasSave = false;
            Last = null;
            _containers.Clear();
            _artifactsTaken.Clear();
            _shopStocks.Clear();
        }

        /// <summary>Enregistre le point de départ de la scène, si aucun point n'a déjà été atteint.</summary>
        internal void SaveStart()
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
            if (Wallet != null) Wallet.Restore(_money);
            if (PlayerInventory != null && _inventory != null) PlayerInventory.RestoreSnapshot(_inventory);
            foreach (var pair in _containers)
                if (pair.Key != null) pair.Key.Inventory.RestoreSnapshot(pair.Value);
            foreach (var pair in _artifactsTaken)
                if (pair.Key != null) pair.Key.RestoreTaken(pair.Value);
            foreach (var pair in _shopStocks)
                if (pair.Key != null) pair.Key.RestoreStock(pair.Value);
            // Après l'inventaire : l'artefact porté doit y être.
            if (Equip != null)
            {
                if (_worn != null) Equip.Equip(_worn);
                else Equip.Unequip();
            }
            if (Repulsor != null) Repulsor.RestoreCharges(_charges);
            if (_moral != null && MoralManager.Instance != null) MoralManager.Instance.RestoreSnapshot(_moral);
            DialogueFlags.RestoreSnapshot(_flags);
            QuestManager.RestoreSnapshot(_quests);
            NoteArchive.RestoreSnapshot(_notes);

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
            _money = Wallet != null ? Wallet.Balance : 0;
            _inventory = PlayerInventory != null ? PlayerInventory.CaptureSnapshot() : null;
            _containers.Clear();
            foreach (var container in FindObjectsByType<LootContainer>(FindObjectsInactive.Include))
                _containers[container] = container.Inventory.CaptureSnapshot();
            _artifactsTaken.Clear();
            foreach (var spawner in FindObjectsByType<ArtifactSpawner>(FindObjectsInactive.Include))
                _artifactsTaken[spawner] = spawner.CaptureTaken();
            _shopStocks.Clear();
            foreach (var shop in FindObjectsByType<ShopManager>(FindObjectsInactive.Include))
                _shopStocks[shop] = shop.CaptureStock();
            _worn = Equip != null ? Equip.Worn : null;
            _charges = Repulsor != null ? Repulsor.CaptureCharges() : null;
            _moral = MoralManager.Instance != null ? MoralManager.Instance.CaptureSnapshot() : null;
            _flags = DialogueFlags.CaptureSnapshot();
            _quests = QuestManager.CaptureSnapshot();
            _notes = NoteArchive.CaptureSnapshot();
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

        ArtifactEquip Equip => equip != null || health == null ? equip : equip = health.GetComponent<ArtifactEquip>();
        ArtifactRepulsor Repulsor => repulsor != null || health == null ? repulsor : repulsor = health.GetComponent<ArtifactRepulsor>();

        PlayerWallet Wallet => wallet != null || health == null ? wallet : wallet = health.GetComponent<PlayerWallet>();

        void OnRetryRequested(RetryRequested _) => Restore();
    }
}
