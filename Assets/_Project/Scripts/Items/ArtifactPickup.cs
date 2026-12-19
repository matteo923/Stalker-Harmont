using Harmont.Audio;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Artefact posé au sol : accompagne un <see cref="WorldItem"/> (ramassage « Ramasser &lt;nom&gt; ») d'une lueur
    /// pulsante et d'un bourdonnement discret. La couleur, la portée et la fréquence de pulsation viennent de
    /// l'<see cref="ArtifactData"/> du WorldItem : la lumière ponctuelle et l'émission des rendus oscillent entre
    /// <see cref="minPulse"/> et 100 %, le son en boucle (PlaceholderAudio Hum) est spatialisé et suit la pulsation.
    /// Le ramassage détruit l'objet, donc la lueur et le son avec.
    /// </summary>
    [RequireComponent(typeof(WorldItem))]
    [DisallowMultipleComponent]
    public sealed class ArtifactPickup : MonoBehaviour
    {
        const float TwoPi = Mathf.PI * 2f;

        [Header("Lueur")]
        [SerializeField] Light glowLight;
        [Tooltip("Rendus dont l'émission (_EmissionColor) pulse avec la lueur.")]
        [SerializeField] Renderer[] glowRenderers = new Renderer[0];
        [SerializeField, Min(0f), Tooltip("Intensité de la lumière au sommet de la pulsation.")]
        float lightIntensity = 3f;
        [SerializeField, Min(0f), Tooltip("Multiplicateur de la couleur HDR de l'artefact pour l'émission.")]
        float emissionIntensity = 1.5f;
        [SerializeField, Range(0f, 1f), Tooltip("Fraction de la lueur au creux de la pulsation.")]
        float minPulse = 0.35f;

        [Header("Son")]
        [SerializeField] AudioSource humSource;
        [SerializeField, Range(0f, 1f)] float humVolume = 0.12f;
        [SerializeField, Range(0.1f, 3f), Tooltip("Hauteur du bourdonnement (1 = 50 Hz).")]
        float humPitch = 1f;
        [SerializeField, Min(0.01f)] float humMinDistance = 0.5f;
        [SerializeField, Min(0.1f)] float humMaxDistance = 6f;

        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        WorldItem _worldItem;
        MaterialPropertyBlock _block;
        Color _glowColor = Color.white;
        float _pulseHz;
        float _phase;

        /// <summary>Artefact représenté (null si le WorldItem porte un autre objet).</summary>
        public ArtifactData Artifact => _worldItem != null ? _worldItem.Item as ArtifactData : null;
        public Light GlowLight => glowLight;
        public AudioSource HumSource => humSource;
        /// <summary>Niveau courant de la pulsation, de <see cref="minPulse"/> à 1.</summary>
        public float Pulse { get; private set; } = 1f;

        void Awake()
        {
            _worldItem = GetComponent<WorldItem>();
            _block = new MaterialPropertyBlock();
            _phase = Random.value * TwoPi;
        }

        void OnEnable()
        {
            ApplyArtifact();
            if (humSource != null)
            {
                humSource.clip = PlaceholderAudio.Get(PlaceholderSound.Hum);
                humSource.loop = true;
                humSource.playOnAwake = false;
                humSource.spatialBlend = 1f;
                humSource.rolloffMode = AudioRolloffMode.Linear;
                humSource.minDistance = humMinDistance;
                humSource.maxDistance = Mathf.Max(humMinDistance + 0.01f, humMaxDistance);
                humSource.pitch = humPitch;
                humSource.volume = humVolume;
                humSource.time = Random.value * humSource.clip.length * 0.99f;
                humSource.Play();
            }
            UpdateGlow();
        }

        void OnDisable()
        {
            if (humSource != null) humSource.Stop();
        }

        void Update() => UpdateGlow();

        /// <summary>Relit couleur, portée et pulsation dans l'ArtifactData (après un WorldItem.Setup).</summary>
        public void ApplyArtifact()
        {
            ArtifactData artifact = Artifact;
            _glowColor = artifact != null ? artifact.GlowColor : Color.white;
            _pulseHz = artifact != null ? artifact.GlowPulseHz : 0f;
            if (glowLight != null)
            {
                glowLight.type = LightType.Point;
                glowLight.color = LightColor(_glowColor);
                if (artifact != null) glowLight.range = artifact.GlowRange;
            }
        }

        void UpdateGlow()
        {
            if (_pulseHz > 0f) _phase = Mathf.Repeat(_phase + TwoPi * _pulseHz * Time.deltaTime, TwoPi);
            Pulse = _pulseHz > 0f ? Mathf.Lerp(minPulse, 1f, 0.5f + 0.5f * Mathf.Sin(_phase)) : 1f;

            if (glowLight != null) glowLight.intensity = lightIntensity * Pulse;
            if (humSource != null) humSource.volume = humVolume * Mathf.Lerp(0.7f, 1f, Pulse);

            _block.SetColor(EmissionColorId, _glowColor * (emissionIntensity * Pulse));
            foreach (var r in glowRenderers)
                if (r != null) r.SetPropertyBlock(_block);
        }

        /// <summary>Couleur LDR de la lumière : la teinte HDR ramenée à une composante maximale de 1.</summary>
        static Color LightColor(Color hdr)
        {
            float max = Mathf.Max(hdr.r, Mathf.Max(hdr.g, hdr.b));
            return max > 1e-4f ? new Color(hdr.r / max, hdr.g / max, hdr.b / max, 1f) : Color.white;
        }
    }
}
