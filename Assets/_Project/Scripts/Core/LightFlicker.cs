using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Vacillement d'une lumière par un bruit de Perlin fractal à graine : l'intensité (et l'émission
    /// d'une ampoule facultative) oscille autour de sa valeur de base de ±amplitude (LightFlickerConfig).
    /// Graine tirée de la position monde (par défaut) combinée à <see cref="seed"/> : deux lampadaires
    /// placés à des endroits différents ne vacillent jamais ensemble, sans réglage par instance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LightFlicker : MonoBehaviour
    {
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] LightFlickerConfig config;
        [Tooltip("Lumières modulées (vide = celles des enfants).")]
        [SerializeField] Light[] lights;
        [Tooltip("Ampoule émissive facultative, modulée comme les lumières.")]
        [SerializeField] Renderer bulb;
        [Tooltip("Graine propre, combinée à la position si seedFromPosition.")]
        [SerializeField] int seed;
        [Tooltip("Mêle la position monde à la graine : chaque instance placée diffère.")]
        [SerializeField] bool seedFromPosition = true;

        float[] baseIntensities;
        Color baseEmission;
        MaterialPropertyBlock block;
        Vector3 offset;
        float speedScale = 1f;

        /// <summary>Graine effective (position et graine propre).</summary>
        public int EffectiveSeed { get; private set; }

        /// <summary>Facteur appliqué à la dernière mise à jour (1 = intensité de base).</summary>
        public float CurrentFactor { get; private set; } = 1f;

        void Awake()
        {
            if (lights == null || lights.Length == 0)
                lights = GetComponentsInChildren<Light>(true);
            baseIntensities = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
                baseIntensities[i] = lights[i] != null ? lights[i].intensity : 0f;

            if (bulb != null && bulb.sharedMaterial != null && bulb.sharedMaterial.HasProperty(EmissionColorId))
            {
                baseEmission = bulb.sharedMaterial.GetColor(EmissionColorId);
                block = new MaterialPropertyBlock();
            }
        }

        void OnEnable()
        {
            if (config == null)
            {
                Debug.LogWarning($"[Harmont] LightFlicker sur {name} : LightFlickerConfig manquant.", this);
                enabled = false;
                return;
            }
            EffectiveSeed = seedFromPosition ? CombineSeed(seed, transform.position) : seed;
            Prepare(EffectiveSeed, config, out offset, out speedScale);
        }

        void OnDisable() => Apply(1f);

        void Update()
        {
            CurrentFactor = Evaluate(offset, speedScale, Time.time, config);
            Apply(CurrentFactor);
        }

        void Apply(float factor)
        {
            if (baseIntensities == null) return;
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].intensity = baseIntensities[i] * factor;

            if (block != null)
            {
                bulb.GetPropertyBlock(block);
                block.SetColor(EmissionColorId, baseEmission * factor);
                bulb.SetPropertyBlock(block);
            }
        }

        /// <summary>Facteur d'intensité à l'instant <paramref name="time"/> pour une graine donnée.</summary>
        public static float Sample(int seed, float time, LightFlickerConfig config)
        {
            Prepare(seed, config, out Vector3 noiseOffset, out float scale);
            return Evaluate(noiseOffset, scale, time, config);
        }

        /// <summary>Graine stable tirée de la position au centimètre près.</summary>
        public static int CombineSeed(int seed, Vector3 position)
        {
            unchecked
            {
                int h = seed;
                h = h * 73856093 ^ Mathf.RoundToInt(position.x * 100f);
                h = h * 19349663 ^ Mathf.RoundToInt(position.y * 100f);
                h = h * 83492791 ^ Mathf.RoundToInt(position.z * 100f);
                return h;
            }
        }

        static void Prepare(int seed, LightFlickerConfig config, out Vector3 noiseOffset, out float scale)
        {
            var random = new System.Random(seed);
            // Décalages loin de l'origine du bruit (motif symétrique autour de 0) mais assez petits pour la précision.
            noiseOffset = new Vector3(
                (float)random.NextDouble() * 1000f + 10f,
                (float)random.NextDouble() * 1000f + 10f,
                (float)random.NextDouble() * 100f);
            scale = 1f + ((float)random.NextDouble() * 2f - 1f) * config.speedJitter;
        }

        static float Evaluate(Vector3 noiseOffset, float scale, float time, LightFlickerConfig config)
        {
            float x = noiseOffset.x + (time + noiseOffset.z) * config.speed * scale;
            float sum = 0f, weight = 1f, total = 0f, frequency = 1f;
            for (int o = 0; o < config.octaves; o++)
            {
                sum += (Mathf.Clamp01(Mathf.PerlinNoise(x * frequency, noiseOffset.y + o * 17.3f)) * 2f - 1f) * weight;
                total += weight;
                weight *= config.persistence;
                frequency *= 2.17f;
            }
            float n = total > 0f ? Mathf.Clamp(sum / total * 2f, -1f, 1f) : 0f; // Perlin reste près de 0,5 : ×2 pour couvrir ±1
            return 1f + n * config.amplitude;
        }
    }
}
