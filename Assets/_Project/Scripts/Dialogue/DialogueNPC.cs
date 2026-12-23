using System;
using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using UnityEngine;

namespace Harmont.Dialogue
{
    /// <summary>Dialogue qu'un PNJ peut ouvrir, avec sa priorité et ses conditions.</summary>
    [Serializable]
    public sealed class DialogueOption
    {
        public DialogueData dialogue;
        [Tooltip("La plus haute l'emporte ; à égalité, le premier de la liste.")]
        public int priority;
        [Tooltip("Toutes doivent être remplies ; vide : toujours disponible (dialogue par défaut).")]
        public DialogueCondition[] conditions = Array.Empty<DialogueCondition>();

        public bool IsAvailable(MoralManager moral, InventoryManager inventory)
        {
            if (dialogue == null) return false;
            foreach (DialogueCondition condition in conditions)
                if (!condition.IsMet(moral, inventory)) return false;
            return true;
        }
    }

    /// <summary>
    /// PNJ à qui parler : Interact publie <see cref="DialogueRequested"/> avec le dialogue disponible le plus prioritaire,
    /// et le PNJ se tourne vers le joueur. Sans dialogue disponible, ou mort, il ne propose rien.
    /// </summary>
    public sealed class DialogueNPC : MonoBehaviour, IInteractable
    {
        const float FacingTolerance = 0.5f; // degrés

        [SerializeField] string prompt = "Parler";
        [SerializeField] DialogueOption[] dialogues = Array.Empty<DialogueOption>();
        [Min(1f), Tooltip("Vitesse à laquelle il se tourne vers le joueur (degrés par seconde).")]
        [SerializeField] float turnSpeed = 240f;

        NPCHealth _health;
        Transform _faced;

        public string Prompt => prompt;

        /// <summary>Configure les dialogues (scripts de construction, tests).</summary>
        public void Setup(params DialogueOption[] options) => dialogues = options;

        void Awake() => _health = GetComponentInParent<NPCHealth>();

        void OnDisable() => _faced = null;

        public bool CanInteract(GameObject interactor) =>
            isActiveAndEnabled && !IsDead && SelectDialogue(interactor) != null;

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor)) return;
            _faced = interactor != null ? interactor.transform : null;
            EventBus.Publish(new DialogueRequested(SelectDialogue(interactor), this));
        }

        /// <summary>Dialogue le plus prioritaire dont les conditions sont remplies pour cet acteur, ou null.</summary>
        public DialogueData SelectDialogue(GameObject interactor)
        {
            InventoryManager inventory = interactor != null ? interactor.GetComponentInParent<InventoryManager>() : null;
            DialogueOption best = null;
            foreach (DialogueOption option in dialogues)
                if ((best == null || option.priority > best.priority) && option.IsAvailable(MoralManager.Instance, inventory))
                    best = option;
            return best?.dialogue;
        }

        bool IsDead => _health != null && _health.IsDead;

        void Update()
        {
            if (_faced == null) return;
            Vector3 direction = _faced.position - transform.position;
            direction.y = 0f;
            if (IsDead || direction.sqrMagnitude < 1e-4f)
            {
                _faced = null;
                return;
            }

            Quaternion target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, target) < FacingTolerance) _faced = null;
        }
    }
}
