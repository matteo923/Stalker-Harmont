using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Applique un QualityPreset : échelle de rendu (via RetroResolution), pas et résolution du brouillard
    /// (Volume global dédié créé à l'exécution, prioritaire sur ceux de la scène), ombres de l'asset URP actif
    /// (restaurées à la désactivation pour ne pas modifier l'asset durablement dans l'Editor).
    /// Choix : argument <c>-quality &lt;id du préréglage&gt;</c>, sinon dernier choix sauvegardé, sinon préréglage par défaut.
    /// F4 fait défiler les préréglages (Editor et builds de développement). <c>-fpslog</c> écrit le FPS moyen
    /// dans le journal toutes les <see cref="fpsLogInterval"/> secondes.
    /// </summary>
    public sealed class GraphicsQuality : MonoBehaviour
    {
        const string QualityArgument = "-quality";
        const string FpsLogArgument = "-fpslog";
        const string PrefsKey = "Harmont.QualityPreset";

        [Tooltip("Préréglages disponibles, du plus léger au plus lourd.")]
        [SerializeField] QualityPreset[] presets = Array.Empty<QualityPreset>();
        [Tooltip("Index du préréglage utilisé sans argument ni choix sauvegardé.")]
        [SerializeField, Min(0)] int defaultPreset;
        [Tooltip("Pixellisation pilotée par le préréglage.")]
        [SerializeField] RetroResolution retroResolution;
        [Tooltip("Priorité du Volume de brouillard créé (au-dessus des Volumes de la scène).")]
        [SerializeField] float volumePriority = 1000f;
        [Tooltip("Période de mesure du FPS moyen avec -fpslog, en secondes.")]
        [SerializeField, Min(0.5f)] float fpsLogInterval = 5f;

        UniversalRenderPipelineAsset _asset;
        float _savedShadowDistance;
        int _savedCascades, _savedMainResolution, _savedAdditionalResolution;
        GameObject _volumeGo;
        VolumeProfile _profile;
        VolumetricFogVolume _fog;
        int _index = -1;
        bool _fpsLog;
        float _fpsTime;
        int _fpsFrames;

        public QualityPreset Current => _index >= 0 && _index < presets.Length ? presets[_index] : null;
        public int CurrentIndex => _index;
        public int PresetCount => presets.Length;

        void OnEnable()
        {
            _asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_asset != null)
            {
                _savedShadowDistance = _asset.shadowDistance;
                _savedCascades = _asset.shadowCascadeCount;
                _savedMainResolution = _asset.mainLightShadowmapResolution;
                _savedAdditionalResolution = _asset.additionalLightsShadowmapResolution;
            }
            else
            {
                Debug.LogWarning("[Harmont] GraphicsQuality : aucun asset URP actif, ombres non réglées.", this);
            }

            CreateFogVolume();
            _fpsLog = HasArgument(FpsLogArgument);
            Select(InitialIndex(), false);
        }

        void OnDisable()
        {
            if (_asset != null)
            {
                _asset.shadowDistance = _savedShadowDistance;
                _asset.shadowCascadeCount = _savedCascades;
                _asset.mainLightShadowmapResolution = _savedMainResolution;
                _asset.additionalLightsShadowmapResolution = _savedAdditionalResolution;
                _asset = null;
            }

            if (_volumeGo != null) Destroy(_volumeGo);
            if (_profile != null) Destroy(_profile);
            _volumeGo = null;
            _profile = null;
            _fog = null;
        }

        void Update()
        {
            if (_fpsLog) LogFps();

            if (!Debug.isDebugBuild || presets.Length == 0) return;
            // Lu directement au clavier : les maps d'entrée sont coupées en pause et en lecture.
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f4Key.wasPressedThisFrame)
                Select((_index + 1) % presets.Length, true);
        }

        /// <summary>Applique le préréglage d'index donné ; s'il est sauvegardé, il sera repris aux prochains chargements.</summary>
        public void Select(int index, bool save)
        {
            if (index < 0 || index >= presets.Length || presets[index] == null)
            {
                Debug.LogWarning($"[Harmont] GraphicsQuality : préréglage {index} absent.", this);
                return;
            }

            _index = index;
            QualityPreset preset = presets[index];
            Apply(preset);
            if (save)
            {
                PlayerPrefs.SetString(PrefsKey, preset.id);
                PlayerPrefs.Save();
            }
            Debug.Log($"[Harmont] GraphicsQuality : préréglage {preset.id}.");
        }

        void Apply(QualityPreset preset)
        {
            if (retroResolution != null) retroResolution.Mode = preset.renderScale;

            if (_fog != null)
            {
                _fog.steps.Override(preset.fogSteps);
                _fog.resolution.Override(preset.fogResolution);
            }

            if (_asset != null)
            {
                _asset.shadowDistance = preset.shadowDistance;
                _asset.shadowCascadeCount = preset.shadowCascades;
                _asset.mainLightShadowmapResolution = preset.mainLightShadowResolution;
                _asset.additionalLightsShadowmapResolution = preset.additionalLightsShadowResolution;
            }
        }

        int InitialIndex()
        {
            string requested = ReadArgument(QualityArgument) ?? PlayerPrefs.GetString(PrefsKey, null);
            int found = IndexOf(requested);
            if (found >= 0) return found;
            if (!string.IsNullOrEmpty(requested))
                Debug.LogWarning($"[Harmont] GraphicsQuality : préréglage « {requested} » inconnu.", this);
            return Mathf.Clamp(defaultPreset, 0, Mathf.Max(0, presets.Length - 1));
        }

        public int IndexOf(string presetName)
        {
            if (string.IsNullOrEmpty(presetName)) return -1;
            for (int i = 0; i < presets.Length; i++)
            {
                if (presets[i] != null && string.Equals(presets[i].id, presetName, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        // Volume global créé à l'exécution : seuls les pas et la résolution du brouillard sont remplacés,
        // densité, couleur et le reste viennent toujours des Volumes de la scène.
        void CreateFogVolume()
        {
            _volumeGo = new GameObject("GraphicsQualityVolume");
            _volumeGo.transform.SetParent(transform, false);
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "GraphicsQualityProfile";
            _fog = _profile.Add<VolumetricFogVolume>(false);
            var volume = _volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = volumePriority;
            volume.sharedProfile = _profile;
        }

        void LogFps()
        {
            _fpsFrames++;
            _fpsTime += Time.unscaledDeltaTime;
            if (_fpsTime < fpsLogInterval) return;
            string preset = Current != null ? Current.id : "?";
            Debug.Log($"[Harmont] FPS moyen {_fpsFrames / _fpsTime:0.0} ({Screen.width}x{Screen.height}, {preset}).");
            _fpsFrames = 0;
            _fpsTime = 0f;
        }

        static string ReadArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        static bool HasArgument(string name)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
