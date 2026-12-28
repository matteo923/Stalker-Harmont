using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Dialogue;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Ligne de contenu d'un conteneur : un objet et sa quantité.</summary>
    [Serializable]
    public struct LootEntry
    {
        public ItemData item;
        [Min(1)] public int amount;

        public LootEntry(ItemData item, int amount)
        {
            this.item = item;
            this.amount = amount;
        }
    }

    /// <summary>Publié quand le joueur fouille un conteneur : l'écran de transfert s'ouvre.</summary>
    public readonly struct LootContainerOpened
    {
        public readonly LootContainer container;
        public readonly InventoryManager inventory;

        public LootContainerOpened(LootContainer container, InventoryManager inventory)
        {
            this.container = container;
            this.inventory = inventory;
        }
    }

    /// <summary>
    /// Conteneur fouillable (caisse, armoire…) : « Fouiller &lt;nom&gt; ». Son contenu vit dans un InventoryManager
    /// (cases et poids de son InventoryConfig), rempli une seule fois au réveil depuis <see cref="contents"/>
    /// (Inspector) ou remplacé par script (<see cref="SetContents"/>) ; ce qui en est retiré n'y revient pas.
    /// Avec <see cref="requiredFlag"/>, il reste sous clé tant que ce drapeau (<see cref="DialogueFlags"/>) n'est pas posé ;
    /// avec <see cref="requiredItem"/> en plus, l'ouvrir en portant cet objet pose le drapeau : il reste ouvert, même la clé partie.
    /// Interact publie <see cref="LootContainerOpened"/> avec l'inventaire de l'interacteur.
    /// </summary>
    [RequireComponent(typeof(InventoryManager))]
    public sealed class LootContainer : MonoBehaviour, IInteractable
    {
        [SerializeField] string displayName = "Caisse";
        [Tooltip("Contenu initial, ajouté une seule fois au réveil.")]
        [SerializeField] List<LootEntry> contents = new List<LootEntry>();
        [Tooltip("Format du prompt ; {0} = nom du conteneur.")]
        [SerializeField] string promptFormat = "Fouiller {0}";
        [Tooltip("Format du prompt quand le conteneur est vide.")]
        [SerializeField] string emptyPromptFormat = "Fouiller {0} (vide)";
        [Tooltip("Drapeau de dialogue qui l'ouvre ; vide = jamais verrouillé.")]
        [SerializeField] string requiredFlag;
        [Tooltip("Clé : l'interacteur qui la porte ouvre le conteneur et pose le drapeau. Elle n'est pas consommée.")]
        [SerializeField] ItemData requiredItem;
        [Tooltip("Format du prompt quand le conteneur est verrouillé.")]
        [SerializeField] string lockedPromptFormat = "{0} (sous clé)";

        InventoryManager _inventory;
        bool _filled;
        bool _keyAtHand; // l'interacteur qui le vise porte la clé : le prompt l'annonce ouvrable

        public string DisplayName => displayName;
        public InventoryManager Inventory { get { EnsureFilled(); return _inventory; } }
        public bool IsEmpty => Inventory.Stacks.Count == 0;

        /// <summary>Vrai tant que le drapeau demandé manque ; relu à chaque fois, il suit donc les points de contrôle.</summary>
        public bool IsLocked => !string.IsNullOrEmpty(requiredFlag) && !DialogueFlags.IsSet(requiredFlag);

        public string Prompt => string.Format(IsLocked && !_keyAtHand ? lockedPromptFormat : IsEmpty ? emptyPromptFormat : promptFormat, displayName);

        void Awake() => EnsureFilled();

        /// <summary>
        /// Garde le conteneur sous clé jusqu'à ce drapeau, que <paramref name="key"/> permet de poser en l'ouvrant
        /// (scripts de construction, tests).
        /// </summary>
        public void LockUntil(string flag, ItemData key = null)
        {
            requiredFlag = flag;
            requiredItem = key;
        }

        /// <summary>Remplace tout le contenu (scripts de construction, génération de butin, tests).</summary>
        public void SetContents(IEnumerable<LootEntry> entries)
        {
            contents = entries != null ? new List<LootEntry>(entries) : new List<LootEntry>();
            if (_inventory == null) _inventory = GetComponent<InventoryManager>();
            _inventory.Initialize(_inventory.Config);
            _filled = true;
            Fill();
        }

        /// <summary>Ajoute <paramref name="amount"/> unités (tout ou rien) ; faux si la place ou le poids manque.</summary>
        public bool Add(ItemData item, int amount = 1) => Inventory.TryAdd(item, amount);

        public bool CanInteract(GameObject interactor)
        {
            InventoryManager inventory = FindInventory(interactor);
            _keyAtHand = HasKey(inventory);
            return isActiveAndEnabled && inventory != null;
        }

        public void Interact(GameObject interactor)
        {
            InventoryManager inventory = FindInventory(interactor);
            if (inventory == null) return;
            if (IsLocked)
            {
                if (!HasKey(inventory)) return;
                DialogueFlags.Set(requiredFlag);
            }
            EventBus.Publish(new LootContainerOpened(this, inventory));
        }

        void EnsureFilled()
        {
            if (_inventory == null) _inventory = GetComponent<InventoryManager>();
            if (_filled) return;
            _filled = true;
            Fill();
        }

        void Fill()
        {
            foreach (LootEntry entry in contents)
            {
                if (entry.item == null || entry.amount <= 0) continue;
                if (!_inventory.TryAdd(entry.item, entry.amount))
                    Debug.LogWarning($"{name} : {entry.item.DisplayName} x{entry.amount} ne tient pas dans le conteneur.", this);
            }
        }

        bool HasKey(InventoryManager inventory) => requiredItem != null && inventory != null && inventory.Count(requiredItem) > 0;

        static InventoryManager FindInventory(GameObject interactor)
        {
            if (interactor == null) return null;
            var inventory = interactor.GetComponentInParent<InventoryManager>();
            return inventory != null ? inventory : interactor.GetComponentInChildren<InventoryManager>();
        }
    }
}
