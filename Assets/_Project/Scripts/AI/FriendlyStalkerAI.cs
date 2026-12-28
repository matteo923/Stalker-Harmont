using Harmont.Audio;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Harmont.AI
{
    /// <summary>
    /// Stalker blessé qui demande de l'aide : le joueur qui le vise lui donne un des objets demandés
    /// (<see cref="FriendlyStalkerConfig"/>), gagne de la morale, puis reçoit un remerciement et un petit objet.
    /// Une seule fois ; si l'inventaire est plein, le cadeau reste à prendre. Mort, il ne demande plus rien.
    /// Visé avec une arme, il se tourne vers le joueur et supplie ; il ne prend rien sous la menace. Blessé par le joueur,
    /// il lui coûte de la morale, une seule fois, puis le fuit et ne demande plus rien ; tué net, il relève du seul
    /// <see cref="MoralWitness"/>. Acculé et visé, il supplie encore.
    /// Variante Désespéré (<see cref="FriendlyStalkerConfig.desperate"/>) : affamé, il braque le joueur qu'il détecte de près
    /// et exige l'objet. Le lui donner désamorce : il baisse son arme et se conduit ensuite comme un Stalker secouru.
    /// Refuser (laisser passer le délai, s'éloigner), le viser ou le blesser le rend hostile : <see cref="HostileStalkerAI"/>,
    /// inactive jusque-là, prend la main. Tant qu'il menace, il compte comme hostile pour la morale.
    /// Une reprise de partie, qui rend l'objet et la morale, le remet aussi dans l'état du point de contrôle.
    /// </summary>
    [RequireComponent(typeof(NPCHealth), typeof(NPCLocomotion))]
    public sealed class FriendlyStalkerAI : MonoBehaviour, IInteractable
    {
        const float RepathInterval = 0.5f;
        /// <summary>Écart (m) toléré entre une fin d'étape et la NavMesh.</summary>
        const float NavMeshReach = 4f;
        /// <summary>Une étape qui éloigne de moins que cela (m) n'en vaut pas la peine : acculé, il reste sur place.</summary>
        const float MinEscapeGain = 0.5f;
        /// <summary>Rapprochement maximal (m) du joueur en chemin, et détour maximal d'une étape (fois sa longueur).</summary>
        const float MaxApproach = 1f, MaxDetour = 2f;
        /// <summary>Distance (m) avant la fin d'une étape où il choisit la suivante, sans s'arrêter.</summary>
        const float LookAhead = 3f;
        /// <summary>Déplacement (m) du joueur qui fait choisir un autre chemin.</summary>
        const float ThreatShift = 2f;
        const int EscapeDirections = 12;
        /// <summary>Écart (m) toléré devant le joueur braqué avant de refaire un pas vers lui.</summary>
        const float StandoffMargin = 0.4f;

        [SerializeField] FriendlyStalkerConfig config;
        [Tooltip("Source du cri quand il braque le joueur ; Désespéré seulement.")]
        [SerializeField] AudioSource voice;

        NPCHealth _health;
        NPCLocomotion _locomotion;
        WeaponController _weapon; // arme du joueur
        Transform _attacker;
        NavMeshPath _path;
        Vector3 _escape, _fledFrom; // fin de l'étape en cours, et place du joueur quand elle fut choisie
        float _pleaUntil, _nextPathTime;
        CheckpointSystem _checkpoints;
        InventoryManager _visitor; // inventaire du joueur qui le vise : le prompt en dépend
        float _thanksUntil;
        bool _savedHelped, _savedGiftPending, _savedAttacked, _savedHostile;

        // Désespéré seulement.
        NPCPerception _perception;
        HostileStalkerAI _hostile;
        NPCWeapon _gun;
        Faction _peacefulFaction;
        float _holdupEnd, _aimedTime;

        /// <summary>Vrai une fois secouru : il ne demande plus rien.</summary>
        public bool Helped { get; private set; }
        /// <summary>Vrai si le cadeau attend une place dans l'inventaire du joueur.</summary>
        public bool GiftPending { get; private set; }
        /// <summary>Vrai une fois blessé par le joueur : il le fuit et ne demande plus rien.</summary>
        public bool Attacked { get; private set; }
        /// <summary>Vrai tant qu'il braque le joueur en attendant l'objet exigé.</summary>
        public bool HoldingUp { get; private set; }
        /// <summary>Vrai une fois le braquage refusé : <see cref="HostileStalkerAI"/> le dirige.</summary>
        public bool Hostile { get; private set; }
        /// <summary>Vrai tant qu'il supplie le joueur qui le vise ; jamais en pleine course.</summary>
        public bool Pleading => Time.time < _pleaUntil && !_health.IsDead && !_locomotion.IsMoving;
        public FriendlyStalkerConfig Config => config;

        public string Prompt
        {
            get
            {
                if (Pleading) return config.pleaText;
                if (Attacked || Hostile) return null;
                if (GiftPending) return string.Format(config.giftPendingFormat, GiftName);
                if (Helped) return IsThanking ? string.Format(config.thanksFormat, GiftName) : null;
                ItemData offered = FindOffer(_visitor);
                return offered != null ? string.Format(config.giveFormat, offered.DisplayName) : config.requestText;
            }
        }

        /// <summary>Vrai s'il est désespéré et n'a encore rien reçu.</summary>
        bool IsDesperate => config.desperate && !Helped;
        string GiftName => config.gift.item != null ? config.gift.item.DisplayName : string.Empty;
        bool IsThanking => Time.time < _thanksUntil;

        void Awake()
        {
            _health = GetComponent<NPCHealth>();
            _locomotion = GetComponent<NPCLocomotion>();
            _path = new NavMeshPath();
            _perception = GetComponent<NPCPerception>();
            _hostile = GetComponent<HostileStalkerAI>();
            _gun = GetComponent<NPCWeapon>();
            _peacefulFaction = _health.Faction;
            if (config != null && (config.desperate
                    ? _perception != null && _hostile != null && _gun != null && voice != null
                    : config.gift.item != null)) return;
            Debug.LogError("[FriendlyStalkerAI] Réglages, cadeau ou composants du Désespéré manquants (Tools/Harmont/Build Friendly Stalker).", this);
            enabled = false;
        }

        void OnEnable()
        {
            _health.Changed += OnHealthChanged;
            if (_weapon == null) _weapon = FindAnyObjectByType<WeaponController>();
            if (_checkpoints == null) _checkpoints = FindAnyObjectByType<CheckpointSystem>();
            if (_checkpoints == null) return;
            _checkpoints.Reached += OnCheckpointReached;
            _checkpoints.Restored += OnCheckpointRestored;
        }

        void OnDisable()
        {
            _health.Changed -= OnHealthChanged;
            EndHoldup();
            if (_checkpoints == null) return;
            _checkpoints.Reached -= OnCheckpointReached;
            _checkpoints.Restored -= OnCheckpointRestored;
        }

        void Update()
        {
            if (_health.IsDead || Hostile) return;
            if (IsDesperate)
            {
                UpdateDesperate();
                return;
            }
            if (Attacked && _attacker != null) UpdateFlee();
            if (IsAimedAt()) _pleaUntil = Time.time + config.pleaHold;
            if (Pleading && _weapon != null) FaceTowards(_weapon.transform.position);
        }

        /// <summary>Braque le joueur détecté de près, puis avance sur lui en attendant l'objet, un refus ou une menace.</summary>
        void UpdateDesperate()
        {
            bool visible = _perception.CanSeePlayer;
            Vector3 player = _perception.LastSeenPosition ?? transform.position;
            float distance = FlatDistance(transform.position, player);
            if (!HoldingUp)
            {
                if (visible && _perception.HasDetectedPlayer && distance <= config.holdupDistance) BeginHoldup();
                return;
            }

            _aimedTime = IsAimedAt() ? _aimedTime + Time.deltaTime : 0f;
            if (Time.time >= _holdupEnd || visible && distance > config.holdupLeaveDistance
                || _aimedTime > config.holdupAimGrace)
            {
                BecomeHostile();
                return;
            }
            if (!visible) return; // il garde en joue l'endroit où il l'a perdu, jusqu'à la fin du délai
            _locomotion.AimAt(_perception.LastSeenBodyPoint);
            Approach(player, distance);
        }

        /// <summary>Vient, arme pointée, à portée de main du joueur : la demande ne s'affiche que de près.</summary>
        void Approach(Vector3 player, float distance)
        {
            if (distance <= config.holdupStandoff + StandoffMargin)
            {
                if (_locomotion.IsMoving && distance <= config.holdupStandoff) _locomotion.Stop();
                return;
            }
            if (Time.time < _nextPathTime) return;
            _nextPathTime = Time.time + RepathInterval;
            Vector3 away = transform.position - player;
            away.y = 0f;
            _locomotion.MoveTo(player + away.normalized * config.holdupStandoff);
        }

        void BeginHoldup()
        {
            HoldingUp = true;
            _health.Faction = Faction.Hostile; // se défendre contre lui n'est pas un meurtre
            _holdupEnd = Time.time + config.holdupPatience;
            _aimedTime = 0f;
            _nextPathTime = 0f;
            voice.PlayOneShot(PlaceholderAudio.Get(PlaceholderSound.Shout));
        }

        /// <summary>Baisse son arme et redevient inoffensif.</summary>
        void EndHoldup()
        {
            if (!HoldingUp) return;
            HoldingUp = false;
            _health.Faction = _peacefulFaction;
            _locomotion.StopAiming();
            _locomotion.Stop();
        }

        void BecomeHostile()
        {
            EndHoldup();
            Hostile = true;
            _health.Faction = Faction.Hostile;
            _hostile.enabled = true;
        }

        /// <summary>Vrai si le joueur tient en joue ce PNJ : arme levée et corps sous le réticule, sans obstacle.</summary>
        bool IsAimedAt()
        {
            if (_weapon == null || !_weapon.isActiveAndEnabled || !_weapon.HasWeapon || !_weapon.IsAiming
                || _weapon.ViewCamera == null) return false;
            Ray center = _weapon.ViewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            int mask = ~(1 << _weapon.gameObject.layer); // la caméra est derrière le joueur
            return Physics.Raycast(center, out RaycastHit hit, config.pleaRange, mask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<FriendlyStalkerAI>() == this;
        }

        /// <summary>Tourne le corps sans <see cref="NPCLocomotion.AimAt"/>, qui lèverait son arme sur le joueur.</summary>
        void FaceTowards(Vector3 point)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                config.pleaTurnSpeed * Time.deltaTime);
        }

        void OnHealthChanged(float health)
        {
            GameObject attacker = _health.LastAttacker;
            if (health <= 0f) HoldingUp = false; // la faction reste : mort en menaçant, il n'est pas un innocent
            if (health <= 0f || Hostile || attacker == null || attacker.GetComponentInParent<PlayerMotor>() == null) return;
            if (IsDesperate)
            {
                if (!HoldingUp) LoseWoundMoral(); // pas encore menaçant
                BecomeHostile();
                return;
            }
            _attacker = attacker.transform;
            _nextPathTime = 0f;
            if (Attacked) return;
            Attacked = true;
            _pleaUntil = 0f;
            LoseWoundMoral();
        }

        void LoseWoundMoral()
        {
            if (MoralManager.Instance != null)
                MoralManager.Instance.ModifyMoral(-config.woundMoralLoss, config.woundMoralReason);
        }

        /// <summary>Court d'étape en étape jusqu'à être assez loin du joueur, et repart s'il se rapproche.</summary>
        void UpdateFlee()
        {
            Vector3 threat = _attacker.position;
            if (Time.time < _nextPathTime || FlatDistance(transform.position, threat) >= config.fleeDistance) return;
            if (_locomotion.IsMoving && FlatDistance(transform.position, _escape) > LookAhead
                && FlatDistance(threat, _fledFrom) <= ThreatShift) return;

            _nextPathTime = Time.time + RepathInterval;
            _fledFrom = threat;
            if (TryGetEscape(threat, out Vector3 escape) && _locomotion.MoveTo(escape, NPCGait.Run)) _escape = escape;
        }

        /// <summary>Fin d'étape la plus éloignée du joueur, par un chemin sans long détour ni passage près de lui ; faux si acculé.</summary>
        bool TryGetEscape(Vector3 threat, out Vector3 escape)
        {
            Vector3 from = transform.position;
            escape = from;
            float distance = FlatDistance(from, threat), best = distance + MinEscapeGain;
            for (int i = 0; i < EscapeDirections; i++)
            {
                Vector3 target = from + Quaternion.Euler(0f, i * 360f / EscapeDirections, 0f) * Vector3.forward * config.fleeStep;
                if (!NavMesh.SamplePosition(target, out NavMeshHit hit, NavMeshReach, NavMesh.AllAreas)) continue;
                float reached = FlatDistance(hit.position, threat);
                if (reached <= best || !IsSafePath(hit.position, threat, distance - MaxApproach)) continue;
                best = reached;
                escape = hit.position;
            }
            return escape != from;
        }

        bool IsSafePath(Vector3 destination, Vector3 threat, float minDistance)
        {
            if (!NavMesh.CalculatePath(transform.position, destination, NavMesh.AllAreas, _path)
                || _path.status != NavMeshPathStatus.PathComplete) return false;
            Vector3[] corners = _path.corners;
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
            {
                if (FlatDistance(corners[i], threat) < minDistance) return false;
                length += Vector3.Distance(corners[i - 1], corners[i]);
            }
            return length <= config.fleeStep * MaxDetour;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        public bool CanInteract(GameObject interactor)
        {
            if (!isActiveAndEnabled || _health.IsDead || Hostile) return false;
            _visitor = interactor != null ? interactor.GetComponentInParent<InventoryManager>() : null;
            return _visitor != null && (Pleading || !Attacked && (!Helped || GiftPending || IsThanking));
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor) || Pleading) return;
            if (!Helped)
            {
                ItemData offered = FindOffer(_visitor);
                if (offered == null || !_visitor.Remove(offered)) return;
                EndHoldup();
                Helped = true;
                GiftPending = config.gift.item != null;
                if (!GiftPending) _thanksUntil = Time.time + config.thanksDuration;
                if (MoralManager.Instance != null)
                    MoralManager.Instance.ModifyMoral(config.moralGain, config.moralReason);
            }
            if (!GiftPending || !_visitor.TryAdd(config.gift.item, config.gift.amount)) return;
            GiftPending = false;
            _thanksUntil = Time.time + config.thanksDuration;
        }

        /// <summary>Premier objet demandé que possède <paramref name="inventory"/> ; null sinon.</summary>
        ItemData FindOffer(InventoryManager inventory)
        {
            if (inventory == null) return null;
            foreach (ItemData item in config.acceptedItems)
                if (inventory.Count(item) > 0) return item;
            return null;
        }

        void OnCheckpointReached(Checkpoint _)
        {
            _savedHelped = Helped;
            _savedGiftPending = GiftPending;
            _savedAttacked = Attacked;
            _savedHostile = Hostile;
        }

        void OnCheckpointRestored()
        {
            Helped = _savedHelped;
            GiftPending = _savedGiftPending;
            _thanksUntil = 0f;
            _pleaUntil = 0f;
            if (Attacked && !_savedAttacked) _locomotion.Stop();
            Attacked = _savedAttacked;
            EndHoldup();
            // Ranimé après être mort en menaçant : il avait gardé la faction de ce moment.
            if (!Hostile && !_health.IsDead) _health.Faction = _peacefulFaction;
            // Mort, ou en fuite après avoir lâché son arme, il ne peut plus braquer personne : il reste hostile.
            if (!Hostile || _savedHostile || _health.IsDead || !_gun.enabled) return;
            Hostile = false;
            _hostile.enabled = false; // baisse l'arme et s'arrête
            _health.Faction = _peacefulFaction;
        }
    }
}
