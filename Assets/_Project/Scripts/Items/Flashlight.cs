using Harmont.Player;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Lampe torche : spot à ombres douces et cookie généré, orientée vers le point visé par la caméra.
    /// Allumée/éteinte par l'action Flashlight. Flicker() la fait vaciller, Illuminates() teste si un point est éclairé.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class Flashlight : MonoBehaviour
    {
        const int CookieSize = 256;
        const float MinFlickerFactor = 0.02f;

        [SerializeField] PlayerInputReader input;
        [Tooltip("Transform de la caméra rendue : origine et direction de la visée.")]
        [SerializeField] Transform viewReference;

        [Header("Faisceau")]
        [SerializeField, Min(0.1f)] float range = 18f;
        [SerializeField, Range(1f, 179f)] float outerAngle = 55f;
        [SerializeField, Range(0f, 179f)] float innerAngle = 35f;
        [SerializeField, Min(0f)] float intensity = 25f;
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

        public bool IsOn => _isOn;
        public float Range => range;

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

        public void SetOn(bool on)
        {
            _isOn = on;
            if (_light != null) _light.enabled = on;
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
            if (!_isOn || _light == null || _light.intensity <= intensity * MinFlickerFactor) return false;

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

        void UpdateFlicker()
        {
            if (_flickerRemaining <= 0f)
            {
                _light.intensity = intensity;
                return;
            }

            _flickerRemaining -= Time.deltaTime;
            float force = CurrentFlickerForce();
            float n = Mathf.PerlinNoise(Time.time * 18f, _flickerSeed);
            float factor = 1f - force * n;
            // Coupures brèves, plus fréquentes avec la force.
            if (Random.value < force * 0.15f) factor *= 0.1f;
            _light.intensity = intensity * Mathf.Max(MinFlickerFactor * 0.5f, factor);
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
                    float halo = 0.45f * (1f - Mathf.SmoothStep(0.3f, 0.95f, r));
                    float ring = 0.25f * Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.05f, 2f));
                    float dirt = 0.85f + 0.15f * Mathf.PerlinNoise(x * 0.06f + 7.3f, y * 0.06f + 2.1f);

                    float v = Mathf.Clamp01((hotspot + halo + ring) * dirt);
                    v *= 1f - Mathf.SmoothStep(0.9f, 1f, r); // bord à zéro
                    byte b = (byte)(v * 255f);
                    pixels[y * CookieSize + x] = new Color32(b, b, b, b);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
