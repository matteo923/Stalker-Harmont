using System;
using System.Collections.Generic;
using UnityEngine;

namespace Harmont.Dialogue
{
    /// <summary>Réponse proposée au joueur et réplique à laquelle elle mène.</summary>
    [Serializable]
    public sealed class DialogueChoice
    {
        [Tooltip("Texte affiché au joueur, en français.")]
        public string text;
        [Tooltip("Id de la réplique suivante ; vide : fin du dialogue.")]
        public string nextLineId;

        public bool EndsDialogue => string.IsNullOrEmpty(nextLineId);
    }

    /// <summary>Réplique de l'interlocuteur et choix offerts au joueur.</summary>
    [Serializable]
    public sealed class DialogueLine
    {
        [Tooltip("Id unique dans ce dialogue, visé par les choix.")]
        public string id;
        [TextArea(2, 6), Tooltip("Texte de l'interlocuteur, en français.")]
        public string text;
        [Tooltip("Aucun choix : la réplique termine le dialogue.")]
        public DialogueChoice[] choices = Array.Empty<DialogueChoice>();
    }

    /// <summary>Dialogue avec un PNJ : interlocuteur, répliques et choix ; il commence à la première réplique.</summary>
    [CreateAssetMenu(menuName = "Harmont/Dialogue/Dialogue Data", fileName = "Dialogue")]
    public sealed class DialogueData : ScriptableObject
    {
        [Tooltip("Nom affiché de l'interlocuteur.")]
        public string speakerName;
        [Tooltip("La première réplique ouvre le dialogue.")]
        public DialogueLine[] lines = Array.Empty<DialogueLine>();

        /// <summary>Réplique d'ouverture, ou null si le dialogue est vide.</summary>
        public DialogueLine FirstLine => lines.Length > 0 ? lines[0] : null;

        /// <summary>Réplique portant cet id (la première en cas de doublon), ou null.</summary>
        public DialogueLine GetLine(string id) =>
            string.IsNullOrEmpty(id) ? null : Array.Find(lines, line => line.id == id);

        /// <summary>Liens défectueux, un message chacun : choix vers une réplique absente, id de réplique vide ou en double.</summary>
        public List<string> FindBrokenLinks()
        {
            var problems = new List<string>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrEmpty(lines[i].id)) problems.Add($"{name} : réplique {i} sans id");
                else if (!ids.Add(lines[i].id)) problems.Add($"{name} : id en double '{lines[i].id}' (réplique {i})");
            }

            foreach (var line in lines)
                foreach (var choice in line.choices)
                    if (!choice.EndsDialogue && !ids.Contains(choice.nextLineId))
                        problems.Add($"{name} : réplique '{line.id}', choix « {choice.text} » vers '{choice.nextLineId}', introuvable");
            return problems;
        }
    }
}
