using Harmont.Items;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>Réglages du Stalker blessé (<see cref="FriendlyStalkerAI"/>) : objets demandés, récompenses et répliques.</summary>
    [CreateAssetMenu(menuName = "Harmont/AI/Friendly Stalker Config", fileName = "FriendlyStalkerConfig")]
    public sealed class FriendlyStalkerConfig : ScriptableObject
    {
        [Tooltip("Objets qui le secourent ; le premier que le joueur possède est donné.")]
        public ItemData[] acceptedItems = System.Array.Empty<ItemData>();
        [Tooltip("Petit objet offert en remerciement.")]
        public LootEntry gift;
        [Min(0f), Tooltip("Morale gagnée en l'aidant.")]
        public float moralGain = 10f;
        [Tooltip("Raison notée dans l'historique de la morale.")]
        public string moralReason = "Helped wounded stalker";

        [Header("Textes")]
        [Tooltip("Demande, quand le joueur n'a rien à donner.")]
        public string requestText = "« Je saigne… Une trousse, une conserve, n'importe quoi… »";
        [Tooltip("Action ; {0} = nom de l'objet donné.")]
        public string giveFormat = "Donner : {0}";
        [Tooltip("Remerciement ; {0} = nom de l'objet offert.")]
        public string thanksFormat = "« Merci, je te dois la vie. Tiens : {0}. »";
        [Tooltip("Cadeau en attente, faute de place ; {0} = nom de l'objet offert.")]
        public string giftPendingFormat = "Prendre {0} (inventaire plein)";
        [Min(0f), Tooltip("Durée d'affichage du remerciement, en s.")]
        public float thanksDuration = 4f;
    }
}
