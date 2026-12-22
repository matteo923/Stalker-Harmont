using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>
    /// Stalker blessé qui demande de l'aide : le joueur qui le vise lui donne un des objets demandés
    /// (<see cref="FriendlyStalkerConfig"/>), gagne de la morale, puis reçoit un remerciement et un petit objet.
    /// Une seule fois ; si l'inventaire est plein, le cadeau reste à prendre. Mort, il ne demande plus rien.
    /// Une reprise de partie, qui rend l'objet et la morale, le remet aussi dans l'état du point de contrôle.
    /// </summary>
    [RequireComponent(typeof(NPCHealth))]
    public sealed class FriendlyStalkerAI : MonoBehaviour, IInteractable
    {
        [SerializeField] FriendlyStalkerConfig config;

        NPCHealth _health;
        CheckpointSystem _checkpoints;
        InventoryManager _visitor; // inventaire du joueur qui le vise : le prompt en dépend
        float _thanksUntil;
        bool _savedHelped, _savedGiftPending;

        /// <summary>Vrai une fois secouru : il ne demande plus rien.</summary>
        public bool Helped { get; private set; }
        /// <summary>Vrai si le cadeau attend une place dans l'inventaire du joueur.</summary>
        public bool GiftPending { get; private set; }
        public FriendlyStalkerConfig Config => config;

        public string Prompt
        {
            get
            {
                if (GiftPending) return string.Format(config.giftPendingFormat, config.gift.item.DisplayName);
                if (Helped) return IsThanking ? string.Format(config.thanksFormat, config.gift.item.DisplayName) : null;
                ItemData offered = FindOffer(_visitor);
                return offered != null ? string.Format(config.giveFormat, offered.DisplayName) : config.requestText;
            }
        }

        bool IsThanking => Time.time < _thanksUntil;

        void Awake()
        {
            _health = GetComponent<NPCHealth>();
            if (config != null && config.gift.item != null) return;
            Debug.LogError("[FriendlyStalkerAI] Réglages ou cadeau manquants (Tools/Harmont/Build Friendly Stalker).", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (_checkpoints == null) _checkpoints = FindAnyObjectByType<CheckpointSystem>();
            if (_checkpoints == null) return;
            _checkpoints.Reached += OnCheckpointReached;
            _checkpoints.Restored += OnCheckpointRestored;
        }

        void OnDisable()
        {
            if (_checkpoints == null) return;
            _checkpoints.Reached -= OnCheckpointReached;
            _checkpoints.Restored -= OnCheckpointRestored;
        }

        public bool CanInteract(GameObject interactor)
        {
            if (!isActiveAndEnabled || _health.IsDead) return false;
            _visitor = interactor != null ? interactor.GetComponentInParent<InventoryManager>() : null;
            return _visitor != null && (!Helped || GiftPending || IsThanking);
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor)) return;
            if (!Helped)
            {
                ItemData offered = FindOffer(_visitor);
                if (offered == null || !_visitor.Remove(offered)) return;
                Helped = true;
                GiftPending = true;
                if (MoralManager.Instance != null)
                    MoralManager.Instance.ModifyMoral(config.moralGain, config.moralReason);
            }
            if (!GiftPending || !_visitor.TryAdd(config.gift.item, config.gift.amount)) return;
            GiftPending = false;
            _thanksUntil = Time.time + config.thanksDuration;
        }

        /// <summary>Premier objet demandé que possède <paramref name="inventory"/> ; null sinon.</summary>
        ItemData FindOffer(InventoryManager inventory)
        {
            if (inventory == null) return null;
            foreach (ItemData item in config.acceptedItems)
                if (inventory.Count(item) > 0) return item;
            return null;
        }

        void OnCheckpointReached(Checkpoint _)
        {
            _savedHelped = Helped;
            _savedGiftPending = GiftPending;
        }

        void OnCheckpointRestored()
        {
            Helped = _savedHelped;
            GiftPending = _savedGiftPending;
            _thanksUntil = 0f;
        }
    }
}
