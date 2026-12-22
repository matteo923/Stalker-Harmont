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

        [Header("Agression")]
        [Min(0f), Tooltip("Distance (m) à laquelle il voit l'arme pointée sur lui et supplie.")]
        public float pleaRange = 20f;
        [Min(0f), Tooltip("Durée (s) de la supplication une fois l'arme détournée.")]
        public float pleaHold = 1f;
        [Min(0f), Tooltip("Vitesse (degrés/s) à laquelle il se tourne vers le joueur qui le vise.")]
        public float pleaTurnSpeed = 240f;
        [Min(0f), Tooltip("Blessé, il court jusqu'à cette distance (m) du joueur.")]
        public float fleeDistance = 25f;
        [Min(1f), Tooltip("Longueur (m) de chaque étape de sa course.")]
        public float fleeStep = 12f;
        [Min(0f), Tooltip("Morale perdue en le blessant, une seule fois.")]
        public float woundMoralLoss = 15f;
        [Tooltip("Raison de ce malus, notée dans l'historique de la morale.")]
        public string woundMoralReason = "Wounded friendly stalker";

        [Header("Textes")]
        [Tooltip("Supplication, quand le joueur le vise avec une arme.")]
        public string pleaText = "« Non, tire pas ! Pitié, je t'ai rien fait ! »";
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
