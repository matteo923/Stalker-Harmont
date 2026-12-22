using System;
using Harmont.Audio;
using Harmont.Combat;
using Harmont.Core;
using Harmont.Morale;
using Harmont.Player;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Harmont.AI
{
    /// <summary>États d'un Stalker hostile.</summary>
    public enum HostileStalkerState
    {
        Patrol,
        Alert,
        Combat,
        Flee,
    }

    /// <summary>Étape d'une ronde : où aller, et combien de temps y rester.</summary>
    [Serializable]
    public struct PatrolPoint
    {
        public Transform point;
        [Tooltip("Secondes d'arrêt une fois sur place.")]
        [Min(0f)] public float pause;
    }

    /// <summary>
    /// Machine à états d'un Stalker hostile, déplacé par <see cref="NPCLocomotion"/>. Patrol : il marche d'un point de
    /// ronde au suivant, marque la pause de chacun, puis repart du premier après le dernier. Un point hors d'atteinte ou
    /// un passage bloqué ne l'arrête pas : il passe au suivant. Sans point de ronde, il ne donne aucun ordre.
    /// Alert : un bruit entendu ou le joueur détecté (<see cref="NPCPerception"/>) l'attire à la dernière position
    /// connue ; il fouille les alentours, puis reprend sa ronde au point interrompu. Tout nouvel indice le redirige.
    /// Combat : joueur détecté et en vue. Il crie, puis tire coup par coup en gardant ses distances ; la dispersion et
    /// le retard de sa visée laissent une chance à qui bouge. Joueur perdu de vue, il tient l'endroit en joue, puis
    /// passe en Alert. Une couverture libre à portée (<see cref="CoverPoint"/>) qui le cache du joueur prime sur les
    /// distances : il y court, s'y abrite, en sort d'un pas de côté, penché pour tirer, y revient, et la quitte dès qu'elle ne
    /// le cache plus. Flee : presque mort, il lâche son arme et court loin du joueur ou du dernier bruit, sans jamais
    /// reprendre le combat ; le joueur qui l'achève perd de la morale. Mort (<see cref="NPCHealth"/>), il n'agit plus.
    /// En escouade (<see cref="Squad"/>), il partage ses alertes et ne tire que si une place de tireur est libre.
    /// </summary>
    [RequireComponent(typeof(NPCLocomotion), typeof(NPCPerception))]
    public sealed class HostileStalkerAI : MonoBehaviour
    {
        /// <summary>Attente minimale (s) après un trajet manqué, pour ne pas chercher un chemin à chaque image.</summary>
        const float RetryDelay = 1f;
        /// <summary>Un PNJ en trajet qui avance de moins de <see cref="StuckDistance"/> m en ce temps (s) est bloqué.</summary>
        const float StuckTime = 3f;
        const float StuckDistance = 0.3f;
        /// <summary>Un indice à moins de cette distance (m) du précédent prolonge la recherche sans nouveau trajet.</summary>
        const float SameSpotDistance = 0.5f;
        /// <summary>Écart (m) toléré entre un indice (bruit contre un mur, tir à hauteur d'épaule) et la NavMesh.</summary>
        const float NavMeshReach = 4f;
        /// <summary>Hauteur (m) de départ des balles, à l'épaule : dans le corps, donc jamais derrière un mur collé.</summary>
        const float ShotHeight = 1.4f;
        /// <summary>Marge (m) des seuils de distance en combat, contre les allers-retours.</summary>
        const float DistanceMargin = 1.5f;
        const float RepathInterval = 0.5f;
        /// <summary>Un recul qui éloigne de moins que cela (m) n'en vaut pas la peine : dos au mur, il tient sa place.</summary>
        const float MinRetreatGain = 0.5f;
        static readonly float[] RetreatAngles = { 0f, 40f, -40f, 80f, -80f };
        /// <summary>En fuite, détour maximal d'une étape (fois sa longueur) et rapprochement maximal (m) du danger en chemin.</summary>
        const float MaxEscapeDetour = 2f;
        const float EscapeApproach = 1f;
        /// <summary>En fuite, distance (m) avant la fin d'une étape où il choisit la suivante, sans s'arrêter.</summary>
        const float EscapeLookAhead = 3f;
        /// <summary>En fuite, déplacement (m) du danger qui fait choisir un autre chemin.</summary>
        const float ThreatShift = 2f;

        /// <summary>Hauteurs (m) des yeux du joueur et de ceux du PNJ, debout.</summary>
        const float EyeHeight = 1.65f;
        /// <summary>Couverture plus loin que cela (m) : il y court, sinon il s'y replie en visant.</summary>
        const float RunToCoverDistance = 3f;
        /// <summary>Attente (s) avant de chercher une autre couverture quand le trajet vers la précédente a échoué.</summary>
        const float CoverRetryDelay = 3f;
        /// <summary>Part aléatoire des temps passés à l'abri et à découvert.</summary>
        const float CoverJitter = 0.25f;

        enum Spacing { Hold, Approach, Retreat }

        /// <summary>None : à découvert, sans couverture. Reach : en route vers elle. Hide : à l'abri. StepOut : pas de côté. Expose : à découvert pour tirer.</summary>
        enum CoverPhase { None, Reach, Hide, StepOut, Expose }

        [SerializeField] HostileStalkerConfig config;
        [Tooltip("Points de la ronde, dans l'ordre. Positions relevées au réveil.")]
        [SerializeField] PatrolPoint[] patrolPoints = Array.Empty<PatrolPoint>();
        [Tooltip("Source du cri.")]
        [SerializeField] AudioSource voice;

        NPCLocomotion _locomotion;
        NPCPerception _perception;
        NPCHealth _health;
        NPCWeapon _weapon;
        BodyLean _lean;
        Vector3[] _positions = Array.Empty<Vector3>(); // relevées : des points enfants du PNJ ne le suivent pas
        float[] _pauses = Array.Empty<float>();
        bool _travelling;
        float _resumeTime, _progressTime;
        Vector3 _progressPosition;
        float _clueTime = float.NegativeInfinity; // instant du dernier indice suivi : les plus anciens sont ignorés
        bool _searching;
        float _searchEnd;
        Vector3 _searchCenter;
        Spacing _spacing;
        Vector3 _targetPosition, _aimPoint, _pathTarget; // joueur (pieds), point visé en retard sur lui, joueur au dernier trajet
        float _loseSightTime, _nextShotTime, _nextPathTime;
        CoverPoint _cover;
        CoverPhase _coverPhase;
        bool _runToCover, _seenFromCover;
        float _nextCoverCheck, _coverPhaseEnd;
        NavMeshPath _path;
        Vector3 _threat, _escape; // en fuite : danger, et fin de l'étape en cours

        /// <summary>Levé au cri d'entrée en combat.</summary>
        public event Action Shouted;
        /// <summary>Levé à chaque coup tiré.</summary>
        public event Action Fired;

        public HostileStalkerState State { get; private set; } = HostileStalkerState.Patrol;
        /// <summary>Indice du point de ronde visé, ou du prochain pendant une pause.</summary>
        public int PatrolIndex { get; private set; }
        /// <summary>Position de l'indice suivi en Alert.</summary>
        public Vector3 AlertPosition { get; private set; }
        /// <summary>Couverture réservée en combat ; null s'il se bat sans.</summary>
        public CoverPoint Cover => _cover;
        /// <summary>Vrai s'il est arrivé à sa couverture et s'y cache.</summary>
        public bool IsInCover => _coverPhase == CoverPhase.Hide;

        /// <summary>Son escouade, qui se déclare elle-même ; null s'il est seul.</summary>
        public Squad Squad { get; internal set; }

        void Awake()
        {
            _locomotion = GetComponent<NPCLocomotion>();
            _perception = GetComponent<NPCPerception>();
            _health = GetComponent<NPCHealth>();
            _weapon = GetComponent<NPCWeapon>();
            _lean = GetComponent<BodyLean>();
            _path = new NavMeshPath();
            SetPatrol(patrolPoints);
            if (config != null && config.weapon != null && voice != null) return;
            Debug.LogError("[HostileStalkerAI] Réglages, arme ou voix manquants.", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (_health != null) _health.Changed += OnHealthChanged;
        }

        void OnDisable()
        {
            if (_health != null) _health.Changed -= OnHealthChanged;
            _locomotion.StopAiming();
            LeaveCover();
            ResumePatrol();
        }

        /// <summary>
        /// Remplace la ronde et la commence à son premier point, après l'alerte en cours s'il y en a une ; les points
        /// vides sont ignorés.
        /// </summary>
        public void SetPatrol(params PatrolPoint[] points)
        {
            patrolPoints = points ?? Array.Empty<PatrolPoint>();
            PatrolPoint[] valid = Array.FindAll(patrolPoints, p => p.point != null);
            _positions = Array.ConvertAll(valid, p => p.point.position);
            _pauses = Array.ConvertAll(valid, p => p.pause);
            PatrolIndex = 0;
            if (State == HostileStalkerState.Patrol) ResumePatrol();
        }

        /// <summary>Abandonne le trajet en cours et repart vers le point de ronde visé.</summary>
        void ResumePatrol()
        {
            StopTravel();
            _resumeTime = 0f;
            State = HostileStalkerState.Patrol;
        }

        void Update()
        {
            if (_health != null && _health.IsDead)
            {
                enabled = false;
                return;
            }
            if (State != HostileStalkerState.Flee && _health != null
                && _health.Current < _health.Max * config.fleeHealthRatio) EnterFlee();
            if (State is HostileStalkerState.Patrol or HostileStalkerState.Alert)
            {
                if (_perception.HasDetectedPlayer && _perception.CanSeePlayer) EnterCombat();
                else if (TryGetClue(out Vector3 clue))
                {
                    Investigate(clue);
                    ShareAlert(clue);
                }
            }
            switch (State)
            {
                case HostileStalkerState.Patrol:
                    UpdatePatrol();
                    break;
                case HostileStalkerState.Alert:
                    UpdateAlert();
                    break;
                case HostileStalkerState.Combat:
                    UpdateCombat();
                    break;
                case HostileStalkerState.Flee:
                    UpdateFlee();
                    break;
            }
        }

        void UpdatePatrol()
        {
            if (_positions.Length == 0) return;
            if (_travelling)
            {
                if (IsEnRoute()) return;
                EndTravel(_locomotion.HasArrived);
            }
            if (Time.time < _resumeTime) return;

            if (!Travel(_positions[PatrolIndex])) EndTravel(false);
        }

        void EndTravel(bool arrived)
        {
            float pause = _pauses[PatrolIndex];
            _resumeTime = Time.time + (arrived ? pause : Mathf.Max(pause, RetryDelay));
            PatrolIndex = (PatrolIndex + 1) % _positions.Length;
        }

        /// <summary>
        /// Indice plus récent que le dernier suivi : bruit entendu, ou joueur détecté. Un joueur seulement entrevu ne
        /// compte pas, sauf en fuite ; en vue et détecté, il prime sur les bruits.
        /// </summary>
        bool TryGetClue(out Vector3 position)
        {
            bool detected = (_perception.HasDetectedPlayer || State == HostileStalkerState.Flee)
                && _perception.LastSeenPosition.HasValue;
            bool seen = detected && _perception.LastSeenTime > _clueTime;
            bool heard = _perception.LastHeardPosition.HasValue && _perception.LastHeardTime > _clueTime
                && !(detected && _perception.CanSeePlayer);
            position = default;
            if (!seen && !heard) return false;

            bool useSight = seen && (!heard || _perception.LastSeenTime >= _perception.LastHeardTime);
            position = useSight ? _perception.LastSeenPosition.Value : _perception.LastHeardPosition.Value;
            _clueTime = useSight ? _perception.LastSeenTime : _perception.LastHeardTime;
            return true;
        }

        void ShareAlert(Vector3 position)
        {
            if (Squad != null) Squad.ShareAlert(this, position);
        }

        /// <summary>Alerte transmise par l'escouade : il y va, sauf mort, au combat ou en fuite, et ne la retransmet pas.</summary>
        public void ReceiveAlert(Vector3 position)
        {
            if (!isActiveAndEnabled || _health != null && _health.IsDead
                || State is HostileStalkerState.Combat or HostileStalkerState.Flee) return;
            _clueTime = Time.time; // prime sur ce qu'il a entendu jusque-là, dont le tir de l'allié qui la transmet
            Investigate(position);
        }

        void Investigate(Vector3 clue)
        {
            if (State == HostileStalkerState.Alert
                && (clue - AlertPosition).sqrMagnitude < SameSpotDistance * SameSpotDistance)
            {
                _searchEnd = Time.time + config.searchDuration;
                return;
            }
            State = HostileStalkerState.Alert;
            AlertPosition = clue;
            _searching = false;
            StopTravel();
            Travel(OnNavMesh(clue));
        }

        void UpdateAlert()
        {
            if (!_searching)
            {
                // Arrivé, bloqué ou position hors d'atteinte : il cherche là où il est.
                if (IsEnRoute()) return;
                _searching = true;
                _searchCenter = transform.position;
                _searchEnd = Time.time + config.searchDuration;
                _resumeTime = Time.time + config.searchPause;
            }
            if (Time.time >= _searchEnd)
            {
                ResumePatrol();
                return;
            }
            if (_travelling)
            {
                if (IsEnRoute()) return;
                _resumeTime = Time.time + config.searchPause;
            }
            if (Time.time < _resumeTime) return;

            // Endroit au hasard en ligne droite depuis le centre : jamais de détour derrière un mur.
            Vector2 offset = Random.insideUnitCircle.normalized * (config.searchRadius * Random.Range(0.5f, 1f));
            NavMesh.Raycast(_searchCenter, _searchCenter + new Vector3(offset.x, 0f, offset.y), out NavMeshHit edge,
                NavMesh.AllAreas);
            if (!Travel(edge.position)) _resumeTime = Time.time + RetryDelay;
        }

        void EnterCombat()
        {
            State = HostileStalkerState.Combat;
            StopTravel();
            _spacing = Spacing.Hold;
            _nextCoverCheck = 0f;
            _aimPoint = _perception.LastSeenBodyPoint;
            _nextShotTime = Time.time + config.shoutToShotDelay;
            voice.PlayOneShot(config.shoutClip != null ? config.shoutClip : PlaceholderAudio.Get(PlaceholderSound.Shout));
            Shouted?.Invoke();
            ShareAlert(_perception.LastSeenPosition.Value);
        }

        void UpdateCombat()
        {
            bool visible = _perception.CanSeePlayer;
            if (visible)
            {
                _targetPosition = _perception.LastSeenPosition.Value;
                _loseSightTime = Time.time + config.loseSightDelay;
            }
            else if (_coverPhase is not (CoverPhase.None or CoverPhase.Expose))
            {
                // Il se cache de lui-même : le joueur n'est perdu que s'il reste introuvable une fois à découvert.
                _loseSightTime = Time.time + config.loseSightDelay;
            }
            else if (Time.time >= _loseSightTime)
            {
                // Indices antérieurs périmés ; un bruit entendu depuis le redirigera.
                _clueTime = Mathf.Max(_clueTime, _perception.LastSeenTime);
                _locomotion.StopAiming();
                LeaveCover();
                Investigate(_targetPosition);
                return;
            }

            Vector3 offset = _targetPosition - transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            UpdateCover(visible);
            if (_coverPhase == CoverPhase.None) KeepDistance(distance, visible);
            Aim(distance);
            bool canFire = _coverPhase is CoverPhase.None or CoverPhase.Expose; // sinon le mur prendrait les balles
            canFire &= visible && _locomotion.IsAiming && distance <= config.maxCombatDistance;
            if (!canFire)
            {
                if (Squad != null) Squad.ReleaseFire(this);
            }
            else if (Time.time >= _nextShotTime
                && (Squad == null || Squad.TryClaimFire(this, config.squadMaxShooters))) Fire();
        }

        /// <summary>Choisit une couverture, puis alterne abri et sortie tant qu'elle le cache du joueur.</summary>
        void UpdateCover(bool visible)
        {
            if (_coverPhase != CoverPhase.None && _cover == null) LeaveCover(); // détruite
            if (Time.time >= _nextCoverCheck)
            {
                _nextCoverCheck = Time.time + RepathInterval;
                if (_coverPhase != CoverPhase.None && !IsUsable(_cover, DistanceMargin)) LeaveCover();
                if (_coverPhase == CoverPhase.None && visible) TakeCover();
            }

            switch (_coverPhase)
            {
                case CoverPhase.Reach:
                    if (IsEnRoute()) return;
                    if (_locomotion.HasArrived) BeginCoverPhase(CoverPhase.Hide, config.coverHideDuration);
                    else AbandonCover();
                    break;
                case CoverPhase.Hide:
                    if (Time.time < _coverPhaseEnd) return;
                    if (!TryGetPeek(_cover, out Vector3 peek, out int side) || !Travel(peek))
                    {
                        AbandonCover();
                        return;
                    }
                    _coverPhase = CoverPhase.StepOut;
                    _locomotion.Lean = side;
                    _seenFromCover = false;
                    _nextShotTime = Mathf.Max(_nextShotTime, Time.time + config.aimTime);
                    break;
                case CoverPhase.StepOut:
                    _seenFromCover |= visible;
                    if (IsEnRoute()) return;
                    if (_locomotion.HasArrived) BeginCoverPhase(CoverPhase.Expose, config.coverExposeDuration);
                    else AbandonCover();
                    break;
                case CoverPhase.Expose:
                    _seenFromCover |= visible;
                    if (Time.time < _coverPhaseEnd) return;
                    // Joueur parti : inutile de se recacher, il le guette puis passe en alerte.
                    if (_seenFromCover) ReturnToCover();
                    else LeaveCover();
                    break;
            }
        }

        void BeginCoverPhase(CoverPhase phase, float duration)
        {
            _runToCover = false; // la suite se fait en visant
            _coverPhase = phase;
            _coverPhaseEnd = Time.time + duration * (1f + Random.Range(-CoverJitter, CoverJitter));
        }

        /// <summary>Réserve la couverture utilisable au trajet le plus court, et part vers elle.</summary>
        void TakeCover()
        {
            CoverPoint best = null;
            float shortest = config.coverSearchDistance;
            Vector3 fromTarget = transform.position - _targetPosition;
            foreach (CoverPoint cover in CoverPoint.All)
            {
                // Le vol d'oiseau, moins coûteux que le reste, écarte d'abord les trop lointaines ; jamais au-delà du joueur.
                if (!cover.IsFreeFor(this) || Vector3.Distance(transform.position, cover.transform.position) >= shortest
                    || Vector3.Dot(fromTarget, cover.transform.position - _targetPosition) <= 0f
                    || !IsUsable(cover, 0f)) continue;
                float length = PathLength(cover.transform.position);
                if (length >= shortest) continue;
                shortest = length;
                best = cover;
            }
            if (best == null || !best.TryClaim(this)) return;
            _cover = best;
            _spacing = Spacing.Hold;
            _runToCover = shortest > RunToCoverDistance;
            ReturnToCover();
        }

        void ReturnToCover()
        {
            StopTravel();
            _locomotion.Lean = 0f;
            _coverPhase = CoverPhase.Reach;
            if (!Travel(_cover.transform.position)) AbandonCover();
        }

        void LeaveCover()
        {
            if (_coverPhase == CoverPhase.None) return;
            if (_cover != null) _cover.Release(this);
            _cover = null;
            _coverPhase = CoverPhase.None;
            _locomotion.Lean = 0f;
            _runToCover = false;
            StopTravel();
        }

        /// <summary>Quitte une couverture inaccessible, sans la reprendre aussitôt.</summary>
        void AbandonCover()
        {
            LeaveCover();
            _nextCoverCheck = Time.time + CoverRetryDelay;
        }

        /// <summary>Vrai si la couverture cache du joueur, à distance de combat, et permet de se découvrir pour lui tirer dessus.</summary>
        bool IsUsable(CoverPoint cover, float margin)
        {
            Vector3 offset = cover.transform.position - _targetPosition;
            offset.y = 0f;
            float distance = offset.magnitude;
            return cover.IsFreeFor(this)
                && distance >= config.minCombatDistance - margin && distance <= config.maxCombatDistance
                && cover.Hides(_targetPosition + Vector3.up * EyeHeight, _perception.Occluders)
                && TryGetPeek(cover, out _, out _);
        }

        /// <summary>Endroit où se découvrir en se penchant, à portée de tir du joueur, et de quel côté.</summary>
        bool TryGetPeek(CoverPoint cover, out Vector3 peek, out int side)
        {
            if (!cover.TryGetPeek(_perception.LastSeenBodyPoint, EyeHeight, ShotHeight, _perception.Occluders,
                    _lean != null ? _lean.Config : null, out peek, out side)) return false;
            Vector3 offset = peek - _targetPosition;
            offset.y = 0f;
            return offset.magnitude <= config.maxCombatDistance;
        }

        /// <summary>Longueur du trajet à pied ; infinie si la destination est hors d'atteinte.</summary>
        float PathLength(Vector3 destination)
        {
            if (!NavMesh.CalculatePath(transform.position, destination, NavMesh.AllAreas, _path)
                || _path.status != NavMeshPathStatus.PathComplete) return float.PositiveInfinity;
            Vector3[] corners = _path.corners;
            float length = 0f;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        /// <summary>Reste entre les distances minimale et maximale : approche jusqu'au milieu, ou recule en visant.</summary>
        void KeepDistance(float distance, bool visible)
        {
            float min = config.minCombatDistance, max = config.maxCombatDistance;
            Spacing previous = _spacing;
            if (distance < min) _spacing = Spacing.Retreat;
            else if (distance > max) _spacing = Spacing.Approach;
            else if (_spacing == Spacing.Retreat && distance >= Mathf.Min(min + DistanceMargin, max)
                || _spacing == Spacing.Approach && visible && distance <= (min + max) * 0.5f) _spacing = Spacing.Hold;

            if (_spacing != previous)
            {
                StopTravel();
                _nextPathTime = 0f;
            }
            if (_spacing == Spacing.Hold || Time.time < _nextPathTime) return;
            bool targetMoved = (_targetPosition - _pathTarget).sqrMagnitude > 1f;
            if (_travelling && _locomotion.IsMoving && !targetMoved) return;

            _nextPathTime = Time.time + RepathInterval;
            _pathTarget = _targetPosition;
            if (_spacing == Spacing.Approach) Travel(OnNavMesh(_targetPosition));
            else if (TryGetRetreat(_targetPosition, config.minCombatDistance + 2f * DistanceMargin - distance,
                out Vector3 retreat)) Travel(retreat);
            else StopTravel();
        }

        /// <summary>Endroit en ligne droite, à <paramref name="step"/> m au plus, le plus loin possible du danger, à l'opposé de lui ou de biais.</summary>
        bool TryGetRetreat(Vector3 threat, float step, out Vector3 position)
        {
            Vector3 from = transform.position, away = from - threat;
            away.y = 0f;
            float distance = away.magnitude;
            away = distance > 0.01f ? away / distance : -transform.forward;
            float best = distance + MinRetreatGain;
            position = from;
            foreach (float angle in RetreatAngles)
            {
                NavMesh.Raycast(from, from + Quaternion.Euler(0f, angle, 0f) * away * step, out NavMeshHit edge,
                    NavMesh.AllAreas);
                float reached = FlatDistance(edge.position, threat);
                if (!float.IsFinite(reached) || reached <= best) continue;
                best = reached;
                position = edge.position;
            }
            return position != from;
        }

        /// <summary>Tient le joueur en joue, avec un retard ; trop loin de lui ou de sa couverture, il baisse l'arme pour courir.</summary>
        void Aim(float distance)
        {
            float follow = config.aimLag > 0f ? 1f - Mathf.Exp(-Time.deltaTime / config.aimLag) : 1f;
            _aimPoint = Vector3.Lerp(_aimPoint, _perception.LastSeenBodyPoint, follow);

            bool wasAiming = _locomotion.IsAiming;
            if (_runToCover && _coverPhase == CoverPhase.Reach
                || distance > config.maxCombatDistance + (wasAiming ? DistanceMargin : 0f))
            {
                _locomotion.StopAiming();
                _locomotion.Gait = NPCGait.Run;
                return;
            }
            if (!wasAiming) _nextShotTime = Mathf.Max(_nextShotTime, Time.time + config.aimTime);
            _locomotion.AimAt(_aimPoint);
        }

        void Fire()
        {
            WeaponData weapon = config.weapon;
            float rate = config.shotsPerMinute
                * (weapon.Balance != null ? weapon.Balance.FireRateMultiplier(CombatSide.Enemy) : 1f);
            float interval = 60f / rate * (1f + Random.Range(-config.shotIntervalJitter, config.shotIntervalJitter));
            _nextShotTime = Time.time + Mathf.Max(interval, weapon.SecondsPerShotFor(CombatSide.Enemy));

            Vector3 origin = transform.position + Vector3.up * ShotHeight;
            if (_lean != null) origin = _lean.LeanPoint(origin);
            Vector3 direction = WeaponController.Spread((_aimPoint - origin).normalized, Vector3.up, config.spreadDegrees);
            if (gameObject.scene.GetPhysicsScene().Raycast(origin, direction, out RaycastHit hit, weapon.Range,
                    config.shotMask, QueryTriggerInteraction.Ignore))
            {
                if (_weapon != null) _weapon.PlayImpact(hit);
                hit.collider.GetComponentInParent<IDamageable>()?.TakeDamage(
                    new DamageInfo(weapon.DamageFor(CombatSide.Enemy), DamageType.Physical, gameObject, hit.point));
            }

            _clueTime = Time.time; // il entend son propre tir : pas un indice
            EventBus.Publish(new GunshotFired(origin));
            if (weapon.NoiseRadius > 0f) EventBus.Publish(new NoiseEmitted(origin, weapon.NoiseRadius));
            _locomotion.PlayFire();
            if (_weapon != null) _weapon.PlayShot();
            Fired?.Invoke();
            ShareAlert(_targetPosition);
        }

        /// <summary>Lâche son arme et fuit l'auteur du dernier coup, à défaut le joueur combattu.</summary>
        void EnterFlee()
        {
            _threat = _health.LastAttacker != null ? _health.LastAttacker.transform.position
                : State == HostileStalkerState.Combat ? _targetPosition
                : transform.position + transform.forward;
            _locomotion.StopAiming();
            LeaveCover();
            StopTravel();
            if (_weapon != null) _weapon.Drop();
            _nextPathTime = 0f;
            State = HostileStalkerState.Flee;
        }

        /// <summary>Court d'étape en étape jusqu'à être assez loin du danger ; s'y arrête tant que rien ne l'inquiète.</summary>
        void UpdateFlee()
        {
            if (TryGetClue(out Vector3 clue)) _threat = clue;
            bool enRoute = IsEnRoute();
            if (Time.time < _nextPathTime || FlatDistance(transform.position, _threat) >= config.fleeDistance) return;
            if (enRoute && FlatDistance(transform.position, _escape) > EscapeLookAhead
                && FlatDistance(_threat, _pathTarget) <= ThreatShift) return;

            _nextPathTime = Time.time + RepathInterval;
            _pathTarget = _threat;
            if (!TryGetEscape(out _escape) && !TryGetRetreat(_threat, config.fleeStep, out _escape)) return; // acculé
            if (Travel(_escape)) _locomotion.Gait = NPCGait.Run;
        }

        /// <summary>Fin d'étape la plus éloignée du danger, par un chemin sans long détour ni passage près de lui.</summary>
        bool TryGetEscape(out Vector3 position)
        {
            Vector3 from = transform.position, away = from - _threat;
            away.y = 0f;
            float distance = away.magnitude;
            away = distance > 0.01f ? away / distance : -transform.forward;
            float best = distance + MinRetreatGain;
            position = from;
            foreach (float angle in RetreatAngles)
            {
                Vector3 target = from + Quaternion.Euler(0f, angle, 0f) * away * config.fleeStep;
                if (!NavMesh.SamplePosition(target, out NavMeshHit hit, NavMeshReach, NavMesh.AllAreas)) continue;
                float reached = FlatDistance(hit.position, _threat);
                if (reached <= best || PathLength(hit.position) > config.fleeStep * MaxEscapeDetour
                    || Array.Exists(_path.corners, c => FlatDistance(c, _threat) < distance - EscapeApproach)) continue;
                best = reached;
                position = hit.position;
            }
            return position != from;
        }

        /// <summary>Achevé en fuite par le joueur : sa morale baisse.</summary>
        void OnHealthChanged(float health)
        {
            if (health > 0f || State != HostileStalkerState.Flee || _health.LastAttacker == null
                || _health.LastAttacker.GetComponentInParent<PlayerMotor>() == null) return;
            if (MoralManager.Instance != null)
                MoralManager.Instance.ModifyMoral(-config.fleeingKillMoralLoss, config.fleeingKillReason);
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        static Vector3 OnNavMesh(Vector3 position) =>
            NavMesh.SamplePosition(position, out NavMeshHit hit, NavMeshReach, NavMesh.AllAreas) ? hit.position : position;

        void StopTravel()
        {
            if (_travelling) _locomotion.Stop();
            _travelling = false;
        }

        /// <summary>Part à pied ; faux si le trajet est impossible.</summary>
        bool Travel(Vector3 destination)
        {
            _travelling = _locomotion.MoveTo(destination);
            _progressTime = Time.time;
            _progressPosition = transform.position;
            return _travelling;
        }

        /// <summary>Vrai tant que le trajet avance ; sinon il est clos, un passage bloqué étant abandonné.</summary>
        bool IsEnRoute()
        {
            if (!_travelling) return false;
            if (_locomotion.IsMoving && !IsStuck()) return true;
            if (_locomotion.IsMoving) _locomotion.Stop();
            _travelling = false;
            return false;
        }

        bool IsStuck()
        {
            if ((transform.position - _progressPosition).sqrMagnitude > StuckDistance * StuckDistance)
            {
                _progressPosition = transform.position;
                _progressTime = Time.time;
            }
            return Time.time - _progressTime > StuckTime;
        }

#if UNITY_EDITOR
        /// <summary>Ronde du PNJ sélectionné : points reliés dans l'ordre, point visé en jaune ; en alerte, indice suivi en magenta ; en combat, ligne de visée et distances gardées en rouge, couverture prise en cyan ; en fuite, danger en blanc.</summary>
        void OnDrawGizmosSelected()
        {
            Vector3[] route = Application.isPlaying
                ? _positions
                : Array.ConvertAll(Array.FindAll(patrolPoints, p => p.point != null), p => p.point.position);
            for (int i = 0; i < route.Length; i++)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(route[i], route[(i + 1) % route.Length]);
                if (Application.isPlaying && i == PatrolIndex) Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(route[i], 0.25f);
            }
            if (State == HostileStalkerState.Combat)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(transform.position + Vector3.up * ShotHeight, _aimPoint);
                UnityEditor.Handles.color = Color.red;
                UnityEditor.Handles.DrawWireDisc(_targetPosition, Vector3.up, config.minCombatDistance);
                UnityEditor.Handles.DrawWireDisc(_targetPosition, Vector3.up, config.maxCombatDistance);
            }
            if (_cover != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(transform.position, _cover.transform.position);
            }
            if (State == HostileStalkerState.Flee)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawLine(transform.position, _threat);
                Gizmos.DrawWireSphere(_threat, 0.35f);
            }
            if (State != HostileStalkerState.Alert) return;
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(transform.position, AlertPosition);
            Gizmos.DrawWireSphere(AlertPosition, 0.35f);
        }
#endif
    }
}
