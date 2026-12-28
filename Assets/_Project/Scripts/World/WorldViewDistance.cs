using Harmont.Core.Rendering;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.World
{
    /// <summary>
    /// Applique un <see cref="WorldViewConfig"/> tant qu'il est actif, à poser à côté du <see cref="CellStreamer"/> :
    /// plan lointain des caméras Cinemachine et brouillard (Volume global créé à l'exécution, au-dessus de ceux des
    /// scènes et sous celui de GraphicsQuality). Hors du monde ouvert, les scènes gardent leurs réglages.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldViewDistance : MonoBehaviour
    {
        [SerializeField] WorldViewConfig config;
        [Tooltip("Priorité du Volume de brouillard : au-dessus des scènes (10), sous GraphicsQuality (1000).")]
        [SerializeField] float volumePriority = 100f;

        GameObject _volume;
        VolumeProfile _profile;

        public WorldViewConfig Config
        {
            get => config;
            set
            {
                config = value;
                if (!isActiveAndEnabled) return;
                Remove();
                Apply();
            }
        }

        void OnEnable() => Apply();

        void OnDisable() => Remove();

        void Apply()
        {
            if (config == null) return;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "WorldViewProfile";
            var fog = _profile.Add<VolumetricFogVolume>();
            fog.density.Override(config.fogDensity);
            fog.maxDistance.Override(config.fogDistance);
            fog.baseHeight.Override(config.fogBaseHeight);
            fog.heightFalloff.Override(config.fogHeightFalloff);

            _volume = new GameObject("WorldViewVolume");
            _volume.transform.SetParent(transform, false);
            var volume = _volume.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = volumePriority;
            volume.sharedProfile = _profile;
            CinemachineCore.CameraUpdatedEvent.AddListener(SetFarClip);
        }

        void Remove()
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(SetFarClip);
            if (_volume != null) Destroy(_volume);
            if (_profile != null) Destroy(_profile);
            _volume = null;
            _profile = null;
        }

        /// <summary>Le Brain réécrit l'objectif à chaque image : repris juste après lui, il se rétablit seul ensuite.</summary>
        void SetFarClip(CinemachineBrain brain)
        {
            if (brain.OutputCamera != null) brain.OutputCamera.farClipPlane = config.farClip;
        }
    }
}
