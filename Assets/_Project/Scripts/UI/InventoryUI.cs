using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Fenêtre d'inventaire : l'action Inventory l'ouvre (état Inventory) et la referme, Échap aussi (GameStateController).
    /// Grille de cases construite à l'exécution d'après l'InventoryManager du joueur, icônes et quantités par pile
    /// (un objet de 2 cases couvre deux cases), poids actuel/maximal et détail de la case survolée (souris)
    /// ou sélectionnée (manette, navigation de la map UI). Rafraîchie à chaque <see cref="InventoryManager.OnChanged"/>.
    /// </summary>
    public sealed class InventoryUI : MonoBehaviour
    {
        [SerializeField] GameObject content;
        [Tooltip("Conteneur de la grille (pivot en haut à gauche) : cases et icônes y sont créées à l'exécution.")]
        [SerializeField] RectTransform grid;
        [SerializeField] Text weightLabel;
        [SerializeField] Text detailsLabel;
        [Tooltip("Cherché sur le joueur, puis dans la scène, s'il est vide.")]
        [SerializeField] InventoryManager inventory;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerInputReader input;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        [Header("Apparence")]
        [SerializeField] float cellSize = 96f;
        [SerializeField] float cellSpacing = 8f;
        [SerializeField] Color cellColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        [SerializeField] Color cellHighlightColor = new Color(0.35f, 0.35f, 0.3f, 1f);
        [SerializeField] Color cellSelectedColor = new Color(0.55f, 0.5f, 0.3f, 1f);
        [SerializeField] Color itemBackgroundColor = new Color(0.3f, 0.28f, 0.22f, 0.9f);
        [SerializeField] Color overweightColor = new Color(0.9f, 0.3f, 0.25f, 1f);
        [SerializeField] int amountFontSize = 22;

        readonly List<Button> _cells = new List<Button>();
        readonly List<GameObject> _itemViews = new List<GameObject>();
        RectTransform _itemLayer;
        GameObject _lastSelected;
        Color _weightColor;
        bool _subscribed;

        public bool IsOpen => content != null && content.activeSelf;
        /// <summary>Nombre de piles affichées dans la grille.</summary>
        public int DisplayedStackCount => _itemViews.Count;
        public string WeightText => weightLabel != null ? weightLabel.text : string.Empty;
        public InventoryManager Inventory => inventory;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            if (inventory == null && input != null) inventory = input.GetComponentInParent<InventoryManager>();
            if (inventory == null) inventory = FindAnyObjectByType<InventoryManager>();
            if (weightLabel != null) _weightColor = weightLabel.color;
            if (content != null) content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            if (input != null) input.InventoryPressed += OnInventoryPressed;
            Bind(inventory);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            if (input != null) input.InventoryPressed -= OnInventoryPressed;
            Unbind();
        }

        void Start() => Rebuild();

        /// <summary>Change l'inventaire affiché (par défaut celui du joueur).</summary>
        public void SetInventory(InventoryManager target)
        {
            Unbind();
            inventory = target;
            if (isActiveAndEnabled) Bind(target);
            Rebuild();
        }

        void Bind(InventoryManager target)
        {
            if (target == null || _subscribed) return;
            target.OnChanged += Refresh;
            _subscribed = true;
        }

        void Unbind()
        {
            if (inventory != null && _subscribed) inventory.OnChanged -= Refresh;
            _subscribed = false;
        }

        void OnInventoryPressed()
        {
            if (gameState == null) return;
            if (gameState.Current == GameState.Playing) gameState.SetState(GameState.Inventory);
            else if (gameState.Current == GameState.Inventory) gameState.SetState(GameState.Playing);
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (content == null) return;
            bool open = evt.current == GameState.Inventory;
            if (open == IsOpen) return;

            content.SetActive(open);
            if (open)
            {
                Refresh();
                if (_cells.Count > 0) Select(_cells[0].gameObject);
            }
            else if (EventSystem.current != null && IsCell(EventSystem.current.currentSelectedGameObject))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        void Update()
        {
            if (!IsOpen) return;
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            // La souris peut désélectionner en cliquant à côté : la manette doit retrouver une case.
            if (selected == null && _lastSelected != null) Select(_lastSelected);
            else if (selected != _lastSelected && IsCell(selected)) ShowDetails(selected);
        }

        /// <summary>Recrée les cases (nombre et rangées de l'InventoryConfig) puis les piles.</summary>
        void Rebuild()
        {
            if (grid == null) return;
            foreach (var cell in _cells) if (cell != null) Destroy(cell.gameObject);
            _cells.Clear();
            if (_itemLayer != null) Destroy(_itemLayer.gameObject);
            _itemLayer = null;
            _itemViews.Clear();
            _lastSelected = null;
            if (inventory == null)
            {
                if (weightLabel != null) weightLabel.text = string.Empty;
                return;
            }

            int count = inventory.SlotCount;
            int perRow = PerRow;
            int rows = (count + perRow - 1) / perRow;
            grid.sizeDelta = new Vector2(perRow * cellSize + (perRow - 1) * cellSpacing, rows * cellSize + (rows - 1) * cellSpacing);

            for (int i = 0; i < count; i++) _cells.Add(CreateCell(i));
            for (int i = 0; i < count; i++) LinkNavigation(i, count, perRow);

            var layer = new GameObject("Items", typeof(RectTransform));
            layer.transform.SetParent(grid, false);
            _itemLayer = (RectTransform)layer.transform;
            _itemLayer.anchorMin = _itemLayer.anchorMax = _itemLayer.pivot = new Vector2(0f, 1f);
            _itemLayer.anchoredPosition = Vector2.zero;
            _itemLayer.sizeDelta = grid.sizeDelta;

            Refresh();
        }

        /// <summary>Redessine les piles, le poids et le détail de la case courante.</summary>
        void Refresh()
        {
            if (inventory == null || grid == null) return;
            if (_cells.Count != inventory.SlotCount || _itemLayer == null)
            {
                Rebuild();
                return;
            }

            foreach (var view in _itemViews) Destroy(view);
            _itemViews.Clear();
            foreach (var stack in inventory.Stacks) _itemViews.Add(CreateItemView(stack));

            if (weightLabel != null)
            {
                float total = inventory.TotalWeightKg, max = inventory.MaxWeightKg;
                weightLabel.text = $"Poids : {total:0.0} / {max:0.0} kg";
                weightLabel.color = total > max ? overweightColor : _weightColor;
            }
            ShowDetails(_lastSelected);
        }

        Button CreateCell(int slot)
        {
            var go = new GameObject($"Slot{slot}", typeof(RectTransform));
            go.transform.SetParent(grid, false);
            var rect = (RectTransform)go.transform;
            PlaceInGrid(rect, slot, 1);

            var image = go.AddComponent<Image>();
            image.color = Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = cellColor;
            colors.highlightedColor = cellHighlightColor;
            colors.selectedColor = cellSelectedColor;
            colors.pressedColor = cellSelectedColor;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            button.colors = colors;

            // Survol à la souris = sélection : le détail suit la souris comme la manette.
            var trigger = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => Select(go));
            trigger.triggers.Add(enter);
            return button;
        }

        void LinkNavigation(int slot, int count, int perRow)
        {
            int col = slot % perRow;
            var nav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = col > 0 ? _cells[slot - 1] : null,
                selectOnRight = col < perRow - 1 && slot + 1 < count ? _cells[slot + 1] : null,
                selectOnUp = slot - perRow >= 0 ? _cells[slot - perRow] : null,
                selectOnDown = slot + perRow < count ? _cells[slot + perRow] : null
            };
            _cells[slot].navigation = nav;
        }

        GameObject CreateItemView(InventoryStack stack)
        {
            int size = Mathf.Clamp(stack.Item.Size, ItemData.MinSize, ItemData.MaxSize);
            var go = new GameObject(stack.Item.DisplayName, typeof(RectTransform));
            go.transform.SetParent(_itemLayer, false);
            PlaceInGrid((RectTransform)go.transform, stack.Slot, size);
            var background = go.AddComponent<Image>();
            background.color = itemBackgroundColor;
            background.raycastTarget = false;

            if (stack.Item.Icon != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform));
                iconGo.transform.SetParent(go.transform, false);
                var iconRect = (RectTransform)iconGo.transform;
                iconRect.anchorMin = Vector2.zero;
                iconRect.anchorMax = Vector2.one;
                float pad = cellSize * 0.1f;
                iconRect.offsetMin = new Vector2(pad, pad);
                iconRect.offsetMax = new Vector2(-pad, -pad);
                var icon = iconGo.AddComponent<Image>();
                icon.sprite = stack.Item.Icon;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }

            if (stack.Item.IsStackable || stack.Amount > 1)
            {
                var amountGo = new GameObject("Amount", typeof(RectTransform));
                amountGo.transform.SetParent(go.transform, false);
                var amountRect = (RectTransform)amountGo.transform;
                amountRect.anchorMin = Vector2.zero;
                amountRect.anchorMax = Vector2.one;
                amountRect.offsetMin = new Vector2(4f, 2f);
                amountRect.offsetMax = new Vector2(-6f, -2f);
                var amount = amountGo.AddComponent<Text>();
                amount.font = weightLabel != null ? weightLabel.font : null;
                amount.fontSize = amountFontSize;
                amount.alignment = TextAnchor.LowerRight;
                amount.color = Color.white;
                amount.raycastTarget = false;
                amount.text = $"x{stack.Amount}";
                amountGo.AddComponent<Shadow>();
            }
            return go;
        }

        void PlaceInGrid(RectTransform rect, int slot, int size)
        {
            int perRow = PerRow;
            float step = cellSize + cellSpacing;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(slot % perRow * step, -(slot / perRow) * step);
            rect.sizeDelta = new Vector2(size * cellSize + (size - 1) * cellSpacing, cellSize);
        }

        void Select(GameObject cell)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(cell);
            ShowDetails(cell);
        }

        void ShowDetails(GameObject cell)
        {
            _lastSelected = cell;
            if (detailsLabel == null) return;
            int slot = cell != null ? _cells.FindIndex(c => c != null && c.gameObject == cell) : -1;
            InventoryStack stack = inventory != null ? inventory.GetStackAt(slot) : null;
            detailsLabel.text = stack == null
                ? string.Empty
                : $"<b>{stack.Item.DisplayName}</b>  x{stack.Amount}  —  {stack.WeightKg:0.0} kg\n{stack.Item.Description}";
        }

        bool IsCell(GameObject go) => go != null && _cells.Exists(c => c != null && c.gameObject == go);

        int PerRow => inventory != null ? Mathf.Clamp(inventory.Config.slotsPerRow, 1, inventory.SlotCount) : 1;
    }
}
