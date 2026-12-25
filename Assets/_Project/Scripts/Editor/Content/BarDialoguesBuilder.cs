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
        public const string TomasPath = QuestBuilderUtil.DialogueFolder + "/Dial_Tomas.asset";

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

        /// <summary>
        /// Présentation : sa fille Léna est malade et il n'a plus de quoi payer. Il attend, sans rien demander de
        /// précis : la quête s'ajoute au Sprint 18.
        /// </summary>
        public static DialogueData SaveTomas() => QuestBuilderUtil.SaveDialogue(TomasPath, dialogue =>
        {
            dialogue.speakerName = "Tomas";
            dialogue.lines = new[]
            {
                QuestBuilderUtil.Line("accueil", "Pardon. Je t'ai pris pour quelqu'un d'autre. Tu viens de dehors ?",
                    QuestBuilderUtil.Choice("Tu es qui ?", "presentation"),
                    QuestBuilderUtil.Choice("Tu attends quelqu'un ?", "espoir"),
                    QuestBuilderUtil.Choice("Laisse tomber.", "depart")),
                QuestBuilderUtil.Line("presentation", "Tomas. J'habite à deux rues. Je ne viens pas boire. C'est pour ma fille, Léna. Elle est malade.",
                    QuestBuilderUtil.Choice("Qu'est-ce qu'elle a ?", "maladie"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),
                QuestBuilderUtil.Line("espoir", "N'importe qui d'assez bon pour écouter. Moi, c'est Tomas. Ma fille est malade. Léna.",
                    QuestBuilderUtil.Choice("Qu'est-ce qu'elle a ?", "maladie"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),

                QuestBuilderUtil.Line("maladie", "Une fièvre qui ne tombe pas. Elle tousse. Je compte les secondes entre deux quintes.",
                    QuestBuilderUtil.Choice("Et les médicaments ?", "argent"),
                    QuestBuilderUtil.Choice("Qui veille sur elle ?", "voisine")),
                QuestBuilderUtil.Line("voisine", "La voisine, pour la nuit. Léna croit que je suis parti chercher du pain.",
                    QuestBuilderUtil.Choice("Et les médicaments ?", "argent"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),
                QuestBuilderUtil.Line("argent", "J'ai vendu l'alliance, puis le poêle. Je n'ai plus de quoi payer.",
                    QuestBuilderUtil.Choice("Rentre auprès d'elle.", "attente"),
                    QuestBuilderUtil.Choice("Je suis désolé.", "depart")),
                QuestBuilderUtil.Line("attente", "Les mains vides ? Non. J'attends. Quelqu'un finira bien par m'aider.",
                    QuestBuilderUtil.Choice("Tiens bon.", "depart")),

                QuestBuilderUtil.Line("depart", "Je ne bouge pas d'ici. Si tu repasses, je serai là."),
            };
        });
    }
}
