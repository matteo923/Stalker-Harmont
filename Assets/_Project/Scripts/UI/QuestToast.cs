using System.Collections.Generic;
using Harmont.Core;
using Harmont.Quests;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Notifications de quête du HUD : nouvelle quête, objectif mis à jour, quête terminée, suivies du titre de la quête.
    /// Une seule à la fois, les suivantes attendent leur tour ; suspendues quand le jeu est figé.
    /// Ne montre jamais les conséquences du choix final (morale, récompenses).
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class QuestToast : MonoBehaviour
    {
        enum Kind { Started, Updated, Completed }

        readonly struct Entry
        {
            public readonly QuestData Quest;
            public readonly Kind Kind;

            public Entry(QuestData quest, Kind kind)
            {
                Quest = quest;
                Kind = kind;
            }
        }

        [SerializeField] string startedLabel = "Nouvelle quête";
        [SerializeField] string updatedLabel = "Objectif mis à jour";
        [SerializeField] string completedLabel = "Quête terminée";
        [Min(0.1f), Tooltip("Durée d'affichage d'une notification, en secondes.")]
        [SerializeField] float duration = 2.5f;
        [Min(0f), Tooltip("Temps vide entre deux notifications, en secondes.")]
        [SerializeField] float gap = 0.25f;

        readonly List<Entry> _pending = new();
        Text _text;
        float _hideAt, _nextAt;

        void Awake()
        {
            _text = GetComponent<Text>();
            _text.enabled = false;
        }

        void OnEnable()
        {
            EventBus.Subscribe<QuestStarted>(OnStarted);
            EventBus.Subscribe<QuestAdvanced>(OnAdvanced);
            EventBus.Subscribe<QuestCompleted>(OnCompleted);
            EventBus.Subscribe<QuestFailed>(OnFailed);
            EventBus.Subscribe<RetryRequested>(OnRetryRequested);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<QuestStarted>(OnStarted);
            EventBus.Unsubscribe<QuestAdvanced>(OnAdvanced);
            EventBus.Unsubscribe<QuestCompleted>(OnCompleted);
            EventBus.Unsubscribe<QuestFailed>(OnFailed);
            EventBus.Unsubscribe<RetryRequested>(OnRetryRequested);
            Clear();
        }

        // Affichage différé à Update : la dernière étape et la fin de la quête arrivent ensemble, seule la fin doit rester.
        void Update()
        {
            if (_text.enabled && Time.time >= _hideAt) _text.enabled = false;
            if (_pending.Count == 0 || Time.time < _nextAt || Time.timeScale == 0f) return;

            Entry entry = _pending[0];
            _pending.RemoveAt(0);
            _text.text = $"{Label(entry.Kind)}\n{entry.Quest.title}";
            _text.enabled = true;
            _hideAt = Time.time + duration;
            _nextAt = _hideAt + gap;
        }

        void OnStarted(QuestStarted e) => _pending.Add(new Entry(e.quest, Kind.Started));

        void OnAdvanced(QuestAdvanced e)
        {
            RemovePendingUpdate(e.quest);
            _pending.Add(new Entry(e.quest, Kind.Updated));
        }

        void OnCompleted(QuestCompleted e)
        {
            RemovePendingUpdate(e.quest);
            _pending.Add(new Entry(e.quest, Kind.Completed));
        }

        void OnFailed(QuestFailed e) => _pending.RemoveAll(p => p.Quest == e.quest);

        // Le point de contrôle ramène les quêtes en arrière : ces notifications ne valent plus.
        void OnRetryRequested(RetryRequested _) => Clear();

        void RemovePendingUpdate(QuestData quest) => _pending.RemoveAll(p => p.Quest == quest && p.Kind == Kind.Updated);

        void Clear()
        {
            _pending.Clear();
            _text.enabled = false;
            _hideAt = _nextAt = 0f;
        }

        string Label(Kind kind) => kind switch
        {
            Kind.Started => startedLabel,
            Kind.Updated => updatedLabel,
            _ => completedLabel,
        };
    }
}
