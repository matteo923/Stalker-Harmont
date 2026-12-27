using System;
using System.Collections.Generic;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Harmont.Editor
{
    /// <summary>
    /// Création de quêtes, de dialogues et de notes par les scripts de construction. <see cref="SaveQuest"/>,
    /// <see cref="SaveDialogue"/> et <see cref="SaveNote"/> créent l'asset ou le mettent à jour (GUID conservé) ; relancés sans changement,
    /// ils n'écrivent rien. Le script fait foi : une retouche faite dans l'Inspector est remplacée.
    /// Des données invalides sont refusées avec une erreur, l'asset existant restant intact.
    /// Créer la quête avant les dialogues qui la citent.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class QuestBuilderUtil
    {
        public const string QuestFolder = "Assets/_Project/ScriptableObjects/Quests";
        public const string DialogueFolder = "Assets/_Project/ScriptableObjects/Dialogues";

        /// <summary>Crée ou met à jour la quête à <paramref name="path"/> ; null si elle est invalide.</summary>
        public static QuestData SaveQuest(string path, Action<QuestData> fill) => Save(path, fill, quest => quest.FindProblems());

        /// <summary>Crée ou met à jour le dialogue à <paramref name="path"/> ; null s'il est vide ou invalide.</summary>
        public static DialogueData SaveDialogue(string path, Action<DialogueData> fill) => Save(path, fill, dialogue =>
        {
            List<string> problems = dialogue.FindBrokenLinks();
            if (dialogue.FirstLine == null) problems.Add($"{dialogue.name} : aucune réplique");
            return problems;
        });

        /// <summary>Crée ou met à jour le bilan d'acte à <paramref name="path"/> ; null s'il est invalide.</summary>
        public static ActRecap SaveRecap(string path, Action<ActRecap> fill) => Save(path, fill, recap => recap.FindProblems());

        /// <summary>Crée ou met à jour la note à <paramref name="path"/>, avec son enregistrement s'il est donné ; null si le titre ou le texte est vide.</summary>
        public static NoteData SaveNote(string path, string title, string text, AudioLog recording = null) => Save<NoteData>(path, note =>
        {
            var so = new SerializedObject(note);
            so.FindProperty("title").stringValue = title;
            so.FindProperty("text").stringValue = text;
            so.FindProperty("recording").objectReferenceValue = recording;
            so.ApplyModifiedPropertiesWithoutUndo();
        }, note =>
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(note.Title) || string.IsNullOrWhiteSpace(note.Text))
                problems.Add($"{note.name} : titre ou texte vide");
            return problems;
        });

        /// <summary>Crée ou met à jour l'enregistrement, sans fichier audio, à <paramref name="path"/> ; null s'il n'a pas de réplique ou une réplique vide.</summary>
        public static AudioLog SaveRecording(string path, string speakerName, params AudioLogLine[] lines) => Save<AudioLog>(path, log =>
        {
            log.speakerName = speakerName;
            log.lines = lines;
        }, log =>
        {
            var problems = new List<string>();
            if (log.lines.Length == 0 || Array.Exists(log.lines, line => string.IsNullOrWhiteSpace(line.text)))
                problems.Add($"{log.name} : aucune réplique, ou réplique vide");
            return problems;
        });

        /// <summary>Réplique d'un enregistrement, affichée <paramref name="duration"/> s.</summary>
        public static AudioLogLine Spoken(string text, float duration) => new AudioLogLine { text = text, duration = duration };

        static T Save<T>(string path, Action<T> fill, Func<T, List<string>> findProblems) where T : ScriptableObject
        {
            // Rempli à part : l'asset n'est touché que si le résultat est valide et différent.
            var data = ScriptableObject.CreateInstance<T>();
            data.name = System.IO.Path.GetFileNameWithoutExtension(path);
            fill(data);
            List<string> problems = findProblems(data);
            if (problems.Count > 0)
            {
                Debug.LogError($"[Harmont] {path} refusé : {string.Join(" ; ", problems)}");
                Object.DestroyImmediate(data);
                return null;
            }

            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                TestRoomBuilder.EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
                AssetDatabase.CreateAsset(data, path);
                return data;
            }
            if (EditorJsonUtility.ToJson(asset) != EditorJsonUtility.ToJson(data))
            {
                EditorUtility.CopySerialized(data, asset);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            Object.DestroyImmediate(data);
            return asset;
        }

        // Étapes et choix finaux.

        public static QuestStep Talk(string id, string objective, string targetId) => Step(id, objective, QuestStepType.Talk, targetId);

        public static QuestStep Reach(string id, string objective, string targetId) => Step(id, objective, QuestStepType.Reach, targetId);

        public static QuestStep Interact(string id, string objective, string targetId) => Step(id, objective, QuestStepType.Interact, targetId);

        public static QuestStep Collect(string id, string objective, ItemData item, int amount = 1) =>
            new QuestStep { id = id, objective = objective, type = QuestStepType.Collect, item = item, amount = amount };

        static QuestStep Step(string id, string objective, QuestStepType type, string targetId) =>
            new QuestStep { id = id, objective = objective, type = type, targetId = targetId };

        public static QuestEnding Ending(string id, string text, float moralDelta, string moralReason, params QuestItemReward[] items) =>
            new QuestEnding { id = id, text = text, moralDelta = moralDelta, moralReason = moralReason, items = items };

        /// <summary>Choix final payé <paramref name="money"/>, sans effet sur la morale.</summary>
        public static QuestEnding PaidEnding(string id, string text, int money) =>
            new QuestEnding { id = id, text = text, money = money };

        public static QuestItemReward Reward(ItemData item, int amount = 1) => new QuestItemReward { item = item, amount = amount };

        // Répliques, choix, conditions et effets.

        public static DialogueLine Line(string id, string text, params DialogueChoice[] choices) =>
            new DialogueLine { id = id, text = text, choices = choices };

        /// <summary>Choix menant à <paramref name="nextLineId"/> ; null ou vide : fin du dialogue.</summary>
        public static DialogueChoice Choice(string text, string nextLineId, params DialogueEffect[] effects) =>
            new DialogueChoice { text = text, nextLineId = nextLineId, effects = effects };

        /// <summary>Le même choix, masqué tant que toutes les conditions ne sont pas remplies.</summary>
        public static DialogueChoice When(this DialogueChoice choice, params DialogueCondition[] conditions)
        {
            choice.conditions = conditions;
            return choice;
        }

        /// <summary>Drapeau posé, ou pas encore posé si <paramref name="isSet"/> est faux.</summary>
        public static DialogueCondition FlagIs(string flag, bool isSet) =>
            new DialogueCondition { type = DialogueConditionType.Flag, flag = flag, negate = !isSet };

        public static DialogueCondition HasItem(ItemData item, int amount = 1) =>
            new DialogueCondition { type = DialogueConditionType.HasItem, item = item, amount = amount };

        public static DialogueCondition QuestIs(QuestData quest, DialogueQuestState state) =>
            new DialogueCondition { type = DialogueConditionType.QuestState, quest = quest, questState = state };

        public static DialogueEffect StartQuest(QuestData quest) =>
            new DialogueEffect { type = DialogueEffectType.StartQuest, quest = quest };

        public static DialogueEffect ResolveQuest(QuestData quest, string endingId) =>
            new DialogueEffect { type = DialogueEffectType.ResolveQuest, quest = quest, questEndingId = endingId };

        public static DialogueEffect Moral(float delta, string reason) =>
            new DialogueEffect { type = DialogueEffectType.Moral, moralDelta = delta, moralReason = reason };

        public static DialogueEffect SetFlag(string flag) => new DialogueEffect { type = DialogueEffectType.SetFlag, flag = flag };

        public static DialogueEffect GiveMoney(int money) => new DialogueEffect { type = DialogueEffectType.GiveMoney, money = money };

        /// <summary>Ouvre la boutique (ShopManager) du PNJ ; le choix doit finir le dialogue.</summary>
        public static DialogueEffect OpenShop() => new DialogueEffect { type = DialogueEffectType.OpenShop };

        public static DialogueEffect RemoveItem(ItemData item, int amount = 1) =>
            new DialogueEffect { type = DialogueEffectType.RemoveItem, item = item, amount = amount };

        /// <summary>Dialogue qu'un PNJ ouvre quand toutes les conditions sont remplies (<see cref="DialogueNPC.Setup"/>).</summary>
        public static DialogueOption Option(DialogueData dialogue, int priority, params DialogueCondition[] conditions) =>
            new DialogueOption { dialogue = dialogue, priority = priority, conditions = conditions };
    }
}
