using System.Collections.Generic;
using Harmont.Audio;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Silence à l'approche d'un Visiteur : en état Passive ou Observing (<see cref="VisitorAI.State"/>), quand
    /// l'auditeur (<see cref="AudioListener"/>) est à moins de <see cref="VisitorConfig.ambientSilenceRadius"/>,
    /// les sons d'ambiance (<see cref="AmbientAudioGroup"/>) baissent progressivement, jusqu'au plancher
    /// <see cref="VisitorConfig.ambientSilenceFloor"/> à <see cref="VisitorConfig.ambientSilenceInnerRadius"/>,
    /// puis reviennent quand il s'éloigne, change d'état ou disparaît (fondus réglables).
    /// Plusieurs Visiteurs : le plus proche l'emporte.
    /// À mesure que le silence tombe, le Visiteur émet un bourdonnement grave et statique
    /// (<see cref="PlaceholderSound.Drone"/>) qui monte en volume et en hauteur avec lui.
    /// </summary>
    [RequireComponent(typeof(VisitorAI))]
    [DisallowMultipleComponent]
    public sealed class VisitorAudioPresence : MonoBehaviour
    {
        VisitorAI _ai;
        AudioListener _listener;
        AudioSource _drone;
        float _silence;

        /// <summary>Force du silence imposé, de 0 (aucun) à 1 (plein), après fondu.</summary>
        public float Silence => _silence;

        /// <summary>Gain que ce Visiteur impose aux sons d'ambiance (1 = intact).</summary>
        public float Gain
        {
            get
            {
                VisitorConfig config = _ai != null ? _ai.Config : null;
                return config != null ? Mathf.Lerp(1f, config.ambientSilenceFloor, _silence) : 1f;
            }
        }

        /// <summary>Source du bourdonnement grave, créée à l'éveil.</summary>
        public AudioSource Drone => _drone;

        void Awake()
        {
            _ai = GetComponent<VisitorAI>();
            _drone = gameObject.AddComponent<AudioSource>();
            _drone.clip = PlaceholderAudio.Get(PlaceholderSound.Drone);
            _drone.loop = true;
            _drone.playOnAwake = false;
            _drone.volume = 0f;
            _drone.rolloffMode = AudioRolloffMode.Linear;
            _drone.minDistance = 1f;
            _drone.dopplerLevel = 0f;
        }

        void OnEnable() => AmbientAudioGroup.AddPresence(this);

        void OnDisable()
        {
            _silence = 0f;
            if (_drone != null) { _drone.volume = 0f; _drone.Stop(); }
            AmbientAudioGroup.RemovePresence(this);
        }

        void Update()
        {
            VisitorConfig config = _ai.Config;
            if (config == null) return;

            float target = 0f;
            bool active = _ai.State == VisitorState.Passive || _ai.State == VisitorState.Observing;
            if (active && TryGetListener(out Transform ear))
            {
                float distance = Vector3.Distance(ear.position, transform.position);
                float inner = Mathf.Min(config.ambientSilenceInnerRadius, config.ambientSilenceRadius);
                target = distance >= config.ambientSilenceRadius ? 0f
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(config.ambientSilenceRadius, inner, distance));
            }

            float fade = target > _silence ? config.ambientSilenceFadeIn : config.ambientSilenceFadeOut;
            _silence = Mathf.MoveTowards(_silence, target, Time.deltaTime / fade);
            UpdateDrone(config);
        }

        // Le bourdonnement monte quand le silence tombe (courbe quadratique : discret au bord, net au contact).
        void UpdateDrone(VisitorConfig config)
        {
            if (_silence <= 0f)
            {
                if (_drone.isPlaying) _drone.Stop();
                _drone.volume = 0f;
                return;
            }

            _drone.spatialBlend = config.droneSpatialBlend;
            _drone.maxDistance = Mathf.Max(config.droneMaxDistance, _drone.minDistance + 0.1f);
            _drone.volume = config.droneVolume * _silence * _silence;
            _drone.pitch = Mathf.Lerp(config.droneLowPitch, 1f, _silence);
            if (!_drone.isPlaying) _drone.Play();
        }

        void LateUpdate() => AmbientAudioGroup.Apply();

        bool TryGetListener(out Transform ear)
        {
            if (_listener == null || !_listener.isActiveAndEnabled)
                _listener = FindAnyObjectByType<AudioListener>();
            ear = _listener != null ? _listener.transform : null;
            return ear != null;
        }
    }

    /// <summary>
    /// Sons d'ambiance, regroupés à part pour être baissés ensemble par les <see cref="VisitorAudioPresence"/>.
    /// En font partie les sources inscrites par <see cref="Register"/> et, relevées d'elles-mêmes, les sources
    /// posées dans le monde qui tournent en boucle (<see cref="IsAmbient"/>) ; jamais celles d'un Visiteur.
    /// Le gain multiplie le volume que chaque source a reçu de son propre script : un volume réécrit par
    /// celui-ci devient la nouvelle base, et la base est rendue quand plus aucun Visiteur n'impose de silence.
    /// </summary>
    [NoAutoStaticsCleanup] // état vidé à la main par ResetStatics
    public static class AmbientAudioGroup
    {
        sealed class Entry
        {
            public AudioSource source;
            public float baseVolume;
            public float written;
            public bool attenuated;
        }

        const float RescanInterval = 1f;

        static readonly List<Entry> Entries = new();
        static readonly HashSet<AudioSource> Explicit = new();
        static readonly List<VisitorAudioPresence> Presences = new();
        static int _appliedFrame = -1;
        static float _nextRescan;

        /// <summary>Gain appliqué en ce moment aux sons d'ambiance (1 = intact).</summary>
        public static float CurrentGain { get; private set; } = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Entries.Clear();
            Explicit.Clear();
            Presences.Clear();
            _appliedFrame = -1;
            _nextRescan = 0f;
            CurrentGain = 1f;
        }

        /// <summary>Source posée dans le monde (3D) et en boucle : un son d'ambiance.</summary>
        public static bool IsAmbient(AudioSource source) =>
            source != null && source.loop && source.spatialBlend >= 0.5f
            && source.GetComponentInParent<VisitorAI>() == null;

        /// <summary>Inscrit une source dans l'ambiance, quels que soient ses réglages.</summary>
        public static void Register(AudioSource source)
        {
            if (source == null || !Explicit.Add(source)) return;
            Track(source);
        }

        /// <summary>Retire une source de l'ambiance et lui rend son volume.</summary>
        public static void Unregister(AudioSource source)
        {
            Explicit.Remove(source);
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                if (Entries[i].source != source) continue;
                Restore(Entries[i]);
                Entries.RemoveAt(i);
            }
        }

        /// <summary>Vrai si la source fait partie de l'ambiance suivie.</summary>
        public static bool Contains(AudioSource source)
        {
            foreach (Entry entry in Entries)
                if (entry.source == source) return true;
            return false;
        }

        internal static void AddPresence(VisitorAudioPresence presence)
        {
            if (!Presences.Contains(presence)) Presences.Add(presence);
            _nextRescan = 0f;
        }

        internal static void RemovePresence(VisitorAudioPresence presence)
        {
            Presences.Remove(presence);
            if (Presences.Count > 0) return;
            foreach (Entry entry in Entries) Restore(entry);
            CurrentGain = 1f;
        }

        /// <summary>Applique le gain du Visiteur le plus imposant (une fois par image).</summary>
        internal static void Apply()
        {
            if (_appliedFrame == Time.frameCount) return;
            _appliedFrame = Time.frameCount;

            if (Time.time >= _nextRescan)
            {
                _nextRescan = Time.time + RescanInterval;
                Rescan();
            }

            float gain = 1f;
            foreach (VisitorAudioPresence presence in Presences)
                if (presence != null) gain = Mathf.Min(gain, presence.Gain);
            CurrentGain = gain;

            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = Entries[i];
                if (entry.source == null) { Entries.RemoveAt(i); continue; }

                // Volume changé par le script de la source : c'est la nouvelle base.
                if (!entry.attenuated || !Mathf.Approximately(entry.source.volume, entry.written))
                    entry.baseVolume = entry.source.volume;

                if (gain >= 1f) { Restore(entry); continue; }
                entry.written = entry.baseVolume * gain;
                entry.source.volume = entry.written;
                entry.attenuated = true;
            }
        }

        static void Rescan()
        {
            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude))
                if (IsAmbient(source)) Track(source);
        }

        static void Track(AudioSource source)
        {
            if (Contains(source)) return;
            Entries.Add(new Entry { source = source, baseVolume = source.volume });
        }

        static void Restore(Entry entry)
        {
            if (!entry.attenuated) return;
            entry.attenuated = false;
            if (entry.source != null && Mathf.Approximately(entry.source.volume, entry.written))
                entry.source.volume = entry.baseVolume;
        }
    }
}
