using Harmont.Core;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Résultat d'une tentative de ramassage.</summary>
    public enum PickupResult
    {
        PickedUp,
        InventoryFull,
        TooHeavy,
        NoInventory
    }

    /// <summary>
    /// Objet posé au sol : « Ramasser &lt;nom&gt; ». Interact ajoute la quantité à l'InventoryManager de l'interacteur
    /// (tout ou rien) puis retire l'objet de la scène ; en cas de refus, le prompt affiche « Inventaire plein »
    /// ou « Trop lourd » pendant <see cref="refusalDuration"/> secondes.
    /// Un objet que le <see cref="CheckpointSystem"/> devra rendre à une reprise n'est qu'éteint (<see cref="IsTaken"/>) :
    /// il est détruit au point de contrôle suivant.
    /// </summary>
    public sealed class WorldItem : MonoBehaviour, IInteractable
    {
        [SerializeField] ItemData item;
        [SerializeField, Min(1)] int amount = 1;
        [Tooltip("Format du prompt ; {0} = nom de l'objet, {1} = quantité.")]
        [SerializeField] string promptFormat = "Ramasser {0}";
        [Tooltip("Format utilisé quand la quantité dépasse 1.")]
        [SerializeField] string promptFormatMany = "Ramasser {0} ({1})";
        [SerializeField] string inventoryFullText = "Inventaire plein";
        [SerializeField] string tooHeavyText = "Trop lourd";
        [SerializeField, Min(0f)] float refusalDuration = 2f;

        string _refusal;
        float _refusalUntil;

        public ItemData Item => item;
        public int Amount => amount;

        /// <summary>Ramassé, mais gardé éteint pour une reprise au point de contrôle : absent pour tout le jeu.</summary>
        public bool IsTaken { get; private set; }

        /// <summary>Jeté par le joueur : une reprise, qui le lui rend, le retire s'il l'a été après le point.</summary>
        public bool IsDropped { get; internal set; }

        public string Prompt
        {
            get
            {
                if (_refusal != null && Time.time < _refusalUntil) return _refusal;
                if (item == null) return null;
                return string.Format(amount > 1 ? promptFormatMany : promptFormat, item.DisplayName, amount);
            }
        }

        /// <summary>Configure l'objet (scripts de construction, tests).</summary>
        public void Setup(ItemData newItem, int newAmount)
        {
            item = newItem;
            amount = Mathf.Max(1, newAmount);
        }

        public bool CanInteract(GameObject interactor) => isActiveAndEnabled && item != null && FindInventory(interactor) != null;

        public void Interact(GameObject interactor) => TryPickup(FindInventory(interactor));

        /// <summary>Tente d'ajouter l'objet à <paramref name="inventory"/> ; détruit l'objet en cas de succès.</summary>
        public PickupResult TryPickup(InventoryManager inventory)
        {
            if (inventory == null || item == null) return PickupResult.NoInventory;

            if (inventory.TryAdd(item, amount))
            {
                _refusal = null;
                var checkpoints = FindAnyObjectByType<CheckpointSystem>();
                if (checkpoints != null && checkpoints.Remembers(this)) Withdraw();
                else Destroy(gameObject);
                return PickupResult.PickedUp;
            }

            bool tooHeavy = inventory.TotalWeightKg + item.WeightKg * amount > inventory.MaxWeightKg + 1e-4f;
            _refusal = tooHeavy ? tooHeavyText : inventoryFullText;
            _refusalUntil = Time.time + refusalDuration;
            return tooHeavy ? PickupResult.TooHeavy : PickupResult.InventoryFull;
        }

        /// <summary>Éteint l'objet ramassé, jusqu'à <see cref="PutBack"/>.</summary>
        internal void Withdraw()
        {
            IsTaken = true;
            gameObject.SetActive(false);
        }

        /// <summary>Remet à sa place un objet ramassé ; sans effet sur les autres.</summary>
        internal void PutBack()
        {
            if (!IsTaken) return;
            IsTaken = false;
            gameObject.SetActive(true);
        }

        static InventoryManager FindInventory(GameObject interactor)
        {
            if (interactor == null) return null;
            var inventory = interactor.GetComponentInParent<InventoryManager>();
            return inventory != null ? inventory : interactor.GetComponentInChildren<InventoryManager>();
        }
    }
}
