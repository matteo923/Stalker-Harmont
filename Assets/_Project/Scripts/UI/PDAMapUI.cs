using Harmont.Core;
using Harmont.World;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Carte du PDA, dessinée d'après <see cref="WorldGrid"/> : une case par cellule, nord en haut, brouillard sur les
    /// cellules jamais visitées (<see cref="VisitedCells"/>), flèche du joueur tournée comme lui. Affichée par <see cref="PDAUI"/>.
    /// À poser sur un objet toujours actif : elle note aussi, PDA fermé, les cellules où passe le joueur, mais seulement
    /// dans le monde ouvert (scène à <see cref="CellStreamer"/>) ; ailleurs, sa position ne correspond à aucune cellule.
    /// </summary>
    public sealed class PDAMapUI : MonoBehaviour
    {
        /// <summary>Côté d'une cellule dans la texture, trait compris.</summary>
        const int CellPixels = 8;
        const int MapPixels = CellPixels * WorldGrid.CellsPerSide;
        const int MarkerPixels = 9;
        const float StreamerSearchInterval = 0.5f;

        [Tooltip("Affiché avec l'onglet Carte.")]
        [SerializeField] GameObject content;
        [Tooltip("Carré couvrant le monde, sud-ouest en bas à gauche ; texture créée à l'exécution.")]
        [SerializeField] RawImage cells;
        [Tooltip("Enfant de la carte ; pointe vers le nord sans rotation. Texture créée à l'exécution.")]
        [SerializeField] RawImage marker;

        [Header("Apparence")]
        [SerializeField] Color32 visitedColor = new Color32(82, 122, 62, 255);
        [SerializeField] Color32 fogColor = new Color32(14, 24, 13, 255);
        [Tooltip("Hachures du brouillard.")]
        [SerializeField] Color32 fogHatchColor = new Color32(22, 38, 20, 255);
        [SerializeField] Color32 lineColor = new Color32(30, 50, 26, 255);

        Texture2D _map, _arrow;
        Color32[] _pixels;
        CellStreamer _streamer;
        float _nextSearch;

        public bool IsShown => content.activeInHierarchy;
        /// <summary>Vrai si le joueur est dans le monde ouvert, donc sur la carte.</summary>
        public bool HasPosition => TryGetPlayer(out Transform player) && WorldGrid.Contains(WorldGrid.CellAt(player.position));

        void Awake()
        {
            _pixels = new Color32[MapPixels * MapPixels];
            _map = CreateTexture("PDAMap", MapPixels);
            cells.texture = _map;
            _arrow = CreateTexture("PDAMapMarker", MarkerPixels);
            DrawArrow();
            marker.texture = _arrow;
        }

        void OnDestroy()
        {
            Destroy(_map);
            Destroy(_arrow);
        }

        void Update()
        {
            bool discovered = TryGetPlayer(out Transform player) && VisitedCells.Add(WorldGrid.CellAt(player.position));
            if (!IsShown) return;
            if (discovered) Draw();
            PlaceMarker();
        }

        /// <summary>Affiche la carte à jour, ou la masque.</summary>
        public void Show(bool shown)
        {
            content.SetActive(shown);
            if (!shown) return;
            Draw();
            PlaceMarker();
        }

        /// <summary>
        /// Joueur suivi par le <see cref="CellStreamer"/> ; faux hors du monde ouvert et tant qu'il n'est pas à sa place
        /// (changement de scène, chargement ou reprise en attente de sa cellule).
        /// </summary>
        bool TryGetPlayer(out Transform player)
        {
            player = null;
            if (_streamer == null)
            {
                if (Time.unscaledTime < _nextSearch) return false;
                _nextSearch = Time.unscaledTime + StreamerSearchInterval;
                _streamer = FindAnyObjectByType<CellStreamer>();
                if (_streamer == null) return false;
            }
            if (SceneTransitionManager.IsTransitioning || _streamer.Focus.HasValue) return false;
            player = _streamer.Target;
            return player != null;
        }

        void Draw()
        {
            for (int y = 0; y < MapPixels; y++)
                for (int x = 0; x < MapPixels; x++)
                {
                    bool line = x % CellPixels == 0 || y % CellPixels == 0;
                    bool visited = VisitedCells.Contains(new Vector2Int(x / CellPixels, y / CellPixels));
                    _pixels[y * MapPixels + x] = line ? lineColor
                        : visited ? visitedColor
                        : (x + y) % 4 == 0 ? fogHatchColor : fogColor;
                }
            _map.SetPixels32(_pixels);
            _map.Apply(false);
        }

        void PlaceMarker()
        {
            bool visible = HasPosition;
            marker.gameObject.SetActive(visible);
            if (!visible) return;
            Transform player = _streamer.Target;
            var rect = (RectTransform)marker.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(player.position.x, player.position.z) / WorldGrid.WorldSize;
            rect.anchoredPosition = Vector2.zero;
            rect.localRotation = Quaternion.Euler(0f, 0f, -player.eulerAngles.y); // lacet horaire vu du dessus
        }

        /// <summary>Pointe de flèche vers le haut, échancrée à la base ; blanche, teintée par le RawImage.</summary>
        void DrawArrow()
        {
            const int middle = MarkerPixels / 2;
            var pixels = new Color32[MarkerPixels * MarkerPixels];
            for (int y = 0; y < MarkerPixels; y++)
                for (int x = 0; x < MarkerPixels; x++)
                {
                    int side = Mathf.Abs(x - middle);
                    if (side <= (MarkerPixels - 1 - y) / 2 && y >= middle - 1 - side)
                        pixels[y * MarkerPixels + x] = new Color32(255, 255, 255, 255);
                }
            _arrow.SetPixels32(pixels);
            _arrow.Apply(false, true);
        }

        static Texture2D CreateTexture(string textureName, int size) => new(size, size, TextureFormat.RGBA32, false)
        {
            name = textureName,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
    }
}
