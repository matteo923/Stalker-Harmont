using Harmont.Core.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.Trailer
{
    /// <summary>
    /// Bandes noires : une caméra de fond, qui ne dessine rien, remplit tout l'écran de noir ; la caméra du plan est
    /// réduite (Camera.rect) au format de <see cref="TrailerSettings"/>. Sur du 1920 × 1080 en 2,39:1, l'image fait
    /// 803 pixels de haut. Le rect suit la taille de l'écran.
    /// </summary>
    public sealed class TrailerLetterbox : MonoBehaviour
    {
        [SerializeField] TrailerSettings settings;
        [SerializeField] Camera shotCamera;
        [Tooltip("Caméra noire plein écran, rendue avant celle du plan. Ses Volumes sont lus sur son propre layer.")]
        [SerializeField] Camera backgroundCamera;

        VolumeProfile _profile;
        Volume _volume;

        void OnEnable()
        {
            if (settings == null || shotCamera == null || backgroundCamera == null)
            {
                Debug.LogError("[TrailerLetterbox] Références manquantes.", this);
                enabled = false;
                return;
            }

            // Le brouillard du Renderer s'applique à toute caméra, même sans Volume : sans cela, les bandes seraient grises.
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "LetterboxNoFog";
            _profile.Add<VolumetricFogVolume>().density.Override(0f);
            _volume = backgroundCamera.gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.sharedProfile = _profile;
            Apply();
        }

        void OnDisable()
        {
            if (_volume != null) Destroy(_volume);
            if (_profile != null) Destroy(_profile);
        }

        void LateUpdate() => Apply();

        void Apply()
        {
            Rect rect = ComputeRect((float)backgroundCamera.pixelWidth / backgroundCamera.pixelHeight, settings.AspectRatio);
            if (shotCamera.rect != rect) shotCamera.rect = rect;
        }

        /// <summary>Plus grand rect centré au format <paramref name="image"/> dans un écran au format <paramref name="screen"/>.</summary>
        public static Rect ComputeRect(float screen, float image)
        {
            float width = Mathf.Min(1f, image / screen);
            float height = Mathf.Min(1f, screen / image);
            return new Rect((1f - width) * 0.5f, (1f - height) * 0.5f, width, height);
        }
    }
}
