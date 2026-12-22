using System.Collections.Generic;
using Harmont.AI;
using Harmont.Core;
using Harmont.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Sous-titres HUD des répliques des PNJ (<see cref="BarkSpoken"/>) à portée de voix du joueur : une ligne par PNJ,
    /// la plus récente en bas ; la plus ancienne cède la place. Un PNJ qui se tait perd la sienne.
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
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<BarkSpoken>(OnBarkSpoken);
            EventBus.Unsubscribe<BarkSilenced>(OnBarkSilenced);
            _entries.Clear();
            Refresh();
        }

        void Update()
        {
            if (_entries.RemoveAll(e => Time.time >= e.End) > 0) Refresh();
        }

        void OnBarkSpoken(BarkSpoken bark)
        {
            if (!IsAudible(bark)) return;
            _entries.RemoveAll(e => e.Speaker == bark.speaker);
            if (_entries.Count >= maxLines) _entries.RemoveRange(0, _entries.Count - maxLines + 1);
            string text = string.IsNullOrEmpty(bark.set.speakerName)
                ? bark.line : string.Format(format, bark.set.speakerName, bark.line);
            _entries.Add(new Entry(bark.speaker, text, Time.time + bark.set.duration));
            Refresh();
        }

        void OnBarkSilenced(BarkSilenced bark)
        {
            if (_entries.RemoveAll(e => e.Speaker == bark.speaker) > 0) Refresh();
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
