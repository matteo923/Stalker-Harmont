using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête secondaire Q01, « Le prix du lait » : trouver un médicament pour Léna, la fille de Tomas, puis le donner ou le
    /// vendre. Créée ou mise à jour par Build Hub et Build Sector 1 (<see cref="QuestBuilderUtil.SaveQuest"/> : le script fait foi).
    /// Dialogues dans <see cref="BarDialoguesBuilder.SaveTomas"/>. Relancer ensuite Build Player (catalogue de sauvegarde).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class PriceOfMilkBuilder
    {
        public const string QuestPath = QuestBuilderUtil.QuestFolder + "/Q01_PriceOfMilk.asset";
        const string MedicinePath = "Assets/_Project/ScriptableObjects/Items/Item_MedicineBox.asset";

        // Cibles des étapes, à donner aux QuestTrigger des scènes.
        public const string TomasTarget = "tomas";
        public const string TomasTableTarget = "table_tomas";

        public const string GiveEnding = "donner";
        public const string SellEnding = "vendre";
        public const int Price = 200;
        const float GiveMoral = 15f;
        const float SellMoral = -10f;

        /// <summary>Boîte de médicaments ; null, erreur signalée, si Build Items ne l'a pas créée.</summary>
        public static ItemData LoadMedicine()
        {
            var medicine = AssetDatabase.LoadAssetAtPath<ItemData>(MedicinePath);
            if (medicine == null) Debug.LogError($"[Harmont] {MedicinePath} introuvable (Tools/Harmont/Build Items).");
            return medicine;
        }

        /// <summary>Crée ou met à jour la quête ; null si elle est invalide ou si le médicament manque.</summary>
        public static QuestData Save()
        {
            ItemData medicine = LoadMedicine();
            if (medicine == null) return null;
            return QuestBuilderUtil.SaveQuest(QuestPath, quest =>
            {
                quest.id = "q01_price_of_milk";
                quest.title = "Le prix du lait";
                quest.act = 1;
                quest.summary = "Léna, la fille de Tomas, est malade et ne garde que le lait. "
                    + "Son père n'a plus de quoi payer un médicament.";
                quest.steps = new[]
                {
                    QuestBuilderUtil.Talk("demande", "Promettre à Tomas de chercher un médicament.", TomasTarget),
                    QuestBuilderUtil.Collect("medicament", "Trouver une boîte de médicaments pour Léna, dans l'ambulance de la décharge.", medicine),
                    // Un lieu et non un dialogue : arrivé à la table, Tomas ouvre aussitôt son dialogue de retour.
                    QuestBuilderUtil.Reach("retour", "Rapporter la boîte à Tomas, à sa table du bar.", TomasTableTarget),
                };
                QuestEnding sell = QuestBuilderUtil.Ending(SellEnding, $"Vendre la boîte {Price}.", SellMoral,
                    "Price of milk: sold the medicine to a sick child's father");
                sell.money = Price;
                quest.endings = new[]
                {
                    QuestBuilderUtil.Ending(GiveEnding, "Donner la boîte.", GiveMoral, "Price of milk: gave the medicine away"),
                    sell,
                };
            });
        }
    }
}
