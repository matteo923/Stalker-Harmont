using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Harmont.Quests
{
    public enum QuestStatus { NotStarted, Active, Completed, Failed }

    /// <summary>Publié quand une quête commence.</summary>
    public readonly struct QuestStarted
    {
        public readonly QuestData quest;

        public QuestStarted(QuestData quest) => this.quest = quest;
    }

    /// <summary>Publié à chaque étape franchie, la suivante étant déjà en cours.</summary>
    public readonly struct QuestAdvanced
    {
        public readonly QuestData quest;
        /// <summary>Étape qui vient d'être franchie.</summary>
        public readonly QuestStep completedStep;

        public QuestAdvanced(QuestData quest, QuestStep completedStep)
        {
            this.quest = quest;
            this.completedStep = completedStep;
        }
    }

    /// <summary>Publié une seule fois par quête, récompenses déjà remises.</summary>
    public readonly struct QuestCompleted
    {
        public readonly QuestData quest;
        /// <summary>Choix final retenu ; null si la quête n'en propose pas.</summary>
        public readonly QuestEnding ending;

        public QuestCompleted(QuestData quest, QuestEnding ending)
        {
            this.quest = quest;
            this.ending = ending;
        }
    }

    /// <summary>Publié quand une quête échoue.</summary>
    public readonly struct QuestFailed
    {
        public readonly QuestData quest;

        public QuestFailed(QuestData quest) => this.quest = quest;
    }

    /// <summary>Avancement des quêtes enregistré au point de contrôle.</summary>
    public sealed class QuestSnapshot
    {
        public readonly struct Entry
        {
            public readonly QuestData quest;
            public readonly QuestStatus status;
            /// <summary>Nombre d'étapes franchies.</summary>
            public readonly int step;

            public Entry(QuestData quest, QuestStatus status, int step)
            {
                this.quest = quest;
                this.status = status;
                this.step = step;
            }
        }

        public readonly IReadOnlyList<Entry> entries;

        public QuestSnapshot(IReadOnlyList<Entry> entries) => this.entries = entries;
    }

    /// <summary>
    /// Avancement des quêtes, conservé entre les scènes et vidé au lancement du jeu.
    /// Le point de contrôle l'enregistre avec l'inventaire et la morale.
    /// Une quête se joue une fois : terminée ou échouée, elle ne repart pas et ne récompense plus.
    /// Chaque changement est publié sur l'<see cref="EventBus"/>.
    /// </summary>
    [NoAutoStaticsCleanup] // vidé à la main par ResetOnLoad
    public static class QuestManager
    {
        sealed class Progress
        {
            public QuestData quest;
            public QuestStatus status;
            public int step;
        }

        static readonly Dictionary<string, Progress> s_quests = new(StringComparer.Ordinal); // par id de quête

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Clear();

        /// <summary>Oublie l'avancement de toutes les quêtes.</summary>
        public static void Clear() => s_quests.Clear();

        /// <summary>Copie de l'avancement de toutes les quêtes, pour le point de contrôle.</summary>
        public static QuestSnapshot CaptureSnapshot()
        {
            var entries = new List<QuestSnapshot.Entry>(s_quests.Count);
            foreach (Progress progress in s_quests.Values)
                entries.Add(new QuestSnapshot.Entry(progress.quest, progress.status, progress.step));
            return new QuestSnapshot(entries);
        }

        /// <summary>Remplace tout l'avancement par <paramref name="snapshot"/>, sans publier d'événement.</summary>
        public static void RestoreSnapshot(QuestSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            s_quests.Clear();
            foreach (QuestSnapshot.Entry entry in snapshot.entries)
                s_quests.Add(entry.quest.id, new Progress { quest = entry.quest, status = entry.status, step = entry.step });
        }

        /// <summary>Accès de la sauvegarde à l'avancement des quêtes.</summary>
        public static ISaveable Saveable { get; } = new Adapter();

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data)
            {
                var quests = new List<SavedQuest>(s_quests.Count);
                foreach (Progress progress in s_quests.Values)
                    quests.Add(new SavedQuest { id = progress.quest.id, status = progress.status, step = progress.step });
                data.quests = quests.ToArray();
            }

            public void LoadFrom(SaveData data, ISaveAssets assets)
            {
                var entries = new List<QuestSnapshot.Entry>(data.quests.Length);
                foreach (SavedQuest saved in data.quests)
                {
                    QuestData quest = assets.FindQuest(saved.id);
                    if (quest != null) entries.Add(new QuestSnapshot.Entry(quest, saved.status, saved.step));
                    else Debug.LogWarning($"[Save] Quête « {saved.id} » inconnue : ignorée.");
                }
                RestoreSnapshot(new QuestSnapshot(entries));
            }
        }

        /// <summary>Remplit <paramref name="results"/> des quêtes déjà démarrées, même terminées ou échouées, de la plus ancienne à la plus récente.</summary>
        public static void GetStartedQuests(List<QuestData> results)
        {
            results.Clear();
            // Aucune quête n'est retirée une à une : le dictionnaire garde l'ordre d'ajout.
            foreach (Progress progress in s_quests.Values) results.Add(progress.quest);
        }

        public static QuestStatus GetStatus(QuestData quest) => Find(quest)?.status ?? QuestStatus.NotStarted;

        /// <summary>Étape en cours ; null si la quête n'est pas active ou attend son choix final.</summary>
        public static QuestStep GetCurrentStep(QuestData quest) =>
            FindActive(quest) is { } progress && progress.step < quest.steps.Length ? quest.steps[progress.step] : null;

        /// <summary>Vrai si toutes les étapes sont franchies et qu'il reste à choisir la fin.</summary>
        public static bool IsAwaitingEnding(QuestData quest) =>
            FindActive(quest) is { } progress && progress.step >= quest.steps.Length;

        /// <summary>Démarre la quête ; faux si elle a déjà été démarrée (même terminée ou échouée) ou si ses données sont invalides.</summary>
        public static bool TryStart(QuestData quest)
        {
            if (quest == null || Find(quest) != null) return false;
            List<string> problems = quest.FindProblems();
            if (problems.Count > 0)
            {
                Debug.LogWarning($"[QuestManager] Quête refusée : {string.Join(" ; ", problems)}", quest);
                return false;
            }

            s_quests.Add(quest.id, new Progress { quest = quest, status = QuestStatus.Active });
            EventBus.Publish(new QuestStarted(quest));
            return true;
        }

        /// <summary>
        /// Franchit l'étape <paramref name="stepId"/> ; faux si ce n'est pas l'étape en cours : un signal répété n'en saute pas une.
        /// Après la dernière, une quête sans choix final se termine d'elle-même ; sinon elle attend <see cref="TryComplete"/>.
        /// </summary>
        public static bool TryAdvance(QuestData quest, string stepId)
        {
            QuestStep step = GetCurrentStep(quest);
            if (step == null || step.id != stepId) return false;

            Find(quest).step++;
            EventBus.Publish(new QuestAdvanced(quest, step));
            // Un abonné a pu faire échouer la quête : l'état est relu.
            if (quest.endings.Length == 0 && IsAwaitingEnding(quest)) Finish(quest, null);
            return true;
        }

        /// <summary>
        /// Termine la quête par le choix <paramref name="endingId"/> et remet ses récompenses, une seule fois.
        /// Faux s'il reste des étapes, si le choix n'existe pas, si les objets ne tiennent pas dans l'inventaire
        /// ou si le joueur ne peut pas payer : rien n'est alors remis et la quête reste à terminer.
        /// </summary>
        public static bool TryComplete(QuestData quest, string endingId)
        {
            if (!IsAwaitingEnding(quest)) return false;
            QuestEnding ending = Array.Find(quest.endings, e => e.id == endingId);
            return ending != null && Finish(quest, ending);
        }

        /// <summary>Fait échouer une quête active, sans récompense ; faux si elle ne l'est pas.</summary>
        public static bool TryFail(QuestData quest)
        {
            Progress progress = FindActive(quest);
            if (progress == null) return false;
            progress.status = QuestStatus.Failed;
            EventBus.Publish(new QuestFailed(quest));
            return true;
        }

        static bool Finish(QuestData quest, QuestEnding ending)
        {
            Progress progress = Find(quest);
            // Avant les récompenses : elles lèvent des événements d'où l'on pourrait rappeler TryComplete.
            progress.status = QuestStatus.Completed;
            if (ending != null && !(CanPay(ending) && TryGiveItems(ending.items)))
            {
                progress.status = QuestStatus.Active;
                return false;
            }
            if (ending != null) GiveMoralAndMoney(quest, ending);
            EventBus.Publish(new QuestCompleted(quest, ending));
            return true;
        }

        /// <summary>Remet tous les objets, ou aucun.</summary>
        static bool TryGiveItems(QuestItemReward[] rewards)
        {
            if (rewards.Length == 0) return true;
            // Sur le joueur, pas le premier venu : les conteneurs ont aussi un InventoryManager.
            InventoryManager inventory = FindOnPlayer<InventoryManager>();
            if (inventory == null) return false;

            InventorySnapshot before = inventory.CaptureSnapshot();
            foreach (QuestItemReward reward in rewards)
            {
                if (inventory.TryAdd(reward.item, reward.amount)) continue;
                inventory.RestoreSnapshot(before);
                return false;
            }
            return true;
        }

        /// <summary>Vrai si le choix ne coûte rien ou si le solde suffit ; sans portefeuille, l'argent est ignoré.</summary>
        static bool CanPay(QuestEnding ending)
        {
            if (ending.money >= 0) return true;
            PlayerWallet wallet = FindOnPlayer<PlayerWallet>();
            return wallet == null || wallet.CanAfford(-ending.money);
        }

        static T FindOnPlayer<T>() where T : Component
        {
            var player = Object.FindAnyObjectByType<PlayerHealth>();
            return player != null ? player.GetComponent<T>() : null;
        }

        static void GiveMoralAndMoney(QuestData quest, QuestEnding ending)
        {
            if (ending.moralDelta != 0f)
            {
                if (MoralManager.Instance != null) MoralManager.Instance.ModifyMoral(ending.moralDelta, ending.moralReason);
                else Debug.LogWarning($"[QuestManager] {quest.name} : aucun MoralManager, morale ignorée.", quest);
            }
            if (ending.money == 0) return;
            PlayerWallet wallet = FindOnPlayer<PlayerWallet>();
            if (wallet == null)
                Debug.LogWarning($"[QuestManager] {quest.name} : aucun portefeuille, argent ignoré ({ending.money}).", quest);
            else if (ending.money > 0) wallet.Add(ending.money);
            else wallet.TrySpend(-ending.money); // solde vérifié par CanPay
        }

        static Progress Find(QuestData quest) =>
            quest != null && quest.id != null && s_quests.TryGetValue(quest.id, out Progress progress) ? progress : null;

        static Progress FindActive(QuestData quest) =>
            Find(quest) is { status: QuestStatus.Active } progress ? progress : null;
    }
}
