using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Quête secondaire Q02, « La Dernière Fréquence » : retrouver le PDA de Marek, dont trois enregistrements révèlent qu'il
    /// a vendu l'itinéraire de son équipe au Syndicat, puis cacher la trahison à sa sœur Irina ou la lui vendre.
    /// Notes créées par Build Items (<see cref="SaveNotes"/>), quête par Build Hub et Build Sector 1 (<see cref="Save"/>) : le script fait foi.
    /// Dialogues dans <see cref="BarDialoguesBuilder.SaveIrina"/>. Relancer ensuite Build Player (catalogue de sauvegarde).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class LastFrequencyBuilder
    {
        public const string QuestPath = QuestBuilderUtil.QuestFolder + "/Q02_LastFrequency.asset";
        const string PdaPath = "Assets/_Project/ScriptableObjects/Items/Item_PDA_Marek.asset";
        const string NoteFolder = "Assets/_Project/ScriptableObjects/Items/Notes";
        const string Speaker = "Marek";

        // Cibles des étapes, à donner aux QuestTrigger des scènes.
        public const string SignalTarget = "transformateur";
        public const string IrinaPlaceTarget = "comptoir_irina";

        public const string HideEnding = "cacher";
        public const string RevealEnding = "reveler";
        public const int Price = 120;
        const float HideMoral = 10f;
        const float RevealMoral = -5f;

        /// <summary>PDA de Marek ; null, erreur signalée, si Build Items ne l'a pas créé.</summary>
        public static ItemData LoadPda()
        {
            var pda = AssetDatabase.LoadAssetAtPath<ItemData>(PdaPath);
            if (pda == null) Debug.LogError($"[Harmont] {PdaPath} introuvable (Tools/Harmont/Build Items).");
            return pda;
        }

        /// <summary>Les trois enregistrements du PDA, dans l'ordre d'écoute. Sans voix pour l'instant : sous-titres et souffle de bande.</summary>
        public static NoteData[] SaveNotes() => new[]
        {
            SaveNote("1_Offre", "PDA de Marek, 1 : L'offre",
                "Fichier vocal. Quatre jours avant le départ. On entend des verres, puis une porte.",
                QuestBuilderUtil.Spoken("Un type du Syndicat m'a payé à boire. Il sait combien je dois, et à qui.", 5f),
                QuestBuilderUtil.Spoken("Il ne veut ni arme ni artefact. Juste notre itinéraire. Une page.", 4.5f),
                QuestBuilderUtil.Spoken("J'ai dit non. Il m'a laissé sa fréquence quand même.", 4f)),
            SaveNote("2_Prix", "PDA de Marek, 2 : Le prix",
                "Fichier vocal. La veille du départ. Il parle tout bas.",
                QuestBuilderUtil.Spoken("J'ai appelé. J'ai tout lu : l'heure, les haltes, le chemin du retour.", 5f),
                QuestBuilderUtil.Spoken("Ils prendront le chargement. Personne ne sera blessé. Ils ont promis.", 4.5f),
                QuestBuilderUtil.Spoken("L'argent est dans ma botte. Les autres dorment. Ils m'ont gardé du pain.", 5f)),
            SaveNote("3_Frequence", "PDA de Marek, 3 : La dernière fréquence",
                "Fichier vocal, le dernier. Du vent, une respiration courte. L'enregistrement s'arrête net.",
                QuestBuilderUtil.Spoken("Ils n'ont rien demandé. Ils ont tiré. Toute l'équipe. Il ne reste que moi.", 5f),
                QuestBuilderUtil.Spoken("J'appelle leur fréquence. Quelqu'un écoute. Personne ne répond.", 4.5f),
                QuestBuilderUtil.Spoken("Irina... c'est moi qui leur ai vendu la route. C'est moi.", 5f)),
        };

        static NoteData SaveNote(string file, string title, string text, params AudioLogLine[] lines)
        {
            AudioLog recording = QuestBuilderUtil.SaveRecording($"{NoteFolder}/AudioLog_PDA_Marek_{file}.asset", Speaker, lines);
            return recording == null ? null : QuestBuilderUtil.SaveNote($"{NoteFolder}/Note_PDA_Marek_{file}.asset", title, text, recording);
        }

        /// <summary>Crée ou met à jour la quête ; null si elle est invalide ou si le PDA manque.</summary>
        public static QuestData Save()
        {
            ItemData pda = LoadPda();
            if (pda == null) return null;
            return QuestBuilderUtil.SaveQuest(QuestPath, quest =>
            {
                quest.id = "q02_last_frequency";
                quest.title = "La Dernière Fréquence";
                quest.act = 1;
                quest.summary = "Marek tenait la radio de son équipe. Personne n'est rentré. "
                    + "Sa sœur Irina écoute encore sa fréquence, au bar.";
                quest.steps = new[]
                {
                    // En premier : la quête démarre par la demande d'Irina ou par le ramassage du PDA (QuestTrigger.startsQuest).
                    QuestBuilderUtil.Collect("pda", "Retrouver le PDA de Marek.", pda),
                    QuestBuilderUtil.Reach("signal", "Suivre le dernier signal de Marek, sous un transformateur de la décharge.", SignalTarget),
                    // Un lieu et non un dialogue : revenu au comptoir, le joueur ouvre aussitôt le dialogue de retour.
                    QuestBuilderUtil.Reach("retour", "Écouter les trois enregistrements de Marek (PDA, onglet Notes), puis retrouver Irina au comptoir.",
                        IrinaPlaceTarget),
                };
                QuestEnding reveal = QuestBuilderUtil.Ending(RevealEnding, $"Révéler la trahison contre ses économies, {Price}.", RevealMoral,
                    "Last frequency: sold the truth to a grieving sister");
                reveal.money = Price;
                quest.endings = new[]
                {
                    QuestBuilderUtil.Ending(HideEnding, "Effacer les enregistrements et cacher la trahison.", HideMoral,
                        "Last frequency: spared a grieving sister"),
                    reveal,
                };
            });
        }
    }
}
