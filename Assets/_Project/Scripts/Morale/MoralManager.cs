using System;
using System.Collections.Generic;
using Harmont.Save;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Morale
{
    /// <summary>Un changement de morale : raison et delta réellement appliqué (après bornes).</summary>
    public readonly struct MoralChange
    {
        public readonly string reason;
        public readonly float delta;

        public MoralChange(string reason, float delta)
        {
            this.reason = reason;
            this.delta = delta;
        }
    }

    /// <summary>Morale enregistrée au point de contrôle : score et copie figée de l'historique.</summary>
    public sealed class MoralSnapshot
    {
        public readonly float score;
        public readonly IReadOnlyList<MoralChange> history;

        public MoralSnapshot(float score, IReadOnlyList<MoralChange> history)
        {
            this.score = score;
            this.history = history;
        }
    }

    /// <summary>
    /// Morale du joueur : un seul exemplaire, persistant entre les scènes (DontDestroyOnLoad en jeu).
    /// Le score est borné par <see cref="MoralConfig"/> et ne sert qu'à la logique : le joueur ne voit jamais le chiffre,
    /// l'affichage passe par <see cref="State"/> ou <see cref="OnMoralChanged"/>.
    /// </summary>
    [NoAutoStaticsCleanup] // s_instance réinitialisé à la main par ResetStatics
    public sealed class MoralManager : MonoBehaviour, ISaveable
    {
        [SerializeField] MoralConfig config;

        static MoralManager s_instance;

        float moralScore;
        readonly List<MoralChange> history = new();

        /// <summary>Exemplaire actif, null s'il n'y en a pas.</summary>
        public static MoralManager Instance => s_instance;

        /// <summary>Score borné : logique interne seulement, jamais affiché au joueur.</summary>
        public float Score => moralScore;

        /// <summary>État déduit du score et des seuils.</summary>
        public MoralState State => ComputeState(moralScore);

        /// <summary>Vrai sous le seuil d'instabilité.</summary>
        public bool IsUnstable => config != null && moralScore < config.instabilityThreshold;

        /// <summary>Changements de score dans l'ordre (raison, delta appliqué).</summary>
        public IReadOnlyList<MoralChange> History => history;

        /// <summary>Réglages utilisés.</summary>
        public MoralConfig Config => config;

        /// <summary>Levé à chaque changement de score : (score, état).</summary>
        public event Action<float, MoralState> OnMoralChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_instance = null;

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }
            s_instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);
            if (config != null)
                Initialize(config);
        }

        void OnDestroy()
        {
            if (s_instance == this)
                s_instance = null;
        }

        /// <summary>Applique les réglages, remet le score à la valeur de départ et vide l'historique, sans lever d'événement.</summary>
        public void Initialize(MoralConfig moralConfig)
        {
            if (moralConfig == null)
                throw new ArgumentNullException(nameof(moralConfig));
            config = moralConfig;
            moralScore = Mathf.Clamp(config.start, config.min, config.max);
            history.Clear();
            if (s_instance == null)
                s_instance = this;
        }

        /// <summary>Ajoute <paramref name="delta"/> au score (borné) ; lève OnMoralChanged si le score change.</summary>
        public void ModifyMoral(float delta, string reason)
        {
            if (config == null)
            {
                Debug.LogError("[Morale] MoralManager sans MoralConfig.", this);
                return;
            }
            float previous = moralScore;
            moralScore = Mathf.Clamp(moralScore + delta, config.min, config.max);
            if (Mathf.Approximately(previous, moralScore))
                return;

            history.Add(new MoralChange(reason, moralScore - previous));
            MoralState state = State;
#if UNITY_EDITOR
            Debug.Log($"[Morale] {delta:+0.##;-0.##} ({reason}) : {previous:0.##} → {moralScore:0.##}, {state}", this);
#endif
            OnMoralChanged?.Invoke(moralScore, state);
        }

        /// <summary>Copie du score et de l'historique, pour le point de contrôle.</summary>
        public MoralSnapshot CaptureSnapshot() => new(moralScore, history.ToArray());

        /// <summary>Remet le score (borné) et l'historique enregistrés ; lève OnMoralChanged si le score change.</summary>
        public void RestoreSnapshot(MoralSnapshot snapshot)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            float previous = moralScore;
            moralScore = config != null ? Mathf.Clamp(snapshot.score, config.min, config.max) : snapshot.score;
            history.Clear();
            history.AddRange(snapshot.history);
            if (!Mathf.Approximately(previous, moralScore))
                OnMoralChanged?.Invoke(moralScore, State);
        }

        void ISaveable.SaveTo(SaveData data) => data.moral = new SavedMoral
        {
            score = moralScore,
            history = history.ConvertAll(c => new SavedMoralChange { reason = c.reason, delta = c.delta }).ToArray(),
        };

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets) => RestoreSnapshot(new MoralSnapshot(data.moral.score,
            Array.ConvertAll(data.moral.history, c => new MoralChange(c.reason, c.delta))));

        MoralState ComputeState(float score)
        {
            if (config == null) return MoralState.Medium;
            if (score >= config.highThreshold) return MoralState.High;
            if (score < config.lowThreshold) return MoralState.Low;
            return MoralState.Medium;
        }
    }
}
