using Harmont.Combat;
using Harmont.Core;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>Ce que les mains font de l'arme (WeaponAimRig).</summary>
    public enum WeaponHold
    {
        /// <summary>Aucune arme, ou geste mené par l'animation (rechargement, lancer, coup reçu, mort).</summary>
        None,
        /// <summary>Arme portée hors visée.</summary>
        Carry,
        /// <summary>Visée ou tir : canon vers le point visé.</summary>
        Aim,
    }

    /// <summary>
    /// Transmet à l'Animator (AC_Player) la vitesse horizontale de PlayerMotor dans le repère du personnage, amortie
    /// (PlayerMotorConfig.animationDampTime), sans root motion. Les clips du blend tree sont placés à leur vitesse
    /// naturelle (m/s) ; pour que la foulée suive le déplacement réel, la vitesse s est répartie entre une position
    /// dans le blend tree m (MoveX/MoveY, même direction) et une cadence k (MoveSpeed), avec s = k × m :
    /// <list type="bullet">
    /// <item>s ≤ kmin·marche : k = kmin, mélange avec la pose d'idle ;</item>
    /// <item>jusqu'à kmax·marche : clips de marche purs (m = marche), k = s / marche ;</item>
    /// <item>jusqu'à la course : m glisse de la marche à la course, k revient à 1 ;</item>
    /// <item>au-delà : m = s, k = 1.</item>
    /// </list>
    /// Marche et course de la direction : ellipse par quadrant entre les 4 vitesses naturelles (écrites par Build Player).
    /// <para>
    /// Haut du corps (couche UpperBody, masquée aux bras, au buste et à la tête) : Aim et Charge suivent la visée et
    /// la charge de BoltThrower, Throw démarre le geste (BoltThrower.ThrowStarted) dont l'Animation Event lâche le
    /// boulon (AnimatorEventRelay → BoltThrower.ReleaseBolt). Le poids de la couche monte pendant la visée, la charge
    /// et le geste ; il règle aussi l'orientation du buste et de la tête vers le point visé (OnAnimatorIK).
    /// </para>
    /// <para>
    /// Coup reçu (DamageTaken) : trigger Hit de la couche UpperBody, au plus un par PlayerMotorConfig.hitMinInterval,
    /// jamais pendant un geste de lancer. Mort (PlayerDied) : le corps s’effondre (Ragdoll) en temps réel (le jeu est figé) et lâche
    /// son arme ; sans Ragdoll, Dead vrai joue l’état Die. La fin publie PlayerDeathAnimationEnded. Reprise (PV rendus par PlayerHealth) : Dead
    /// faux et retour immédiat à l'idle, debout.
    /// </para>
    /// <para>
    /// Armes (WeaponController) : Weapon suit le jeu d'animations de l'arme en main (WeaponData.AnimationSet), Fire
    /// part à chaque coup, Reload au début d'un rechargement ; la couche monte pendant le geste (tag WeaponAction)
    /// et l'Animation Event ReloadMagazine du clip remplit le chargeur (AnimatorEventRelay → WeaponController).
    /// Un coup reçu n'interrompt pas un rechargement. Arme en main sans viser : la couche reste pleine sur la pose
    /// de port (RifleCarry, PistolCarry), à l'arrêt comme en déplacement ; le buste ne s'oriente vers le point visé qu'en visée,
    /// en charge, pendant un geste ou un coup reçu. Arme en main, seule la tête suit le point visé par OnAnimatorIK :
    /// le buste et les bras sont orientés par WeaponAimRig, selon Hold, pour aligner le canon.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(100)] // après PlayerMotor
    public sealed class PlayerAnimator : MonoBehaviour
    {
        public const string UpperBodyLayer = "UpperBody";
        public const string ThrowState = "Throw";
        public const string HitState = "Hit";
        public const string DieState = "Die";
        public const string PistolFireState = "PistolFire";
        public const string PistolReloadState = "PistolReload";
        public const string RifleFireState = "RifleFire";
        public const string RifleReloadState = "RifleReload";
        public const string RifleCarryState = "RifleCarry";
        public const string PistolCarryState = "PistolCarry";
        /// <summary>Tag des états de tir et de rechargement de la couche UpperBody.</summary>
        public const string WeaponActionTag = "WeaponAction";
        const string IdleState = "Idle";
        const string AimState = "Aim";

        static readonly int MoveX = Animator.StringToHash("MoveX");
        static readonly int MoveY = Animator.StringToHash("MoveY");
        static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
        static readonly int AimParam = Animator.StringToHash("Aim");
        static readonly int ChargeParam = Animator.StringToHash("Charge");
        static readonly int ThrowParam = Animator.StringToHash("Throw");
        static readonly int ThrowStateHash = Animator.StringToHash(ThrowState);
        static readonly int HitParam = Animator.StringToHash("Hit");
        static readonly int DeadParam = Animator.StringToHash("Dead");
        static readonly int HitStateHash = Animator.StringToHash(HitState);
        static readonly int DieStateHash = Animator.StringToHash(DieState);
        static readonly int WeaponParam = Animator.StringToHash("Weapon");
        static readonly int FireParam = Animator.StringToHash("Fire");
        static readonly int ReloadParam = Animator.StringToHash("Reload");
        static readonly int PistolReloadHash = Animator.StringToHash(PistolReloadState);
        static readonly int RifleReloadHash = Animator.StringToHash(RifleReloadState);
        static readonly int RifleCarryHash = Animator.StringToHash(RifleCarryState);
        static readonly int PistolCarryHash = Animator.StringToHash(PistolCarryState);

        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerMotorConfig config;
        [SerializeField] Animator animator;
        [Header("Haut du corps")]
        [SerializeField] PlayerInputReader input;
        [SerializeField] BoltThrower thrower;
        [Tooltip("Relais des Animation Events et d'OnAnimatorIK, sur l'objet de l'Animator.")]
        [SerializeField] AnimatorEventRelay relay;
        [Tooltip("Vitesses naturelles des clips de marche (m/s) : x droite, y gauche, z avant, w arrière. Écrites par Build Player depuis AC_Player.")]
        [SerializeField] Vector4 walkSpeeds = Vector4.one;
        [Tooltip("Vitesses naturelles des clips de course (m/s), même ordre. Écrites par Build Player depuis AC_Player.")]
        [SerializeField] Vector4 runSpeeds = Vector4.one * 3f;
        [Header("Coup reçu et mort")]
        [Tooltip("PV du joueur : la reprise (PV rendus après la mort) remet le personnage debout.")]
        [SerializeField] PlayerHealth health;
        [Tooltip("Effondrement physique à la mort ; vide : clip Die.")]
        [SerializeField] Ragdoll ragdoll;
        [Tooltip("Arme en main, lâchée à la mort.")]
        [SerializeField] WeaponModels weaponModels;
        [Header("Armes")]
        [Tooltip("Arme en main : visée, tir et rechargement animés, chargeur rempli à l'Animation Event du rechargement.")]
        [SerializeField] WeaponController weapon;

        Vector2 _smoothed, _smoothVelocity;
        int _upperLayer = -1;
        float _upperWeight, _lookWeight, _weaponStance;
        float _lastHitTime = float.NegativeInfinity;
        bool _dead, _deathAnimationEnded;
        AnimatorUpdateMode _updateMode;
        AnimatorCullingMode _cullingMode;

        /// <summary>Poids courant de la couche UpperBody (0 sans visée, charge, geste ni arme en main).</summary>
        public float UpperBodyWeight => _upperWeight;
        /// <summary>Tenue courante de l'arme : guide WeaponAimRig.</summary>
        public WeaponHold Hold
        {
            get
            {
                if (_dead || !CarriesWeapon() || thrower.IsCharging || IsThrowing() || IsHit() || IsReloadAnimated())
                    return WeaponHold.None;
                return input.IsAiming || IsWeaponAction() ? WeaponHold.Aim : WeaponHold.Carry;
            }
        }
        /// <summary>
        /// Part des clips d'armes Mixamo dans la pose (0 : pose de port, construite avec la prise de Build Player).
        /// </summary>
        public float ClipGripWeight
        {
            get
            {
                if (_dead || !CarriesWeapon()) return 0f;
                float clip = ClipGrip(animator.GetCurrentAnimatorStateInfo(_upperLayer));
                if (animator.IsInTransition(_upperLayer))
                    clip = Mathf.Lerp(clip, ClipGrip(animator.GetNextAnimatorStateInfo(_upperLayer)),
                        animator.GetAnimatorTransitionInfo(_upperLayer).normalizedTime);
                return clip * _upperWeight;
            }
        }
        /// <summary>Instant (s) du clip de rechargement de l'arme en main ; faux hors rechargement ou s'il est interrompu.</summary>
        public bool TryGetReloadTime(out float seconds)
        {
            seconds = 0f;
            if (_dead || !CarriesWeapon()) return false;
            AnimatorStateInfo state = animator.IsInTransition(_upperLayer)
                ? animator.GetNextAnimatorStateInfo(_upperLayer) : animator.GetCurrentAnimatorStateInfo(_upperLayer);
            if (state.shortNameHash != (weapon.Weapon.AnimationSet == WeaponAnimationSet.Rifle ? RifleReloadHash : PistolReloadHash))
                return false;
            seconds = state.normalizedTime * state.length;
            return true;
        }
        /// <summary>Vrai en visée ou penché : le personnage fait face à la caméra.</summary>
        public bool FacesView => !_dead && motor.FacesView;
        /// <summary>Vrai de PlayerDied à la reprise.</summary>
        public bool IsDead => _dead;
        /// <summary>Vrai une fois l'état Die joué jusqu'au bout.</summary>
        public bool DeathAnimationEnded => _deathAnimationEnded;

        void Awake()
        {
            if (motor == null || config == null || animator == null)
            {
                Debug.LogError("[PlayerAnimator] Références manquantes.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            _upperLayer = animator.GetLayerIndex(UpperBodyLayer);
            if (_upperLayer < 0 || input == null || thrower == null || relay == null)
            {
                Debug.LogError("[PlayerAnimator] Haut du corps inactif : couche UpperBody, PlayerInputReader, "
                    + "BoltThrower et AnimatorEventRelay requis.", this);
                _upperLayer = -1;
            }
            if (health == null)
                Debug.LogError("[PlayerAnimator] PlayerHealth manquant : la reprise ne remettra pas le personnage debout.", this);
            if (weapon == null && _upperLayer >= 0)
                Debug.LogError("[PlayerAnimator] WeaponController manquant : armes non animées.", this);
        }

        bool WeaponsAnimated => _upperLayer >= 0 && weapon != null;

        void OnEnable()
        {
            EventBus.Subscribe<DamageTaken>(OnDamageTaken);
            EventBus.Subscribe<PlayerDied>(OnPlayerDied);
            if (health != null) health.Changed += OnHealthChanged;
            if (_upperLayer < 0) return;
            thrower.ThrowStarted += OnThrowStarted;
            relay.BoltReleased += thrower.ReleaseBolt;
            relay.AnimatorIK += OnAnimatorIK;
            if (!WeaponsAnimated) return;
            weapon.Fired += OnWeaponFired;
            weapon.ReloadStarted += OnReloadStarted;
            weapon.WeaponChanged += OnWeaponChanged;
            relay.MagazineLoaded += weapon.OnReloadAnimationEvent;
            OnWeaponChanged(weapon.Weapon);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<DamageTaken>(OnDamageTaken);
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
            if (health != null) health.Changed -= OnHealthChanged;
            if (_upperLayer < 0) return;
            thrower.ThrowStarted -= OnThrowStarted;
            relay.BoltReleased -= thrower.ReleaseBolt;
            relay.AnimatorIK -= OnAnimatorIK;
            if (!WeaponsAnimated) return;
            weapon.Fired -= OnWeaponFired;
            weapon.ReloadStarted -= OnReloadStarted;
            weapon.WeaponChanged -= OnWeaponChanged;
            relay.MagazineLoaded -= weapon.OnReloadAnimationEvent;
        }

        // ---------- Armes ----------

        void OnWeaponChanged(WeaponData data)
        {
            animator.ResetTrigger(FireParam);
            animator.ResetTrigger(ReloadParam);
            animator.SetInteger(WeaponParam, data != null ? (int)data.AnimationSet : (int)WeaponAnimationSet.None);
        }

        void OnWeaponFired() => animator.SetTrigger(FireParam);

        void OnReloadStarted() => animator.SetTrigger(ReloadParam);

        /// <summary>Vrai pendant un tir ou un rechargement de la couche UpperBody, ou s'il va commencer.</summary>
        bool IsWeaponAction() => WeaponsAnimated && (animator.GetBool(FireParam) || animator.GetBool(ReloadParam)
            || animator.GetCurrentAnimatorStateInfo(_upperLayer).IsTag(WeaponActionTag)
            || animator.GetNextAnimatorStateInfo(_upperLayer).IsTag(WeaponActionTag));

        /// <summary>Vrai si une arme animée est en main : pose de port hors visée.</summary>
        bool CarriesWeapon() => WeaponsAnimated && weapon.Weapon != null
            && weapon.Weapon.AnimationSet != WeaponAnimationSet.None;

        bool IsReloadAnimated() => WeaponsAnimated && (weapon.IsReloading || animator.GetBool(ReloadParam)
            || IsReloadState(animator.GetCurrentAnimatorStateInfo(_upperLayer))
            || IsReloadState(animator.GetNextAnimatorStateInfo(_upperLayer)));

        static bool IsReloadState(AnimatorStateInfo state) =>
            state.shortNameHash == PistolReloadHash || state.shortNameHash == RifleReloadHash;

        static float ClipGrip(AnimatorStateInfo state) =>
            state.shortNameHash == RifleCarryHash || state.shortNameHash == PistolCarryHash ? 0f : 1f;

        void OnThrowStarted() => animator.SetTrigger(ThrowParam);

        void Update()
        {
            if (_dead)
            {
                UpdateDeath();
                return;
            }
            UpdateLocomotion();
            if (_upperLayer >= 0)
                UpdateUpperBody();
        }

        // ---------- Coup reçu et mort ----------

        void OnDamageTaken(DamageTaken _)
        {
            if (_dead || _upperLayer < 0 || IsThrowing() || IsReloadAnimated()) return;
            if (Time.time - _lastHitTime < config.hitMinInterval) return;
            _lastHitTime = Time.time;
            animator.SetTrigger(HitParam);
        }

        // Le jeu est figé à la mort (timeScale 0) : l'Animator passe en temps réel et anime même hors caméra.
        void OnPlayerDied(PlayerDied _)
        {
            if (_dead) return;
            _dead = true;
            _deathAnimationEnded = false;
            if (ragdoll != null)
            {
                Collapse();
                return;
            }
            _updateMode = animator.updateMode;
            _cullingMode = animator.cullingMode;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.ResetTrigger(HitParam);
            animator.SetBool(DeadParam, true);
            if (_upperLayer >= 0)
            {
                _upperWeight = _lookWeight = 0f;
                animator.SetLayerWeight(_upperLayer, 0f);
            }
        }

        /// <summary>Le corps passe au ragdoll, qui tombe même jeu figé ; la capsule du joueur s’efface et l’arme est lâchée.</summary>
        void Collapse()
        {
            if (weaponModels != null) weaponModels.Drop(motor.Velocity);
            if (motor.TryGetComponent(out CharacterController body)) body.enabled = false;
            _upperWeight = _lookWeight = 0f;
            ragdoll.Collapse(health != null ? health.LastHit : default, true);
        }

        void EndDeathAnimation()
        {
            _deathAnimationEnded = true;
            EventBus.Publish(new PlayerDeathAnimationEnded());
        }

        void UpdateDeath()
        {
            if (_deathAnimationEnded) return;
            if (ragdoll != null)
            {
                if (ragdoll.IsSettled) EndDeathAnimation();
                return;
            }
            if (animator.IsInTransition(0)) return;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != DieStateHash || state.normalizedTime < 1f) return;
            EndDeathAnimation();
        }

        void OnHealthChanged(float value)
        {
            if (_dead && value > 0f) StandUp();
        }

        /// <summary>Reprise : Dead faux, idle et visée remis d'un coup (le joueur réapparaît au point de contrôle).</summary>
        void StandUp()
        {
            _dead = false;
            _deathAnimationEnded = false;
            if (ragdoll != null)
            {
                ragdoll.StandUp();
                if (weaponModels != null) weaponModels.PickUp();
                if (motor.TryGetComponent(out CharacterController body)) body.enabled = true;
            }
            else
            {
                animator.updateMode = _updateMode;
                animator.cullingMode = _cullingMode;
            }
            animator.SetBool(DeadParam, false);
            animator.ResetTrigger(HitParam);
            animator.ResetTrigger(ThrowParam);
            animator.ResetTrigger(FireParam);
            animator.ResetTrigger(ReloadParam);
            animator.Play(IdleState, 0, 0f);
            if (_upperLayer >= 0) animator.Play(AimState, _upperLayer, 0f);
            animator.Update(0f);
            _smoothed = _smoothVelocity = Vector2.zero;
            _lastHitTime = float.NegativeInfinity;
        }

        bool IsThrowing() => thrower.IsThrowPending
            || animator.GetCurrentAnimatorStateInfo(_upperLayer).shortNameHash == ThrowStateHash
            || animator.GetNextAnimatorStateInfo(_upperLayer).shortNameHash == ThrowStateHash;

        bool IsHit() => animator.GetBool(HitParam)
            || animator.GetCurrentAnimatorStateInfo(_upperLayer).shortNameHash == HitStateHash
            || animator.GetNextAnimatorStateInfo(_upperLayer).shortNameHash == HitStateHash;

        void UpdateUpperBody()
        {
            bool aiming = input.IsAiming;
            bool charging = thrower.IsCharging;
            animator.SetBool(AimParam, aiming);
            animator.SetBool(ChargeParam, charging);

            bool active = aiming || charging || IsThrowing() || IsHit() || IsWeaponAction();
            float step = Time.deltaTime / config.upperBodyBlendTime;
            _lookWeight = Mathf.MoveTowards(_lookWeight, active ? 1f : 0f, step);
            _upperWeight = Mathf.MoveTowards(_upperWeight, active || CarriesWeapon() ? 1f : 0f, step);
            _weaponStance = Mathf.MoveTowards(_weaponStance, CarriesWeapon() && !charging && !IsThrowing() ? 1f : 0f, step);
            animator.SetLayerWeight(_upperLayer, _upperWeight);
        }

        /// <summary>Buste (sans arme) et tête tournés vers le point visé, dans la mesure du poids de la couche.</summary>
        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != _upperLayer) return;
            if (_dead)
            {
                animator.SetLookAtWeight(0f);
                return;
            }
            float weight = Mathf.Min(_upperWeight, _lookWeight) * config.lookAtWeight;
            if (weight <= 0f || !thrower.TryGetAimPoint(out Vector3 target))
            {
                animator.SetLookAtWeight(0f);
                return;
            }
            animator.SetLookAtWeight(weight, config.lookAtBodyWeight * (1f - _weaponStance), config.lookAtHeadWeight, 0f, config.lookAtClamp);
            animator.SetLookAtPosition(target);
        }

        void UpdateLocomotion()
        {
            Vector3 velocity = motor.Velocity;
            velocity.y = 0f;
            Vector3 local = motor.transform.InverseTransformDirection(velocity);
            _smoothed = Vector2.SmoothDamp(_smoothed, new Vector2(local.x, local.z), ref _smoothVelocity,
                config.animationDampTime, Mathf.Infinity, Time.deltaTime);

            Vector2 move = _smoothed;
            float cadence = 1f;
            float speed = _smoothed.magnitude;
            if (speed > 1e-4f)
            {
                Vector2 dir = _smoothed / speed;
                cadence = Cadence(speed, Natural(walkSpeeds, dir), Natural(runSpeeds, dir),
                    config.animationMinCadence, config.animationMaxCadence);
                move = _smoothed / cadence;
            }
            animator.SetFloat(MoveX, move.x);
            animator.SetFloat(MoveY, move.y);
            animator.SetFloat(MoveSpeed, cadence);
        }

        /// <summary>Cadence k pour la vitesse <paramref name="speed"/> (position dans le blend tree = speed / k).</summary>
        internal static float Cadence(float speed, float walk, float run, float minCadence, float maxCadence)
        {
            maxCadence = Mathf.Clamp(maxCadence, 1f, run / walk);
            if (speed <= minCadence * walk)
                return minCadence;
            if (speed <= maxCadence * walk)
                return speed / walk;
            if (speed >= run)
                return 1f;
            float t = (speed - maxCadence * walk) / (run - maxCadence * walk);
            return speed / Mathf.Lerp(walk, run, t);
        }

        /// <summary>Vitesse naturelle dans la direction locale <paramref name="dir"/> (ellipse par quadrant).</summary>
        internal static float Natural(Vector4 speeds, Vector2 dir)
        {
            float rx = dir.x >= 0f ? speeds.x : speeds.y;
            float ry = dir.y >= 0f ? speeds.z : speeds.w;
            float a = dir.x / Mathf.Max(rx, 1e-3f);
            float b = dir.y / Mathf.Max(ry, 1e-3f);
            return 1f / Mathf.Sqrt(a * a + b * b);
        }
    }
}
