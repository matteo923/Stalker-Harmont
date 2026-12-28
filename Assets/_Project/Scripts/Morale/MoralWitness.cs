using Harmont.AI;
using Harmont.Core;
using Harmont.Player;
using UnityEngine;

namespace Harmont.Morale
{
    /// <summary>
    /// Témoin moral d'un PNJ : tué par le joueur alors qu'il est innocent (Neutre ou Amical), il lui coûte
    /// <see cref="MoralConfig.innocentKillLoss"/> de morale, sauf s'il a attaqué le premier : tir sur le joueur, même
    /// manqué, ou blessure infligée avant d'avoir été touché par lui. Riposter ne l'excuse donc pas d'être innocent.
    /// </summary>
    [RequireComponent(typeof(NPCHealth))]
    public sealed class MoralWitness : MonoBehaviour
    {
        NPCHealth _health;
        HostileStalkerAI _ai; // facultatif : ses tirs visent toujours le joueur
        PlayerHealth _player;
        bool _provoked;

        /// <summary>Vrai si le PNJ a attaqué le joueur avant que celui-ci ne le touche.</summary>
        public bool AttackedFirst { get; private set; }

        void Awake()
        {
            _health = GetComponent<NPCHealth>();
            _ai = GetComponent<HostileStalkerAI>();
        }

        void OnEnable()
        {
            _health.Changed += OnHealthChanged;
            if (_ai != null) _ai.Fired += OnAttack;
            EventBus.Subscribe<DamageTaken>(OnPlayerDamaged);
        }

        void OnDisable()
        {
            _health.Changed -= OnHealthChanged;
            if (_ai != null) _ai.Fired -= OnAttack;
            EventBus.Unsubscribe<DamageTaken>(OnPlayerDamaged);
        }

        /// <summary>Qui a frappé le premier ; rendu par une reprise au point de contrôle.</summary>
        internal (bool provoked, bool attackedFirst) Memory
        {
            get => (_provoked, AttackedFirst);
            set => (_provoked, AttackedFirst) = value;
        }

        void OnAttack()
        {
            if (!_provoked) AttackedFirst = true;
        }

        void OnPlayerDamaged(DamageTaken _)
        {
            if (_player == null) _player = FindAnyObjectByType<PlayerHealth>();
            if (_player != null && _player.LastHit.source == gameObject) OnAttack();
        }

        void OnHealthChanged(float health)
        {
            GameObject attacker = _health.LastAttacker;
            if (attacker == null || attacker.GetComponentInParent<PlayerMotor>() == null) return;
            _provoked = true;
            if (health > 0f || AttackedFirst || _health.Faction == Faction.Hostile) return;

            MoralManager moral = MoralManager.Instance;
            if (moral != null && moral.Config != null)
                moral.ModifyMoral(-moral.Config.innocentKillLoss, moral.Config.innocentKillReason);
        }
    }
}
