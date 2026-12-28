using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête secondaire Q13, « La Cachette du Pendu » : une clé rouillée sur un pendu ouvre sa cachette, où une enveloppe attend son
    /// fils Ilya : une lettre et de l'argent. Tout lui remettre, ne donner que la lettre, ou tout garder.
    /// Lettre créée par Build Items (<see cref="SaveLetter"/>). Tools/Harmont/Build Hanged Stash crée ou met à jour la quête et les
    /// dialogues (le script fait foi), après Build Items. Relancer ensuite Build Player (catalogue de sauvegarde).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class HangedStashBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Hanged Stash";
        public const string QuestPath = QuestBuilderUtil.QuestFolder + "/Q13_HangedStash.asset";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string KeyPath = ItemsFolder + "/Item_RustyKey.asset";
        const string EnvelopePath = ItemsFolder + "/Item_IlyaEnvelope.asset";
        const string LetterPath = ItemsFolder + "/Notes/Note_IlyaLetter.asset";

        /// <summary>Cible de l'étape « ilya », à donner au QuestTrigger de la scène.</summary>
        public const string IlyaPlaceTarget = "ilya_bar";

        /// <summary>Posé en ouvrant la cachette avec la clé.</summary>
        public const string LockerOpenFlag = "q13_casier_ouvert";

        public const string GiveAllEnding = "tout_remettre";
        public const string LetterOnlyEnding = "lettre_seule";
        public const string KeepAllEnding = "tout_garder";
        /// <summary>Argent de l'enveloppe, versé au joueur par les deux fins où il le garde.</summary>
        public const int Money = 150;
        const float GiveAllMoral = 10f;
        const float LetterOnlyMoral = -5f;
        const float KeepAllMoral = -10f;

        /// <summary>Issue de Q13 : Ilya a tout reçu, n'a eu que la lettre, ou croit que son père n'a rien laissé.</summary>
        public const string GiveAllFlag = "q13_tout_remis";
        public const string LetterOnlyFlag = "q13_lettre_seule";
        public const string KeepAllFlag = "q13_tout_garde";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            QuestData quest = Save();
            if (quest == null || SaveIlya(quest) == null) return; // erreur déjà signalée
            Debug.Log($"[Harmont] Build Hanged Stash : {QuestPath}, dialogues d'Ilya à jour.");
        }

        /// <summary>Clé rouillée ; null, erreur signalée, si Build Items ne l'a pas créée.</summary>
        public static ItemData LoadKey() => LoadItem(KeyPath);

        /// <summary>Enveloppe d'Ilya, lettre et argent ; null, erreur signalée, si Build Items ne l'a pas créée.</summary>
        public static ItemData LoadEnvelope() => LoadItem(EnvelopePath);

        static ItemData LoadItem(string path)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null) Debug.LogError($"[Harmont] {path} introuvable (Tools/Harmont/Build Items).");
            return item;
        }

        /// <summary>Lettre du pendu à son fils, contenue dans l'enveloppe : elle se lit dans le PDA dès le ramassage.</summary>
        public static NoteData[] SaveLetter() => new[]
        {
            QuestBuilderUtil.SaveNote(LetterPath, "Lettre à Ilya",
                "Ilya,\n\n"
                + "Si tu lis ceci, quelqu'un a trouvé la clé sur moi, et il a été honnête.\n\n"
                + "Le Syndicat veut l'argent. Je leur ai dit que j'avais tout bu. Ils ne me croient pas. Ils vont revenir.\n\n"
                + $"Il y a {Money} dans l'enveloppe. Je les ai gagnés sans voler personne. Ne paie pas mes dettes avec. "
                + "Achète de bonnes chaussures et va loin d'ici.\n\n"
                + "Je ne rentrais pas parce que j'avais honte. Ce n'était jamais à cause de toi.\n\n"
                + "Papa"),
        };

        /// <summary>Crée ou met à jour la quête ; null si elle est invalide ou si un objet manque.</summary>
        public static QuestData Save()
        {
            ItemData key = LoadKey(), envelope = LoadEnvelope();
            if (key == null || envelope == null) return null;
            return QuestBuilderUtil.SaveQuest(QuestPath, quest =>
            {
                quest.id = "q13_hanged_stash";
                quest.title = "La Cachette du Pendu";
                quest.act = 1;
                quest.summary = "Le Syndicat a pendu un homme sans trouver ce qu'il cachait. Il avait encore une clé sur lui, et un fils, Ilya.";
                quest.steps = new[]
                {
                    // En premier : ramasser la clé démarre la quête (QuestTrigger.startsQuest).
                    QuestBuilderUtil.Collect("cle", "Prendre la clé rouillée du pendu.", key),
                    QuestBuilderUtil.Collect("enveloppe", "Trouver la cachette que la clé ouvre.", envelope),
                    // Un lieu et non un dialogue : arrivé près d'Ilya, le joueur ouvre aussitôt le dialogue du choix.
                    QuestBuilderUtil.Reach("ilya", "Lire la lettre (PDA, onglet Notes), puis trouver Ilya. Il traîne au bar.", IlyaPlaceTarget),
                };
                QuestEnding letterOnly = QuestBuilderUtil.Ending(LetterOnlyEnding, $"Donner la lettre à Ilya et garder l'argent, {Money}.",
                    LetterOnlyMoral, "Hanged stash: gave the letter, kept the money");
                letterOnly.money = Money;
                QuestEnding keepAll = QuestBuilderUtil.Ending(KeepAllEnding, $"Tout garder : la lettre et l'argent, {Money}.",
                    KeepAllMoral, "Hanged stash: robbed a dead man's son");
                keepAll.money = Money;
                quest.endings = new[]
                {
                    QuestBuilderUtil.Ending(GiveAllEnding, "Tout remettre à Ilya : la lettre et l'argent.", GiveAllMoral,
                        "Hanged stash: gave a son his inheritance"),
                    letterOnly,
                    keepAll,
                };
            });
        }

        /// <summary>
        /// Dialogues d'Ilya, à donner à son <see cref="DialogueNPC"/> : le choix final, puis un dialogue par issue ; avant l'étape
        /// « ilya », il n'a rien à dire. Null si l'un est invalide ou si un objet manque.
        /// </summary>
        public static DialogueOption[] SaveIlya(QuestData quest)
        {
            ItemData key = LoadKey(), envelope = LoadEnvelope();
            if (key == null || envelope == null) return null;

            DialogueData visit = SaveDialogue("Dial_Ilya",
                QuestBuilderUtil.Line("accueil", "Si tu cherches mon père, il n'est pas là. Il n'est jamais là.",
                    QuestBuilderUtil.Choice("Il est mort. Je l'ai trouvé.", "mort"),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")),
                QuestBuilderUtil.Line("mort", "Mort. Bon. Et il a laissé quelque chose ? Des dettes, sûrement.",
                    QuestBuilderUtil.Choice($"Une lettre et {Money}. Tout est à toi.", "tout", Resolve(GiveAllEnding, GiveAllFlag)),
                    QuestBuilderUtil.Choice("Une lettre. Rien d'autre.", "lettre", Resolve(LetterOnlyEnding, LetterOnlyFlag)),
                    QuestBuilderUtil.Choice("Rien du tout.", "rien", Resolve(KeepAllEnding, KeepAllFlag)),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")),
                QuestBuilderUtil.Line("tout", "C'est son écriture. Il avait honte... Moi, je croyais qu'il m'avait oublié. Tu pouvais tout garder. Merci."),
                QuestBuilderUtil.Line("lettre", $"C'est son écriture. Il parle de {Money}, dans l'enveloppe. Elle est vide. Quelqu'un a dû passer avant toi, hein ?"),
                QuestBuilderUtil.Line("rien", "Rien. Même pas un mot. Au moins, il n'a jamais changé."),
                QuestBuilderUtil.Line("depart", "C'est ce qu'il disait aussi."));

            DialogueData given = SaveDialogue("Dial_Ilya_Given",
                QuestBuilderUtil.Line("accueil", "J'ai acheté les chaussures. Demain, je pars. La lettre vient avec moi."));
            DialogueData letterOnlyAfter = SaveDialogue("Dial_Ilya_Letter",
                QuestBuilderUtil.Line("accueil", $"J'ai la lettre. C'est déjà ça. Si tu croises celui qui a les {Money}, dis-lui que mes chaussures prennent l'eau."));
            DialogueData robbed = SaveDialogue("Dial_Ilya_Robbed",
                QuestBuilderUtil.Line("accueil", "Encore toi ? Il ne m'a rien laissé, tu l'as dit. Alors il n'y a rien à ajouter."));

            if (visit == null || given == null || letterOnlyAfter == null || robbed == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(visit, 0, QuestBuilderUtil.QuestIs(quest, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(given, 0, QuestBuilderUtil.FlagIs(GiveAllFlag, true)),
                QuestBuilderUtil.Option(letterOnlyAfter, 0, QuestBuilderUtil.FlagIs(LetterOnlyFlag, true)),
                QuestBuilderUtil.Option(robbed, 0, QuestBuilderUtil.FlagIs(KeepAllFlag, true)),
            };

            // L'enveloppe et la clé partent dans tous les cas : objets de quête, le joueur ne pourrait plus s'en défaire.
            // La cachette ne doit donc pas consommer la clé. La lettre reste lisible dans le PDA.
            DialogueEffect[] Resolve(string ending, string flag) => new[]
            {
                QuestBuilderUtil.RemoveItem(envelope),
                QuestBuilderUtil.RemoveItem(key),
                QuestBuilderUtil.SetFlag(flag),
                QuestBuilderUtil.ResolveQuest(quest, ending),
            };
        }

        static DialogueData SaveDialogue(string file, params DialogueLine[] lines) =>
            QuestBuilderUtil.SaveDialogue($"{QuestBuilderUtil.DialogueFolder}/{file}.asset", dialogue =>
            {
                dialogue.speakerName = "Ilya";
                dialogue.lines = lines;
            });
    }
}
