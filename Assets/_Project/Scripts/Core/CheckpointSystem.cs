using System;
using System.Collections.Generic;
using Harmont.Anomalies;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Points de contrôle : enregistre l'état du joueur, de la morale, des quêtes, des drapeaux et des notes dans un
    /// <see cref="SaveData"/> gardé en mémoire, par les mêmes <see cref="ISaveable"/> que <see cref="SaveManager"/>
    /// (au départ, puis à chaque <see cref="Checkpoint"/> atteint). Sur RetryRequested, restaure cet état et repasse
    /// en Playing.
    /// La scène n'est pas rechargée : le contenu des LootContainer, les artefacts pris et le stock des boutiques sont
    /// gardés par référence d'objet, UniqueId ou non, et non dans la partie « monde » de la sauvegarde. Portes et morts
    /// ne sont pas annulées par une reprise.
    /// </summary>
    public sealed class CheckpointSystem : MonoBehaviour
    {
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerHealth health;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        SaveData _data = new();
        readonly LiveAssets _assets = new();
        readonly Dictionary<LootContainer, InventorySnapshot> _containers = new();
        readonly Dictionary<ArtifactSpawner, bool[]> _artifactsTaken = new();
        readonly Dictionary<ShopManager, int[]> _shopStocks = new();

        public bool HasSave { get; private set; }
        public Checkpoint Last { get; private set; }
        public Vector3 SavedPosition => _data.position;
        public float SavedHealth => _data.health;
        public int SavedBolts => _data.bolts;
        /// <summary>Inventaire du joueur enregistré.</summary>
        public InventorySnapshot SavedInventory => SavedStack.ToSnapshot(_data.inventory, _assets);
        /// <summary>Artefact porté enregistré (null si aucun).</summary>
        public ArtifactData SavedWorn => _assets.FindItem(_data.worn) as ArtifactData;
        /// <summary>Morale enregistrée.</summary>
        public MoralSnapshot SavedMoral => _data.moral.ToSnapshot();

        /// <summary>Charges restantes enregistrées de <paramref name="artifact"/> (0 s'il n'est pas répulsif).</summary>
        public int SavedChargesLeft(ArtifactData artifact)
        {
            if (artifact == null || !artifact.Repulse.IsRepulsor) return 0;
            int used = Array.Find(_data.charges, saved => saved.artifact == artifact.Id).used;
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

            SaveManager.Apply(_data, health, _assets);
            foreach (var pair in _containers)
                if (pair.Key != null) pair.Key.Inventory.RestoreSnapshot(pair.Value);
            foreach (var pair in _artifactsTaken)
                if (pair.Key != null) pair.Key.RestoreTaken(pair.Value);
            foreach (var pair in _shopStocks)
                if (pair.Key != null) pair.Key.RestoreStock(pair.Value);

            if (gameState != null) gameState.Revive();
            Restored?.Invoke();
        }

        void Save(Vector3 position, Quaternion rotation)
        {
            _data = SaveManager.Capture(health);
            _data.position = position; // le point de réapparition, pas l'endroit où il a été atteint
            _data.rotation = rotation;
            _assets.Capture(health);
            _containers.Clear();
            foreach (var container in FindObjectsByType<LootContainer>(FindObjectsInactive.Include))
                _containers[container] = container.Inventory.CaptureSnapshot();
            _artifactsTaken.Clear();
            foreach (var spawner in FindObjectsByType<ArtifactSpawner>(FindObjectsInactive.Include))
                _artifactsTaken[spawner] = spawner.CaptureTaken();
            _shopStocks.Clear();
            foreach (var shop in FindObjectsByType<ShopManager>(FindObjectsInactive.Include))
                _shopStocks[shop] = shop.CaptureStock();
            HasSave = true;
        }

        void OnRetryRequested(RetryRequested _) => Restore();

        /// <summary>
        /// Assets désignés par l'enregistrement, relevés sur les systèmes eux-mêmes : la reprise ne dépend pas des
        /// catalogues du SaveManager, qui peuvent être absents ou en retard sur le contenu.
        /// </summary>
        sealed class LiveAssets : ISaveAssets
        {
            readonly Dictionary<string, ItemData> _items = new();
            readonly List<QuestData> _quests = new();
            NoteData[] _notes = Array.Empty<NoteData>();

            public void Capture(PlayerHealth player)
            {
                _items.Clear();
                foreach (var inventory in player.GetComponentsInChildren<InventoryManager>(true))
                    foreach (InventoryStack stack in inventory.Stacks) Add(stack.Item);
                foreach (var repulsor in player.GetComponentsInChildren<ArtifactRepulsor>(true))
                    foreach (ArtifactData artifact in repulsor.CaptureCharges().Keys) Add(artifact);
                QuestManager.GetStartedQuests(_quests);
                _notes = NoteArchive.CaptureSnapshot();
            }

            // Sans id, l'objet n'est pas sauvegardé : SavedStack le signale.
            void Add(ItemData item)
            {
                if (!string.IsNullOrEmpty(item.Id)) _items[item.Id] = item;
            }

            public ItemData FindItem(string id) => _items.TryGetValue(id, out ItemData item) ? item : null;
            public QuestData FindQuest(string id) => _quests.Find(quest => quest.id == id);
            public NoteData FindNote(string assetName) => Array.Find(_notes, note => note.name == assetName);
        }
    }
}
