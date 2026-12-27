using System;
using System.Collections.Generic;
using System.Text;
using Harmont.Dialogue;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Quests
{
    /// <summary>Phrase du bilan, retenue si sa note a été lue et son drapeau posé ; sans condition, toujours retenue.</summary>
    [Serializable]
    public sealed class ActRecapEntry
    {
        [Tooltip("Id unique dans ce bilan, stable (sauvegardes).")]
        public string id;
        [TextArea(2, 5), Tooltip("Phrase affichée au joueur, en français, sans chiffre de morale.")]
        public string text;
        [Tooltip("Note que le joueur doit avoir lue ; facultative.")]
        public NoteData note;
        [Tooltip("Drapeau de dialogue exigé ; facultatif.")]
        public string flag;
        [Tooltip("Vrai : phrase retenue quand la condition n'est pas remplie.")]
        public bool negate;

        public bool IsMet()
        {
            bool met = (note == null || Contains(NoteArchive.Notes, note)) && (string.IsNullOrEmpty(flag) || DialogueFlags.IsSet(flag));
            return met != negate;
        }

        static bool Contains(IReadOnlyList<NoteData> notes, NoteData wanted)
        {
            foreach (NoteData read in notes) if (read == wanted) return true;
            return false;
        }
    }

    /// <summary>
    /// Bilan d'un acte, lu dans le PDA une fois sa dernière quête terminée : découvertes, puis choix faits.
    /// <see cref="Freeze"/> retient les phrases à la fin de l'acte : la suite du jeu ne les change plus. Elles sont gardées
    /// en <see cref="DialogueFlags"/>, donc par le point de contrôle et la sauvegarde.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Quests/Act Recap", fileName = "ActRecap")]
    public sealed class ActRecap : ScriptableObject
    {
        [Tooltip("Identifiant unique parmi les bilans, stable (sauvegardes).")]
        public string id;
        [Tooltip("Titre affiché au joueur.")]
        public string title;
        [Tooltip("Quête dont la fin termine l'acte.")]
        public QuestData finalQuest;
        public ActRecapEntry[] discoveries = Array.Empty<ActRecapEntry>();
        public ActRecapEntry[] choices = Array.Empty<ActRecapEntry>();

        public bool IsAvailable => finalQuest != null && QuestManager.GetStatus(finalQuest) == QuestStatus.Completed;

        string FrozenFlag => "recap_" + id;

        /// <summary>Retient les phrases vraies à cet instant ; sans effet si l'acte n'est pas fini ou si c'est déjà fait.</summary>
        public void Freeze()
        {
            if (!IsAvailable || DialogueFlags.IsSet(FrozenFlag)) return;
            // Tout est évalué avant de poser le premier drapeau.
            var kept = new List<ActRecapEntry>();
            kept.AddRange(Array.FindAll(discoveries, entry => entry.IsMet()));
            kept.AddRange(Array.FindAll(choices, entry => entry.IsMet()));
            foreach (ActRecapEntry entry in kept) DialogueFlags.Set(EntryFlag(entry));
            DialogueFlags.Set(FrozenFlag);
        }

        /// <summary>Ajoute à <paramref name="text"/> chaque phrase retenue de <paramref name="entries"/>, une par paragraphe.</summary>
        public void AppendTo(StringBuilder text, ActRecapEntry[] entries)
        {
            // Acte fini dans une sauvegarde antérieure au bilan : rien n'a été retenu, l'état actuel en tient lieu.
            bool frozen = DialogueFlags.IsSet(FrozenFlag);
            foreach (ActRecapEntry entry in entries)
                if (frozen ? DialogueFlags.IsSet(EntryFlag(entry)) : entry.IsMet()) text.Append("- ").Append(entry.text).Append('\n');
        }

        string EntryFlag(ActRecapEntry entry) => FrozenFlag + "_" + entry.id;

        /// <summary>Défauts du bilan, un message chacun : id ou quête absents, phrase vide, id de phrase vide ou en double.</summary>
        public List<string> FindProblems()
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(id)) problems.Add($"{name} : bilan sans id");
            if (finalQuest == null) problems.Add($"{name} : bilan sans quête finale");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ActRecapEntry[] entries in new[] { discoveries, choices })
                foreach (ActRecapEntry entry in entries)
                {
                    if (string.IsNullOrWhiteSpace(entry.id)) problems.Add($"{name} : phrase sans id");
                    else if (!ids.Add(entry.id)) problems.Add($"{name} : id en double '{entry.id}'");
                    if (string.IsNullOrWhiteSpace(entry.text)) problems.Add($"{name} : phrase '{entry.id}' vide");
                }
            return problems;
        }
    }
}
