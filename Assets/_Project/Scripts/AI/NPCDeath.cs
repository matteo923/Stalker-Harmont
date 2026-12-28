using System.Collections.Generic;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Morale;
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

    /// <summary>PNJ vivant à un point de contrôle : ce qu'une reprise lui rend, qu'il soit mort depuis ou non.</summary>
    public sealed class LivingState
    {
        public Vector3 position;
        public Quaternion rotation;
        public float health;
        public Faction faction;
        /// <summary>Arme en main.</summary>
        public bool armed;
        /// <summary><see cref="HostileStalkerAI"/> active : faux pour un Désespéré encore paisible.</summary>
        public bool hostile;
        internal (bool provoked, bool attackedFirst) memory;
    }

    /// <summary>
    /// Mort d'un PNJ (<see cref="NPCHealth"/>) : il lâche son arme, cesse de voir et de marcher, et son corps s'effondre
    /// (<see cref="Ragdoll"/>). Ses colliders de tir disparaissent : le cadavre a les siens et ne gêne personne.
    /// <see cref="Restore"/> défait tout cela, à une reprise au point de contrôle.
    /// </summary>
    [RequireComponent(typeof(NPCHealth), typeof(Ragdoll))]
    public sealed class NPCDeath : MonoBehaviour
    {
        NPCHealth _health;
        Ragdoll _ragdoll;
        readonly List<Behaviour> _stopped = new(); // éteints par la mort, à rallumer
        readonly List<Collider> _removed = new();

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
            if (TryGetComponent(out NPCPerception perception)) Stop(perception);
            if (TryGetComponent(out NPCLocomotion locomotion)) Stop(locomotion);
            if (TryGetComponent(out BodyLean lean)) Stop(lean);
            if (TryGetComponent(out NavMeshAgent agent)) Stop(agent);
            if (TryGetComponent(out Collider body)) Remove(body);
            if (_health.HeadCollider != null) Remove(_health.HeadCollider);
            _ragdoll.Collapse(_health.LastHit);
        }

        void Stop(Behaviour behaviour)
        {
            if (!behaviour.enabled) return;
            behaviour.enabled = false;
            _stopped.Add(behaviour);
        }

        void Remove(Collider hitbox)
        {
            if (!hitbox.enabled) return;
            hitbox.enabled = false;
            _removed.Add(hitbox);
        }

        /// <summary>État du PNJ, pour <see cref="Restore"/> ; null s'il est mort.</summary>
        public LivingState CaptureLiving()
        {
            if (_health.IsDead) return null;
            return new LivingState
            {
                position = transform.position,
                rotation = transform.rotation,
                health = _health.Current,
                faction = _health.Faction,
                armed = TryGetComponent(out NPCWeapon weapon) && weapon.enabled,
                hostile = TryGetComponent(out HostileStalkerAI ai) && ai.enabled,
                memory = TryGetComponent(out MoralWitness witness) ? witness.Memory : default,
            };
        }

        /// <summary>
        /// Remet ce PNJ, mort ou vivant, dans l'état où il était au point de contrôle. Il a tout oublié de ce qui a suivi et
        /// reprend sa ronde.
        /// </summary>
        public void Restore(LivingState state)
        {
            if (_health.IsDead) _ragdoll.StandUp();
            else Forget();
            // L'agent d'un mort, encore éteint, se posera de lui-même à cette place.
            if (TryGetComponent(out NavMeshAgent agent) && agent.isActiveAndEnabled && agent.isOnNavMesh) agent.Warp(state.position);
            transform.SetPositionAndRotation(state.position, state.rotation);
            if (state.armed && TryGetComponent(out NPCWeapon weapon)) weapon.PickUp();
            foreach (Collider hitbox in _removed)
                if (hitbox != null) hitbox.enabled = true;
            for (int i = _stopped.Count - 1; i >= 0; i--) // l'agent d'abord : la marche s'en sert
                if (_stopped[i] != null) _stopped[i].enabled = true;
            _removed.Clear();
            _stopped.Clear();
            _health.Faction = state.faction;
            _health.Restore(state.health);
            if (TryGetComponent(out MoralWitness witness)) witness.Memory = state.memory;
            if (!TryGetComponent(out HostileStalkerAI ai)) return;
            ai.enabled = false; // oublie son combat, s'il n'a pas encore vu sa propre mort
            ai.enabled = state.hostile;
        }

        /// <summary>Vivant : oublie joueur, bruits et trajet, comme à l'extinction de ces composants.</summary>
        void Forget()
        {
            if (TryGetComponent(out NPCPerception perception) && perception.enabled)
            {
                perception.enabled = false;
                perception.enabled = true;
            }
            if (!TryGetComponent(out NPCLocomotion locomotion) || !locomotion.enabled) return;
            locomotion.enabled = false;
            locomotion.enabled = true;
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
