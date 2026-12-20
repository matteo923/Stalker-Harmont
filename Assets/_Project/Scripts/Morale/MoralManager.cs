using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Harmont.Morale
{
    /// <summary>
    /// Morale du joueur : un seul exemplaire, persistant entre les scènes (DontDestroyOnLoad en jeu).
    /// Le score est borné par <see cref="MoralConfig"/> et ne sert qu'à la logique : le joueur ne voit jamais le chiffre,
    /// l'affichage passe par <see cref="State"/> ou <see cref="OnMoralChanged"/>.
    /// </summary>
    [NoAutoStaticsCleanup] // s_instance réinitialisé à la main par ResetStatics
    public sealed class MoralManager : MonoBehaviour
    {
        [SerializeField] MoralConfig config;

        static MoralManager s_instance;

        float moralScore;

        /// <summary>Exemplaire actif, null s'il n'y en a pas.</summary>
        public static MoralManager Instance => s_instance;

        /// <summary>Score borné : logique interne seulement, jamais affiché au joueur.</summary>
        public float Score => moralScore;

        /// <summary>État déduit du score et des seuils.</summary>
        public MoralState State => ComputeState(moralScore);

        /// <summary>Vrai sous le seuil d'instabilité.</summary>
        public bool IsUnstable => config != null && moralScore < config.instabilityThreshold;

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

        /// <summary>Applique les réglages et remet le score à la valeur de départ, sans lever d'événement.</summary>
        public void Initialize(MoralConfig moralConfig)
        {
            if (moralConfig == null)
                throw new ArgumentNullException(nameof(moralConfig));
            config = moralConfig;
            moralScore = Mathf.Clamp(config.start, config.min, config.max);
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

            MoralState state = State;
#if UNITY_EDITOR
            Debug.Log($"[Morale] {delta:+0.##;-0.##} ({reason}) : {previous:0.##} → {moralScore:0.##}, {state}", this);
#endif
            OnMoralChanged?.Invoke(moralScore, state);
        }

        MoralState ComputeState(float score)
        {
            if (config == null) return MoralState.Medium;
            if (score >= config.highThreshold) return MoralState.High;
            if (score < config.lowThreshold) return MoralState.Low;
            return MoralState.Medium;
        }
    }
}
