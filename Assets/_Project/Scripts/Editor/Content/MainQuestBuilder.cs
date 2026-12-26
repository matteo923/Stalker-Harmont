using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête principale, créée ou mise à jour par Build Hub et Build Sector 1 (<see cref="QuestBuilderUtil.SaveQuest"/> : le script fait
    /// foi). Après l'ajout d'une quête, relancer Build Player : la sauvegarde ne retrouve que celles de son catalogue.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class MainQuestBuilder
    {
        public const string Act1Path = QuestBuilderUtil.QuestFolder + "/Q_Main_Act1.asset";

        // Cibles des étapes, à donner aux QuestTrigger des scènes.
        public const string FenceTarget = "receleur";
        public const string CampTarget = "campement_kowalski";
        public const string NotebookTarget = "carnet_kowalski";
        public const string FenceTableTarget = "table_receleur";

        // Choix finaux : prix entier, ou reste dû si une avance a été versée.
        public const string FullPayEnding = "paye";
        public const string BalanceEnding = "solde";
        public const int Reward = 300;
        public const int Advance = 100;

        /// <summary>Acte 1 : retrouver Kowalski pour le Receleur ; null si la quête est invalide.</summary>
        public static QuestData SaveAct1() => QuestBuilderUtil.SaveQuest(Act1Path, quest =>
        {
            quest.id = "main_act1";
            quest.title = "Le contrat";
            quest.act = 1;
            quest.summary = $"Le Receleur paie {Reward} pour retrouver Kowalski, un Stalker parti camper à la décharge "
                + "et jamais revenu.";
            quest.steps = new[]
            {
                QuestBuilderUtil.Talk("contrat", "Conclure le contrat avec le Receleur.", FenceTarget),
                QuestBuilderUtil.Reach("campement", "Trouver le campement de Kowalski, à la décharge.", CampTarget),
                QuestBuilderUtil.Interact("carnet", "Lire le carnet de Kowalski.", NotebookTarget),
                // Un lieu et non un dialogue : arrivé à la table, le Receleur ouvre aussitôt son dialogue de retour.
                QuestBuilderUtil.Reach("retour", "Retourner voir le Receleur, à sa table du bar.", FenceTableTarget),
            };
            quest.endings = new[]
            {
                QuestBuilderUtil.PaidEnding(FullPayEnding, "Raconter ce que dit le carnet.", Reward),
                QuestBuilderUtil.PaidEnding(BalanceEnding, "Raconter ce que dit le carnet et toucher le solde.", Reward - Advance),
            };
        });
    }
}
