using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Carte du PDA, dessinée d'après <see cref="WorldGrid"/> : une case par cellule, nord en haut, brouillard sur les
    /// cellules jamais visitées (<see cref="VisitedCells"/>), flèche du joueur tournée comme lui. Affichée par <see cref="PDAUI"/>.
    /// Par-dessus, les <see cref="MapMarker"/> des couches affichées et le repère du joueur : un clic gauche sur la carte le
    /// place, un clic droit l'enlève.
    /// À poser sur un objet toujours actif : elle note aussi, PDA fermé, les cellules où passe le joueur, mais seulement
    /// dans le monde ouvert (scène à <see cref="CellStreamer"/>) ; ailleurs, sa position ne correspond à aucune cellule.
    /// </summary>
    public sealed class PDAMapUI : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>Côté d'une cellule dans la texture, trait compris.</summary>
        const int CellPixels = 8;
        const int MapPixels = CellPixels * WorldGrid.CellsPerSide;
        const int MarkerPixels = 9;
        const string LayerMarkerName = "LayerMarker";
        const string PlayerMarkerName = "PlayerMarker";
        const float StreamerSearchInterval = 0.5f;

        [Tooltip("Affiché avec l'onglet Carte.")]
        [SerializeField] GameObject content;
        [Tooltip("Carré couvrant le monde, sud-ouest en bas à gauche ; texture créée à l'exécution.")]
        [SerializeField] RawImage cells;
        [Tooltip("Enfant de la carte ; pointe vers le nord sans rotation. Texture créée à l'exécution.")]
        [SerializeField] RawImage marker;
        [Tooltip("Couches que le joueur peut masquer, dans l'ordre affiché.")]
        [SerializeField] MapLayer[] layers = Array.Empty<MapLayer>();

        [Header("Apparence")]
        [SerializeField] Color32 visitedColor = new Color32(82, 122, 62, 255);
        [SerializeField] Color32 fogColor = new Color32(14, 24, 13, 255);
        [Tooltip("Hachures du brouillard.")]
        [SerializeField] Color32 fogHatchColor = new Color32(22, 38, 20, 255);
        [SerializeField] Color32 lineColor = new Color32(30, 50, 26, 255);

        [Tooltip("Repère placé par le joueur.")]
        [SerializeField] Color playerMarkerColor = Color.white;
        [SerializeField, Min(1f)] float layerMarkerSize = 18f;
        [SerializeField, Min(1f)] float playerMarkerSize = 27f;

        readonly List<RawImage> _layerMarkers = new(); // réutilisés, les premiers seuls affichés
        RawImage _playerMarker;
        Texture2D _map, _arrow, _diamond, _cross;
        Color32[] _pixels;
        CellStreamer _streamer;
        float _nextSearch;

        /// <summary>Levé quand le joueur place ou enlève son repère.</summary>
        public event Action PlayerMarkerChanged;

        public IReadOnlyList<MapLayer> Layers => layers;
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
            _diamond = CreateTexture("PDAMapDiamond", MarkerPixels);
            DrawShape(_diamond, (x, y) => x + y <= MarkerPixels / 2 - 1);
            _cross = CreateTexture("PDAMapCross", MarkerPixels);
            DrawShape(_cross, (x, y) => x == y && x < MarkerPixels / 2);
            _playerMarker = CreateMarker(PlayerMarkerName, _cross, playerMarkerSize);
            _playerMarker.color = playerMarkerColor;
        }

        void OnDestroy()
        {
            Destroy(_map);
            Destroy(_arrow);
            Destroy(_diamond);
            Destroy(_cross);
        }

        void Update()
        {
            bool discovered = TryGetPlayer(out Transform player) && VisitedCells.Add(WorldGrid.CellAt(player.position));
            if (!IsShown) return;
            if (discovered) Draw();
            PlaceMarkers();
            PlaceMarker();
        }

        /// <summary>Affiche la carte à jour, ou la masque.</summary>
        public void Show(bool shown)
        {
            content.SetActive(shown);
            if (!shown) return;
            Draw();
            PlaceMarkers();
            PlaceMarker();
        }

        /// <summary>Place le repère du joueur là où il se trouve, ou enlève celui qui existe ; faux s'il n'est pas sur la carte.</summary>
        public bool TogglePlayerMarker()
        {
            if (MapMarker.PlayerPosition.HasValue) SetPlayerMarker(null);
            else if (HasPosition) SetPlayerMarker(_streamer.Target.position);
            else return false;
            return true;
        }

        void IPointerClickHandler.OnPointerClick(PointerEventData eventData)
        {
            // Les clics du reste du PDA remontent aussi jusqu'ici.
            if (eventData.pointerPressRaycast.gameObject != cells.gameObject) return;
            if (eventData.button == PointerEventData.InputButton.Right) SetPlayerMarker(null);
            if (eventData.button != PointerEventData.InputButton.Left) return;
            RectTransform rect = cells.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out Vector2 point)) return;
            Vector2 at = (point - rect.rect.min) / rect.rect.size * WorldGrid.WorldSize;
            SetPlayerMarker(new Vector3(at.x, 0f, at.y));
        }

        void SetPlayerMarker(Vector3? position)
        {
            MapMarker.PlayerPosition = position;
            PlaceMarkers();
            PlayerMarkerChanged?.Invoke();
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

        /// <summary>Repères des couches affichées, puis celui du joueur.</summary>
        void PlaceMarkers()
        {
            int count = 0;
            foreach (MapMarker placed in MapMarker.All)
            {
                if (!placed.IsVisible) continue;
                if (count == _layerMarkers.Count) _layerMarkers.Add(CreateMarker(LayerMarkerName, _diamond, layerMarkerSize));
                RawImage image = _layerMarkers[count++];
                image.color = placed.Layer.Color;
                MoveTo(image, placed.Position);
                image.gameObject.SetActive(true);
            }
            for (int i = count; i < _layerMarkers.Count; i++) _layerMarkers[i].gameObject.SetActive(false);

            _playerMarker.gameObject.SetActive(MapMarker.PlayerPosition.HasValue);
            if (MapMarker.PlayerPosition is { } position) MoveTo(_playerMarker, position);
        }

        static void MoveTo(RawImage image, Vector3 position)
        {
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(position.x, position.z) / WorldGrid.WorldSize;
            rect.anchoredPosition = Vector2.zero;
        }

        /// <summary>Sous le repère du joueur et sa flèche, qui restent les derniers dessinés.</summary>
        RawImage CreateMarker(string markerName, Texture2D texture, float size)
        {
            var go = new GameObject(markerName, typeof(RectTransform));
            go.transform.SetParent(cells.transform, false);
            go.transform.SetAsFirstSibling();
            var image = go.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            return image;
        }

        void PlaceMarker()
        {
            bool visible = HasPosition;
            marker.gameObject.SetActive(visible);
            if (!visible) return;
            Transform player = _streamer.Target;
            MoveTo(marker, player.position);
            marker.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -player.eulerAngles.y); // lacet horaire vu du dessus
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

        /// <summary>Forme blanche, teintée par le RawImage, cernée de noir ; <paramref name="contains"/> reçoit la distance au centre en x et en y.</summary>
        static void DrawShape(Texture2D texture, Func<int, int, bool> contains)
        {
            const int middle = MarkerPixels / 2;
            var pixels = new Color32[MarkerPixels * MarkerPixels];
            for (int y = 0; y < MarkerPixels; y++)
                for (int x = 0; x < MarkerPixels; x++)
                {
                    int dx = Mathf.Abs(x - middle), dy = Mathf.Abs(y - middle);
                    if (contains(dx, dy)) pixels[y * MarkerPixels + x] = new Color32(255, 255, 255, 255);
                    else if (contains(Mathf.Abs(dx - 1), dy) || contains(dx, Mathf.Abs(dy - 1)))
                        pixels[y * MarkerPixels + x] = new Color32(0, 0, 0, 255);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
        }

        static Texture2D CreateTexture(string textureName, int size) => new(size, size, TextureFormat.RGBA32, false)
        {
            name = textureName,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
    }
}
