using Harmont.Core;
using Harmont.Core.Rendering;
using Harmont.Save;
using Unity.Cinemachine;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Harmont.World
{
    /// <summary>Le jour baisse (EventBus).</summary>
    public readonly struct DuskStarted
    {
    }

    /// <summary>La nuit est tombée (EventBus).</summary>
    public readonly struct NightStarted
    {
    }

    /// <summary>Le jour se lève (EventBus).</summary>
    public readonly struct DawnStarted
    {
    }

    /// <summary>
    /// Horloge du monde ouvert, à poser à côté du <see cref="CellStreamer"/>. Fait avancer l'heure et règle d'après elle
    /// la lumière principale, l'ambiance, le ciel (fond uni de la caméra) et la couleur du brouillard.
    /// L'heure est gardée entre les scènes, sauvegardée, et rendue par une reprise au point de contrôle ; elle s'arrête en
    /// pause et dans les scènes sans horloge.
    /// <see cref="DuskStarted"/>, <see cref="NightStarted"/> et <see cref="DawnStarted"/> ne sont publiés que lorsque le
    /// temps s'écoule : après un chargement ou une reprise, lire <see cref="Phase"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup] // réinitialisé à la main par ResetOnLoad
    public sealed class WorldClock : MonoBehaviour
    {
        /// <summary>Valeur de <see cref="s_hour"/> tant qu'aucune horloge n'a tourné.</summary>
        const double NotStarted = -1d;

        static double s_hour = NotStarted;

        [SerializeField] WorldClockConfig config;
        [Tooltip("Lumière directionnelle à faire tourner ; vide : celle de la scène, créée s'il n'y en a pas.")]
        [SerializeField] Light mainLight;
        [Tooltip("Priorité du Volume de couleur du brouillard : au-dessus de WorldViewDistance (100), sous GraphicsQuality (1000).")]
        [SerializeField] float volumePriority = 110f;

        GameObject _volume;
        VolumeProfile _profile;
        VolumetricFogVolume _fog;
        Camera _camera;
        Color _cameraColor, _sky;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Clear();

        /// <summary>Oublie l'heure : la prochaine horloge part de l'heure de départ (tests, nouvelle partie).</summary>
        public static void Clear() => s_hour = NotStarted;

        /// <summary>Accès de la sauvegarde à l'heure du monde.</summary>
        public static ISaveable Saveable { get; } = new Adapter();

        /// <summary>À affecter aussitôt le composant ajouté par script.</summary>
        public WorldClockConfig Config
        {
            get => config;
            set => config = value;
        }

        /// <summary>Heure du monde, de 0 à 24 exclu.</summary>
        public double Hour => s_hour >= 0d ? s_hour : config != null ? config.startHour : 0d;

        public DayPhase Phase => config != null ? config.PhaseAt(Hour) : DayPhase.Day;

        void OnDisable()
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(PaintSky);
            // La caméra suit le joueur dans la scène suivante ; lumière et ambiance, elles, partent avec la scène.
            if (_camera != null) _camera.backgroundColor = _cameraColor;
            if (_volume != null) Destroy(_volume);
            if (_profile != null) Destroy(_profile);
            _camera = null;
            _volume = null;
            _profile = null;
            _fog = null;
        }

        void Update()
        {
            if (config == null) return;
            Advance(Time.deltaTime * WorldClockConfig.HoursPerDay / (config.dayMinutes * 60d));
            if (_volume == null) Setup();
            Apply();
        }

        /// <summary>Fait passer ces heures et publie, dans l'ordre, les phases commencées entre-temps.</summary>
        public void Advance(double hours)
        {
            s_hour = Hour;
            while (hours > 0d)
            {
                DayPhase next = NextPhase(out double wait);
                if (hours < wait)
                {
                    s_hour = WorldClockConfig.Wrap(s_hour + hours);
                    return;
                }
                hours -= wait;
                s_hour = config.StartOf(next);
                switch (next)
                {
                    case DayPhase.Dusk: EventBus.Publish(new DuskStarted()); break;
                    case DayPhase.Night: EventBus.Publish(new NightStarted()); break;
                    case DayPhase.Dawn: EventBus.Publish(new DawnStarted()); break;
                }
            }
        }

        DayPhase NextPhase(out double wait)
        {
            var next = (DayPhase)(((int)config.PhaseAt(s_hour) + 1) % 4);
            wait = WorldClockConfig.HoursBetween(s_hour, config.StartOf(next));
            if (wait <= 0d) wait = WorldClockConfig.HoursPerDay; // phases confondues : pas de boucle sans fin
            return next;
        }

        void Setup()
        {
            if (mainLight == null) mainLight = FindMainLight();
            RenderSettings.sun = mainLight;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "WorldClockProfile";
            _fog = _profile.Add<VolumetricFogVolume>();
            _volume = new GameObject("WorldClockVolume");
            _volume.transform.SetParent(transform, false);
            var volume = _volume.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = volumePriority;
            volume.sharedProfile = _profile;
            CinemachineCore.CameraUpdatedEvent.AddListener(PaintSky);
        }

        Light FindMainLight()
        {
            if (RenderSettings.sun != null) return RenderSettings.sun;
            foreach (Light candidate in FindObjectsByType<Light>())
                if (candidate.type == LightType.Directional) return candidate;
            var created = new GameObject("WorldClockLight").AddComponent<Light>();
            created.transform.SetParent(transform, false);
            created.type = LightType.Directional;
            created.shadows = LightShadows.Soft;
            return created;
        }

        void Apply()
        {
            WorldClockConfig.Look look = config.LookAt(s_hour);
            Quaternion rotation = config.LightRotationAt(s_hour, out float fade);
            if (mainLight != null)
            {
                mainLight.transform.rotation = rotation;
                mainLight.color = look.light;
                mainLight.intensity = look.lightIntensity * fade;
            }
            RenderSettings.ambientLight = look.ambient;
            _fog.color.Override(look.fog.linear); // le shader la lit telle quelle, en linéaire
            _fog.mainLightScattering.Override(config.fogLightScattering);
            _sky = look.sky;
        }

        void PaintSky(CinemachineBrain brain)
        {
            Camera output = brain.OutputCamera;
            if (output == null) return;
            if (output != _camera)
            {
                if (_camera != null) _camera.backgroundColor = _cameraColor;
                _camera = output;
                _cameraColor = output.backgroundColor;
            }
            output.backgroundColor = _sky;
        }

        sealed class Adapter : ISaveable
        {
            public void SaveTo(SaveData data) => data.worldHour = s_hour;

            public void LoadFrom(SaveData data, ISaveAssets assets) => s_hour = data.worldHour;
        }
    }
}
