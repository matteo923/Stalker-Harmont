using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête secondaire Q04, « L'Homme dans la Boue » : Youri est coincé au bord d'une gelée de sorcière. Le tirer de là avec
    /// une corde, et il indique sa cache ; ou prendre son sac et partir. La corde n'est pas une étape : l'abandonner reste
    /// possible sans l'avoir trouvée.
    /// Tools/Harmont/Build Man In Slime crée ou met à jour la quête et les dialogues (le script fait foi), après Build Items.
    /// Relancer ensuite Build Player (catalogue de sauvegarde).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class ManInSlimeBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Man In Slime";
        public const string QuestPath = QuestBuilderUtil.QuestFolder + "/Q04_ManInSlime.asset";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";

        /// <summary>Cible de l'étape, à donner au QuestTrigger (Talk) posé sur Youri.</summary>
        public const string YouriTarget = "youri";

        public const string HelpEnding = "aider";
        public const string RobEnding = "prendre_sac";
        const float HelpMoral = 15f;
        const float RobMoral = -15f;

        // Contenu du sac : un artefact né dans la gelée, et des munitions.
        const int PistolAmmo = 24;
        const int RifleAmmo = 20;

        /// <summary>Issue de Q04 : Youri tiré de la gelée (il a indiqué sa cache), ou abandonné sans son sac.</summary>
        public const string YouriSavedFlag = "q04_youri_sauve";
        public const string YouriRobbedFlag = "q04_youri_abandonne";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            QuestData quest = Save();
            if (quest == null || SaveYouri(quest) == null) return; // erreur déjà signalée
            Debug.Log($"[Harmont] Build Man In Slime : {QuestPath} et dialogues de Youri à jour.");
        }

        /// <summary>Corde ; null, erreur signalée, si Build Items ne l'a pas créée.</summary>
        public static ItemData LoadRope() => LoadItem("Item_Rope");

        static ItemData LoadItem(string file)
        {
            string path = $"{ItemsFolder}/{file}.asset";
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null) Debug.LogError($"[Harmont] {path} introuvable (Tools/Harmont/Build Items).");
            return item;
        }

        /// <summary>Crée ou met à jour la quête ; null si elle est invalide ou si un objet du sac manque.</summary>
        public static QuestData Save()
        {
            ItemData artifact = LoadItem("Artifact_Braise");
            ItemData pistolAmmo = LoadItem("Item_PistolAmmo");
            ItemData rifleAmmo = LoadItem("Item_RifleAmmo");
            if (artifact == null || pistolAmmo == null || rifleAmmo == null) return null;
            return QuestBuilderUtil.SaveQuest(QuestPath, quest =>
            {
                quest.id = "q04_man_in_slime";
                quest.title = "L'Homme dans la Boue";
                quest.act = 1;
                quest.summary = "Youri s'est pris les jambes au bord d'une gelée de sorcière. Une corde suffirait à le tirer de là. "
                    + "Son sac, lui, est tombé au sec.";
                quest.steps = new[]
                {
                    QuestBuilderUtil.Talk("appel", "Répondre à l'homme qui appelle, au bord d'une gelée.", YouriTarget),
                };
                quest.endings = new[]
                {
                    QuestBuilderUtil.Ending(HelpEnding, "Tirer Youri de là avec une corde.", HelpMoral,
                        "Man in the slime: pulled him out"),
                    QuestBuilderUtil.Ending(RobEnding, "Prendre son sac et partir.", RobMoral,
                        "Man in the slime: robbed him and left him to die",
                        QuestBuilderUtil.Reward(artifact),
                        QuestBuilderUtil.Reward(pistolAmmo, PistolAmmo),
                        QuestBuilderUtil.Reward(rifleAmmo, RifleAmmo)),
                };
            });
        }

        /// <summary>
        /// Dialogues de Youri, un par état de la quête, à donner à son <see cref="DialogueNPC"/> ; null si l'un est invalide
        /// ou si la corde manque. La cache est sous la voiture retournée, à l'est de la cour de la décharge.
        /// </summary>
        public static DialogueOption[] SaveYouri(QuestData slime)
        {
            ItemData rope = LoadRope();
            if (rope == null) return null;

            // La quête démarre par un choix qui ferme le dialogue : l'étape est franchie aussitôt, sans état intermédiaire.
            DialogueData call = SaveDialogue("Dial_Youri",
                QuestBuilderUtil.Line("accueil", "Stop ! Pas un pas de plus. Regarde le sol. Ça brille, hein ? Moi, je n'ai pas regardé.",
                    QuestBuilderUtil.Choice("Tu es coincé ?", "coince"),
                    QuestBuilderUtil.Choice("Tu es qui ?", "presentation")),
                QuestBuilderUtil.Line("presentation", "Youri. Je ramasse ce que la Zone laisse traîner. Aujourd'hui, c'est elle qui me ramasse.",
                    QuestBuilderUtil.Choice("Tu es coincé ?", "coince")),
                QuestBuilderUtil.Line("coince", "Les deux jambes. Mes bottes tiennent encore. Quand elles auront fondu, ce sera mon tour.",
                    QuestBuilderUtil.Choice("Donne-moi la main.", "main"),
                    QuestBuilderUtil.Choice("Comment te sortir de là ?", "corde")),
                QuestBuilderUtil.Line("main", "Non ! Elle te prendrait aussi. Il faut tirer de loin.",
                    QuestBuilderUtil.Choice("Avec quoi ?", "corde")),
                QuestBuilderUtil.Line("corde", "Une corde. Rien d'autre. Il doit bien en traîner une par ici. Mon sac est tombé au sec, mais il n'y en a pas dedans.",
                    QuestBuilderUtil.Choice("Ne bouge pas.", null, QuestBuilderUtil.StartQuest(slime))));

            DialogueData stuck = SaveDialogue("Dial_Youri_Stuck",
                QuestBuilderUtil.Line("accueil", "Tu es là. Je sens le froid passer dans la semelle. Dis-moi que tu as une corde.",
                    // Sans corde, le choix est masqué : son effet la retire.
                    QuestBuilderUtil.Choice("Attrape la corde !", "sauve",
                        QuestBuilderUtil.RemoveItem(rope),
                        QuestBuilderUtil.SetFlag(YouriSavedFlag),
                        QuestBuilderUtil.ResolveQuest(slime, HelpEnding)),
                    QuestBuilderUtil.Choice("Qu'est-ce qu'il y a dans ton sac ?", "sac"),
                    QuestBuilderUtil.Choice("Tiens bon.", "depart")),
                QuestBuilderUtil.Line("sac", "Une Braise. Des balles. Trois semaines de travail. Pourquoi tu me demandes ça ?",
                    QuestBuilderUtil.Choice("Parce que je le prends.", "abandonne",
                        QuestBuilderUtil.SetFlag(YouriRobbedFlag),
                        QuestBuilderUtil.ResolveQuest(slime, RobEnding)),
                    QuestBuilderUtil.Choice("Pour rien. Tiens bon.", "depart")),
                QuestBuilderUtil.Line("sauve", "Tire ! Encore ! ... C'est bon. Je sens mes pieds. Écoute, j'ai une cache. La voiture retournée, à l'est de la cour. Prends tout."),
                QuestBuilderUtil.Line("abandonne", "Non. Non, attends ! Garde le sac, mais reviens avec une corde ! Reviens !"),
                QuestBuilderUtil.Line("depart", "Je ne risque pas de partir. Fais vite."));

            DialogueData saved = SaveDialogue("Dial_Youri_Saved",
                QuestBuilderUtil.Line("accueil", "Je souffle un peu, et je rentre. Ma cache, n'oublie pas : la voiture retournée, à l'est de la cour. Elle est à toi."));
            DialogueData robbed = SaveDialogue("Dial_Youri_Robbed",
                QuestBuilderUtil.Line("accueil", "Tu as le sac. Tu as tout. Alors ne reste pas là à regarder."));

            if (call == null || stuck == null || saved == null || robbed == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(call, 0, QuestBuilderUtil.QuestIs(slime, DialogueQuestState.NotStarted)),
                QuestBuilderUtil.Option(stuck, 0, QuestBuilderUtil.QuestIs(slime, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(saved, 0, QuestBuilderUtil.FlagIs(YouriSavedFlag, true)),
                QuestBuilderUtil.Option(robbed, 0, QuestBuilderUtil.FlagIs(YouriRobbedFlag, true)),
            };
        }

        static DialogueData SaveDialogue(string file, params DialogueLine[] lines) =>
            QuestBuilderUtil.SaveDialogue($"{QuestBuilderUtil.DialogueFolder}/{file}.asset", dialogue =>
            {
                dialogue.speakerName = "Youri";
                dialogue.lines = lines;
            });
    }
}
