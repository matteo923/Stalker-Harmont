using System;
using System.Collections;
using System.Collections.Generic;
using Harmont.AI;
using Harmont.Anomalies;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Quests;
using Harmont.Save;
using Harmont.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Core
{
    /// <summary>
    /// Points de contrôle : enregistre l'état du joueur, de la morale, des quêtes, des drapeaux, des notes et des
    /// cellules visitées dans un <see cref="SaveData"/> gardé en mémoire, par les mêmes <see cref="ISaveable"/> que <see cref="SaveManager"/>
    /// (au départ, puis à chaque <see cref="Checkpoint"/> atteint). Sur RetryRequested, restaure cet état et repasse
    /// en Playing.
    /// La scène n'est pas rechargée : le contenu des LootContainer, les artefacts pris et le stock des boutiques sont
    /// gardés par référence d'objet, UniqueId ou non, et non dans la partie « monde » de la sauvegarde. Les portes
    /// reprennent leur position et les PNJ vivants au point, tués depuis ou non, leur place, leurs PV et leur arme
    /// (<see cref="NPCDeath.Restore"/>). Un objet au sol ramassé depuis le point (<see cref="WorldItem.IsTaken"/>)
    /// retrouve sa place ; un objet jeté depuis disparaît, puisque l'inventaire rendu le contient ou qu'il est à sa place.
    /// Dans le monde ouvert, un objet dont la cellule a été déchargée est retrouvé par son UniqueId
    /// (<see cref="WorldState.RestoreLoot"/>, <see cref="WorldState.Rewind"/>), et la reprise attend, écran de mort affiché, que la cellule du point et
    /// ses voisines soient revenues (<see cref="WorldSaveBridge"/>).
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
        /// <summary>Objets au sol présents au point de contrôle, hors artefacts d'un ArtifactSpawner.</summary>
        readonly HashSet<WorldItem> _ground = new();
        readonly Dictionary<Door, DoorState> _doors = new();
        /// <summary>PNJ vivants au point de contrôle.</summary>
        readonly Dictionary<NPCDeath, LivingState> _living = new();
        /// <summary>Scène et UniqueId des objets ci-dessus qui en ont un.</summary>
        readonly Dictionary<Component, (string scene, string id)> _addresses = new();
        readonly HashSet<(string scene, string id, Type type)> _known = new();
        bool _waiting;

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
        void OnDisable()
        {
            EventBus.Unsubscribe<RetryRequested>(OnRetryRequested);
            StopAllCoroutines();
            _waiting = false;
        }

        // Point de départ : reprendre sans point atteint ramène au spawn.
        void Start() => SaveStart();

        /// <summary>Oublie l'enregistrement : ses conteneurs et son point appartiennent à la scène quittée.</summary>
        internal void Forget()
        {
            HasSave = false;
            Last = null;
            ClearLoot();
        }

        void ClearLoot()
        {
            foreach (WorldItem item in FindObjectsByType<WorldItem>(FindObjectsInactive.Include))
                if (item.IsTaken) Destroy(item.gameObject); // ramassé pour de bon
            _ground.Clear();
            _doors.Clear();
            _living.Clear();
            _containers.Clear();
            _artifactsTaken.Clear();
            _shopStocks.Clear();
            _addresses.Clear();
            _known.Clear();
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

        /// <summary>
        /// Remet le joueur dans l'état enregistré et repasse en Playing ; aussitôt, sauf dans le monde ouvert si la cellule
        /// du point ou une voisine est déchargée : une fois qu'elles sont revenues.
        /// </summary>
        public void Restore()
        {
            if (!HasSave || health == null || _waiting) return;
            var bridge = FindAnyObjectByType<WorldSaveBridge>();
            if (bridge != null && bridge.IsMissing(_data.position)) StartCoroutine(RestoreOnArrival(bridge));
            else RestoreNow();
        }

        IEnumerator RestoreOnArrival(WorldSaveBridge bridge)
        {
            _waiting = true;
            yield return bridge.Bring(WorldGrid.CellAt(_data.position));
            yield return null; // les Start de la cellule
            _waiting = false;
            RestoreNow();
            if (bridge != null) bridge.FollowPlayer();
        }

        void RestoreNow()
        {
            if (!HasSave || health == null) return;
            SaveManager.Apply(_data, health, _assets);
            foreach (var pair in _doors)
                if (pair.Key != null) pair.Key.RestoreState(pair.Value);
                else if (_addresses.TryGetValue(pair.Key, out var at)) WorldState.Rewind(at.scene, at.id, door: pair.Value);
            // Avant les conteneurs : le butin remis sur un vivant n'est pas un vol sur un cadavre.
            foreach (var pair in _living)
                if (pair.Key != null) pair.Key.Restore(pair.Value);
                else if (_addresses.TryGetValue(pair.Key, out var at)) WorldState.Rewind(at.scene, at.id, living: pair.Value);
            foreach (var pair in _containers)
                if (pair.Key != null) pair.Key.Inventory.RestoreSnapshot(pair.Value);
                else if (_addresses.TryGetValue(pair.Key, out var at)) WorldState.RestoreLoot(at.scene, at.id, contents: pair.Value);
            foreach (var pair in _artifactsTaken)
                if (pair.Key != null) pair.Key.RestoreTaken(pair.Value);
                else if (_addresses.TryGetValue(pair.Key, out var at)) WorldState.RestoreLoot(at.scene, at.id, artifactsTaken: pair.Value);
            foreach (var pair in _shopStocks)
                if (pair.Key != null) pair.Key.RestoreStock(pair.Value);
                else if (_addresses.TryGetValue(pair.Key, out var at)) WorldState.RestoreLoot(at.scene, at.id, shopStock: pair.Value);

            foreach (WorldItem item in FindObjectsByType<WorldItem>(FindObjectsInactive.Include))
                if (item.IsDropped && !Remembers(item)) Destroy(item.gameObject);
            foreach (WorldItem item in _ground)
                if (item != null) item.PutBack();
                else if (_addresses.TryGetValue(item, out var at)) WorldState.PutBack(at.scene, at.id);

            if (gameState != null) gameState.Revive();
            Restored?.Invoke();
        }

        void Save(Vector3 position, Quaternion rotation)
        {
            _data = SaveManager.Capture(health);
            _data.position = position; // le point de réapparition, pas l'endroit où il a été atteint
            _data.rotation = rotation;
            _assets.Capture(health);
            ClearLoot();
            foreach (var container in FindObjectsByType<LootContainer>(FindObjectsInactive.Include))
                if (Locate(container)) _containers[container] = container.Inventory.CaptureSnapshot();
            foreach (var spawner in FindObjectsByType<ArtifactSpawner>(FindObjectsInactive.Include))
                if (Locate(spawner)) _artifactsTaken[spawner] = spawner.CaptureTaken();
            foreach (var shop in FindObjectsByType<ShopManager>(FindObjectsInactive.Include))
                if (Locate(shop)) _shopStocks[shop] = shop.CaptureStock();
            foreach (var item in FindObjectsByType<WorldItem>(FindObjectsInactive.Include)) RememberGround(item);
            foreach (var door in FindObjectsByType<Door>(FindObjectsInactive.Exclude)) Remember(door);
            foreach (var npc in FindObjectsByType<NPCDeath>(FindObjectsInactive.Exclude)) Remember(npc);
            HasSave = true;
        }

        void Remember(Door door)
        {
            if (Locate(door)) _doors[door] = door.CaptureState();
        }

        void Remember(NPCDeath npc)
        {
            if (npc.CaptureLiving() is { } living && Locate(npc)) _living[npc] = living;
        }

        /// <summary>L'ArtifactSpawner rend lui-même ce qu'il a posé.</summary>
        void RememberGround(WorldItem item)
        {
            if (!item.IsTaken && item.GetComponentInParent<ArtifactSpawner>(true) == null && Locate(item)) _ground.Add(item);
        }

        /// <summary>
        /// Vrai si cet objet était au sol au point de contrôle, même si sa cellule a été rechargée depuis : une reprise
        /// doit le rendre.
        /// </summary>
        internal bool Remembers(WorldItem item)
        {
            if (!HasSave) return false;
            return _ground.Contains(item) || item.TryGetComponent(out UniqueId identity)
                && _known.Contains((item.gameObject.scene.path, identity.Id, typeof(WorldItem)));
        }

        /// <summary>
        /// Ajoute à l'enregistrement une cellule qui arrive, avant ses Start : absente au point de contrôle, elle est encore
        /// telle qu'elle était alors. Un objet déjà enregistré, dont la cellule revient, garde son état d'alors.
        /// </summary>
        internal void Include(Scene cell)
        {
            if (!HasSave) return;
            foreach (GameObject root in cell.GetRootGameObjects())
            {
                foreach (var container in root.GetComponentsInChildren<LootContainer>(true))
                    if (Locate(container)) _containers[container] = container.Inventory.CaptureSnapshot();
                foreach (var spawner in root.GetComponentsInChildren<ArtifactSpawner>(true))
                    if (Locate(spawner)) _artifactsTaken[spawner] = spawner.CaptureState().taken; // tirage pas encore fait
                foreach (var shop in root.GetComponentsInChildren<ShopManager>(true))
                    if (Locate(shop)) _shopStocks[shop] = shop.CaptureStock();
                foreach (var item in root.GetComponentsInChildren<WorldItem>(true)) RememberGround(item);
                foreach (var door in root.GetComponentsInChildren<Door>()) Remember(door);
                foreach (var npc in root.GetComponentsInChildren<NPCDeath>()) Remember(npc);
            }
        }

        /// <summary>Retient où retrouver l'objet une fois détruit ; faux s'il est déjà enregistré.</summary>
        bool Locate(Component item)
        {
            if (!item.TryGetComponent(out UniqueId identity) || string.IsNullOrEmpty(identity.Id)) return true;
            var address = (item.gameObject.scene.path, identity.Id, item.GetType());
            if (!_known.Add(address)) return false;
            _addresses[item] = (address.path, address.Id);
            return true;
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
