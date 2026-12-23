using System;
using Harmont.Items;
using Harmont.Morale;
using UnityEngine;

namespace Harmont.Dialogue
{
    public enum DialogueConditionType { MoralState, HasItem, Flag }

    /// <summary>Condition d'un choix de dialogue : état moral, objet possédé ou drapeau posé.</summary>
    [Serializable]
    public sealed class DialogueCondition
    {
        public DialogueConditionType type;
        [Tooltip("Vrai quand la condition n'est pas remplie (ex. : drapeau pas encore posé).")]
        public bool negate;
        [Tooltip("MoralState : état exigé.")]
        public MoralState moralState;
        [Tooltip("HasItem : objet que le joueur doit posséder.")]
        public ItemData item;
        [Min(1), Tooltip("HasItem : quantité minimale.")]
        public int amount = 1;
        [Tooltip("Flag : nom du drapeau.")]
        public string flag;

        /// <summary>Évalue la condition ; sans morale ou sans inventaire dans la scène, rien n'est atteint ni possédé.</summary>
        public bool IsMet(MoralManager moral, InventoryManager inventory)
        {
            bool met = type switch
            {
                DialogueConditionType.MoralState => moral != null && moral.State == moralState,
                DialogueConditionType.HasItem => inventory != null && item != null && inventory.Count(item) >= Mathf.Max(1, amount),
                DialogueConditionType.Flag => DialogueFlags.IsSet(flag),
                _ => false,
            };
            return met != negate;
        }

        /// <summary>Donnée manquante, ou null si la condition est complète.</summary>
        public string FindProblem() => type switch
        {
            DialogueConditionType.HasItem when item == null => "condition sans objet",
            DialogueConditionType.Flag when string.IsNullOrEmpty(flag) => "condition sans drapeau",
            _ => null,
        };
    }
}
