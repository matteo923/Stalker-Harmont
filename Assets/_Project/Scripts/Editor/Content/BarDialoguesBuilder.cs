using Harmont.Dialogue;
using Unity.Scripting.LifecycleManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Dialogues des habitués du bar, créés ou mis à jour par Build Hub (<see cref="QuestBuilderUtil.SaveDialogue"/> :
    /// le script fait foi).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BarDialoguesBuilder
    {
        public const string BarmanPath = QuestBuilderUtil.DialogueFolder + "/Dial_Barman.asset";
        public const string FencePath = QuestBuilderUtil.DialogueFolder + "/Dial_Fence.asset";

        /// <summary>Accueil, nouvelles de la Zone et rumeur sur les Visiteurs ; chaque sujet ramène au comptoir.</summary>
        public static DialogueData SaveBarman() => QuestBuilderUtil.SaveDialogue(BarmanPath, dialogue =>
        {
            dialogue.speakerName = "Le Barman";
            dialogue.lines = new[]
            {
                QuestBuilderUtil.Line("accueil", "Porte fermée, arme rangée. Tu bois ou tu parles ?", BarmanTopics()),
                QuestBuilderUtil.Line("comptoir", "Quoi d'autre ?", BarmanTopics()),

                QuestBuilderUtil.Line("nouvelles", "Rien de bon. Les Vautours tiennent les ruelles, et le champ a encore bougé.",
                    QuestBuilderUtil.Choice("Les Vautours ?", "vautours"),
                    QuestBuilderUtil.Choice("Le champ ?", "champ"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("vautours", "Des Stalkers qui trouvent plus simple de fouiller les autres. Ils crient avant de tirer. Profites-en.",
                    QuestBuilderUtil.Choice("Et le champ ?", "champ"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("champ", "Des anomalies. Lance un boulon, regarde, marche ensuite. Les pressés y sont encore.",
                    QuestBuilderUtil.Choice("Et les Vautours ?", "vautours"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),

                QuestBuilderUtil.Line("visiteurs", "Des silhouettes de poussière. Elles restent au loin et te regardent. Au début.",
                    QuestBuilderUtil.Choice("Tu en as vu ?", "temoin"),
                    QuestBuilderUtil.Choice("Qu'est-ce qu'ils veulent ?", "rumeur"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("temoin", "Un seul. Une nuit, derrière la vitre. Il n'est pas entré. J'ai resservi tout le monde.",
                    QuestBuilderUtil.Choice("Qu'est-ce qu'il voulait ?", "rumeur"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("rumeur", "On dit qu'ils sentent ce que tu as fait. Aide un type, ils passent. Laisse-le crever, ils approchent.",
                    QuestBuilderUtil.Choice("Tu y crois ?", "avis"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("avis", "Je compte les verres. Les salauds reviennent moins souvent que les autres.",
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir"),
                    QuestBuilderUtil.Choice("J'y penserai.", "depart")),

                QuestBuilderUtil.Line("depart", "C'est ça. Ferme bien derrière toi."),
            };
        });

        static DialogueChoice[] BarmanTopics() => new[]
        {
            QuestBuilderUtil.Choice("Quoi de neuf dans la Zone ?", "nouvelles"),
            QuestBuilderUtil.Choice("Et les Visiteurs ?", "visiteurs"),
            QuestBuilderUtil.Choice("Rien. Je repars.", "depart"),
        };

        /// <summary>
        /// Présentation et deux services. Réponses provisoires : « commerce » en attendant le troc (Sprint 16),
        /// « contrat » en attendant les contrats (Sprint 17).
        /// </summary>
        public static DialogueData SaveFence() => QuestBuilderUtil.SaveDialogue(FencePath, dialogue =>
        {
            dialogue.speakerName = "Le Receleur";
            dialogue.lines = new[]
            {
                QuestBuilderUtil.Line("accueil", "Doucement. On ne surprend pas un homme à sa table. Tu veux quoi ?", FenceTopics()),
                QuestBuilderUtil.Line("table", "Autre chose ?", FenceTopics()),

                QuestBuilderUtil.Line("presentation", "Celui qui achète ce que les autres n'osent pas garder. Pas de nom. Ici, on dit le Receleur.",
                    QuestBuilderUtil.Choice("D'où vient ta marchandise ?", "provenance"),
                    QuestBuilderUtil.Choice("Autre chose.", "table")),
                QuestBuilderUtil.Line("provenance", "De gens qui n'en ont plus besoin. Ne pose pas la question deux fois.",
                    QuestBuilderUtil.Choice("Autre chose.", "table"),
                    QuestBuilderUtil.Choice("Compris. Je repars.", "depart")),

                QuestBuilderUtil.Line("commerce", "Pas ce soir. Ma marchandise est encore dehors. Garde tes trouvailles et repasse.",
                    QuestBuilderUtil.Choice("Autre chose.", "table"),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")),
                QuestBuilderUtil.Line("contrat", "Rien pour toi aujourd'hui. Reste en vie, j'aurai bientôt du travail.",
                    QuestBuilderUtil.Choice("Autre chose.", "table"),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")),

                QuestBuilderUtil.Line("depart", "Tu ne m'as pas vu."),
            };
        });

        static DialogueChoice[] FenceTopics() => new[]
        {
            QuestBuilderUtil.Choice("Tu es qui ?", "presentation"),
            QuestBuilderUtil.Choice("Commercer", "commerce"),
            QuestBuilderUtil.Choice("Contrat", "contrat"),
            QuestBuilderUtil.Choice("Rien. Je repars.", "depart"),
        };
    }
}
