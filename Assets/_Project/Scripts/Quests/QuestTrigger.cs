using Harmont.Core;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Quests
{
    /// <summary>
    /// Fait avancer <see cref="quest"/> quand son étape en cours est du type choisi et vise <see cref="targetId"/> :
    /// <list type="bullet">
    /// <item>Reach : le joueur vivant est dans la zone (collider trigger de cet objet), même s'il y était déjà ;</item>
    /// <item>Collect : le joueur possède la quantité demandée, même ramassée avant l'étape (posable n'importe où dans la scène) ;
    /// avec <see cref="startsQuest"/>, l'objet de la première étape démarre aussi la quête ;</item>
    /// <item>Talk : un dialogue avec le DialogueNPC de cet objet, ou d'un enfant, est allé à son terme ;</item>
    /// <item>Interact : le joueur a actionné un IInteractable de cet objet ou d'un enfant (une porte verrouillée ne compte pas).</item>
    /// </list>
    /// Avant son étape, un signal est sans effet : parler, atteindre et interagir sont à refaire le moment venu.
    /// </summary>
    public sealed class QuestTrigger : MonoBehaviour
    {
        [SerializeField] QuestData quest;
        [Tooltip("Doit être celui de l'étape. Flag n'est pas géré ici.")]
        [SerializeField] QuestStepType type;
        [Tooltip("Talk, Reach, Interact : targetId de l'étape. Inutile pour Collect.")]
        [SerializeField] string targetId;
        [Tooltip("Collect : posséder l'objet de la première étape démarre aussi la quête, sans l'avoir reçue d'un PNJ.")]
        [SerializeField] bool startsQuest;

        InventoryManager _inventory;

        /// <summary>Configure le déclencheur (scripts de construction, tests).</summary>
        public void Setup(QuestData newQuest, QuestStepType newType, string newTargetId = null, bool newStartsQuest = false)
        {
            quest = newQuest;
            type = newType;
            targetId = newTargetId;
            startsQuest = newStartsQuest;
        }

        void OnEnable()
        {
            EventBus.Subscribe<DialogueEnded>(OnDialogueEnded);
            EventBus.Subscribe<ObjectInteracted>(OnObjectInteracted);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<DialogueEnded>(OnDialogueEnded);
            EventBus.Unsubscribe<ObjectInteracted>(OnObjectInteracted);
        }

        void Start()
        {
            string problem = FindProblem();
            if (problem != null) Debug.LogWarning($"[QuestTrigger] {name} : {problem}.", this);
        }

        /// <summary>Défaut de réglage, ou null si le déclencheur peut servir.</summary>
        public string FindProblem()
        {
            if (quest == null) return "aucune quête";
            if (type == QuestStepType.Flag) return "type Flag non géré";
            if (type == QuestStepType.Reach && !HasTriggerCollider()) return "aucun collider trigger pour la zone";
            if (startsQuest && !CanStartQuest()) return $"{quest.name} ne commence pas par une étape Collect : elle ne peut démarrer ici";
            foreach (QuestStep step in quest.steps)
                if (Matches(step)) return null;
            return $"aucune étape {type} de {quest.name} ne vise '{targetId}'";
        }

        // L'inventaire est relu plutôt qu'écouté : l'objet déjà possédé compte, et OnChanged peut survenir au milieu
        // d'un échange annulable ou d'une reprise au point de contrôle, quand les quêtes ne sont pas encore restaurées.
        void Update()
        {
            if (type != QuestStepType.Collect) return;
            if (startsQuest && QuestManager.GetStatus(quest) == QuestStatus.NotStarted && CanStartQuest() && Owned(quest.steps[0]))
                QuestManager.TryStart(quest);
            if (CurrentStep() is { } step && Owned(step)) Advance(step);
        }

        bool CanStartQuest() => type == QuestStepType.Collect && quest != null && quest.steps.Length > 0 && Matches(quest.steps[0]);

        bool Owned(QuestStep step) => PlayerInventory is { } inventory && inventory.Count(step.item) >= step.amount;

        // Stay et non Enter : l'étape peut commencer alors que le joueur est déjà dans la zone.
        void OnTriggerStay(Collider other)
        {
            if (!isActiveAndEnabled || type != QuestStepType.Reach || CurrentStep() is not { } step) return;
            var health = other.GetComponentInParent<PlayerHealth>();
            if (health != null && !health.IsDead) Advance(step);
        }

        void OnDialogueEnded(DialogueEnded evt)
        {
            if (type != QuestStepType.Talk || !evt.completed || !Owns(evt.npc)) return;
            if (CurrentStep() is { } step) Advance(step);
        }

        void OnObjectInteracted(ObjectInteracted evt)
        {
            if (type != QuestStepType.Interact || !Owns(evt.target) || evt.target is Door { IsLocked: true }) return;
            if (CurrentStep() is { } step) Advance(step);
        }

        /// <summary>Étape en cours de la quête si ce déclencheur la concerne, sinon null.</summary>
        QuestStep CurrentStep() => QuestManager.GetCurrentStep(quest) is { } step && Matches(step) ? step : null;

        bool Matches(QuestStep step) => step.type == type && (type == QuestStepType.Collect || step.targetId == targetId);

        void Advance(QuestStep step) => QuestManager.TryAdvance(quest, step.id);

        bool Owns(Component target) => target != null && target.transform.IsChildOf(transform);

        bool HasTriggerCollider()
        {
            foreach (Collider zone in GetComponents<Collider>())
                if (zone.isTrigger) return true;
            return false;
        }

        // Sur le joueur, pas le premier venu : les conteneurs ont aussi un InventoryManager.
        InventoryManager PlayerInventory
        {
            get
            {
                if (_inventory != null) return _inventory;
                var player = FindAnyObjectByType<PlayerHealth>();
                _inventory = player != null ? player.GetComponent<InventoryManager>() : null;
                return _inventory != null ? _inventory : null; // vrai null, pour « is { } »
            }
        }
    }
}
