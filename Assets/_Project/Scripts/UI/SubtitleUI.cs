using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Sous-titres HUD des répliques des PNJ (<see cref="BarkSpoken"/>) à portée de voix du joueur : une ligne par PNJ,
    /// la plus récente en bas ; la plus ancienne cède la place. Un PNJ qui se tait perd la sienne.
    /// Les enregistrements audio (<see cref="AudioLogLineSpoken"/>) y passent aussi, sans condition de portée.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class SubtitleUI : MonoBehaviour
    {
        readonly struct Entry
        {
            public readonly GameObject Speaker;
            public readonly string Text;
            public readonly float End;

            public Entry(GameObject speaker, string text, float end)
            {
                Speaker = speaker;
                Text = text;
                End = end;
            }
        }

        [Tooltip("Joueur qui écoute ; cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerMotor listener;
        [Tooltip("Format d'une ligne ; {0} = nom du PNJ, {1} = réplique.")]
        [SerializeField] string format = "{0} : {1}";
        [Min(1), Tooltip("Nombre de répliques affichées à la fois.")]
        [SerializeField] int maxLines = 2;

        readonly List<Entry> _entries = new();
        Text _text;

        void Awake()
        {
            _text = GetComponent<Text>();
            Refresh();
        }

        void OnEnable()
        {
            EventBus.Subscribe<BarkSpoken>(OnBarkSpoken);
            EventBus.Subscribe<BarkSilenced>(OnBarkSilenced);
            EventBus.Subscribe<AudioLogLineSpoken>(OnLogLine);
            EventBus.Subscribe<AudioLogStopped>(OnLogStopped);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<BarkSpoken>(OnBarkSpoken);
            EventBus.Unsubscribe<BarkSilenced>(OnBarkSilenced);
            EventBus.Unsubscribe<AudioLogLineSpoken>(OnLogLine);
            EventBus.Unsubscribe<AudioLogStopped>(OnLogStopped);
            _entries.Clear();
            Refresh();
        }

        void Update()
        {
            if (_entries.RemoveAll(e => Time.time >= e.End) > 0) Refresh();
        }

        void OnBarkSpoken(BarkSpoken bark)
        {
            if (IsAudible(bark)) Add(bark.speaker, bark.set.speakerName, bark.line, bark.set.duration);
        }

        void OnBarkSilenced(BarkSilenced bark) => Remove(bark.speaker);
        void OnLogLine(AudioLogLineSpoken log) => Add(log.source, log.speakerName, log.line, log.duration);
        void OnLogStopped(AudioLogStopped log) => Remove(log.source);

        void Add(GameObject speaker, string speakerName, string line, float duration)
        {
            _entries.RemoveAll(e => e.Speaker == speaker);
            if (_entries.Count >= maxLines) _entries.RemoveRange(0, _entries.Count - maxLines + 1);
            string text = string.IsNullOrEmpty(speakerName) ? line : string.Format(format, speakerName, line);
            _entries.Add(new Entry(speaker, text, Time.time + duration));
            Refresh();
        }

        void Remove(GameObject speaker)
        {
            if (_entries.RemoveAll(e => e.Speaker == speaker) > 0) Refresh();
        }

        bool IsAudible(BarkSpoken bark)
        {
            if (listener == null) listener = FindAnyObjectByType<PlayerMotor>();
            return listener != null && Vector3.Distance(listener.transform.position, bark.speaker.transform.position)
                <= bark.set.audibleDistance;
        }

        void Refresh()
        {
            _text.text = string.Join("\n", _entries.ConvertAll(e => e.Text));
            _text.enabled = _entries.Count > 0;
        }
    }
}
