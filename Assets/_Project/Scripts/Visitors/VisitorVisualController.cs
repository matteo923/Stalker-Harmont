using Harmont.Morale;
using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Pilote l'aspect du nuage de poussières d'un Visiteur : densité (débit et plafond de
    /// particules), couleur des poussières et turbulence (module Noise). Les valeurs de base
    /// (débit, nombre maximal, bruit) sont celles du ParticleSystem posées par le script de
    /// construction ; les réglages sont des multiplicateurs, modifiables à l'exécution.
    /// En jeu, s'il suit la morale, couleur et turbulence glissent progressivement entre l'aspect
    /// « morale haute » (clair, diffus, turbulence douce) et « morale basse » (gris sombre,
    /// turbulence nerveuse), selon la place du score entre les bornes de <see cref="MoralConfig"/>.
    /// Condensation : les particules sont attirées vers des points de la surface de la silhouette
    /// cible (SM_Visitor_Target, échantillonnée par Build Visitor Entity), de 0 % au seuil haut de
    /// la morale (70) à 100 % au seuil bas (35) ; elles rejoignent la forme chacune à son tour,
    /// pour une silhouette d'abord esquissée puis nette.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    [DisallowMultipleComponent]
    public sealed class VisitorVisualController : MonoBehaviour
    {
        [Tooltip("Multiplicateur du débit et du nombre maximal de particules (1 = valeurs de base).")]
        [SerializeField, Range(0f, 3f)] float density = 1f;

        [Tooltip("Couleur des poussières (multipliée par la lueur du matériau).")]
        [SerializeField] Color color = new Color(0.72f, 0.74f, 0.76f, 0.85f);

        [Tooltip("Multiplicateur de la force du module Noise (1 = valeur de base).")]
        [SerializeField, Range(0f, 4f)] float turbulence = 1f;

        [Tooltip("Multiplicateur de la fréquence et du défilement du bruit (1 = valeurs de base) : haut = mouvement nerveux.")]
        [SerializeField, Range(0.1f, 4f)] float nervousness = 1f;

        [Header("Morale (en jeu)")]
        [Tooltip("En jeu, couleur, turbulence et nervosité suivent la morale du MoralManager.")]
        [SerializeField] bool followMorale = true;

        [Tooltip("Temps de réponse (s) du glissement vers l'aspect visé : plus long = plus doux.")]
        [SerializeField, Min(0.01f)] float moraleResponseTime = 1.5f;

        [Tooltip("Morale haute : poussières claires et diffuses (alpha plus faible).")]
        [SerializeField] Color highMoraleColor = new Color(0.86f, 0.88f, 0.9f, 0.6f);

        [Tooltip("Morale basse : gris sombre, plus dense à l'œil.")]
        [SerializeField] Color lowMoraleColor = new Color(0.28f, 0.29f, 0.31f, 0.95f);

        [SerializeField, Range(0f, 4f)] float highMoraleTurbulence = 0.7f;
        [SerializeField, Range(0f, 4f)] float lowMoraleTurbulence = 2.6f;
        [SerializeField, Range(0.1f, 4f)] float highMoraleNervousness = 0.6f;
        [SerializeField, Range(0.1f, 4f)] float lowMoraleNervousness = 2.8f;

        [Header("Condensation en silhouette")]
        [Tooltip("Part des particules attirées vers la silhouette cible (0 = nuage libre, 1 = silhouette nette). Suit la morale en jeu.")]
        [SerializeField, Range(0f, 1f)] float condensation;

        [Tooltip("Vitesse d'attraction (1/s) d'une particule pleinement condensée vers son point de surface.")]
        [SerializeField, Min(0f)] float condensationPullRate = 14f;

        [Tooltip("Étalement de l'arrivée des particules : plus large = transition plus progressive entre nuage et silhouette.")]
        [SerializeField, Range(0.05f, 1f)] float condensationSpread = 0.25f;

        [Tooltip("Silhouette cible (référence ; les points sont échantillonnés par Build Visitor Entity).")]
        [SerializeField] Mesh targetMesh;

        [Tooltip("Nombre de points échantillonnés sur la surface de la silhouette.")]
        [SerializeField, Min(16)] int targetPointCount = 1024;

        [SerializeField, HideInInspector] Vector3[] targetPoints = System.Array.Empty<Vector3>();

        [Header("Valeurs de base (posées par Build Visitor Entity)")]
        [SerializeField, Min(0f)] float baseRate = 380f;
        [SerializeField, Min(1)] int baseMaxParticles = 2000;
        [SerializeField, Min(0f)] float baseNoiseStrength = 0.12f;
        [SerializeField, Min(0f)] float baseNoiseFrequency = 0.8f;
        [SerializeField, Min(0f)] float baseNoiseScrollSpeed = 0.25f;

        ParticleSystem _particles;
        MoralManager _moral;
        float _targetBlend = -1f;   // 1 = morale haute, 0 = basse ; < 0 : pas encore lié
        float _blend;
        float _blendVelocity;
        ParticleSystem.Particle[] _buffer;

        public float Density
        {
            get => density;
            set { density = Mathf.Clamp(value, 0f, 3f); Apply(); }
        }

        public Color Color
        {
            get => color;
            set { color = value; Apply(); }
        }

        public float Turbulence
        {
            get => turbulence;
            set { turbulence = Mathf.Clamp(value, 0f, 4f); Apply(); }
        }

        public float Nervousness
        {
            get => nervousness;
            set { nervousness = Mathf.Clamp(value, 0.1f, 4f); Apply(); }
        }

        /// <summary>Part des particules attirées vers la silhouette (0 à 1).</summary>
        public float Condensation
        {
            get => condensation;
            set => condensation = Mathf.Clamp01(value);
        }

        /// <summary>Vrai : l'attraction vers la silhouette est suspendue (nuage dispersé par une balle).</summary>
        public bool CondensationPaused { get; set; }

        /// <summary>Nombre de points de surface (espace local) de la silhouette cible.</summary>
        public int TargetPointCount => targetPoints != null ? targetPoints.Length : 0;

        /// <summary>Suivi de la morale en jeu (couleur, turbulence, nervosité).</summary>
        public bool FollowMorale
        {
            get => followMorale;
            set { followMorale = value; if (!value) Unbind(); }
        }

        void Awake() => Apply();

        void OnValidate() => Apply();

        void OnDisable() => Unbind();

        void Update()
        {
            if (!followMorale) return;
            if (_moral == null && !TryBind()) return;

            float previous = _blend;
            _blend = Mathf.SmoothDamp(_blend, _targetBlend, ref _blendVelocity, moraleResponseTime);
            if (!Mathf.Approximately(previous, _blend))
                ApplyBlend();
        }

        void LateUpdate()
        {
            if (CondensationPaused || condensation <= 0f || targetPoints == null || targetPoints.Length == 0) return;
            if (_particles == null && !TryGetComponent(out _particles)) return;

            int max = _particles.main.maxParticles;
            if (_buffer == null || _buffer.Length < max) _buffer = new ParticleSystem.Particle[max];
            int count = _particles.GetParticles(_buffer);
            if (count == 0) return;

            // Chaque particule tire de sa graine un rang d'arrivée : à condensation c, celles dont le
            // rang est sous c rejoignent la forme ; à 1, toutes. Point de surface fixe par particule.
            const uint RankSteps = 1021u;
            float reach = condensation * (1f + condensationSpread);
            float dt = Time.deltaTime;
            uint pointCount = (uint)targetPoints.Length;
            for (int i = 0; i < count; i++)
            {
                ref ParticleSystem.Particle p = ref _buffer[i];
                uint seed = p.randomSeed;
                float rank = (seed % RankSteps) / (float)RankSteps;
                float w = Mathf.Clamp01((reach - rank) / condensationSpread);
                if (w <= 0f) continue;
                w = w * w * (3f - 2f * w);

                Vector3 target = targetPoints[(seed / RankSteps) % pointCount];
                p.position = Vector3.Lerp(p.position, target, 1f - Mathf.Exp(-condensationPullRate * w * dt));
                p.velocity *= 1f - w;
            }
            _particles.SetParticles(_buffer, count);
        }

        bool TryBind()
        {
            MoralManager moral = MoralManager.Instance;
            if (moral == null || moral.Config == null) return false;
            _moral = moral;
            _moral.OnMoralChanged += HandleMoralChanged;
            // Premier lien : aspect posé directement, sans glissement depuis l'état par défaut.
            _targetBlend = _blend = ScoreToBlend(_moral.Score);
            _blendVelocity = 0f;
            ApplyBlend();
            return true;
        }

        void Unbind()
        {
            if (_moral != null)
                _moral.OnMoralChanged -= HandleMoralChanged;
            _moral = null;
            _targetBlend = -1f;
        }

        void HandleMoralChanged(float score, MoralState state) => _targetBlend = ScoreToBlend(score);

        float ScoreToBlend(float score)
        {
            MoralConfig config = _moral.Config;
            return config != null ? Mathf.InverseLerp(config.min, config.max, score) : 0.5f;
        }

        void ApplyBlend()
        {
            color = Color.Lerp(lowMoraleColor, highMoraleColor, _blend);
            turbulence = Mathf.Lerp(lowMoraleTurbulence, highMoraleTurbulence, _blend);
            nervousness = Mathf.Lerp(lowMoraleNervousness, highMoraleNervousness, _blend);
            MoralConfig config = _moral != null ? _moral.Config : null;
            if (config != null)
            {
                float score = Mathf.Lerp(config.min, config.max, _blend);
                condensation = Mathf.InverseLerp(config.highThreshold, config.lowThreshold, score);
            }
            Apply();
        }

        /// <summary>Reporte densité, couleur, turbulence et nervosité sur le ParticleSystem.</summary>
        public void Apply()
        {
            if (_particles == null && !TryGetComponent(out _particles)) return;

            var main = _particles.main;
            main.maxParticles = Mathf.Max(1, Mathf.RoundToInt(baseMaxParticles * density));
            // Légère variation par particule : de la couleur à une teinte 25 % plus sombre.
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(color.r * 0.75f, color.g * 0.75f, color.b * 0.75f, color.a), color);

            var emission = _particles.emission;
            emission.rateOverTime = baseRate * density;

            var noise = _particles.noise;
            noise.enabled = turbulence > 0f;
            noise.strength = baseNoiseStrength * turbulence;
            noise.frequency = baseNoiseFrequency * nervousness;
            noise.scrollSpeed = baseNoiseScrollSpeed * nervousness;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Échantillonne <see cref="targetPointCount"/> points répartis selon l'aire des triangles
        /// de <paramref name="mesh"/>, ramenés dans l'espace local du Visiteur par
        /// <paramref name="meshToLocal"/>. Tirage déterministe. Editor seulement (le mesh importé
        /// n'est pas lisible en build).
        /// </summary>
        public void BakeTargetPoints(Mesh mesh, Matrix4x4 meshToLocal)
        {
            targetMesh = mesh;
            targetPoints = System.Array.Empty<Vector3>();
            if (mesh == null) return;

            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            int triCount = triangles.Length / 3;
            if (triCount == 0) return;

            var cumulative = new float[triCount];
            float total = 0f;
            for (int t = 0; t < triCount; t++)
            {
                Vector3 a = vertices[triangles[t * 3]];
                Vector3 b = vertices[triangles[t * 3 + 1]];
                Vector3 c = vertices[triangles[t * 3 + 2]];
                total += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                cumulative[t] = total;
            }

            var rng = new System.Random(9173);
            var points = new Vector3[targetPointCount];
            for (int i = 0; i < points.Length; i++)
            {
                float pick = (float)rng.NextDouble() * total;
                int t = System.Array.BinarySearch(cumulative, pick);
                if (t < 0) t = ~t;
                t = Mathf.Min(t, triCount - 1);

                float r1 = Mathf.Sqrt((float)rng.NextDouble());
                float r2 = (float)rng.NextDouble();
                Vector3 a = vertices[triangles[t * 3]];
                Vector3 b = vertices[triangles[t * 3 + 1]];
                Vector3 c = vertices[triangles[t * 3 + 2]];
                points[i] = meshToLocal.MultiplyPoint3x4((1f - r1) * a + r1 * (1f - r2) * b + r1 * r2 * c);
            }
            targetPoints = points;
        }
#endif
    }
}
