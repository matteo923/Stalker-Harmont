using Harmont.Audio;
using Harmont.Core;
using Harmont.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.UI
{
    /// <summary>
    /// Retour des dégâts : Volume global dédié créé à l'exécution (vignette rouge à chaque DamageTaken,
    /// cumulée puis estompée), puis sous le seuil de PV désaturation, vignette permanente et battement de coeur
    /// en boucle, croissants jusqu'à 0 PV. Tout disparaît quand les PV remontent (soin, reprise au point de contrôle).
    /// Chaque coup déclenche aussi une secousse CinemachineImpulse (écouteurs ajoutés aux CinemachineCamera)
    /// et une courte vibration manette, coupées net en pause, hors jeu et à la mort.
    /// Active le post-traitement de la caméra principale. Intensité globale : FeedbackConfig.intensity.
    /// </summary>
    public sealed class DamageFeedback : MonoBehaviour
    {
        [SerializeField] FeedbackConfig config;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerHealth health;

        GameObject _volumeGo;
        VolumeProfile _profile;
        Volume _volume;
        Vignette _vignette;
        ColorAdjustments _color;
        AudioSource _heartbeat;
        CinemachineImpulseSource _impulse;
        Gamepad _rumblePad;
        float _rumbleEnd;
        bool _playing = true;

        float _hit;
        float _low;
        float _lastHealth = -1f;

        /// <summary>Impulsion de coup en cours, 0..1.</summary>
        public float HitLevel => _hit;
        /// <summary>Niveau de l'effet PV bas (lissé), 0..1.</summary>
        public float LowHealthLevel => _low;

        void Awake()
        {
            if (health == null) health = FindAnyObjectByType<PlayerHealth>();
            if (config == null) config = ScriptableObject.CreateInstance<FeedbackConfig>();
            CreateVolume();
            CreateHeartbeat();
            CreateImpulseSource();
            EnableCameraPostProcessing();
            Apply();
        }

        void Start()
        {
            AddImpulseListeners();
            var state = FindAnyObjectByType<GameStateController>();
            if (state != null) _playing = state.Current == GameState.Playing;
        }

        void OnEnable()
        {
            EventBus.Subscribe<DamageTaken>(OnDamageTaken);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<PlayerDied>(OnPlayerDied);
            if (_volume != null) _volume.weight = 1f;
            if (health != null)
            {
                health.Changed += OnHealthChanged;
                _lastHealth = health.Current;
            }
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<DamageTaken>(OnDamageTaken);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
            StopShakeAndRumble();
            if (health != null) health.Changed -= OnHealthChanged;
            if (_volume != null) _volume.weight = 0f;
            if (_heartbeat != null) _heartbeat.Stop();
        }

        void OnDestroy()
        {
            if (_volumeGo != null) Destroy(_volumeGo);
            if (_profile != null) Destroy(_profile);
        }

        void OnDamageTaken(DamageTaken e)
        {
            float strength = Mathf.Clamp01(e.amount / config.damageForFullHit);
            _hit = Mathf.Clamp01(_hit + strength);
            if (!_playing || (health != null && health.IsDead)) return;
            Shake(strength * config.intensity);
            Rumble(strength * config.intensity);
        }

        // Pause, inventaire, lecture ou mort : plus rien ne tremble ni ne vibre.
        void OnGameStateChanged(GameStateChanged e)
        {
            _playing = e.current == GameState.Playing;
            if (!_playing) StopShakeAndRumble();
        }

        void OnPlayerDied(PlayerDied _)
        {
            _playing = false;
            StopShakeAndRumble();
        }

        // Reprise ou soin : les PV remontent, l'impulsion de coup s'efface aussitôt.
        void OnHealthChanged(float value)
        {
            if (value > _lastHealth) _hit = 0f;
            _lastHealth = value;
        }

        void Update()
        {
            if (_rumblePad != null && Time.unscaledTime >= _rumbleEnd) StopRumble();
            float dt = Time.deltaTime;
            _hit = Mathf.MoveTowards(_hit, 0f, config.hitDecay * dt);
            _low = Mathf.MoveTowards(_low, LowHealthTarget(), config.lowHealthFadeSpeed * Time.unscaledDeltaTime);
            Apply();
        }

        void Shake(float strength)
        {
            if (strength <= 0f || config.shakeForce <= 0f) return;
            _impulse.ImpulseDefinition.ImpulseDuration = config.shakeDuration;
            _impulse.GenerateImpulseWithForce(strength * config.shakeForce);
        }

        void Rumble(float strength)
        {
            Gamepad pad = Gamepad.current;
            if (pad == null || strength <= 0f) return;
            if (_rumblePad != null && _rumblePad != pad) _rumblePad.ResetHaptics();
            _rumblePad = pad;
            pad.SetMotorSpeeds(Mathf.Clamp01(config.rumbleLow * strength), Mathf.Clamp01(config.rumbleHigh * strength));
            _rumbleEnd = Time.unscaledTime + config.rumbleDuration;
        }

        void StopRumble()
        {
            if (_rumblePad == null) return;
            _rumblePad.ResetHaptics();
            _rumblePad = null;
        }

        void StopShakeAndRumble()
        {
            StopRumble();
            CinemachineImpulseManager.Instance.Clear();
        }

        float LowHealthTarget()
        {
            if (health == null) return 0f;
            float threshold = Mathf.Min(config.lowHealthThreshold, health.Max);
            return Mathf.Clamp01((threshold - health.Current) / threshold);
        }

        void Apply()
        {
            float k = config.intensity;
            _vignette.intensity.value = Mathf.Clamp01((_hit * config.hitVignette + _low * config.lowHealthVignette) * k);
            _vignette.color.value = config.vignetteColor;
            _vignette.smoothness.value = config.vignetteSmoothness;
            _color.saturation.value = config.lowHealthSaturation * _low * k;

            // Battement muet à la mort : l'écran de mort prend le relais.
            bool dead = health != null && health.IsDead;
            float volume = dead ? 0f : config.heartbeatVolume * _low * k;
            _heartbeat.volume = volume;
            _heartbeat.pitch = Mathf.Lerp(config.heartbeatPitch.x, config.heartbeatPitch.y, _low);
            if (volume > 0.001f && !_heartbeat.isPlaying) _heartbeat.Play();
            else if (volume <= 0.001f && _heartbeat.isPlaying) _heartbeat.Stop();
        }

        void CreateVolume()
        {
            _volumeGo = new GameObject("DamageFeedbackVolume");
            _volumeGo.transform.SetParent(transform, false);
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "DamageFeedbackProfile";

            _vignette = _profile.Add<Vignette>(true);
            _vignette.intensity.value = 0f;
            _vignette.color.value = config.vignetteColor;
            _vignette.smoothness.value = config.vignetteSmoothness;
            _vignette.center.value = new Vector2(0.5f, 0.5f);
            _vignette.rounded.overrideState = false;
            _vignette.center.overrideState = false;

            _color = _profile.Add<ColorAdjustments>(false);
            _color.saturation.overrideState = true;
            _color.saturation.value = 0f;

            _volume = _volumeGo.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = config.volumePriority;
            _volume.weight = 1f;
            _volume.sharedProfile = _profile;
        }

        void CreateHeartbeat()
        {
            _heartbeat = gameObject.AddComponent<AudioSource>();
            _heartbeat.clip = PlaceholderAudio.Get(PlaceholderSound.Heartbeat);
            _heartbeat.loop = true;
            _heartbeat.playOnAwake = false;
            _heartbeat.spatialBlend = 0f;
            _heartbeat.volume = 0f;
        }

        void CreateImpulseSource()
        {
            _impulse = gameObject.AddComponent<CinemachineImpulseSource>();
            CinemachineImpulseDefinition def = _impulse.ImpulseDefinition;
            def.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            def.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Rumble;
            def.ImpulseDuration = config.shakeDuration;
            _impulse.DefaultVelocity = Vector3.one;
        }

        /// <summary>Ajoute un CinemachineImpulseListener aux caméras virtuelles qui n'en ont pas.</summary>
        static void AddImpulseListeners()
        {
            foreach (CinemachineCamera vcam in FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include))
            {
                if (vcam.GetComponent<CinemachineImpulseListener>() == null)
                    vcam.gameObject.AddComponent<CinemachineImpulseListener>();
            }
        }

        static void EnableCameraPostProcessing()
        {
            Camera cam = Camera.main;
            if (cam == null) cam = FindAnyObjectByType<Camera>();
            if (cam == null) return;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
    }
}
