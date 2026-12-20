using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Pilote l'aspect du nuage de poussières d'un Visiteur : densité (débit et plafond de
    /// particules), couleur des poussières et turbulence (module Noise). Les valeurs de base
    /// (débit, nombre maximal, force du bruit) sont celles du ParticleSystem posées par le
    /// script de construction ; les réglages sont des multiplicateurs, modifiables à l'exécution.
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

        [Header("Valeurs de base (posées par Build Visitor Entity)")]
        [SerializeField, Min(0f)] float baseRate = 380f;
        [SerializeField, Min(1)] int baseMaxParticles = 2000;
        [SerializeField, Min(0f)] float baseNoiseStrength = 0.12f;

        ParticleSystem _particles;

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

        void Awake() => Apply();

        void OnValidate() => Apply();

        /// <summary>Reporte densité, couleur et turbulence sur le ParticleSystem.</summary>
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
        }
    }
}
