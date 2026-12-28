using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Harmont.World
{
    /// <summary>
    /// Charge en additif les scènes de cellule autour du joueur et décharge les lointaines. Distance en cellules,
    /// diagonales comprises : 2 donne un carré de 5 × 5. L'écart entre les deux seuils évite de recharger sans cesse
    /// une cellule quand le joueur longe un bord.
    /// Une seule opération à la fois, la plus proche d'abord : au plus une cellule arrive ou part par image, et celle du
    /// joueur n'attend jamais que l'opération déjà lancée. Les déchargements passent après les chargements.
    /// Le <see cref="WorldState"/> relève une cellule avant son départ et lui rend son état à son retour.
    /// Une cellule sans scène est ignorée. Dans un build, les cellules doivent être dans la liste des scènes ;
    /// l'éditeur les charge par leur chemin.
    /// </summary>
    public sealed class CellStreamer : MonoBehaviour
    {
        /// <summary>Cellules chargées jusqu'à cette distance comprise.</summary>
        public const int LoadDistance = 2;

        /// <summary>Cellules déchargées au-delà de cette distance.</summary>
        public const int UnloadDistance = 3;

        const float PlayerSearchInterval = 0.5f;

#if UNITY_EDITOR
        const string SceneFolder = "Assets/_Project/Scenes/World";
#endif

        [Tooltip("Joueur suivi ; vide : celui conservé par PersistentRoot, sinon celui de la scène.")]
        [SerializeField] Transform target;

        readonly Dictionary<Vector2Int, Scene> _loaded = new();
        readonly HashSet<Vector2Int> _missing = new();
        AsyncOperation _operation;
        Vector2Int _loading;
        Vector2Int? _leaving; // cellule en cours de déchargement, encore dans _loaded
        bool _isLoading;
        bool _arriving;
        float _nextSearch;
        float _loadStart;

        /// <summary>Nombre de cellules en place.</summary>
        public int LoadedCount => _loaded.Count;

        /// <summary>Durée du dernier chargement de cellule, de sa demande à sa mise en place, en secondes ; 0 avant le premier.</summary>
        public float LastLoadSeconds { get; private set; }

        /// <summary>Cellule en place, entre les Awake et les Start de ses objets.</summary>
        public event Action<Vector2Int> CellLoaded;

        /// <summary>Cellule partie : ses objets sont détruits.</summary>
        public event Action<Vector2Int> CellUnloaded;

        /// <summary>Joueur suivi.</summary>
        public Transform Target
        {
            get => target;
            set => target = value;
        }

        /// <summary>
        /// Cellule autour de laquelle charger à la place de celle du joueur ; null : le joueur. Sert au chargement d'une
        /// sauvegarde, où le joueur n'est posé qu'ensuite (<see cref="WorldSaveBridge"/>).
        /// </summary>
        public Vector2Int? Focus { get; set; }

        /// <summary>Vrai si la cellule doit encore arriver ; faux si elle est là, n'a pas de scène ou est hors du monde.</summary>
        public bool IsPending(Vector2Int cell) =>
            WorldGrid.Contains(cell) && !IsLoaded(cell) && !_missing.Contains(cell);

        /// <summary>Vrai si la cellule est en place ; faux dès que son déchargement commence.</summary>
        public bool IsLoaded(Vector2Int cell) => _loaded.ContainsKey(cell) && _leaving != cell;

        void Awake()
        {
            // Créé avec la scène d'arrivée d'un passage : le sol doit venir sous le voile, sans attendre la fin du fondu.
            _arriving = SceneTransitionManager.IsTransitioning;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
        }

        void Update()
        {
            if (!SceneTransitionManager.IsTransitioning) _arriving = false;
            else if (!_arriving) return; // scène sur le départ : une cellule lancée ici arriverait dans la suivante

            if (_operation != null)
            {
                if (!_operation.isDone) return;
                _operation = null;
                _isLoading = false;
            }

            if (!Focus.HasValue && !FindTarget()) return;
            Vector2Int center = Focus ?? WorldGrid.CellAt(target.position);
            if (!LoadNearest(center)) UnloadFarthest(center);
        }

        bool FindTarget()
        {
            if (target != null) return true;
            PlayerHealth player = PersistentRoot.Current != null ? PersistentRoot.Current.Player : null;
            if (player == null)
            {
                if (Time.unscaledTime < _nextSearch) return false;
                _nextSearch = Time.unscaledTime + PlayerSearchInterval;
                player = FindAnyObjectByType<PlayerHealth>();
                if (player == null) return false;
            }
            target = player.transform;
            return true;
        }

        /// <summary>Lance la cellule absente la plus proche, celle du joueur en tête ; faux s'il n'en manque aucune.</summary>
        bool LoadNearest(Vector2Int center)
        {
            for (int ring = 0; ring <= LoadDistance; ring++)
                for (int y = -ring; y <= ring; y++)
                    for (int x = -ring; x <= ring; x++)
                    {
                        var cell = new Vector2Int(center.x + x, center.y + y);
                        if (Distance(center, cell) != ring || !WorldGrid.Contains(cell)) continue;
                        if (_loaded.ContainsKey(cell) || _missing.Contains(cell)) continue;
                        if (BeginLoad(cell)) return true;
                    }
            return false;
        }

        bool BeginLoad(Vector2Int cell)
        {
            string sceneName = WorldGrid.SceneNameOf(cell);
            Scene open = SceneManager.GetSceneByName(sceneName);
            if (open.isLoaded) // déjà ouverte par ailleurs, par exemple dans l'éditeur avant le lancement
            {
                Add(cell, open);
                return true;
            }

            _loading = cell;
            _isLoading = true;
            _loadStart = Time.realtimeSinceStartup;
            _operation = LoadAsync(sceneName);
            if (_operation != null) return true;
            _isLoading = false;
            _missing.Add(cell);
            return false;
        }

        /// <summary>Null si la cellule n'a pas de scène.</summary>
        static AsyncOperation LoadAsync(string sceneName)
        {
#if UNITY_EDITOR
            string path = $"{SceneFolder}/{sceneName}.unity";
            return AssetDatabase.AssetPathExists(path)
                ? EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive))
                : null;
#else
            return Application.CanStreamedLevelBeLoaded(sceneName)
                ? SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive)
                : null;
#endif
        }

        void UnloadFarthest(Vector2Int center)
        {
            int farthest = UnloadDistance;
            Vector2Int cell = default;
            Scene scene = default;
            foreach (var pair in _loaded)
            {
                int distance = Distance(center, pair.Key);
                if (distance <= farthest) continue;
                farthest = distance;
                cell = pair.Key;
                scene = pair.Value;
            }
            // Le maillage du terrain est stocké dans la scène : sans cette option, il resterait en mémoire.
            if (farthest > UnloadDistance)
            {
                WorldState.Capture(scene);
                _leaving = cell;
                _operation = SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!_isLoading || scene.name != WorldGrid.SceneNameOf(_loading)) return;
            _isLoading = false;
            WorldState.Restore(scene);
            LastLoadSeconds = Time.realtimeSinceStartup - _loadStart;
            Add(_loading, scene);
        }

        void Add(Vector2Int cell, Scene scene)
        {
            _loaded.Add(cell, scene);
            CellLoaded?.Invoke(cell);
        }

        /// <summary>Aussi appelé quand un changement de scène emporte les cellules.</summary>
        void OnSceneUnloaded(Scene scene)
        {
            foreach (var pair in _loaded)
            {
                if (pair.Value != scene) continue;
                Vector2Int cell = pair.Key;
                _loaded.Remove(cell);
                if (_leaving == cell) _leaving = null;
                CellUnloaded?.Invoke(cell);
                return;
            }
        }

        static int Distance(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
    }
}
