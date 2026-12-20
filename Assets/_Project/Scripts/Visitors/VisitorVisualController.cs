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
    }
}
