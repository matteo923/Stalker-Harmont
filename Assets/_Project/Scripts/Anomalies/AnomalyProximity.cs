using Harmont.Audio;
using Harmont.Core;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>
    /// Indices de proximité : près d'une anomalie active (AnomalyRegistry), bourdonnement et vacillement de la lampe
    /// croissent avec la proximité de la surface du volume le plus proche. Le son est en 2D (non spatialisé) et le
    /// niveau est lissé et légèrement bruité : on sent le danger sans jamais en connaître la direction exacte.
    /// Muet en pause, hors jeu et à la mort.
    /// </summary>
    public sealed class AnomalyProximity : MonoBehaviour
    {
        [Tooltip("Lampe qui vacille ; cherchée dans les enfants si vide.")]
        [SerializeField] Flashlight flashlight;

        [Header("Portée")]
        [Tooltip("Distance à la surface du volume où les indices commencent (m).")]
        [SerializeField, Min(0.5f)] float range = 8f;
        [Tooltip("Distance à la surface où les indices sont au maximum (m).")]
        [SerializeField, Min(0f)] float fullDistance = 0.5f;
        [Tooltip("Vitesse de lissage du niveau (par seconde) : masque les petits écarts de distance.")]
        [SerializeField, Min(0.1f)] float smoothing = 1.5f;
        [Tooltip("Fluctuation lente du niveau (0..1), pour brouiller la lecture fine de la distance.")]
        [SerializeField, Range(0f, 0.5f)] float wobble = 0.15f;

        [Header("Bourdonnement")]
        [SerializeField, Range(0f, 1f)] float humMaxVolume = 0.45f;
        [SerializeField] Vector2 humPitch = new(0.85f, 1.2f);

        [Header("Lampe")]
        [Tooltip("Intervalle entre deux vacillements (s) : x au maximum, y en limite de portée.")]
        [SerializeField] Vector2 flickerInterval = new(0.35f, 3.5f);
        [Tooltip("Force du vacillement : x en limite de portée, y au maximum.")]
        [SerializeField] Vector2 flickerForce = new(0.15f, 0.75f);
        [SerializeField] Vector2 flickerDuration = new(0.12f, 0.4f);

        AudioSource _hum;
        float _level;
        float _nextFlicker;
        float _seed;
        bool _playing = true;

        /// <summary>Niveau d'indice lissé, 0 (rien) .. 1 (contre le volume).</summary>
        public float Level => _level;

        void Awake()
        {
            if (flashlight == null) flashlight = GetComponentInChildren<Flashlight>();
            _seed = Random.value * 100f;
            _hum = gameObject.AddComponent<AudioSource>();
            _hum.clip = PlaceholderAudio.Get(PlaceholderSound.Hum);
            _hum.loop = true;
            _hum.playOnAwake = false;
            _hum.spatialBlend = 0f; // aucune direction
            _hum.volume = 0f;
        }

        void Start()
        {
            var state = FindAnyObjectByType<GameStateController>();
            if (state != null) _playing = state.Current == GameState.Playing;
        }

        void OnEnable()
        {
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<PlayerDied>(OnPlayerDied);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
            _level = 0f;
            if (_hum != null) _hum.Stop();
        }

        void OnGameStateChanged(GameStateChanged e) => _playing = e.current == GameState.Playing;

        void OnPlayerDied(PlayerDied _) => _playing = false;

        void Update()
        {
            float target = _playing ? TargetLevel() : 0f;
            float dt = _playing ? Time.deltaTime : Time.unscaledDeltaTime;
            _level = Mathf.MoveTowards(_level, target, smoothing * dt);
            UpdateHum();
            if (_playing) UpdateFlicker();
        }

        /// <summary>Niveau brut selon la surface d'anomalie la plus proche, avec une fluctuation lente.</summary>
        float TargetLevel()
        {
            float distance = NearestDistance(transform.position);
            if (distance >= range) return 0f;
            float level = 1f - Mathf.InverseLerp(fullDistance, range, distance);
            level *= level; // croît surtout dans les derniers mètres
            float noise = Mathf.PerlinNoise(Time.time * 0.35f, _seed) * 2f - 1f;
            return Mathf.Clamp01(level + noise * wobble * level);
        }

        static float NearestDistance(Vector3 position)
        {
            float best = float.PositiveInfinity;
            var all = AnomalyRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var anomaly = all[i];
                if (anomaly == null || !anomaly.TryGetComponent(out BoxCollider box) || !box.enabled) continue;
                float d = Vector3.Distance(box.ClosestPoint(position), position);
                if (d < best) best = d;
            }
            return best;
        }

        void UpdateHum()
        {
            float volume = humMaxVolume * _level;
            _hum.volume = volume;
            _hum.pitch = Mathf.Lerp(humPitch.x, humPitch.y, _level);
            if (volume > 0.001f && !_hum.isPlaying) _hum.Play();
            else if (volume <= 0.001f && _hum.isPlaying) _hum.Stop();
        }

        void UpdateFlicker()
        {
            if (flashlight == null || !flashlight.IsOn || _level <= 0.02f) return;
            _nextFlicker -= Time.deltaTime;
            if (_nextFlicker > 0f) return;

            flashlight.Flicker(Mathf.Lerp(flickerForce.x, flickerForce.y, _level),
                Random.Range(flickerDuration.x, flickerDuration.y));
            float interval = Mathf.Lerp(flickerInterval.y, flickerInterval.x, _level);
            _nextFlicker = Random.Range(interval * 0.6f, interval * 1.4f);
        }
    }
}
