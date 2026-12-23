using System;
using Harmont.Audio;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Publié à chaque réplique d'un enregistrement en cours de lecture ; SubtitleUI l'affiche.</summary>
    public readonly struct AudioLogLineSpoken
    {
        /// <summary>Objet qui porte le lecteur.</summary>
        public readonly GameObject source;
        public readonly string speakerName;
        public readonly string line;
        /// <summary>Durée d'affichage (s).</summary>
        public readonly float duration;

        public AudioLogLineSpoken(GameObject source, string speakerName, string line, float duration)
        {
            this.source = source;
            this.speakerName = speakerName;
            this.line = line;
            this.duration = duration;
        }
    }

    /// <summary>Publié quand un enregistrement s'arrête, à sa fin ou avant.</summary>
    public readonly struct AudioLogStopped
    {
        public readonly GameObject source;

        public AudioLogStopped(GameObject source) => this.source = source;
    }

    /// <summary>Réplique sous-titrée d'un enregistrement ; elle commence à la fin de la précédente.</summary>
    [Serializable]
    public sealed class AudioLogLine
    {
        [TextArea(2, 4)] public string text;
        [Min(0.1f), Tooltip("Durée (s), à caler sur le fichier audio s'il y en a un.")]
        public float duration = 3f;
    }

    /// <summary>Enregistrement audio joint à une note (<see cref="NoteData.Recording"/>) et lu depuis le PDA.</summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Audio Log", fileName = "AudioLog")]
    public sealed class AudioLog : ScriptableObject
    {
        [Tooltip("Voix enregistrée ; vide : bip et souffle de bande générés par code.")]
        public AudioClip clip;
        [Tooltip("Nom affiché devant les sous-titres ; facultatif.")]
        public string speakerName;
        public AudioLogLine[] lines = Array.Empty<AudioLogLine>();

        /// <summary>Durée (s) hors bip : celle des répliques, ou du fichier s'il est plus long.</summary>
        public float Duration
        {
            get
            {
                float total = 0f;
                foreach (AudioLogLine line in lines) total += line.duration;
                return clip != null ? Mathf.Max(total, clip.length) : total;
            }
        }

        /// <summary>Indice de la réplique à cet instant (s) ; -1 avant la première et après la dernière.</summary>
        public int LineAt(float time)
        {
            if (time < 0f) return -1;
            for (int i = 0; i < lines.Length; i++)
            {
                time -= lines[i].duration;
                if (time < 0f) return i;
            }
            return -1;
        }
    }

    /// <summary>
    /// Lit un <see cref="AudioLog"/> à la fois, en 2D, et publie ses sous-titres. Suspendu tant que le jeu est figé.
    /// Sans fichier audio : bip, souffle en boucle pendant les répliques, bip de fin.
    /// Ajouté à l'exécution (AddComponent) : jamais dans une scène ni un prefab, ce fichier porte le nom de l'asset.
    /// </summary>
    public sealed class AudioLogPlayer : MonoBehaviour
    {
        AudioSource _source;
        float _time; // négatif pendant le bip de début
        int _line = -1;
        bool _paused;

        /// <summary>Enregistrement en cours ; null à l'arrêt.</summary>
        public AudioLog Current { get; private set; }
        /// <summary>Réplique en cours ; null entre deux.</summary>
        public string CurrentLine => Current != null && _line >= 0 ? Current.lines[_line].text : null;

        /// <summary>Lecture, arrêt ou changement de réplique.</summary>
        public event Action Changed;

        void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
        }

        void OnDisable() => Stop();

        /// <summary>Lit l'enregistrement depuis le début ; celui en cours s'arrête.</summary>
        public void Play(AudioLog log)
        {
            Stop();
            if (log == null) return;
            Current = log;
            _line = -1;
            _paused = false;
            bool recorded = log.clip != null;
            _source.clip = recorded ? log.clip : PlaceholderAudio.Get(PlaceholderSound.TapeHiss);
            _source.loop = !recorded;
            _source.Play();
            _time = 0f;
            if (!recorded) _time = -PlayBeep();
            UpdateLine();
            Changed?.Invoke();
        }

        /// <summary>Coupe la lecture ; sans effet à l'arrêt.</summary>
        public void Stop()
        {
            if (Current == null) return;
            if (_source != null) _source.Stop();
            Current = null;
            _line = -1;
            EventBus.Publish(new AudioLogStopped(gameObject));
            Changed?.Invoke();
        }

        void Update()
        {
            if (Current == null) return;
            // Une AudioSource ignore timeScale : la suspendre avec les sous-titres.
            bool frozen = Time.timeScale == 0f;
            if (frozen != _paused)
            {
                _paused = frozen;
                if (frozen) _source.Pause();
                else _source.UnPause();
            }
            if (frozen) return;

            _time += Time.deltaTime;
            if (_time >= Current.Duration)
            {
                bool recorded = Current.clip != null;
                Stop();
                if (!recorded) PlayBeep();
            }
            else if (UpdateLine()) Changed?.Invoke();
        }

        /// <summary>Passe à la réplique de l'instant et la publie ; vrai si elle a changé.</summary>
        bool UpdateLine()
        {
            int line = Current.LineAt(_time);
            if (line == _line) return false;
            _line = line;
            if (line >= 0)
                EventBus.Publish(new AudioLogLineSpoken(gameObject, Current.speakerName, Current.lines[line].text, Current.lines[line].duration));
            return true;
        }

        /// <summary>Joue le bip et renvoie sa durée (s).</summary>
        float PlayBeep()
        {
            AudioClip beep = PlaceholderAudio.Get(PlaceholderSound.TapeBeep);
            _source.PlayOneShot(beep);
            return beep.length;
        }
    }
}
