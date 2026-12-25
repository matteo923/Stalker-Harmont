using Harmont.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Morale
{
    /// <summary>
    /// Atmosphère du bar selon la morale : plus chaleureuse au-dessus de la morale de départ, plus terne en
    /// dessous, avec une musique un peu plus grave. Un Volume global dédié porte l'étalonnage ; son poids suit la
    /// morale progressivement et reste nul à la morale de départ. Joue aussi les sons de la salle : murmures partout,
    /// verres au comptoir, radio derrière lui. Réglages : HubAtmosphereConfig.
    /// </summary>
    public sealed class HubAtmosphereController : MonoBehaviour
    {
        [SerializeField] HubAtmosphereConfig config;
        [Tooltip("D'où viennent les verres ; vide : cet objet.")]
        [SerializeField] Transform glassesPoint;
        [Tooltip("D'où vient la radio ; vide : cet objet.")]
        [SerializeField] Transform radioPoint;

        MoralManager _moral;
        VolumeProfile _profile;
        Volume _volume;
        WhiteBalance _white;
        ColorAdjustments _color;
        ChannelMixer _mixer;
        AudioSource _music;
        float _level;

        /// <summary>Niveau lissé : -1 terne, 0 neutre, 1 chaleureux.</summary>
        public float Level => _level;
        /// <summary>Niveau visé d'après la morale actuelle, -1..1.</summary>
        public float TargetLevel => ComputeTarget();
        /// <summary>Source de la musique du bar.</summary>
        public AudioSource Music => _music;
        /// <summary>Murmures des clients, dans toute la salle.</summary>
        public AudioSource Murmur { get; private set; }
        /// <summary>Verres, au comptoir.</summary>
        public AudioSource Glasses { get; private set; }
        /// <summary>Radio, derrière le comptoir.</summary>
        public AudioSource Radio { get; private set; }

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("[Morale] HubAtmosphereController sans HubAtmosphereConfig.", this);
                enabled = false;
                return;
            }
            CreateVolume();
            _music = CreateLoop(transform, config.music, PlaceholderSound.BarMusic, config.musicVolume, false);
            Murmur = CreateLoop(transform, config.murmur, PlaceholderSound.BarMurmur, config.murmurVolume, false);
            Glasses = CreateLoop(glassesPoint, config.glasses, PlaceholderSound.BarGlasses, config.glassesVolume, true);
            Radio = CreateLoop(radioPoint, config.radio, PlaceholderSound.BarRadio, config.radioVolume, true);
        }

        // Le joueur entre dans une ambiance déjà établie : pas de transition à l'arrivée.
        void Start() => SnapToTarget();

        void OnDestroy()
        {
            if (_profile != null) Destroy(_profile);
        }

        void Update()
        {
            float target = ComputeTarget();
            if (Mathf.Approximately(_level, target)) return;
            _level = Mathf.MoveTowards(_level, target, config.fadeSpeed * Time.unscaledDeltaTime);
            Apply();
        }

        /// <summary>Place l'ambiance directement à son niveau visé, sans transition.</summary>
        public void SnapToTarget()
        {
            _level = ComputeTarget();
            Apply();
        }

        float ComputeTarget()
        {
            if (_moral != MoralManager.Instance) _moral = MoralManager.Instance;
            if (_moral == null || _moral.Config == null || config == null) return 0f;
            float neutral = _moral.Config.start;
            float score = _moral.Score;
            return score >= neutral
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(neutral, config.warmFullScore, score))
                : -Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(neutral, config.dullFullScore, score));
        }

        void Apply()
        {
            // Les valeurs changent de camp au passage par zéro, où le poids est nul : aucun saut visible.
            bool warm = _level >= 0f;
            _white.temperature.value = warm ? config.warmTemperature : config.dullTemperature;
            ApplySaturation(1f + (warm ? config.warmSaturation : config.dullSaturation) * 0.01f);
            _color.postExposure.value = warm ? config.warmExposure : config.dullExposure;
            _volume.weight = Mathf.Abs(_level);
            _music.pitch = Mathf.Lerp(1f, config.dullMusicPitch, -_level);
        }

        // Par le mélangeur de canaux, et non ColorAdjustments.saturation : une surcharge remplacerait celle du bar et
        // serait remplacée par celle des PV bas (DamageFeedback). Ici, elles se cumulent. Coefficients : luminance Rec. 709.
        void ApplySaturation(float saturation)
        {
            float red = 21.26f * (1f - saturation);
            float green = 71.52f * (1f - saturation);
            float blue = 7.22f * (1f - saturation);
            float own = 100f * saturation;
            _mixer.redOutRedIn.value = red + own;
            _mixer.redOutGreenIn.value = green;
            _mixer.redOutBlueIn.value = blue;
            _mixer.greenOutRedIn.value = red;
            _mixer.greenOutGreenIn.value = green + own;
            _mixer.greenOutBlueIn.value = blue;
            _mixer.blueOutRedIn.value = red;
            _mixer.blueOutGreenIn.value = green;
            _mixer.blueOutBlueIn.value = blue + own;
        }

        void CreateVolume()
        {
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "HubAtmosphereProfile";
            _white = _profile.Add<WhiteBalance>(false);
            _white.temperature.overrideState = true;
            _color = _profile.Add<ColorAdjustments>(false);
            _color.postExposure.overrideState = true;
            _mixer = _profile.Add<ChannelMixer>(true);

            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = config.volumePriority;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;
        }

        // Boucle lancée aussitôt : le clip fourni, sinon le son provisoire.
        AudioSource CreateLoop(Transform point, AudioClip clip, PlaceholderSound fallback, float volume, bool positioned)
        {
            var source = (point != null ? point.gameObject : gameObject).AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = positioned ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = config.ambienceRange;
            source.dopplerLevel = 0f;
            source.volume = volume;
            source.clip = clip != null ? clip : PlaceholderAudio.Get(fallback);
            source.Play();
            return source;
        }
    }
}
