using Harmont.Audio;
using Harmont.Core;
using Harmont.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.UI
{
    /// <summary>
    /// Retour des dégâts : Volume global dédié créé à l'exécution (vignette rouge à chaque DamageTaken,
    /// cumulée puis estompée), puis sous le seuil de PV désaturation, vignette permanente et battement de coeur
    /// en boucle, croissants jusqu'à 0 PV. Tout disparaît quand les PV remontent (soin, reprise au point de contrôle).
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
            EnableCameraPostProcessing();
            Apply();
        }

        void OnEnable()
        {
            EventBus.Subscribe<DamageTaken>(OnDamageTaken);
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
            _hit = Mathf.Clamp01(_hit + e.amount / config.damageForFullHit);
        }

        // Reprise ou soin : les PV remontent, l'impulsion de coup s'efface aussitôt.
        void OnHealthChanged(float value)
        {
            if (value > _lastHealth) _hit = 0f;
            _lastHealth = value;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _hit = Mathf.MoveTowards(_hit, 0f, config.hitDecay * dt);
            _low = Mathf.MoveTowards(_low, LowHealthTarget(), config.lowHealthFadeSpeed * Time.unscaledDeltaTime);
            Apply();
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

        static void EnableCameraPostProcessing()
        {
            Camera cam = Camera.main;
            if (cam == null) cam = FindAnyObjectByType<Camera>();
            if (cam == null) return;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
    }
}
