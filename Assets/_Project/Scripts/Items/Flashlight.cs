using Harmont.Player;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Lampe torche : spot à ombres douces et cookie généré, orientée vers le point visé par la caméra.
    /// Allumée/éteinte par l'action Flashlight. Flicker() la fait vaciller, Illuminates() teste si un point est éclairé.
    /// Batterie (FlashlightConfig) : se vide lampe allumée, faiblit et scintille sous le seuil, éteint la lampe à zéro ;
    /// Recharge(secondes) la remplit ; DrainMultiplier accélère ou ralentit la consommation.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class Flashlight : MonoBehaviour
    {
        const int CookieSize = 256;
        const float MinFlickerFactor = 0.02f;

        [SerializeField] PlayerInputReader input;
        [Tooltip("Réglages de batterie ; sans config, la batterie est infinie.")]
        [SerializeField] FlashlightConfig config;
        [Tooltip("Transform de la caméra rendue : origine et direction de la visée.")]
        [SerializeField] Transform viewReference;

        [Header("Faisceau")]
        [SerializeField, Min(0.1f)] float range = 18f;
        [SerializeField, Range(1f, 179f)] float outerAngle = 55f;
        [SerializeField, Range(0f, 179f)] float innerAngle = 35f;
        [SerializeField, Min(0f)] float intensity = 8f;
        [SerializeField] Color color = new Color(1f, 0.95f, 0.85f);
        [SerializeField] bool startOn;

        [Header("Orientation")]
        [Tooltip("Vitesse de rattrapage de la visée (slerp exponentiel, par seconde).")]
        [SerializeField, Min(0f)] float aimFollowRate = 12f;
        [Tooltip("Layers touchés par le rayon de visée (exclure le joueur).")]
        [SerializeField] LayerMask aimMask = ~0;
        [Tooltip("Layers qui bloquent la lumière pour Illuminates().")]
        [SerializeField] LayerMask occluderMask = ~0;

        Light _light;
        Texture2D _cookie;
        bool _isOn;
        float _flickerForce, _flickerDuration, _flickerRemaining, _flickerSeed;
        float _charge, _nextLowFlicker;
        float _drainMultiplier = 1f;

        public bool IsOn => _isOn;
        public float Range => range;
        public bool HasBattery => config != null;
        /// <summary>Charge restante, en secondes d'éclairage.</summary>
        public float Charge => _charge;
        /// <summary>Charge restante, fraction 0..1 de la capacité (1 sans batterie).</summary>
        public float Charge01 => config != null ? _charge / config.batteryCapacity : 1f;
        public bool IsBatteryLow => config != null && Charge01 < config.lowThreshold;
        public bool IsBatteryEmpty => config != null && _charge <= 0f;
        /// <summary>Multiplicateur de consommation de la batterie (1 = une seconde de charge par seconde allumée).</summary>
        public float DrainMultiplier
        {
            get => _drainMultiplier;
            set => _drainMultiplier = Mathf.Max(0f, value);
        }

        void Awake()
        {
            _light = GetComponent<Light>();
            _cookie = CreateCookie();
            _light.type = LightType.Spot;
            _light.range = range;
            _light.spotAngle = outerAngle;
            _light.innerSpotAngle = Mathf.Min(innerAngle, outerAngle);
            _light.color = color;
            _light.intensity = intensity;
            _light.shadows = LightShadows.Soft;
            _light.cookie = _cookie;
            if (config != null) _charge = config.batteryCapacity * config.startCharge;
            else Debug.LogWarning("[Harmont] Flashlight : FlashlightConfig manquante, batterie infinie.", this);
            SetOn(startOn);
        }

        void OnEnable()
        {
            if (input != null) input.FlashlightPressed += Toggle;
        }

        void OnDisable()
        {
            if (input != null) input.FlashlightPressed -= Toggle;
        }

        void OnDestroy()
        {
            if (_cookie != null) Destroy(_cookie);
        }

        public void Toggle() => SetOn(!_isOn);

        /// <summary>Allume ou éteint ; ne s'allume pas batterie vide.</summary>
        public void SetOn(bool on)
        {
            _isOn = on && !IsBatteryEmpty;
            if (_light != null) _light.enabled = _isOn;
        }

        /// <summary>Ajoute des secondes d'éclairage à la batterie, plafonnées à sa capacité.</summary>
        public void Recharge(float seconds)
        {
            if (config == null || seconds <= 0f) return;
            _charge = Mathf.Min(config.batteryCapacity, _charge + seconds);
            _nextLowFlicker = 0f;
        }

        /// <summary>Fixe la charge (secondes, bornée à la capacité) : passage entre scènes. Éteint la lampe à vide.</summary>
        public void RestoreCharge(float seconds)
        {
            if (config == null) return;
            _charge = Mathf.Clamp(seconds, 0f, config.batteryCapacity);
            _nextLowFlicker = 0f;
            if (_charge <= 0f && _isOn) SetOn(false);
        }

        /// <summary>Fait vaciller la lampe : force 0..1 (1 = coupures franches), pendant durée secondes.</summary>
        public void Flicker(float force, float duration)
        {
            force = Mathf.Clamp01(force);
            if (duration <= 0f || force <= 0f) return;
            // Un vacillement plus fort ou plus long remplace le courant.
            if (_flickerRemaining > 0f && force < CurrentFlickerForce() && duration < _flickerRemaining) return;
            _flickerForce = force;
            _flickerDuration = duration;
            _flickerRemaining = duration;
            _flickerSeed = Random.value * 100f;
        }

        /// <summary>Vrai si la lampe est allumée et que le point est dans son cône, à portée et non masqué.</summary>
        public bool Illuminates(Vector3 point)
        {
            if (!_isOn || _light == null || _light.intensity <= BaseIntensity() * MinFlickerFactor) return false;

            Vector3 origin = transform.position;
            Vector3 toPoint = point - origin;
            float distance = toPoint.magnitude;
            if (distance > range) return false;
            if (distance < 1e-4f) return true;
            if (Vector3.Angle(transform.forward, toPoint) > outerAngle * 0.5f) return false;

            // Le point lui-même ne compte pas comme obstacle : on s'arrête juste avant.
            return !Physics.Raycast(origin, toPoint / distance, distance - 0.05f, occluderMask,
                QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            UpdateBattery();
            UpdateAim();
            UpdateFlicker();
        }

        void UpdateAim()
        {
            if (viewReference == null) return;

            Vector3 camPos = viewReference.position;
            Vector3 camFwd = viewReference.forward;
            float rayLength = range + Vector3.Distance(camPos, transform.position);
            Vector3 target = Physics.Raycast(camPos, camFwd, out RaycastHit hit, rayLength, aimMask,
                QueryTriggerInteraction.Ignore)
                ? hit.point
                : camPos + camFwd * rayLength;

            Vector3 dir = target - transform.position;
            if (dir.sqrMagnitude < 1e-4f) dir = camFwd;
            Quaternion goal = Quaternion.LookRotation(dir, Vector3.up);
            float t = 1f - Mathf.Exp(-aimFollowRate * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, goal, t);
        }

        void UpdateBattery()
        {
            if (!_isOn || config == null) return;

            _charge = Mathf.Max(0f, _charge - Time.deltaTime * _drainMultiplier);
            if (_charge <= 0f)
            {
                SetOn(false);
                return;
            }

            if (!IsBatteryLow) return;
            _nextLowFlicker -= Time.deltaTime;
            if (_nextLowFlicker > 0f) return;

            float severity = LowBatterySeverity();
            Flicker(Mathf.Lerp(config.flickerForce.x, config.flickerForce.y, severity),
                Random.Range(config.flickerDuration.x, config.flickerDuration.y));
            Vector2 a = config.flickerIntervalAtThreshold, b = config.flickerIntervalNearEmpty;
            _nextLowFlicker = Random.Range(Mathf.Lerp(a.x, b.x, severity), Mathf.Lerp(a.y, b.y, severity));
        }

        /// <summary>0 au seuil de batterie faible, 1 batterie vide.</summary>
        float LowBatterySeverity() =>
            config.lowThreshold <= 0f ? 0f : 1f - Mathf.Clamp01(Charge01 / config.lowThreshold);

        /// <summary>Intensité hors vacillement : réduite progressivement sous le seuil de batterie faible.</summary>
        float BaseIntensity() =>
            IsBatteryLow ? intensity * Mathf.Lerp(1f, config.emptyIntensityFactor, LowBatterySeverity()) : intensity;

        void UpdateFlicker()
        {
            float baseIntensity = BaseIntensity();
            if (_flickerRemaining <= 0f)
            {
                _light.intensity = baseIntensity;
                return;
            }

            _flickerRemaining -= Time.deltaTime;
            float force = CurrentFlickerForce();
            float n = Mathf.PerlinNoise(Time.time * 18f, _flickerSeed);
            float factor = 1f - force * n;
            // Coupures brèves, plus fréquentes avec la force.
            if (Random.value < force * 0.15f) factor *= 0.1f;
            _light.intensity = baseIntensity * Mathf.Max(MinFlickerFactor * 0.5f, factor);
        }

        float CurrentFlickerForce() =>
            _flickerRemaining <= 0f ? 0f : _flickerForce * Mathf.Clamp01(_flickerRemaining / _flickerDuration * 2f);

        /// <summary>Cookie 256 × 256 : point chaud central, anneau de réflecteur, halo, rayures de verre.</summary>
        static Texture2D CreateCookie()
        {
            var tex = new Texture2D(CookieSize, CookieSize, TextureFormat.RGBA32, false, true)
            {
                name = "FlashlightCookie",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            var pixels = new Color32[CookieSize * CookieSize];
            float half = (CookieSize - 1) * 0.5f;
            for (int y = 0; y < CookieSize; y++)
            {
                for (int x = 0; x < CookieSize; x++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    float hotspot = Mathf.Exp(-r * r * 9f);
                    float halo = 0.45f * (1f - Smoothstep(0.3f, 0.95f, r));
                    float ring = 0.25f * Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.05f, 2f));
                    float dirt = 0.85f + 0.15f * Mathf.PerlinNoise(x * 0.06f + 7.3f, y * 0.06f + 2.1f);

                    float v = Mathf.Clamp01((hotspot + halo + ring) * dirt);
                    v *= 1f - Smoothstep(0.9f, 1f, r); // bord à zéro
                    byte b = (byte)(v * 255f);
                    pixels[y * CookieSize + x] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Smoothstep du GLSL : 0 sous from, 1 au-delà de to. Mathf.SmoothStep, lui, interpole de from à to.</summary>
        static float Smoothstep(float from, float to, float x)
        {
            float t = Mathf.InverseLerp(from, to, x);
            return t * t * (3f - 2f * t);
        }
    }
}
