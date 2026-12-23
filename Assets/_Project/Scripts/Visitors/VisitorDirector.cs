using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Morale;
using Harmont.Player;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Harmont.Visitors
{
    /// <summary>
    /// Directeur d'apparitions des Visiteurs : décide quand et où un Visiteur entre en scène, pour que ses
    /// apparitions restent rares et surprenantes. Réglages director* dans <see cref="VisitorConfig"/>.
    /// Toutes les <see cref="VisitorConfig.directorTickInterval"/> secondes, hors repos, il tire au sort une
    /// apparition dont la chance par minute dépend de la morale (<see cref="MoralManager.State"/> : basse = plus
    /// souvent) et du bruit récent (<see cref="NoiseEmitted"/> près du joueur, qui s'accumule puis retombe).
    /// L'apparition a lieu dans la zone où se trouve le joueur, sur l'un de ses points définis, seulement si
    /// aucun Visiteur ne s'y trouve déjà (au plus un par zone, Visiteurs posés à la main compris).
    /// Jamais sous les yeux du joueur : le point retenu est hors du champ de la caméra (marge comprise) ou
    /// masqué par un obstacle, à bonne distance ; si le Visiteur, une fois réveillé, ouvre une poursuite à
    /// découvert dans le champ, l'apparition est annulée avant d'être vue et retentée plus tard.
    /// Aucune apparition quand le joueur est dans une <see cref="SafeZone"/>, ni sur un point qui s'y trouve.
    /// Repos : <see cref="VisitorConfig.directorRestTime"/> après chaque apparition, recompté à la disparition.
    /// Coup de feu (<see cref="GunshotFired"/>) : le Visiteur en guet le plus proche, à portée, va observer la
    /// scène de loin (<see cref="VisitorAI.InvestigateGunshot"/>) ; aucun Visiteur n'est créé pour autant.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VisitorDirector : MonoBehaviour
    {
        /// <summary>Zone d'apparition : emprise au sol (le Y est ignoré) et points où un Visiteur peut entrer.</summary>
        [Serializable]
        public sealed class Zone
        {
            [Tooltip("Nom de la zone (debug).")]
            public string name;
            [Tooltip("Emprise de la zone ; seuls X et Z comptent.")]
            public Bounds area;
            [Tooltip("Points où un Visiteur peut apparaître dans cette zone.")]
            public Transform[] spawnPoints;

            /// <summary>Vrai si la position est dans l'emprise (au sol).</summary>
            public bool Contains(Vector3 p) =>
                p.x >= area.min.x && p.x <= area.max.x && p.z >= area.min.z && p.z <= area.max.z;
        }

        [SerializeField] VisitorConfig config;

        [Tooltip("Prefab du Visiteur (Visitor_Entity).")]
        [SerializeField] GameObject visitorPrefab;

        [SerializeField] Zone[] zones = Array.Empty<Zone>();

        [Tooltip("Caméra dont le champ est évité (vide = caméra principale).")]
        [SerializeField] Camera viewCamera;

        [Tooltip("Joueur (vide = PlayerMotor de la scène).")]
        [SerializeField] Transform player;

        static readonly float[] ProbeHeights = { 0.3f, 1f, 1.8f };

        readonly HashSet<VisitorAI> _known = new();
        readonly List<VisitorAI> _scratch = new();
        readonly List<Transform> _candidates = new();

        float _restEnd;
        float _nextTick;
        float _noise;
        float _noiseTime;
        MoralManager _moral;

        // Apparition en attente de vérification (une fois le Visiteur réveillé).
        VisitorAI _pending;
        float _pendingPreviousRest;

        /// <summary>Levé à chaque apparition confirmée (le Visiteur est réveillé et n'est pas vu).</summary>
        public event Action<VisitorAI> Spawned;

        /// <summary>Réglages utilisés.</summary>
        public VisitorConfig Config => config;

        /// <summary>Zones d'apparition.</summary>
        public IReadOnlyList<Zone> Zones => zones;

        /// <summary>Secondes de repos restantes avant qu'une apparition soit possible.</summary>
        public float RestRemaining => Mathf.Max(0f, _restEnd - Time.time);

        /// <summary>Bruit récent, 0..1.</summary>
        public float NoiseLevel => CurrentNoise();

        /// <summary>Chances d'apparition par minute en ce moment (morale et bruit récent ; hors repos).</summary>
        public float ChancePerMinute => config == null ? 0f : MoraleChance() + CurrentNoise() * config.directorNoiseBonus;

        /// <summary>Remplace réglages, prefab et zones (script de construction, tests ; avant Start).</summary>
        public void Configure(VisitorConfig visitorConfig, GameObject prefab, Zone[] spawnZones)
        {
            config = visitorConfig;
            visitorPrefab = prefab;
            zones = spawnZones ?? Array.Empty<Zone>();
        }

        void OnEnable()
        {
            EventBus.Subscribe<NoiseEmitted>(OnNoise);
            EventBus.Subscribe<GunshotFired>(OnGunshot);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<NoiseEmitted>(OnNoise);
            EventBus.Unsubscribe<GunshotFired>(OnGunshot);
        }

        void Start()
        {
            if (config == null || visitorPrefab == null)
            {
                Debug.LogError("[Visitors] VisitorDirector sans VisitorConfig ou sans prefab de Visiteur.", this);
                enabled = false;
                return;
            }
            _moral = MoralManager.Instance;
            _restEnd = Time.time + config.directorStartDelay;
            _nextTick = Time.time + config.directorTickInterval;
            RefreshKnown(); // Visiteurs déjà présents : leur disparition ouvrira un repos
        }

        void Update()
        {
            if (Time.time < _nextTick) return;
            _nextTick = Time.time + config.directorTickInterval;

            RefreshKnown();
            if (_pending != null || Time.time < _restEnd) return;

            float chance = ChancePerMinute * config.directorTickInterval / 60f;
            if (Random.value >= chance) return;
            TrySpawn();
        }

        void LateUpdate()
        {
            if (_pending == null) return;
            if (_pending.State == VisitorState.Idle) return; // pas encore réveillé (Start)
            VisitorAI visitor = _pending;
            _pending = null;

            // Une poursuite part de 14-20 m autour du joueur : annulée avant d'être vue si elle se forme à découvert.
            Camera cam = ResolveCamera();
            if (visitor.State == VisitorState.Aggressive && cam != null && IsSeen(cam, visitor.transform.position))
            {
                visitor.gameObject.SetActive(false); // retiré du rendu dès cette image
                Destroy(visitor.gameObject);
                _known.Remove(visitor);
                _restEnd = Mathf.Max(_pendingPreviousRest, Time.time + config.directorRetryDelay);
                return;
            }
            Spawned?.Invoke(visitor);
        }

        /// <summary>
        /// Tente une apparition tout de suite, sans tirage ni repos : zone du joueur libre, point hors de sa vue.
        /// Renvoie le Visiteur créé (encore à vérifier à son réveil), ou null.
        /// </summary>
        public VisitorAI TrySpawn()
        {
            if (config == null || visitorPrefab == null || _pending != null) return null;
            Transform target = ResolvePlayer();
            Camera cam = ResolveCamera();
            if (target == null || cam == null || SafeZone.Contains(target.position)) return null;

            RefreshKnown();
            Zone zone = FindPlayerZone(target.position);
            if (zone == null || IsOccupied(zone)) return null;
            if (!TryPickPoint(zone, target.position, cam, out Vector3 point)) return null;

            Vector3 toPlayer = Flat(target.position - point);
            Quaternion rotation = toPlayer.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toPlayer, Vector3.up) : Quaternion.identity;
            GameObject go = Instantiate(visitorPrefab, point, rotation);
            go.name = $"Visitor_{zone.name}";
            var ai = go.GetComponent<VisitorAI>();
            if (ai == null)
            {
                Debug.LogError("[Visitors] VisitorDirector : le prefab n'a pas de VisitorAI.", this);
                Destroy(go);
                return null;
            }
            ai.enabled = true; // désactivé dans le prefab ; observateur : caméra principale

            _known.Add(ai);
            _pending = ai;
            _pendingPreviousRest = _restEnd;
            _restEnd = Time.time + config.directorRestTime;
            return ai;
        }

        /// <summary>Vrai si un Visiteur se trouve dans la zone.</summary>
        public bool IsOccupied(Zone zone)
        {
            foreach (VisitorAI visitor in _known)
                if (visitor != null && visitor.State != VisitorState.Gone && zone.Contains(visitor.transform.position))
                    return true;
            return false;
        }

        /// <summary>
        /// Vrai si le joueur verrait ce point (au sol) : dans le champ de la caméra, marge comprise, et non masqué.
        /// Sondé à plusieurs hauteurs d'homme ; le corps du joueur et le nuage d'un Visiteur ne masquent rien.
        /// </summary>
        public bool IsSeen(Camera cam, Vector3 groundPoint)
        {
            Vector3 eye = cam.transform.position;
            float margin = config != null ? config.directorViewMargin : 0f;
            foreach (float height in ProbeHeights)
            {
                Vector3 p = groundPoint + Vector3.up * height;
                Vector3 vp = cam.WorldToViewportPoint(p);
                if (vp.z <= 0f || vp.x < -margin || vp.x > 1f + margin || vp.y < -margin || vp.y > 1f + margin)
                    continue;
                if (!Physics.Linecast(eye, p, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                    return true;
                if (hit.collider.GetComponentInParent<PlayerMotor>() != null
                    || hit.collider.GetComponentInParent<VisitorAI>() != null)
                    return true;
            }
            return false;
        }

        bool TryPickPoint(Zone zone, Vector3 playerPos, Camera cam, out Vector3 point)
        {
            point = default;
            _candidates.Clear();
            if (zone.spawnPoints != null)
                foreach (Transform t in zone.spawnPoints)
                    if (t != null) _candidates.Add(t);

            // Ordre aléatoire : le premier point valide l'emporte.
            for (int i = _candidates.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (_candidates[i], _candidates[j]) = (_candidates[j], _candidates[i]);
            }
            foreach (Transform t in _candidates)
            {
                float d = Flat(t.position - playerPos).magnitude;
                if (d < config.directorSpawnDistanceMin || d > config.directorSpawnDistanceMax) continue;
                if (!NavMesh.SamplePosition(t.position, out NavMeshHit hit, config.navMeshSampleRadius, NavMesh.AllAreas))
                    continue;
                if (SafeZone.Contains(hit.position) || IsSeen(cam, hit.position)) continue;
                point = hit.position;
                return true;
            }
            return false;
        }

        Zone FindPlayerZone(Vector3 playerPos)
        {
            foreach (Zone zone in zones)
                if (zone != null && zone.Contains(playerPos)) return zone;
            return null;
        }

        /// <summary>Relève les Visiteurs de la scène ; la disparition d'un Visiteur connu ouvre un repos.</summary>
        void RefreshKnown()
        {
            int before = _known.Count;
            _known.RemoveWhere(v => v == null);
            if (_known.Count < before && config != null)
                _restEnd = Mathf.Max(_restEnd, Time.time + config.directorRestTime);

            _scratch.Clear();
            _scratch.AddRange(FindObjectsByType<VisitorAI>(FindObjectsInactive.Exclude));
            foreach (VisitorAI visitor in _scratch) _known.Add(visitor);
            _scratch.Clear();
        }

        float MoraleChance()
        {
            MoralState state = _moral != null ? _moral.State : MoralState.High;
            switch (state)
            {
                case MoralState.High: return config.directorChanceHigh;
                case MoralState.Medium: return config.directorChanceMedium;
                default: return config.directorChanceLow;
            }
        }

        void OnNoise(NoiseEmitted noise)
        {
            if (config == null) return;
            Transform target = ResolvePlayer();
            if (target == null || Flat(noise.position - target.position).magnitude > config.directorNoiseRange) return;
            _noise = Mathf.Min(1f, CurrentNoise() + config.directorNoisePerEvent);
            _noiseTime = Time.time;
        }

        /// <summary>
        /// Envoie le Visiteur disponible le plus proche observer la scène. Une arme publie GunshotFired avant son
        /// NoiseEmitted : déjà en route, il n'y réagit pas en surgissant dans le champ.
        /// </summary>
        void OnGunshot(GunshotFired shot)
        {
            if (config == null) return;
            RefreshKnown();
            VisitorAI nearest = null;
            float best = config.directorGunshotRange;
            foreach (VisitorAI visitor in _known)
            {
                if (visitor == null || !visitor.CanInvestigate) continue;
                float distance = Flat(visitor.transform.position - shot.position).magnitude;
                if (distance > best) continue;
                best = distance;
                nearest = visitor;
            }
            if (nearest != null) nearest.InvestigateGunshot(shot.position);
        }

        float CurrentNoise()
        {
            if (config == null || _noise <= 0f) return 0f;
            return Mathf.Max(0f, _noise - (Time.time - _noiseTime) / config.directorNoiseMemory);
        }

        Camera ResolveCamera()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            return viewCamera;
        }

        Transform ResolvePlayer()
        {
            if (player == null)
            {
                PlayerMotor motor = FindAnyObjectByType<PlayerMotor>();
                if (motor != null) player = motor.transform;
            }
            return player;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
