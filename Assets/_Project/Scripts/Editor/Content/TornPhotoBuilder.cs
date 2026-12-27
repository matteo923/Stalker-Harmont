using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête secondaire Q09, « La Photo Déchirée » : réunir les deux moitiés d'une photo trouvée près d'un mort, la montrer au
    /// Barman, qui reconnaît Anya, puis dire à Anya que l'homme est mort, ou lui laisser croire qu'il vit et prendre son argent.
    /// Tools/Harmont/Build Torn Photo crée ou met à jour la quête et les dialogues (le script fait foi), après Build Items ;
    /// Build Hub donne sa scène au Barman, Build Sector 1 pose les moitiés et Build Harmont Street Anya. Relancer ensuite Build Player (catalogue de sauvegarde).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class TornPhotoBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Torn Photo";
        public const string QuestPath = QuestBuilderUtil.QuestFolder + "/Q09_TornPhoto.asset";
        const string PhotoPath = "Assets/_Project/ScriptableObjects/Items/Item_TornPhoto.asset";

        /// <summary>Moitiés de la photo : un seul objet, en deux exemplaires.</summary>
        public const int Halves = 2;

        // Cibles des étapes, à donner aux QuestTrigger des scènes.
        public const string BarmanTarget = "barman";
        public const string AnyaPlaceTarget = "porte_anya";

        public const string TruthEnding = "dire_verite";
        public const string LieEnding = "laisser_croire";
        public const int Price = 100;
        const float TruthMoral = 5f;
        const float LieMoral = -10f;

        /// <summary>Posé quand le Barman a reconnu Anya : il revient à son dialogue habituel.</summary>
        public const string RecognizedFlag = "q09_anya_reconnue";
        /// <summary>Issue de Q09 : Anya sait que Micha est mort, ou le croit vivant.</summary>
        public const string TruthFlag = "q09_verite_dite";
        public const string LieFlag = "q09_mensonge";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            QuestData quest = Save();
            if (quest == null || SaveBarman(quest) == null || SaveAnya(quest) == null) return; // erreur déjà signalée
            Debug.Log($"[Harmont] Build Torn Photo : {QuestPath}, dialogues du Barman et d'Anya à jour.");
        }

        /// <summary>Moitié de photo ; null, erreur signalée, si Build Items ne l'a pas créée.</summary>
        public static ItemData LoadPhoto()
        {
            var photo = AssetDatabase.LoadAssetAtPath<ItemData>(PhotoPath);
            if (photo == null) Debug.LogError($"[Harmont] {PhotoPath} introuvable (Tools/Harmont/Build Items).");
            return photo;
        }

        /// <summary>Crée ou met à jour la quête ; null si elle est invalide ou si la photo manque.</summary>
        public static QuestData Save()
        {
            ItemData photo = LoadPhoto();
            if (photo == null) return null;
            return QuestBuilderUtil.SaveQuest(QuestPath, quest =>
            {
                quest.id = "q09_torn_photo";
                quest.title = "La Photo Déchirée";
                quest.act = 1;
                quest.summary = "Un homme est mort dans la Zone, une photo déchirée près de lui. Lui d'un côté, une femme de l'autre. "
                    + "Elle l'attend peut-être encore.";
                quest.steps = new[]
                {
                    // En premier : ramasser une moitié démarre la quête (QuestTrigger.startsQuest).
                    QuestBuilderUtil.Collect("moitie", "Ramasser une moitié de photo, près d'un corps.", photo),
                    QuestBuilderUtil.Collect("photo", "Retrouver l'autre moitié de la photo.", photo, Halves),
                    QuestBuilderUtil.Talk("barman", "Montrer la photo au Barman. Il connaît tout le monde.", BarmanTarget),
                    // Un lieu et non un dialogue : arrivé à la porte, le joueur ouvre aussitôt le dialogue du choix.
                    QuestBuilderUtil.Reach("anya", "Trouver Anya, la femme de la photo. Elle habite la rue du bar.", AnyaPlaceTarget),
                };
                QuestEnding lie = QuestBuilderUtil.Ending(LieEnding, $"Lui laisser croire qu'il vit et prendre son argent, {Price}.", LieMoral,
                    "Torn photo: sold false hope to a widow");
                lie.money = Price;
                quest.endings = new[]
                {
                    QuestBuilderUtil.Ending(TruthEnding, "Dire à Anya que l'homme est mort.", TruthMoral,
                        "Torn photo: told a widow the truth"),
                    lie,
                };
            });
        }

        /// <summary>
        /// Dialogues du Barman, à donner à son <see cref="DialogueNPC"/> : l'habituel, et la photo quand le joueur tient les deux
        /// moitiés. Null si l'un est invalide ou si la photo manque.
        /// </summary>
        public static DialogueOption[] SaveBarman(QuestData quest)
        {
            ItemData photo = LoadPhoto();
            DialogueData usual = BarDialoguesBuilder.SaveBarman();
            if (photo == null || usual == null) return null;

            // Le drapeau est posé par le choix qui ferme le dialogue : l'interrompre avant laisse la photo à montrer.
            DialogueData recognition = SaveDialogue("Dial_Barman_Photo", usual.speakerName,
                QuestBuilderUtil.Line("accueil", "Porte fermée, arme rangée. C'est quoi, ce papier que tu tiens ?",
                    QuestBuilderUtil.Choice("Une photo. Tu les connais ?", "photo")),
                QuestBuilderUtil.Line("photo", "Rapproche les morceaux. Elle, oui. C'est Anya. Elle habite la rue.",
                    QuestBuilderUtil.Choice("Et lui ?", "micha"),
                    GoToAnya()),
                QuestBuilderUtil.Line("micha", "Micha, son homme. Parti pour une semaine, il y a longtemps. Elle demande encore s'il est passé. Tu l'as vu ?",
                    QuestBuilderUtil.Choice("Il est mort.", "mort"),
                    GoToAnya()),
                QuestBuilderUtil.Line("mort", "Alors c'est à toi de le lui dire. Moi, je ne sais que servir à boire.",
                    GoToAnya()));
            if (recognition == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(usual, 0), // sans condition : toujours quelque chose à dire
                QuestBuilderUtil.Option(recognition, 1,
                    QuestBuilderUtil.QuestIs(quest, DialogueQuestState.InProgress),
                    QuestBuilderUtil.HasItem(photo, Halves),
                    QuestBuilderUtil.FlagIs(RecognizedFlag, false)),
            };

            static DialogueChoice GoToAnya() => QuestBuilderUtil.Choice("J'irai la voir.", null, QuestBuilderUtil.SetFlag(RecognizedFlag));
        }

        /// <summary>
        /// Dialogues d'Anya, à donner à son <see cref="DialogueNPC"/> : le choix final, puis un dialogue par issue ; avant l'étape
        /// « anya », elle n'a rien à dire. Null si l'un est invalide ou si la photo manque.
        /// </summary>
        public static DialogueOption[] SaveAnya(QuestData quest)
        {
            ItemData photo = LoadPhoto();
            if (photo == null) return null;

            DialogueData visit = SaveDialogue("Dial_Anya", "Anya",
                QuestBuilderUtil.Line("accueil", "Qui est là ? Si c'est pour vendre, je n'ai besoin de rien.",
                    QuestBuilderUtil.Choice("J'ai une photo de toi.", "photo"),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")),
                QuestBuilderUtil.Line("photo", "Montre. C'est Micha et moi, devant l'immeuble. Il l'avait emportée entière. Où est-il ?",
                    QuestBuilderUtil.Choice("Il est mort, Anya.", "verite", Resolve(TruthEnding, TruthFlag)),
                    QuestBuilderUtil.Choice("Il est vivant.", "espoir"),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")),
                QuestBuilderUtil.Line("espoir", $"Vivant. Je le savais. Il lui faut de quoi rentrer. J'ai {Price} de côté. Tu peux les lui porter ?",
                    QuestBuilderUtil.Choice($"Donne les {Price}. Il les aura.", "mensonge", Resolve(LieEnding, LieFlag)),
                    QuestBuilderUtil.Choice("Garde-les. Il est mort.", "verite", Resolve(TruthEnding, TruthFlag))),
                QuestBuilderUtil.Line("verite", "Je mettais encore deux assiettes. Ce soir, j'en mettrai une. Laisse-moi la photo. Et merci de l'avoir dit."),
                QuestBuilderUtil.Line("mensonge", "Dis-lui que la porte n'est pas fermée à clé. La photo, je la garde. On la recollera ensemble."),
                QuestBuilderUtil.Line("depart", "Tout le monde repasse. Personne ne reste."));

            DialogueData told = SaveDialogue("Dial_Anya_Told", "Anya",
                QuestBuilderUtil.Line("accueil", "J'ai recollé la photo. On voit la déchirure, mais elle tient. Moi aussi."));
            DialogueData fooled = SaveDialogue("Dial_Anya_Fooled", "Anya",
                QuestBuilderUtil.Line("accueil", "Tu l'as revu ? Pas encore ? Ce n'est rien. J'ai mis deux assiettes, au cas où."));

            if (visit == null || told == null || fooled == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(visit, 0, QuestBuilderUtil.QuestIs(quest, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(told, 0, QuestBuilderUtil.FlagIs(TruthFlag, true)),
                QuestBuilderUtil.Option(fooled, 0, QuestBuilderUtil.FlagIs(LieFlag, true)),
            };

            DialogueEffect[] Resolve(string ending, string flag) => new[]
            {
                QuestBuilderUtil.RemoveItem(photo, Halves),
                QuestBuilderUtil.SetFlag(flag),
                QuestBuilderUtil.ResolveQuest(quest, ending),
            };
        }

        static DialogueData SaveDialogue(string file, string speakerName, params DialogueLine[] lines) =>
            QuestBuilderUtil.SaveDialogue($"{QuestBuilderUtil.DialogueFolder}/{file}.asset", dialogue =>
            {
                dialogue.speakerName = speakerName;
                dialogue.lines = lines;
            });
    }
}
