using System;
using System.Collections;
using System.Collections.Generic;
using Harmont.Items;
using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>Tirage d'un <see cref="ArtifactSpawner"/> et artefacts déjà pris, gardés d'une visite à l'autre de sa scène.</summary>
    public sealed class ArtifactSpawnerState
    {
        public int seed;
        public bool[] taken;
    }

    /// <summary>
    /// Au chargement (Start, une fois toutes les anomalies inscrites), pose l'artefact correspondant au bord de
    /// certaines anomalies du <see cref="AnomalyRegistry"/> : chaque anomalie dont la config figure dans
    /// <see cref="entries"/> tire sa chance (<see cref="chance"/>, générateur à graine <see cref="seed"/>, ordre
    /// des anomalies trié par position pour un résultat stable). L'artefact est posé au sol à
    /// <see cref="edgeDistance"/> du volume, donc risqué à prendre, mais toujours atteignable : un point d'appui
    /// à <see cref="standDistance"/> le voit sans obstacle, est hors de tout volume pour un corps de rayon
    /// <see cref="bodyRadius"/>, et se rejoint en ligne droite sans danger ni obstacle depuis le chemin sûr
    /// (<see cref="SafePath"/>, s'il existe). Sans emplacement valable, l'anomalie reste sans artefact.
    /// La pose suit le chargement, une anomalie par image, pour ne pas figer l'arrivée d'une cellule ; lire ou
    /// enregistrer les artefacts la termine aussitôt.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArtifactSpawner : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("Config des anomalies concernées.")]
            public AnomalyConfig anomalyConfig;
            [Tooltip("Prefab d'artefact posé au bord de ces anomalies.")]
            public ArtifactPickup prefab;
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();

        [Header("Tirage")]
        [SerializeField, Range(0f, 1f), Tooltip("Chance qu'une anomalie porte un artefact.")]
        float chance = 0.5f;
        [SerializeField, Tooltip("Graine du tirage (même graine, mêmes artefacts).")]
        int seed = 1;
        [SerializeField, Tooltip("Ignore la graine et tire une graine différente à chaque chargement.")]
        bool randomizeSeed;

        [Header("Placement")]
        [SerializeField, Min(0.05f), Tooltip("Distance de l'artefact au volume de son anomalie, en m.")]
        float edgeDistance = 0.3f;
        [SerializeField, Min(0f), Tooltip("Hauteur de l'artefact au-dessus du sol, en m.")]
        float hoverHeight = 0.05f;
        [SerializeField, Min(4), Tooltip("Directions essayées autour de chaque anomalie.")]
        int attempts = 16;
        [SerializeField, Min(0f), Tooltip("Écart minimal entre deux artefacts, en m.")]
        float minSpacing = 2f;
        [SerializeField, Tooltip("Sol et obstacles (Environment).")]
        LayerMask obstacleMask = ~0;

        [Header("Accès")]
        [SerializeField, Min(0.1f), Tooltip("Distance du point d'appui à l'artefact (portée d'interaction 2 m).")]
        float standDistance = 1.2f;
        [SerializeField, Min(0.05f), Tooltip("Rayon du corps du joueur, en m.")]
        float bodyRadius = 0.4f;
        [SerializeField, Min(0f), Tooltip("Hauteur sondée pour le danger (centre du corps), en m.")]
        float bodyHeight = 0.9f;
        [SerializeField, Min(0f), Tooltip("Hauteur des yeux pour la ligne de vue vers l'artefact, en m.")]
        float eyeHeight = 1.4f;
        [SerializeField, Min(0.05f), Tooltip("Pas d'échantillonnage du trajet d'accès, en m.")]
        float walkStep = 0.25f;

        const float GroundProbeHeight = 3f;
        const float KneeHeight = 0.5f;
        const float ChestHeight = 1.2f;
        const float ArtifactCenterHeight = 0.25f;

        readonly List<ArtifactPickup> _spawned = new();
        readonly List<(AnomalyBase anomaly, ArtifactPickup artifact)> _pairs = new();
        readonly List<(ArtifactPickup prefab, Vector3 position, Quaternion rotation, string name)> _slots = new();

        /// <summary>Artefacts posés au chargement (null une fois ramassés).</summary>
        public IReadOnlyList<ArtifactPickup> Spawned
        {
            get
            {
                Complete();
                return _spawned;
            }
        }

        /// <summary>Anomalie de chaque artefact posé.</summary>
        public IReadOnlyList<(AnomalyBase anomaly, ArtifactPickup artifact)> Pairs
        {
            get
            {
                Complete();
                return _pairs;
            }
        }

        public float EdgeDistance => edgeDistance;
        public float BodyRadius => bodyRadius;

        int _drawnSeed;
        ArtifactSpawnerState _restored;
        /// <summary>Pose en cours, avancée d'une anomalie par image ; null une fois finie.</summary>
        IEnumerator _pending;

        void Start()
        {
            _pending = _restored == null ? Draw(NewSeed(), null) : Draw(_restored.seed, _restored.taken);
            _restored = null;
            StartCoroutine(SpawnOverFrames());
        }

        void OnEnable()
        {
            if (_pending != null) StartCoroutine(SpawnOverFrames()); // désactivé pendant la pose : elle reprend
        }

        IEnumerator SpawnOverFrames()
        {
            do yield return null;
            while (Step());
        }

        /// <summary>Avance la pose d'une anomalie ; faux quand elle est finie.</summary>
        bool Step()
        {
            if (_pending == null) return false;
            if (_pending.MoveNext()) return true;
            _pending = null;
            return false;
        }

        void Complete()
        {
            while (Step()) { }
        }

        public ArtifactSpawnerState CaptureState()
        {
            if (_restored != null) return _restored;
            bool[] taken = CaptureTaken(); // termine la pose, donc fixe la graine
            return new() { seed = _drawnSeed, taken = taken };
        }

        /// <summary>À appeler avant Start : même tirage qu'à la visite précédente, sans les artefacts déjà pris.</summary>
        public void RestoreState(ArtifactSpawnerState state) => _restored = state;

        /// <summary>Retire les artefacts posés puis refait le tirage.</summary>
        public void Spawn()
        {
            _pending = Draw(NewSeed(), null);
            Complete();
        }

        int NewSeed() => randomizeSeed ? Environment.TickCount : seed;

        IEnumerator Draw(int drawSeed, IReadOnlyList<bool> taken)
        {
            _drawnSeed = drawSeed;
            Clear();
            var anomalies = new List<AnomalyBase>();
            foreach (var anomaly in AnomalyRegistry.All)
                if (anomaly != null && anomaly.TryGetComponent(out BoxCollider _)) anomalies.Add(anomaly);
            anomalies.Sort(CompareByPosition);

            var path = FindAnyObjectByType<SafePath>();
            var random = new System.Random(drawSeed);
            foreach (var anomaly in anomalies)
            {
                if (anomaly == null) continue; // déchargée pendant la pose
                ArtifactPickup prefab = PrefabFor(anomaly.Config);
                if (prefab == null) continue;
                if (random.NextDouble() >= chance) continue;
                if (!TryFindSpot(anomaly, path, random, out Vector3 spot))
                {
                    yield return null;
                    continue;
                }

                Quaternion yaw = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
                ArtifactPickup artifact = Instantiate(prefab, spot, yaw, transform);
                artifact.name = $"{prefab.name}_{anomaly.name}";
                _spawned.Add(artifact);
                _pairs.Add((anomaly, artifact));
                _slots.Add((prefab, spot, yaw, artifact.name));
                yield return null;
            }
            if (taken != null) ApplyTaken(taken);
        }

        void Clear()
        {
            foreach (var artifact in _spawned)
                if (artifact != null) Destroy(artifact.gameObject);
            _spawned.Clear();
            _pairs.Clear();
            _slots.Clear();
        }

        /// <summary>Pour chaque artefact posé, vrai s'il a été ramassé (point de contrôle).</summary>
        public bool[] CaptureTaken()
        {
            Complete();
            var taken = new bool[_spawned.Count];
            for (int i = 0; i < taken.Length; i++) taken[i] = _spawned[i] == null;
            return taken;
        }

        /// <summary>
        /// Rétablit l'état enregistré par <see cref="CaptureTaken"/> : un artefact ramassé depuis réapparaît à sa place,
        /// un artefact pris avant reste absent. Un artefact absent de l'enregistrement (posé après lui, par exemple
        /// quand le point de départ est enregistré avant le tirage) compte comme présent.
        /// </summary>
        public void RestoreTaken(IReadOnlyList<bool> taken)
        {
            Complete();
            ApplyTaken(taken);
        }

        void ApplyTaken(IReadOnlyList<bool> taken)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                ArtifactPickup current = _spawned[i];
                if (taken != null && i < taken.Count && taken[i])
                {
                    if (current != null) Destroy(current.gameObject);
                    _spawned[i] = null;
                }
                else if (current == null && _slots[i].prefab != null)
                {
                    var slot = _slots[i];
                    current = Instantiate(slot.prefab, slot.position, slot.rotation, transform);
                    current.name = slot.name;
                    _spawned[i] = current;
                }
                _pairs[i] = (_pairs[i].anomaly, _spawned[i]);
            }
        }

        /// <summary>Dans le repère du lieu : le même tirage où qu'il soit posé, et tourné, dans le monde.</summary>
        int CompareByPosition(AnomalyBase a, AnomalyBase b)
        {
            Vector3 pa = transform.InverseTransformPoint(a.transform.position), pb = transform.InverseTransformPoint(b.transform.position);
            int c = pa.x.CompareTo(pb.x);
            return c != 0 ? c : pa.z.CompareTo(pb.z);
        }

        ArtifactPickup PrefabFor(AnomalyConfig config)
        {
            if (config == null) return null;
            foreach (var entry in entries)
                if (entry.anomalyConfig == config) return entry.prefab;
            return null;
        }

        /// <summary>Premier emplacement valable autour du volume, en partant d'une direction tirée au hasard.</summary>
        bool TryFindSpot(AnomalyBase anomaly, SafePath path, System.Random random, out Vector3 spot)
        {
            var box = anomaly.GetComponent<BoxCollider>();
            float start = (float)random.NextDouble() * Mathf.PI * 2f;
            for (int i = 0; i < attempts; i++)
            {
                float angle = start + i * Mathf.PI * 2f / attempts;
                if (!TryEdgePoint(box, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), out Vector3 ground)) continue;
                if (IsValid(ground, path))
                {
                    spot = ground + Vector3.up * hoverHeight;
                    return true;
                }
            }
            spot = default;
            return false;
        }

        /// <summary>Point au sol à edgeDistance du bord du volume, dans la direction locale (x, z) donnée.</summary>
        bool TryEdgePoint(BoxCollider box, Vector2 direction, out Vector3 ground)
        {
            Transform t = box.transform;
            Vector3 scale = t.lossyScale;
            float hx = box.size.x * 0.5f + edgeDistance / Mathf.Max(1e-4f, Mathf.Abs(scale.x));
            float hz = box.size.z * 0.5f + edgeDistance / Mathf.Max(1e-4f, Mathf.Abs(scale.z));
            float k = Mathf.Min(
                Mathf.Abs(direction.x) > 1e-4f ? hx / Mathf.Abs(direction.x) : float.MaxValue,
                Mathf.Abs(direction.y) > 1e-4f ? hz / Mathf.Abs(direction.y) : float.MaxValue);
            Vector3 local = box.center + new Vector3(direction.x * k, 0f, direction.y * k);
            Vector3 world = t.TransformPoint(local);

            float top = box.bounds.max.y + GroundProbeHeight;
            var probe = new Vector3(world.x, top, world.z);
            if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, top - box.bounds.min.y + GroundProbeHeight,
                    obstacleMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.7f)
            {
                ground = hit.point;
                return true;
            }
            ground = default;
            return false;
        }

        bool IsValid(Vector3 ground, SafePath path)
        {
            // Hors de tout volume (y compris d'une anomalie voisine) et loin des autres artefacts.
            if (AnomalyRegistry.IsDangerous(ground + Vector3.up * ArtifactCenterHeight, edgeDistance * 0.5f)) return false;
            foreach (var other in _spawned)
                if (other != null && (other.transform.position - ground).sqrMagnitude < minSpacing * minSpacing) return false;
            if (Physics.CheckSphere(ground + Vector3.up * ArtifactCenterHeight, ArtifactCenterHeight * 0.5f,
                    obstacleMask, QueryTriggerInteraction.Ignore)) return false;

            // Point d'appui : vers le chemin sûr s'il existe, sans danger ni obstacle, avec vue sur l'artefact.
            Vector3 target = path != null ? NearestPathPoint(path, ground) : ground;
            Vector3 toward = Flat(target - ground);
            if (toward.sqrMagnitude < 1e-4f) return false;
            Vector3 stand = ground + toward.normalized * Mathf.Min(standDistance, toward.magnitude);
            if (!IsStandable(stand)) return false;
            if (Physics.Linecast(stand + Vector3.up * eyeHeight, ground + Vector3.up * ArtifactCenterHeight,
                    obstacleMask, QueryTriggerInteraction.Ignore)) return false;

            return path == null || IsWalkable(stand, target);
        }

        bool IsStandable(Vector3 foot)
        {
            if (AnomalyRegistry.IsDangerous(foot + Vector3.up * bodyHeight, bodyRadius)) return false;
            Vector3 bottom = foot + Vector3.up * (bodyRadius + 0.05f);
            Vector3 top = foot + Vector3.up * Mathf.Max(bodyRadius + 0.05f, ChestHeight + bodyRadius);
            return !Physics.CheckCapsule(bottom, top, bodyRadius, obstacleMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Trajet en ligne droite du point d'appui au chemin sûr : ni danger, ni obstacle.</summary>
        bool IsWalkable(Vector3 from, Vector3 to)
        {
            to.y = from.y;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / walkStep));
            for (int s = 0; s <= steps; s++)
            {
                Vector3 p = Vector3.Lerp(from, to, s / (float)steps);
                if (AnomalyRegistry.IsDangerous(p + Vector3.up * bodyHeight, bodyRadius)) return false;
            }
            foreach (float h in new[] { KneeHeight, ChestHeight })
                if (Physics.Linecast(from + Vector3.up * h, to + Vector3.up * h, obstacleMask, QueryTriggerInteraction.Ignore))
                    return false;
            return true;
        }

        static Vector3 NearestPathPoint(SafePath path, Vector3 position)
        {
            Vector3 best = position;
            float bestSqr = float.MaxValue;
            for (int i = 0; i + 1 < path.PointCount; i++)
            {
                Vector3 a = path.Point(i), b = path.Point(i + 1);
                Vector3 ab = Flat(b - a);
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(Flat(position - a), ab) / ab.sqrMagnitude) : 0f;
                Vector3 p = Vector3.Lerp(a, b, t);
                float sqr = Flat(p - position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = p;
                }
            }
            if (path.PointCount == 1) best = path.Point(0);
            return best;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        void OnValidate()
        {
            foreach (var entry in entries)
                if (entry.prefab != null && entry.prefab.TryGetComponent(out WorldItem item) && item.Item is not ArtifactData)
                    Debug.LogWarning($"[Harmont] {name} : {entry.prefab.name} ne porte pas d'ArtifactData.", this);
        }
    }
}
