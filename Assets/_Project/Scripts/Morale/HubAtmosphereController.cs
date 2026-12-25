using Harmont.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Morale
{
    /// <summary>
    /// Atmosphère du bar selon la morale : plus chaleureuse au-dessus de la morale de départ, plus terne en
    /// dessous, avec une musique un peu plus grave. Un Volume global dédié porte l'étalonnage ; son poids suit la
    /// morale progressivement et reste nul à la morale de départ. Réglages : HubAtmosphereConfig.
    /// </summary>
    public sealed class HubAtmosphereController : MonoBehaviour
    {
        [SerializeField] HubAtmosphereConfig config;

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

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("[Morale] HubAtmosphereController sans HubAtmosphereConfig.", this);
                enabled = false;
                return;
            }
            CreateVolume();
            CreateMusic();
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

        void CreateMusic()
        {
            _music = gameObject.AddComponent<AudioSource>();
            _music.playOnAwake = false;
            _music.loop = true;
            _music.spatialBlend = 0f;
            _music.volume = config.musicVolume;
            _music.clip = config.music != null ? config.music : PlaceholderAudio.Get(PlaceholderSound.BarMusic);
            _music.Play();
        }
    }
}
