using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Harmont.Core.Rendering
{
    /// <summary>Échelle de rendu 3D : pleine, 0,66 ou 0,5.</summary>
    public enum RetroScale
    {
        Full,
        TwoThirds,
        Half,
    }

    /// <summary>
    /// Pixellisation : rend la 3D à une échelle réduite (1, 0,66 ou 0,5) puis l'agrandit au plus proche voisin
    /// (upscaler URP « unity.point » choisi par UniversalRenderPipeline.SetUpscaler). L'interface en
    /// Screen Space Overlay est dessinée après, en pleine résolution : elle reste nette.
    /// F3 fait défiler les modes (Editor et builds de développement seulement).
    /// L'échelle de l'asset URP est restaurée à la désactivation pour ne pas le modifier durablement dans l'Editor.
    /// </summary>
    public sealed class RetroResolution : MonoBehaviour
    {
        // Identifiant stable de l'upscaler intégré d'URP (UniversalRenderPipeline.k_UpscalerId_Point, interne).
        const string PointUpscalerId = "unity.point";

        [Tooltip("Mode appliqué au démarrage.")]
        [SerializeField] RetroScale mode = RetroScale.TwoThirds;

        UniversalRenderPipelineAsset _asset;
        RenderPipeline _pipeline;
        float _savedScale;

        public RetroScale Mode
        {
            get => mode;
            set
            {
                mode = value;
                Apply();
            }
        }

        public static float ScaleOf(RetroScale scale) => scale switch
        {
            RetroScale.TwoThirds => 0.66f,
            RetroScale.Half => 0.5f,
            _ => 1f,
        };

        void OnEnable()
        {
            _asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_asset == null)
            {
                Debug.LogWarning("[Harmont] RetroResolution : aucun asset URP actif.", this);
                return;
            }

            _savedScale = _asset.renderScale;
            _pipeline = null;
            Apply();
        }

        void OnDisable()
        {
            if (_asset == null) return;
            _asset.renderScale = _savedScale;
            _asset = null;
            _pipeline = null;
        }

        void OnValidate()
        {
            if (isActiveAndEnabled) Apply();
        }

        void Update()
        {
            // Le pipeline peut être recréé (modification de l'asset) : l'upscaler choisi est alors perdu.
            if (_asset != null && RenderPipelineManager.currentPipeline != _pipeline) Apply();

            if (!Debug.isDebugBuild) return;
            // Lu directement au clavier : les maps d'entrée sont coupées en pause et en lecture.
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f3Key.wasPressedThisFrame) return;

            Mode = (RetroScale)(((int)mode + 1) % 3);
            Debug.Log($"[Harmont] RetroResolution : échelle {ScaleOf(mode):0.##}.");
        }

        void Apply()
        {
            if (_asset == null) return;
            _asset.renderScale = ScaleOf(mode);

            _pipeline = RenderPipelineManager.currentPipeline;
            if (_pipeline is UniversalRenderPipeline urp && !urp.SetUpscaler(PointUpscalerId))
                Debug.LogWarning($"[Harmont] RetroResolution : upscaler {PointUpscalerId} indisponible.", this);
        }
    }
}
