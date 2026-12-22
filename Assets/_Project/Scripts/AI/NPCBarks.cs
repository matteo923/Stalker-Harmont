using System;
using Harmont.Core;
using UnityEngine;

namespace Harmont.AI
{
    /// <summary>Réplique dite par un PNJ ; le HUD la sous-titre.</summary>
    public readonly struct BarkSpoken
    {
        public readonly GameObject speaker;
        public readonly NPCBarkSet set;
        public readonly NPCBarkSituation situation;
        public readonly string line;

        public BarkSpoken(GameObject speaker, NPCBarkSet set, NPCBarkSituation situation, string line)
        {
            this.speaker = speaker;
            this.set = set;
            this.situation = situation;
            this.line = line;
        }
    }

    /// <summary>Le PNJ se tait (mort ou désactivé) : sa réplique en cours s'interrompt.</summary>
    public readonly struct BarkSilenced
    {
        public readonly GameObject speaker;

        public BarkSilenced(GameObject speaker) => this.speaker = speaker;
    }

    /// <summary>
    /// Fait parler un PNJ quand il entre en alerte, au combat, en fuite (<see cref="HostileStalkerAI"/>,
    /// <see cref="FriendlyStalkerAI"/>) ou qu'il supplie : une réplique de son <see cref="NPCBarkSet"/>, publiée par
    /// <see cref="BarkSpoken"/>. Jamais deux fois de suite la même dans une situation, tous PNJ confondus : chacun
    /// retient la dernière dite. Une situation retrouvée pendant que sa réplique s'affiche encore ne relance rien.
    /// </summary>
    [RequireComponent(typeof(NPCHealth))]
    public sealed class NPCBarks : MonoBehaviour
    {
        [SerializeField] NPCBarkSet set;

        readonly string[] _lastLines = new string[Enum.GetValues(typeof(NPCBarkSituation)).Length];
        NPCHealth _health;
        HostileStalkerAI _hostile;
        FriendlyStalkerAI _friendly;
        NPCBarkSituation? _situation, _spoken; // en cours, et celle de sa dernière réplique
        float _spokenEnd;

        public NPCBarkSet Set => set;

        void Awake()
        {
            _health = GetComponent<NPCHealth>();
            _hostile = GetComponent<HostileStalkerAI>();
            _friendly = GetComponent<FriendlyStalkerAI>();
            if (set != null) return;
            Debug.LogError("[NPCBarks] Répliques manquantes (Tools/Harmont/Build NPC Stalker).", this);
            enabled = false;
        }

        void OnEnable() => EventBus.Subscribe<BarkSpoken>(OnBarkSpoken);

        void OnDisable()
        {
            EventBus.Unsubscribe<BarkSpoken>(OnBarkSpoken);
            _situation = null;
            Silence();
        }

        /// <summary>Après les Update des IA : l'état lu est celui de l'image.</summary>
        void LateUpdate()
        {
            if (_health.IsDead)
            {
                _situation = null;
                Silence();
                return;
            }
            NPCBarkSituation? current = CurrentSituation();
            if (current == _situation) return;
            _situation = current;
            if (current.HasValue) Speak(current.Value);
        }

        NPCBarkSituation? CurrentSituation()
        {
            if (_friendly != null && _friendly.isActiveAndEnabled && !_friendly.Hostile)
            {
                if (_friendly.Pleading) return NPCBarkSituation.Plea;
                return _friendly.Attacked ? NPCBarkSituation.Flee : null;
            }
            if (_hostile == null || !_hostile.isActiveAndEnabled) return null;
            return _hostile.State switch
            {
                HostileStalkerState.Alert => NPCBarkSituation.Alert,
                HostileStalkerState.Combat => NPCBarkSituation.Combat,
                HostileStalkerState.Flee => NPCBarkSituation.Flee,
                _ => null,
            };
        }

        void Speak(NPCBarkSituation situation)
        {
            if (_spoken == situation && Time.time < _spokenEnd) return;
            string line = set.Pick(situation, _lastLines[(int)situation]);
            if (string.IsNullOrEmpty(line)) return;
            _spoken = situation;
            _spokenEnd = Time.time + set.duration;
            EventBus.Publish(new BarkSpoken(gameObject, set, situation, line)); // il s'entend aussi
        }

        void Silence()
        {
            if (!_spoken.HasValue) return;
            _spoken = null;
            EventBus.Publish(new BarkSilenced(gameObject));
        }

        void OnBarkSpoken(BarkSpoken bark) => _lastLines[(int)bark.situation] = bark.line;
    }
}
