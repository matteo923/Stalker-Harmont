using Harmont.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Morale
{
    /// <summary>
    /// Cicatrices psychologiques : sous le seuil d'instabilité de MoralConfig, la caméra se désaxe légèrement
    /// (Dutch des CinemachineCamera, lente ondulation) et le grain 16 mm se renforce (Volume global dédié,
    /// FilmGrain mélangé par le poids). L'effet suit la morale progressivement : nul au seuil et au-dessus,
    /// maximal à FeedbackConfig.psychFullScore. Intensité globale : FeedbackConfig.intensity.
    /// </summary>
    public sealed class PsychologicalEffects : MonoBehaviour
    {
        [SerializeField] FeedbackConfig config;

        MoralManager _moral;
        CinemachineCamera[] _cameras = System.Array.Empty<CinemachineCamera>();
        GameObject _volumeGo;
        VolumeProfile _profile;
        Volume _volume;
        FilmGrain _grain;
        float _level;
        float _phase;

        /// <summary>Niveau lissé de l'effet, 0..1 (avant intensité globale).</summary>
        public float Level => _level;
        /// <summary>Niveau visé d'après la morale actuelle, 0..1.</summary>
        public float TargetLevel => ComputeTarget();
        /// <summary>Force appliquée (niveau × intensité globale), 0..1.</summary>
        public float AppliedStrength => config != null ? _level * config.intensity : 0f;

        void Awake()
        {
            if (config == null) config = ScriptableObject.CreateInstance<FeedbackConfig>();
            CreateVolume();
        }

        void Start()
        {
            _cameras = FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include);
            _level = ComputeTarget();
            Apply();
        }

        void OnDisable()
        {
            _level = 0f;
            Apply();
        }

        void OnDestroy()
        {
            if (_volumeGo != null) Destroy(_volumeGo);
            if (_profile != null) Destroy(_profile);
        }

        void Update()
        {
            _phase = Mathf.Repeat(_phase + config.psychWobbleFrequency * Time.unscaledDeltaTime, 1f);
            _level = Mathf.MoveTowards(_level, ComputeTarget(), config.psychFadeSpeed * Time.unscaledDeltaTime);
            Apply();
        }

        /// <summary>Recherche à nouveau les caméras virtuelles (après un changement de scène ou de joueur).</summary>
        public void RefreshCameras() => _cameras = FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include);

        /// <summary>Place l'effet directement à son niveau visé, sans transition (reprise, tests).</summary>
        public void SnapToTarget()
        {
            _level = ComputeTarget();
            Apply();
        }

        float ComputeTarget()
        {
            if (_moral != MoralManager.Instance) _moral = MoralManager.Instance;
            if (_moral == null || _moral.Config == null || config == null) return 0f;
            float start = _moral.Config.instabilityThreshold;
            float full = Mathf.Min(config.psychFullScore, start - 0.01f);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, full, _moral.Score));
        }

        void Apply()
        {
            float strength = AppliedStrength;

            if (_volume != null)
            {
                _volume.weight = strength;
                _grain.intensity.value = config.psychGrainIntensity;
                _grain.response.value = config.psychGrainResponse;
            }

            float wobble = 1f - config.psychDutchWobble * 0.5f * (1f - Mathf.Sin(_phase * 2f * Mathf.PI));
            float dutch = config.psychMaxDutch * strength * wobble;
            foreach (CinemachineCamera vcam in _cameras)
            {
                if (vcam == null) continue;
                LensSettings lens = vcam.Lens;
                lens.Dutch = dutch;
                vcam.Lens = lens;
            }
        }

        void CreateVolume()
        {
            _volumeGo = new GameObject("PsychologicalEffectsVolume");
            _volumeGo.transform.SetParent(transform, false);
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "PsychologicalEffectsProfile";

            _grain = _profile.Add<FilmGrain>(false);
            _grain.intensity.overrideState = true;
            _grain.response.overrideState = true;

            _volume = _volumeGo.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = config.volumePriority;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;
        }
    }
}
