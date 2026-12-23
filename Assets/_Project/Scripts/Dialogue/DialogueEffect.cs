using System;
using System.Collections.Generic;
using Harmont.Items;
using Harmont.Morale;
using UnityEngine;

namespace Harmont.Dialogue
{
    public enum DialogueEffectType { Moral, GiveItem, RemoveItem, SetFlag }

    /// <summary>Effet d'un choix de dialogue : morale, objet donné au joueur ou retiré, drapeau posé.</summary>
    [Serializable]
    public sealed class DialogueEffect
    {
        public DialogueEffectType type;
        [Tooltip("Moral : points ajoutés (négatif : retirés).")]
        public float moralDelta;
        [Tooltip("Moral : raison inscrite dans l'historique de la morale.")]
        public string moralReason;
        [Tooltip("GiveItem, RemoveItem : objet donné au joueur ou retiré.")]
        public ItemData item;
        [Min(1), Tooltip("GiveItem, RemoveItem : quantité.")]
        public int amount = 1;
        [Tooltip("SetFlag : nom du drapeau.")]
        public string flag;

        int Amount => Mathf.Max(1, amount);

        /// <summary>Vrai si le joueur possède tout ce que les effets lui retirent.</summary>
        public static bool CanPay(IReadOnlyList<DialogueEffect> effects, InventoryManager inventory)
        {
            foreach (DialogueEffect effect in effects)
            {
                if (effect.type != DialogueEffectType.RemoveItem) continue;
                int needed = 0;
                foreach (DialogueEffect other in effects)
                    if (other.type == DialogueEffectType.RemoveItem && other.item == effect.item) needed += other.Amount;
                if (inventory == null || inventory.Count(effect.item) < needed) return false;
            }
            return true;
        }

        /// <summary>
        /// Applique tous les effets, ou aucun (faux) si un objet manque ou si un objet donné ne tient pas.
        /// Les retraits passent d'abord : ils libèrent la place des objets donnés.
        /// </summary>
        public static bool TryApplyAll(IReadOnlyList<DialogueEffect> effects, MoralManager moral, InventoryManager inventory)
        {
            if (!CanPay(effects, inventory)) return false;

            InventorySnapshot before = inventory != null ? inventory.CaptureSnapshot() : null;
            foreach (DialogueEffect effect in effects)
                if (effect.type == DialogueEffectType.RemoveItem) inventory.Remove(effect.item, effect.Amount);
            foreach (DialogueEffect effect in effects)
            {
                if (effect.type != DialogueEffectType.GiveItem) continue;
                if (inventory != null && inventory.TryAdd(effect.item, effect.Amount)) continue;
                if (inventory != null) inventory.RestoreSnapshot(before);
                return false;
            }

            foreach (DialogueEffect effect in effects)
            {
                if (effect.type == DialogueEffectType.SetFlag) DialogueFlags.Set(effect.flag);
                else if (effect.type == DialogueEffectType.Moral)
                {
                    if (moral != null) moral.ModifyMoral(effect.moralDelta, effect.moralReason);
                    else Debug.LogWarning("[DialogueEffect] Aucun MoralManager : effet de morale ignoré.");
                }
            }
            return true;
        }

        /// <summary>Donnée manquante, ou null si l'effet est complet.</summary>
        public string FindProblem() => type switch
        {
            DialogueEffectType.GiveItem or DialogueEffectType.RemoveItem when item == null => "effet sans objet",
            DialogueEffectType.SetFlag when string.IsNullOrEmpty(flag) => "effet sans drapeau",
            _ => null,
        };
    }
}
