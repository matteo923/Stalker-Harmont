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
        [Tooltip("Toutes doivent être remplies, sinon le choix est masqué.")]
        public DialogueCondition[] conditions = Array.Empty<DialogueCondition>();
        [Tooltip("Appliqués quand le joueur prend le choix. Le choix est masqué s'il lui manque un objet à retirer, ou si une quête à démarrer ou à résoudre n'est pas dans l'état voulu.")]
        public DialogueEffect[] effects = Array.Empty<DialogueEffect>();
        [Tooltip("Faux : effets appliqués une seule fois dans la partie, même si le choix est repris. Vrai : à chaque fois (troc).")]
        public bool repeatEffects;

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

        /// <summary>
        /// Défauts, un message chacun : choix vers une réplique absente, id de réplique vide ou en double,
        /// condition ou effet incomplet (objet, drapeau, quête), plusieurs quêtes résolues par un même choix,
        /// boutique ouverte par un choix qui ne finit pas le dialogue.
        /// </summary>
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
                {
                    string where = $"{name} : réplique '{line.id}', choix « {choice.text} »";
                    if (!choice.EndsDialogue && !ids.Contains(choice.nextLineId))
                        problems.Add($"{where} vers '{choice.nextLineId}', introuvable");
                    foreach (var condition in choice.conditions)
                        if (condition.FindProblem() is string problem) problems.Add($"{where} : {problem}");
                    foreach (var effect in choice.effects)
                        if (effect.FindProblem() is string problem) problems.Add($"{where} : {problem}");
                    if (DialogueEffect.HasSeveralResolutions(choice.effects)) problems.Add($"{where} : plusieurs quêtes résolues");
                    if (DialogueEffect.OpensShop(choice.effects) && !choice.EndsDialogue)
                        problems.Add($"{where} : ouvrir la boutique doit finir le dialogue");
                }
            return problems;
        }
    }
}
