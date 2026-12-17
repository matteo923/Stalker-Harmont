using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Harmont.Anomalies
{
    /// <summary>
    /// Registre des anomalies actives : chaque <see cref="AnomalyBase"/> s'y inscrit à l'activation et s'en retire
    /// à la désactivation. <see cref="IsDangerous"/> dit si une sphère touche un volume d'anomalie.
    /// </summary>
    [NoAutoStaticsCleanup] // réinitialisé à la main par ResetStatics
    public static class AnomalyRegistry
    {
        static readonly List<AnomalyBase> s_anomalies = new();

        /// <summary>Anomalies actives.</summary>
        public static IReadOnlyList<AnomalyBase> All => s_anomalies;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_anomalies.Clear();

        internal static void Register(AnomalyBase anomaly)
        {
            if (anomaly != null && !s_anomalies.Contains(anomaly)) s_anomalies.Add(anomaly);
        }

        internal static void Unregister(AnomalyBase anomaly) => s_anomalies.Remove(anomaly);

        /// <summary>Vrai si la sphère (position, rayon) touche le volume d'une anomalie active.</summary>
        public static bool IsDangerous(Vector3 position, float radius) => FindDangerous(position, radius) != null;

        /// <summary>Première anomalie active dont le volume touche la sphère (position, rayon), sinon null.</summary>
        public static AnomalyBase FindDangerous(Vector3 position, float radius)
        {
            float sqrRadius = Mathf.Max(0f, radius) * Mathf.Max(0f, radius);
            for (int i = s_anomalies.Count - 1; i >= 0; i--)
            {
                var anomaly = s_anomalies[i];
                if (anomaly == null)
                {
                    s_anomalies.RemoveAt(i);
                    continue;
                }
                if (!anomaly.TryGetComponent(out BoxCollider box) || !box.enabled) continue;
                if ((ClosestPoint(box, position) - position).sqrMagnitude <= sqrRadius) return anomaly;
            }
            return null;
        }

        /// <summary>Point du volume (boîte orientée) le plus proche de <paramref name="position"/>, en monde.</summary>
        static Vector3 ClosestPoint(BoxCollider box, Vector3 position)
        {
            Transform t = box.transform;
            Vector3 local = t.InverseTransformPoint(position) - box.center;
            Vector3 half = box.size * 0.5f;
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.y = Mathf.Clamp(local.y, -half.y, half.y);
            local.z = Mathf.Clamp(local.z, -half.z, half.z);
            return t.TransformPoint(local + box.center);
        }

        /// <summary>Couleur d'affichage d'un état (gizmos et contours en jeu).</summary>
        public static Color StateColor(AnomalyState state) => state switch
        {
            AnomalyState.Triggered => new Color(1f, 0.15f, 0.1f),
            AnomalyState.Recovering => new Color(1f, 0.8f, 0.1f),
            _ => new Color(0.6f, 0.2f, 1f)
        };
    }

    /// <summary>
    /// Contours des volumes d'anomalie en jeu, basculés par F2 (lu directement au clavier, comme F1).
    /// Créé automatiquement au chargement, Editor et builds de développement seulement ; un seul par session de jeu,
    /// détruit en quittant le mode Jeu dans l'éditeur (il est DontSave : Unity ne le ferait pas).
    /// Un LineRenderer par anomalie trace les 12 arêtes du BoxCollider, coloré selon l'état.
    /// </summary>
    [NoAutoStaticsCleanup] // s_instance réinitialisé à la main par ResetStatics, le reste est constant
    sealed class AnomalyVolumeDisplay : MonoBehaviour
    {
        const float LineWidth = 0.03f;

        // Parcours des 8 sommets couvrant les 12 arêtes d'une boîte (0-3 bas, 4-7 haut).
        static readonly int[] s_path = { 0, 1, 2, 3, 0, 4, 5, 1, 5, 6, 2, 6, 7, 3, 7, 4 };
        static readonly Vector3[] s_corners =
        {
            new(-1, -1, -1), new(1, -1, -1), new(1, -1, 1), new(-1, -1, 1),
            new(-1, 1, -1), new(1, 1, -1), new(1, 1, 1), new(-1, 1, 1)
        };

        readonly Dictionary<AnomalyBase, LineRenderer> _outlines = new();
        readonly List<AnomalyBase> _stale = new();
        readonly Vector3[] _points = new Vector3[s_path.Length];
        Material _material;
        bool _visible;

        static AnomalyVolumeDisplay s_instance;

        public bool Visible => _visible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_instance = null;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (!Debug.isDebugBuild) return;
            Create();
        }

        /// <summary>
        /// Crée l'afficheur (persistant entre les scènes) s'il n'existe pas, après avoir détruit tout reste
        /// d'une session précédente.
        /// </summary>
        static void Create()
        {
            if (s_instance != null) return;
            DestroyAll();
            var go = new GameObject(nameof(AnomalyVolumeDisplay));
            go.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<AnomalyVolumeDisplay>();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
        }

        /// <summary>Détruit tous les afficheurs, DontSave compris (invisibles pour FindObjectsByType).</summary>
        static void DestroyAll()
        {
            foreach (var display in Resources.FindObjectsOfTypeAll<AnomalyVolumeDisplay>())
                if (display != null) DestroyImmediate(display.gameObject);
            s_instance = null;
        }

#if UNITY_EDITOR
        static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange change)
        {
            if (change != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            DestroyAll();
        }
#endif

        void Awake()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null) _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        }

        void OnDestroy()
        {
            foreach (var line in _outlines.Values)
                if (line != null) Destroy(line.gameObject);
            _outlines.Clear();
            if (_material != null) DestroyImmediate(_material); // DontSave : ne doit pas survivre au mode Jeu
            if (s_instance == this) s_instance = null;
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame) SetVisible(!_visible);
        }

        void LateUpdate()
        {
            if (!_visible) return;
            foreach (var anomaly in AnomalyRegistry.All)
            {
                if (anomaly == null || !anomaly.TryGetComponent(out BoxCollider box)) continue;
                if (!_outlines.TryGetValue(anomaly, out var line) || line == null)
                    _outlines[anomaly] = line = CreateOutline(anomaly);
                line.gameObject.SetActive(true);
                UpdateOutline(line, box, AnomalyRegistry.StateColor(anomaly.State));
            }
            PurgeStale();
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (visible) return;
            foreach (var line in _outlines.Values)
                if (line != null) line.gameObject.SetActive(false);
            PurgeStale();
        }

        void PurgeStale()
        {
            _stale.Clear();
            foreach (var pair in _outlines)
                if (pair.Key == null || pair.Value == null) _stale.Add(pair.Key);
            foreach (var key in _stale)
            {
                if (_outlines[key] != null) Destroy(_outlines[key].gameObject);
                _outlines.Remove(key);
            }
            _stale.Clear();
        }

        LineRenderer CreateOutline(AnomalyBase anomaly)
        {
            var go = new GameObject("VolumeOutline") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(anomaly.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = false;
            line.positionCount = s_path.Length;
            line.widthMultiplier = LineWidth;
            line.numCornerVertices = 0;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (_material != null) line.sharedMaterial = _material;
            return line;
        }

        void UpdateOutline(LineRenderer line, BoxCollider box, Color color)
        {
            Vector3 half = box.size * 0.5f;
            for (int i = 0; i < s_path.Length; i++)
                _points[i] = box.center + Vector3.Scale(s_corners[s_path[i]], half);
            line.SetPositions(_points);
            line.startColor = line.endColor = color;
        }
    }

}
