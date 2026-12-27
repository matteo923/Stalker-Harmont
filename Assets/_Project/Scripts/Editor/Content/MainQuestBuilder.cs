using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête principale et bilan de l'acte 1 (Build HUD). La quête est créée ou mise à jour par Build Hub et Build Sector 1 (<see cref="QuestBuilderUtil.SaveQuest"/> : le script fait
    /// foi). Après l'ajout d'une quête, relancer Build Player : la sauvegarde ne retrouve que celles de son catalogue.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class MainQuestBuilder
    {
        public const string Act1Path = QuestBuilderUtil.QuestFolder + "/Q_Main_Act1.asset";
        public const string Act1RecapPath = QuestBuilderUtil.QuestFolder + "/Recap_Act1.asset";

        // Cibles des étapes, à donner aux QuestTrigger des scènes.
        public const string FenceTarget = "receleur";
        public const string CampTarget = "campement_kowalski";
        public const string ClueTarget = "indice_kowalski";
        public const string FenceTableTarget = "table_receleur";

        const string LogPath = "Assets/_Project/ScriptableObjects/Items/Item_KowalskiLog.asset";

        /// <summary>Drapeau posé quand le carnet est rendu au Receleur : ouvre l'acte 2.</summary>
        public const string Act2Flag = "Act2Unlocked";

        // Choix finaux : prix entier, ou reste dû si une avance a été versée.
        public const string FullPayEnding = "paye";
        public const string BalanceEnding = "solde";
        public const int Reward = 300;
        public const int Advance = 100;

        /// <summary>Carnet de Kowalski, à rapporter au Receleur ; null, erreur signalée, si Build Items ne l'a pas créé.</summary>
        public static ItemData LoadLog()
        {
            var log = AssetDatabase.LoadAssetAtPath<ItemData>(LogPath);
            if (log == null) Debug.LogError($"[Harmont] {LogPath} introuvable (Tools/Harmont/Build Items).");
            return log;
        }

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
                QuestBuilderUtil.Interact("indice", "Lire la page laissée dans la tente.", ClueTarget),
                QuestBuilderUtil.Collect("carnet", "Prendre le carnet de Kowalski, sous l'anomalie, entre les carcasses.", LoadLog()),
                // Un lieu et non un dialogue : arrivé à la table, le Receleur ouvre aussitôt son dialogue de retour.
                QuestBuilderUtil.Reach("retour", "Rapporter le carnet au Receleur, à sa table du bar.", FenceTableTarget),
            };
            quest.endings = new[]
            {
                QuestBuilderUtil.PaidEnding(FullPayEnding, "Rendre le carnet.", Reward),
                QuestBuilderUtil.PaidEnding(BalanceEnding, "Rendre le carnet et toucher le solde.", Reward - Advance),
            };
        });

        /// <summary>Bilan de l'acte 1 pour le PDA ; null, erreur signalée, si une note du campement manque (Build Sector 1).</summary>
        public static ActRecap SaveAct1Recap()
        {
            NoteData tent = LoadNote("Note_S1_Camp_1_Tente"), stove = LoadNote("Note_S1_Camp_2_Rechaud"),
                symbol = LoadNote("Note_S1_Camp_3_Symbole");
            QuestData contract = SaveAct1();
            if (tent == null || stove == null || symbol == null || contract == null) return null;
            return QuestBuilderUtil.SaveRecap(Act1RecapPath, recap =>
            {
                recap.id = "act1";
                recap.title = "Acte I : Le contrat";
                recap.finalQuest = contract;
                recap.discoveries = new[]
                {
                    new ActRecapEntry { id = "campement", text = "Le campement de Kowalski est vide. Son carnet était caché sous une anomalie." },
                    new ActRecapEntry { id = "silhouette", note = tent, text = "Une silhouette grise, sans visage, observait Kowalski. Chaque nuit, elle était plus près." },
                    new ActRecapEntry { id = "signe", note = stove, text = "Le signe gravé sur le mur, un cercle ouvert et deux traits, existe aussi à la gare." },
                    new ActRecapEntry { id = "rails", note = symbol, text = "Kowalski a fui vers la gare. Il a laissé une piste : les rails, et ce signe." },
                };
                recap.choices = new[]
                {
                    new ActRecapEntry { id = "avance", flag = BarDialoguesBuilder.AdvanceFlag,
                        text = "Un homme avait disparu. Tu as demandé une avance avant de le chercher. Le Receleur s'en souviendra." },
                    new ActRecapEntry { id = "sans_avance", flag = BarDialoguesBuilder.AdvanceFlag, negate = true,
                        text = "Tu es parti chercher Kowalski sans rien demander d'avance." },
                    new ActRecapEntry { id = "carnet", text = "Tu as remis le carnet de Kowalski au Receleur. Il sait maintenant où le chercher." },
                };
            });
        }

        static NoteData LoadNote(string asset)
        {
            string path = $"{Sector1CampBuilder.NoteFolder}/{asset}.asset";
            var note = AssetDatabase.LoadAssetAtPath<NoteData>(path);
            if (note == null) Debug.LogError($"[Harmont] {path} introuvable (Tools/Harmont/Build Sector 1).");
            return note;
        }
    }
}
