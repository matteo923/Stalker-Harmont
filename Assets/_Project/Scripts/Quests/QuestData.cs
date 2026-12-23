using System;
using System.Collections.Generic;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Quests
{
    public enum QuestStepType { Talk, Collect, Reach, Interact, Flag }

    /// <summary>Étape d'une quête : parler, ramasser, atteindre, interagir ou attendre un drapeau.</summary>
    [Serializable]
    public sealed class QuestStep
    {
        [Tooltip("Id unique dans cette quête.")]
        public string id;
        [TextArea(1, 3), Tooltip("Objectif affiché au joueur, en français.")]
        public string objective;
        public QuestStepType type;
        [Tooltip("Talk, Reach, Interact : id du PNJ, du lieu ou de l'objet visé.")]
        public string targetId;
        [Tooltip("Collect : objet à ramasser.")]
        public ItemData item;
        [Min(1), Tooltip("Collect : quantité.")]
        public int amount = 1;
        [Tooltip("Flag : nom du drapeau de dialogue attendu.")]
        public string flag;

        /// <summary>Donnée manquante, ou null si l'étape est complète.</summary>
        public string FindProblem() => type switch
        {
            QuestStepType.Talk or QuestStepType.Reach or QuestStepType.Interact when string.IsNullOrWhiteSpace(targetId) => "étape sans cible",
            QuestStepType.Collect when item == null => "étape sans objet",
            QuestStepType.Collect when amount < 1 => "quantité inférieure à 1",
            QuestStepType.Flag when string.IsNullOrWhiteSpace(flag) => "étape sans drapeau",
            _ => null,
        };
    }

    /// <summary>Objet remis au joueur à la fin d'une quête.</summary>
    [Serializable]
    public sealed class QuestItemReward
    {
        public ItemData item;
        [Min(1)] public int amount = 1;
    }

    /// <summary>Choix final d'une quête et ses conséquences : morale, argent, objets.</summary>
    [Serializable]
    public sealed class QuestEnding
    {
        [Tooltip("Id unique dans cette quête.")]
        public string id;
        [TextArea(1, 3), Tooltip("Texte du choix affiché au joueur, en français.")]
        public string text;
        [Tooltip("Points de morale ajoutés (négatif : retirés).")]
        public float moralDelta;
        [Tooltip("Raison inscrite dans l'historique de la morale.")]
        public string moralReason;
        [Tooltip("Argent gagné (négatif : payé).")]
        public int money;
        [Tooltip("Objets remis au joueur.")]
        public QuestItemReward[] items = Array.Empty<QuestItemReward>();

        /// <summary>Donnée manquante, ou null si le choix est complet.</summary>
        public string FindProblem()
        {
            foreach (QuestItemReward reward in items)
            {
                if (reward.item == null) return "récompense sans objet";
                if (reward.amount < 1) return "quantité inférieure à 1";
            }
            return null;
        }
    }

    /// <summary>Quête : identité, étapes à suivre dans l'ordre, puis choix finaux.</summary>
    [CreateAssetMenu(menuName = "Harmont/Quests/Quest Data", fileName = "Quest")]
    public sealed class QuestData : ScriptableObject
    {
        [Tooltip("Identifiant unique parmi toutes les quêtes, stable (sauvegardes).")]
        public string id;
        [Tooltip("Titre affiché au joueur.")]
        public string title;
        [Min(1), Tooltip("Acte de l'histoire où la quête se déroule.")]
        public int act = 1;
        [TextArea(3, 10), Tooltip("Résumé affiché au joueur, en français.")]
        public string summary;
        [Tooltip("Suivies dans l'ordre.")]
        public QuestStep[] steps = Array.Empty<QuestStep>();
        [Tooltip("Proposés après la dernière étape ; vide : la quête se termine sans choix.")]
        public QuestEnding[] endings = Array.Empty<QuestEnding>();

        /// <summary>
        /// Défauts de cette quête, un message chacun : id vide, aucune étape, id d'étape ou de choix final
        /// vide ou en double, étape ou récompense incomplète.
        /// </summary>
        public List<string> FindProblems()
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(id)) problems.Add($"{name} : quête sans id");
            if (steps.Length == 0) problems.Add($"{name} : quête sans étape");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < steps.Length; i++)
                Check($"étape {i}", steps[i].id, steps[i].FindProblem());
            ids.Clear();
            for (int i = 0; i < endings.Length; i++)
                Check($"choix final {i}", endings[i].id, endings[i].FindProblem());
            return problems;

            void Check(string label, string entryId, string problem)
            {
                if (string.IsNullOrWhiteSpace(entryId)) problems.Add($"{name} : {label} sans id");
                else if (!ids.Add(entryId)) problems.Add($"{name} : id en double '{entryId}' ({label})");
                if (problem != null) problems.Add($"{name} : {label} : {problem}");
            }
        }

        /// <summary>Ids portés par plusieurs quêtes, un message par doublon.</summary>
        public static List<string> FindDuplicateIds(IEnumerable<QuestData> quests)
        {
            var problems = new List<string>();
            var owners = new Dictionary<string, QuestData>(StringComparer.Ordinal);
            foreach (QuestData quest in quests)
            {
                if (string.IsNullOrWhiteSpace(quest.id)) continue;
                if (!owners.TryAdd(quest.id, quest))
                    problems.Add($"{quest.name} : id de quête '{quest.id}' déjà pris par {owners[quest.id].name}");
            }
            return problems;
        }

        void OnValidate()
        {
            if (id != null) id = id.Trim();
            act = Mathf.Max(1, act);
        }
    }
}
