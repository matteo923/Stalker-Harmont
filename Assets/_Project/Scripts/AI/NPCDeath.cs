using Harmont.Combat;
using Harmont.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.AI
{
    /// <summary>Cadavre d'un PNJ, gardé d'une visite à l'autre de sa scène.</summary>
    public sealed class CorpseState
    {
        public Vector3 position;
        public Quaternion rotation;
        public Faction faction;
        public bool penalized;
        public RagdollPose pose;
        /// <summary>Arme au sol ; null s'il n'en avait pas.</summary>
        public Pose? weapon;
    }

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

        /// <summary>Corps et arme là où ils sont ; null s'il est vivant.</summary>
        public CorpseState CaptureCorpse()
        {
            if (!_health.IsDead) return null;
            return new CorpseState
            {
                position = transform.position,
                rotation = transform.rotation,
                faction = _health.Faction,
                penalized = TryGetComponent(out LootableCorpse corpse) && corpse.Penalized,
                pose = _ragdoll.CapturePose(),
                weapon = TryGetComponent(out NPCWeapon weapon) ? weapon.DroppedPose : null,
            };
        }

        /// <summary>Remet le PNJ, qui vient d'être chargé vivant, dans l'état de ce cadavre.</summary>
        public void RestoreCorpse(CorpseState state)
        {
            transform.SetPositionAndRotation(state.position, state.rotation);
            _health.Faction = state.faction; // elle a pu changer de son vivant
            if (TryGetComponent(out LootableCorpse corpse)) corpse.RestorePenalized(state.penalized);
            _ragdoll.SetPose(state.pose);
            _health.RestoreDead(); // tout s'arrête comme à sa mort, et le corps prend sa physique dans cette pose
            if (state.pose.settled) _ragdoll.Settle();
            if (state.weapon.HasValue && TryGetComponent(out NPCWeapon weapon)) weapon.PlaceDropped(state.weapon.Value);
        }
    }
}
