using Harmont.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.AI
{
    /// <summary>
    /// Mort d'un PNJ (<see cref="NPCHealth"/>) : il lâche son arme, cesse de voir et de marcher, et son corps s'effondre
    /// (<see cref="Ragdoll"/>). Ses colliders de tir disparaissent : le cadavre a les siens et ne gêne personne.
    /// </summary>
    [RequireComponent(typeof(NPCHealth), typeof(Ragdoll))]
    public sealed class NPCDeath : MonoBehaviour
    {
        NPCHealth _health;
        Ragdoll _ragdoll;

        void Awake()
        {
            _health = GetComponent<NPCHealth>();
            _ragdoll = GetComponent<Ragdoll>();
        }

        void OnEnable() => _health.Changed += OnHealthChanged;

        void OnDisable() => _health.Changed -= OnHealthChanged;

        void OnHealthChanged(float value)
        {
            if (value > 0f || _ragdoll.IsActive) return;
            if (TryGetComponent(out NPCWeapon weapon)) weapon.Drop(); // avant l'arrêt : l'arme garde l'élan du PNJ
            // HostileStalkerAI s'arrête d'elle-même : elle doit encore juger de quel état il est mort.
            if (TryGetComponent(out NPCPerception perception)) perception.enabled = false;
            if (TryGetComponent(out NPCLocomotion locomotion)) locomotion.enabled = false;
            if (TryGetComponent(out BodyLean lean)) lean.enabled = false;
            if (TryGetComponent(out NavMeshAgent agent)) agent.enabled = false;
            if (TryGetComponent(out Collider body)) body.enabled = false;
            if (_health.HeadCollider != null) _health.HeadCollider.enabled = false;
            _ragdoll.Collapse(_health.LastHit);
        }
    }
}
