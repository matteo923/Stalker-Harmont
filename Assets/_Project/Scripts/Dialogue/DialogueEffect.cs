using System;
using System.Collections.Generic;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Quests;
using UnityEngine;

namespace Harmont.Dialogue
{
    public enum DialogueEffectType { Moral, GiveItem, RemoveItem, SetFlag, StartQuest, ResolveQuest, OpenShop, GiveMoney }

    /// <summary>Effet d'un choix de dialogue : morale, objet donné au joueur ou retiré, drapeau posé, quête démarrée ou résolue, boutique du PNJ ouverte, argent versé au joueur.</summary>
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
        [Tooltip("StartQuest, ResolveQuest : quête démarrée ou résolue.")]
        public QuestData quest;
        [Tooltip("ResolveQuest : id du choix final. Sa morale et ses récompenses viennent de la quête : ne pas les répéter ici.")]
        public string questEndingId;
        [Min(0), Tooltip("GiveMoney : argent versé au joueur.")]
        public int money;

        int Amount => Mathf.Max(1, amount);

        /// <summary>
        /// Vrai si le joueur possède tout ce que les effets lui retirent, si les quêtes à démarrer ne l'ont pas été
        /// et si la quête à résoudre attend son choix final.
        /// </summary>
        public static bool CanApply(IReadOnlyList<DialogueEffect> effects, InventoryManager inventory)
        {
            if (HasSeveralResolutions(effects)) return false;
            foreach (DialogueEffect effect in effects)
            {
                if (!effect.IsQuestReady()) return false;
                if (effect.type != DialogueEffectType.RemoveItem) continue;
                int needed = 0;
                foreach (DialogueEffect other in effects)
                    if (other.type == DialogueEffectType.RemoveItem && other.item == effect.item) needed += other.Amount;
                if (inventory == null || inventory.Count(effect.item) < needed) return false;
            }
            return true;
        }

        /// <summary>
        /// Applique tous les effets, ou aucun (faux) si un objet manque, si une quête n'est pas dans l'état voulu
        /// ou si un objet donné, récompense de quête comprise, ne tient pas.
        /// Les retraits passent d'abord : ils libèrent la place des objets donnés.
        /// </summary>
        public static bool TryApplyAll(IReadOnlyList<DialogueEffect> effects, MoralManager moral, InventoryManager inventory)
        {
            if (!CanApply(effects, inventory)) return false;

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
                // Avant les effets sans retour : la remise des récompenses peut encore échouer.
                if (effect.type != DialogueEffectType.ResolveQuest) continue;
                if (QuestManager.TryComplete(effect.quest, effect.questEndingId)) continue;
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
                else if (effect.type == DialogueEffectType.GiveMoney)
                {
                    // Le portefeuille est sur le joueur, avec son inventaire.
                    if (inventory != null && inventory.TryGetComponent(out PlayerWallet wallet)) wallet.Add(effect.money);
                    else Debug.LogWarning($"[DialogueEffect] Aucun portefeuille : argent ignoré ({effect.money}).");
                }
            }
            // En dernier : les abonnés à QuestStarted voient les objets et les drapeaux du choix.
            foreach (DialogueEffect effect in effects)
                if (effect.type == DialogueEffectType.StartQuest) QuestManager.TryStart(effect.quest);
            return true;
        }

        /// <summary>
        /// Vrai si un effet ouvre la boutique du PNJ. <see cref="DialogueManager"/> s'en charge une fois le dialogue
        /// refermé, à chaque passage : <see cref="TryApplyAll"/> l'ignore.
        /// </summary>
        public static bool OpensShop(IReadOnlyList<DialogueEffect> effects)
        {
            foreach (DialogueEffect effect in effects)
                if (effect.type == DialogueEffectType.OpenShop) return true;
            return false;
        }

        /// <summary>Vrai si plusieurs effets résolvent une quête : la première ne pourrait être annulée si la suivante échouait.</summary>
        public static bool HasSeveralResolutions(IReadOnlyList<DialogueEffect> effects)
        {
            int count = 0;
            foreach (DialogueEffect effect in effects)
                if (effect.type == DialogueEffectType.ResolveQuest) count++;
            return count > 1;
        }

        /// <summary>Vrai si l'effet ne touche aucune quête, ou si la sienne est valide et dans l'état voulu.</summary>
        bool IsQuestReady() => type switch
        {
            DialogueEffectType.StartQuest => FindProblem() == null && QuestManager.GetStatus(quest) == QuestStatus.NotStarted,
            DialogueEffectType.ResolveQuest => FindProblem() == null && QuestManager.IsAwaitingEnding(quest),
            _ => true,
        };

        /// <summary>Donnée manquante, ou null si l'effet est complet.</summary>
        public string FindProblem() => type switch
        {
            DialogueEffectType.GiveItem or DialogueEffectType.RemoveItem when item == null => "effet sans objet",
            DialogueEffectType.GiveMoney when money <= 0 => "effet sans argent",
            DialogueEffectType.SetFlag when string.IsNullOrEmpty(flag) => "effet sans drapeau",
            DialogueEffectType.StartQuest or DialogueEffectType.ResolveQuest when quest == null => "effet sans quête",
            DialogueEffectType.StartQuest when quest.FindProblems().Count > 0 => $"quête '{quest.name}' invalide",
            DialogueEffectType.ResolveQuest when !Array.Exists(quest.endings, e => e.id == questEndingId) =>
                $"choix final '{questEndingId}' absent de la quête '{quest.name}'",
            _ => null,
        };
    }
}
