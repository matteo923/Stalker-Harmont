using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>Actions du menu d'objet de l'inventaire.</summary>
    public enum ItemAction
    {
        Use,
        Examine,
        Move,
        Drop,
        Equip
    }

    /// <summary>
    /// Effet d'utilisation d'un objet, porté par un composant du joueur (à côté de l'InventoryManager) :
    /// « Utiliser » n'apparaît que si l'un d'eux accepte l'objet. Use renvoie vrai si une unité est consommée.
    /// </summary>
    public interface IItemUseHandler
    {
        bool CanUse(ItemData item);
        bool Use(ItemData item);
    }

    /// <summary>
    /// Fenêtre d'inventaire : l'action Inventory l'ouvre (état Inventory) et la referme, Échap aussi (GameStateController).
    /// Grille de cases construite à l'exécution d'après l'InventoryManager du joueur, icônes et quantités par pile
    /// (un objet de 2 cases couvre deux cases), solde du <see cref="PlayerWallet"/>, poids actuel/maximal et détail de la case survolée (souris)
    /// ou sélectionnée (manette, navigation de la map UI). Rafraîchie à chaque <see cref="InventoryManager.OnChanged"/>.
    /// Déplacement d'un objet vers des cases libres : glisser-déposer à la souris, ou valider (Submit / clic) sur l'objet
    /// puis sur la case de destination ; refusé avec un message si la place manque, l'objet reste alors où il était.
    /// Valider (Submit / clic) un objet ouvre son menu : Utiliser (si un <see cref="IItemUseHandler"/> l'accepte),
    /// Porter / Retirer (artefact, si le joueur a un <see cref="ArtifactEquip"/>), Examiner (fiche complète), Déplacer, Jeter (la pile entière redevient un WorldItem devant le joueur ;
    /// interdit pour la catégorie Quête), Annuler.
    /// </summary>
    public sealed class InventoryUI : MonoBehaviour
    {
        [SerializeField] GameObject content;
        [Tooltip("Conteneur de la grille (pivot en haut à gauche) : cases et icônes y sont créées à l'exécution.")]
        [SerializeField] RectTransform grid;
        [Tooltip("Solde du joueur ; vide si le porteur de l'inventaire n'a pas de PlayerWallet.")]
        [SerializeField] Text moneyLabel;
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
        [Tooltip("Écart entre le bas de la grille et le haut du détail, que la grille dimensionnée laisse grandir.")]
        [SerializeField, Min(0f)] float detailsGap = 16f;
        [SerializeField] Color cellColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        [SerializeField] Color cellHighlightColor = new Color(0.35f, 0.35f, 0.3f, 1f);
        [SerializeField] Color cellSelectedColor = new Color(0.55f, 0.5f, 0.3f, 1f);
        [SerializeField] Color itemBackgroundColor = new Color(0.3f, 0.28f, 0.22f, 0.9f);
        [SerializeField] Color overweightColor = new Color(0.9f, 0.3f, 0.25f, 1f);
        [SerializeField] int amountFontSize = 22;
        [SerializeField] string moneyFormat = "Argent : {0}";
        [Tooltip("Fond de l'objet en cours de déplacement.")]
        [SerializeField] Color movingItemColor = new Color(0.6f, 0.5f, 0.2f, 0.7f);
        [Tooltip("Durée d'affichage du refus de déplacement (s, temps réel).")]
        [SerializeField] float refusalDuration = 2f;

        [Header("Menu d'objet")]
        [SerializeField] float menuWidth = 180f;
        [SerializeField] float menuButtonHeight = 40f;
        [SerializeField] int menuFontSize = 22;
        [SerializeField] Color menuBackgroundColor = new Color(0.08f, 0.08f, 0.08f, 0.95f);
        [SerializeField] string useLabel = "Utiliser";
        [SerializeField] string equipLabel = "Porter";
        [SerializeField] string unequipLabel = "Retirer";
        [SerializeField] string wornTag = "porté";
        [SerializeField] string examineLabel = "Examiner";
        [SerializeField] string moveLabel = "Déplacer";
        [SerializeField] string dropLabel = "Jeter";
        [SerializeField] string cancelLabel = "Annuler";
        [SerializeField] string questDropRefusal = "Impossible de jeter un objet de quête";
        [SerializeField] string useRefusal = "Impossible d'utiliser cet objet";

        [Header("Fiche d'artefact (Examiner)")]
        [SerializeField] string sellValueLabel = "Valeur de vente";
        [SerializeField] string weightCaption = "Poids";
        [SerializeField] string wornEffectLabel = "Effet porté";
        [SerializeField] string noWornEffectText = "aucun";
        [SerializeField] string carryWeightEffectText = "charge transportable {0:+0.#;-0.#} kg";
        [SerializeField] string healthEffectText = "PV {0:+0.##;-0.##}/s";
        [SerializeField] string staminaEffectText = "récupération d'endurance {0}";
        [SerializeField] string burnEffectText = "résistance aux brûlures {0:0} %";
        [SerializeField] string impactEffectText = "résistance aux chocs {0:0} %";
        [SerializeField] string flashlightEffectText = "consommation de la lampe {0}";
        [SerializeField] string noiseEffectText = "bruit des pas {0}";
        [SerializeField] string speedEffectText = "vitesse {0}";
        [Tooltip("Noms affichés des catégories, dans l'ordre de ItemCategory.")]
        [SerializeField] string[] categoryNames = { "Soin", "Munition", "Artefact", "Quête", "Divers" };

        [Header("Objet jeté")]
        [Tooltip("Distance devant le joueur (m), réduite si un obstacle est plus proche.")]
        [SerializeField, Min(0f)] float dropDistance = 1f;
        [Tooltip("Arête de la caisse créée (m) ; sa largeur suit la taille en cases.")]
        [SerializeField, Min(0.01f)] float dropSize = 0.3f;
        [SerializeField] string dropLayerName = "Interactable";
        [Tooltip("Pris sur un WorldItem de la scène s'il est vide.")]
        [SerializeField] Material dropMaterial;
        [SerializeField] LayerMask dropObstacleMask = ~0;

        readonly List<Button> _cells = new List<Button>();
        readonly List<GameObject> _itemViews = new List<GameObject>();
        readonly List<InventoryStack> _viewStacks = new List<InventoryStack>();
        RectTransform _itemLayer;
        GameObject _lastSelected;
        Color _weightColor;
        bool _subscribed;
        PlayerWallet _wallet;

        InventoryStack _moving;       // pile en cours de déplacement (souris ou manette)
        int _grabOffset;              // case saisie dans la pile (0 ou 1 pour un objet de 2 cases)
        bool _dragging;
        RectTransform _dragView;
        Vector2 _dragPointerOffset;
        string _refusal;
        float _refusalUntil;

        RectTransform _menu;
        readonly Dictionary<ItemAction, Button> _menuButtons = new Dictionary<ItemAction, Button>();
        Button _menuCancel;
        InventoryStack _menuStack;    // pile dont le menu est ouvert
        InventoryStack _examined;     // pile dont la fiche complète est affichée

        public bool IsOpen => content != null && content.activeSelf;
        /// <summary>Nombre de piles affichées dans la grille.</summary>
        public int DisplayedStackCount => _itemViews.Count;
        public string MoneyText => moneyLabel != null ? moneyLabel.text : string.Empty;
        public string WeightText => weightLabel != null ? weightLabel.text : string.Empty;
        public InventoryManager Inventory => inventory;
        /// <summary>Vrai entre le choix d'un objet à déplacer et le choix de sa destination.</summary>
        public bool IsMoving => _moving != null;
        public string DetailsText => detailsLabel != null ? detailsLabel.text : string.Empty;
        /// <summary>Vrai quand le menu d'un objet est ouvert.</summary>
        public bool IsMenuOpen => _menuStack != null;

        /// <summary>Vrai si l'action est proposée dans le menu ouvert (et utilisable).</summary>
        public bool IsActionAvailable(ItemAction action) =>
            _menuStack != null && _menuButtons.TryGetValue(action, out Button b) && b.gameObject.activeSelf && b.interactable;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            if (inventory == null && input != null) inventory = input.GetComponentInParent<InventoryManager>();
            if (inventory == null) inventory = FindAnyObjectByType<InventoryManager>();
            if (weightLabel != null) _weightColor = weightLabel.color;
            if (dropMaterial == null)
            {
                var sample = FindAnyObjectByType<WorldItem>();
                if (sample != null && sample.TryGetComponent(out Renderer sampleRenderer)) dropMaterial = sampleRenderer.sharedMaterial;
            }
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
            CancelMove();
            CloseMenu(false);
        }

        void Start() => Rebuild();

        /// <summary>Change l'inventaire affiché (par défaut celui du joueur).</summary>
        public void SetInventory(InventoryManager target)
        {
            Unbind();
            CancelMove();
            inventory = target;
            if (isActiveAndEnabled) Bind(target);
            Rebuild();
        }

        void Bind(InventoryManager target)
        {
            if (target == null || _subscribed) return;
            target.OnChanged += Refresh;
            _subscribed = true;
            if (target.TryGetComponent(out _wallet)) _wallet.Changed += OnMoneyChanged;
            ShowMoney();
        }

        void Unbind()
        {
            if (inventory != null && _subscribed) inventory.OnChanged -= Refresh;
            _subscribed = false;
            if (_wallet != null) _wallet.Changed -= OnMoneyChanged;
            _wallet = null;
            ShowMoney();
        }

        void OnMoneyChanged(int _) => ShowMoney();

        void ShowMoney()
        {
            if (moneyLabel != null) moneyLabel.text = _wallet != null ? string.Format(moneyFormat, _wallet.Balance) : string.Empty;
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
            CancelMove();
            CloseMenu(false);
            _examined = null;
            _refusalUntil = 0f;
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
            if (_menuStack != null)
            {
                // Menu ouvert : la sélection reste dans le menu (la manette ne doit pas en sortir).
                if (selected == null || !IsMenuButton(selected)) SelectFirstMenuButton();
            }
            // La souris peut désélectionner en cliquant à côté : la manette doit retrouver une case.
            else if (selected == null && _lastSelected != null) Select(_lastSelected);
            else if (selected != _lastSelected && IsCell(selected)) ShowDetails(selected);

            // Fin du message de refus.
            if (_refusal != null && Time.unscaledTime >= _refusalUntil)
            {
                _refusal = null;
                ShowDetails(_lastSelected);
            }
        }

        /// <summary>
        /// Validation d'une case (Submit manette ou clic) : choisit l'objet à déplacer, puis sa case de destination
        /// (case de départ de l'objet). Valider la case d'origine annule ; un refus garde le mode déplacement.
        /// </summary>
        public void SubmitSlot(int slot)
        {
            if (_dragging || inventory == null) return;
            if (_moving == null)
            {
                InventoryStack stack = inventory.GetStackAt(slot);
                if (stack == null) return;
                _moving = stack;
                _grabOffset = 0;
                Refresh();
                return;
            }
            if (TryMoveTo(slot)) CancelMove();
        }

        /// <summary>Déplace la pile en cours pour qu'elle commence en <paramref name="slot"/> moins la case saisie.</summary>
        bool TryMoveTo(int slot)
        {
            if (_moving == null || inventory == null) return false;
            int target = slot - _grabOffset;
            if (inventory.TryMove(_moving.Slot, target)) return true;
            ShowRefusal("Pas assez de place");
            return false;
        }

        void CancelMove()
        {
            bool wasMoving = _moving != null;
            _moving = null;
            _dragging = false;
            _dragView = null;
            if (wasMoving && isActiveAndEnabled) Refresh();
        }

        /// <summary>Validation d'une case : ferme le menu ouvert, sinon termine un déplacement, sinon ouvre le menu de l'objet.</summary>
        void OnCellClicked(int slot)
        {
            if (_dragging) return;
            if (_menuStack != null) CloseMenu(true);
            else if (_moving != null) SubmitSlot(slot);
            else OpenItemMenu(slot);
        }

        /// <summary>Ouvre le menu de l'objet en <paramref name="slot"/> ; faux si la case est vide.</summary>
        public bool OpenItemMenu(int slot)
        {
            if (inventory == null || grid == null) return false;
            InventoryStack stack = inventory.GetStackAt(slot);
            if (stack == null) return false;

            CancelMove();
            EnsureMenu();
            _menuStack = stack;
            _menuButtons[ItemAction.Use].gameObject.SetActive(FindUseHandler(stack.Item) != null);
            ArtifactEquip equip = FindEquip();
            bool wearable = equip != null && stack.Item is ArtifactData;
            Button equipButton = _menuButtons[ItemAction.Equip];
            equipButton.gameObject.SetActive(wearable);
            if (wearable) equipButton.GetComponentInChildren<Text>().text = equip.IsWorn(stack.Item) ? unequipLabel : equipLabel;
            _menuButtons[ItemAction.Drop].interactable = stack.Item.Category != ItemCategory.Quete;
            LinkMenuNavigation();

            // À droite de l'objet, ou à gauche s'il déborderait de la grille.
            int size = Mathf.Clamp(stack.Item.Size, ItemData.MinSize, ItemData.MaxSize);
            int perRow = PerRow;
            float step = cellSize + cellSpacing;
            int col = stack.Slot % perRow, row = stack.Slot / perRow;
            float x = (col + size) * step;
            if (x + menuWidth > grid.sizeDelta.x + cellSpacing) x = col * step - cellSpacing - menuWidth;
            _menu.anchoredPosition = new Vector2(x, -row * step);
            _menu.gameObject.SetActive(true);
            _menu.SetAsLastSibling();

            if (slot >= 0 && slot < _cells.Count) ShowDetails(_cells[slot].gameObject);
            SelectFirstMenuButton();
            return true;
        }

        /// <summary>Exécute une action du menu ouvert ; faux si elle est refusée ou si aucun menu n'est ouvert.</summary>
        public bool ChooseAction(ItemAction action)
        {
            InventoryStack stack = _menuStack;
            if (stack == null) return false;
            CloseMenu(true);
            switch (action)
            {
                case ItemAction.Use:
                    return UseStack(stack);
                case ItemAction.Equip:
                {
                    ArtifactEquip equip = FindEquip();
                    bool done = equip != null && stack.Item is ArtifactData artifact && equip.Toggle(artifact);
                    ShowDetails(_lastSelected);
                    return done;
                }
                case ItemAction.Examine:
                    _examined = stack;
                    ShowDetails(_lastSelected);
                    return true;
                case ItemAction.Move:
                    _moving = stack;
                    _grabOffset = 0;
                    Refresh();
                    return true;
                case ItemAction.Drop:
                    return DropStack(stack) != null;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Retire toute la pile de l'inventaire et la recrée en WorldItem devant le joueur.
        /// Refusé (null) pour un objet de quête.
        /// </summary>
        public WorldItem DropStack(InventoryStack stack)
        {
            if (stack == null || inventory == null) return null;
            if (stack.Item.Category == ItemCategory.Quete)
            {
                ShowRefusal(questDropRefusal);
                return null;
            }
            ItemData item = stack.Item;
            int amount = stack.Amount;
            if (!inventory.Remove(item, amount)) return null;
            return SpawnWorldItem(item, amount);
        }

        WorldItem SpawnWorldItem(ItemData item, int amount)
        {
            Transform origin = inventory.transform;
            Vector3 forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            float width = dropSize * Mathf.Clamp(item.Size, ItemData.MinSize, ItemData.MaxSize);

            // Pas à travers un mur : la caisse s'arrête avant le premier obstacle qui n'est pas le joueur.
            float distance = dropDistance;
            Vector3 start = origin.position + Vector3.up * dropSize;
            if (NearestHit(start, forward, dropDistance, origin, out RaycastHit wall))
                distance = Mathf.Max(0f, wall.distance - width * 0.5f);
            Vector3 position = origin.position + forward * distance;
            // Posée sur le sol sous ce point.
            if (NearestHit(position + Vector3.up, Vector3.down, 3f, origin, out RaycastHit ground)) position.y = ground.point.y;
            position.y += dropSize * 0.5f;

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"WorldItem_{item.Id}";
            int layer = LayerMask.NameToLayer(dropLayerName);
            if (layer >= 0) go.layer = layer;
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            go.transform.localScale = new Vector3(width, dropSize, dropSize);
            if (dropMaterial != null) go.GetComponent<MeshRenderer>().sharedMaterial = dropMaterial;
            var worldItem = go.AddComponent<WorldItem>();
            worldItem.IsDropped = true;
            worldItem.Setup(item, amount);
            return worldItem;
        }

        bool NearestHit(Vector3 start, Vector3 direction, float distance, Transform ignore, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            foreach (RaycastHit hit in Physics.RaycastAll(start, direction, distance, dropObstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(ignore)) continue;
                if (found && hit.distance >= nearest.distance) continue;
                nearest = hit;
                found = true;
            }
            return found;
        }

        bool UseStack(InventoryStack stack)
        {
            IItemUseHandler handler = FindUseHandler(stack.Item);
            if (handler == null || !handler.Use(stack.Item))
            {
                ShowRefusal(useRefusal);
                return false;
            }
            inventory.Remove(stack.Item, 1);
            return true;
        }

        IItemUseHandler FindUseHandler(ItemData item)
        {
            if (inventory == null || item == null) return null;
            foreach (var handler in inventory.GetComponentsInChildren<IItemUseHandler>())
                if (handler.CanUse(item)) return handler;
            return null;
        }

        ArtifactEquip FindEquip() => inventory != null ? inventory.GetComponentInChildren<ArtifactEquip>() : null;

        void ShowRefusal(string message)
        {
            _refusal = message;
            _refusalUntil = Time.unscaledTime + refusalDuration;
            ShowDetails(_lastSelected);
        }

        void CloseMenu(bool reselect)
        {
            if (_menuStack == null) return;
            _menuStack = null;
            if (_menu != null) _menu.gameObject.SetActive(false);
            if (reselect && _lastSelected != null && isActiveAndEnabled) Select(_lastSelected);
        }

        /// <summary>Panneau du menu (créé une fois, sous la grille) : un bouton par action, puis Annuler.</summary>
        void EnsureMenu()
        {
            if (_menu != null) return;
            var go = new GameObject("ItemMenu", typeof(RectTransform));
            go.transform.SetParent(grid, false);
            _menu = (RectTransform)go.transform;
            _menu.anchorMin = _menu.anchorMax = _menu.pivot = new Vector2(0f, 1f);
            _menu.sizeDelta = new Vector2(menuWidth, 0f);
            go.AddComponent<Image>().color = menuBackgroundColor;
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.spacing = 2f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _menuButtons[ItemAction.Use] = CreateMenuButton(useLabel, () => ChooseAction(ItemAction.Use));
            _menuButtons[ItemAction.Equip] = CreateMenuButton(equipLabel, () => ChooseAction(ItemAction.Equip));
            _menuButtons[ItemAction.Examine] = CreateMenuButton(examineLabel, () => ChooseAction(ItemAction.Examine));
            _menuButtons[ItemAction.Move] = CreateMenuButton(moveLabel, () => ChooseAction(ItemAction.Move));
            _menuButtons[ItemAction.Drop] = CreateMenuButton(dropLabel, () => ChooseAction(ItemAction.Drop));
            _menuCancel = CreateMenuButton(cancelLabel, () => CloseMenu(true));
            go.SetActive(false);
        }

        Button CreateMenuButton(string label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(_menu, false);
            go.AddComponent<LayoutElement>().preferredHeight = menuButtonHeight;
            var image = go.AddComponent<Image>();
            image.color = Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = cellColor;
            colors.highlightedColor = cellHighlightColor;
            colors.selectedColor = cellSelectedColor;
            colors.pressedColor = cellSelectedColor;
            colors.disabledColor = new Color(cellColor.r, cellColor.g, cellColor.b, cellColor.a * 0.4f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            button.onClick.AddListener(onClick);

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 0f);
            textRect.offsetMax = Vector2.zero;
            var text = textGo.AddComponent<Text>();
            text.font = weightLabel != null ? weightLabel.font : null;
            text.fontSize = menuFontSize;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = Color.white;
            text.raycastTarget = false;
            text.text = label;
            return button;
        }

        IEnumerable<Button> MenuButtonsInOrder()
        {
            yield return _menuButtons[ItemAction.Use];
            yield return _menuButtons[ItemAction.Equip];
            yield return _menuButtons[ItemAction.Examine];
            yield return _menuButtons[ItemAction.Move];
            yield return _menuButtons[ItemAction.Drop];
            yield return _menuCancel;
        }

        /// <summary>Navigation haut/bas entre les boutons visibles et actifs, sans sortir du menu.</summary>
        void LinkMenuNavigation()
        {
            var usable = new List<Button>();
            foreach (var b in MenuButtonsInOrder())
            {
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                if (b.gameObject.activeSelf && b.interactable) usable.Add(b);
            }
            for (int i = 0; i < usable.Count; i++)
            {
                usable[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? usable[i - 1] : null,
                    selectOnDown = i < usable.Count - 1 ? usable[i + 1] : null
                };
            }
        }

        void SelectFirstMenuButton()
        {
            if (EventSystem.current == null || _menu == null) return;
            foreach (var b in MenuButtonsInOrder())
            {
                if (!b.gameObject.activeSelf || !b.interactable) continue;
                EventSystem.current.SetSelectedGameObject(b.gameObject);
                return;
            }
        }

        bool IsMenuButton(GameObject go) => go != null && _menu != null && go.transform.IsChildOf(_menu) && go.GetComponent<Button>() != null;

        string ExamineText(InventoryStack stack)
        {
            ItemData item = stack.Item;
            int category = (int)item.Category;
            string categoryName = categoryNames != null && category < categoryNames.Length ? categoryNames[category] : item.Category.ToString();
            if (item is ArtifactData artifact)
                return $"<b>{item.DisplayName}</b>  —  {categoryName}\n"
                     + $"{sellValueLabel} : {item.SellValue}  ·  {weightCaption} : {item.WeightKg:0.00} kg\n"
                     + $"{wornEffectLabel} : {WornEffectText(artifact.WornEffect)}\n"
                     + item.Description;
            return $"<b>{item.DisplayName}</b>  —  {categoryName}\n"
                 + $"{item.WeightKg:0.00} kg l'unité  ·  x{stack.Amount}/{item.MaxStack}  ·  valeur {item.SellValue}\n"
                 + item.Description;
        }

        /// <summary>Modificateurs non neutres de l'effet porté, séparés par des virgules ; noWornEffectText s'il est neutre.</summary>
        string WornEffectText(ArtifactWornEffect e)
        {
            var parts = new List<string>();
            if (!Mathf.Approximately(e.carryWeightBonusKg, 0f)) parts.Add(string.Format(carryWeightEffectText, e.carryWeightBonusKg));
            if (!Mathf.Approximately(e.healthPerSecond, 0f)) parts.Add(string.Format(healthEffectText, e.healthPerSecond));
            if (!Mathf.Approximately(e.staminaRegenMultiplier, 1f)) parts.Add(string.Format(staminaEffectText, Multiplier(e.staminaRegenMultiplier)));
            if (e.burnResistance > 0f) parts.Add(string.Format(burnEffectText, e.burnResistance * 100f));
            if (e.impactResistance > 0f) parts.Add(string.Format(impactEffectText, e.impactResistance * 100f));
            if (!Mathf.Approximately(e.flashlightDrainMultiplier, 1f)) parts.Add(string.Format(flashlightEffectText, Multiplier(e.flashlightDrainMultiplier)));
            if (!Mathf.Approximately(e.footstepNoiseMultiplier, 1f)) parts.Add(string.Format(noiseEffectText, Multiplier(e.footstepNoiseMultiplier)));
            if (!Mathf.Approximately(e.moveSpeedMultiplier, 1f)) parts.Add(string.Format(speedEffectText, Multiplier(e.moveSpeedMultiplier)));
            return parts.Count > 0 ? string.Join(", ", parts) : noWornEffectText;
        }

        /// <summary>Multiplicateur lisible : « x2 » au-dessus de 1, « /2 » pour 0,5, « -10 % » sinon.</summary>
        static string Multiplier(float m)
        {
            if (m >= 1f) return $"x{m:0.##}";
            if (m > 0f && Mathf.Approximately(1f / m, Mathf.Round(1f / m))) return $"/{Mathf.Round(1f / m):0}";
            return $"{(m - 1f) * 100f:0} %";
        }

        void OnBeginDrag(int slot, BaseEventData data)
        {
            if (inventory == null || _itemLayer == null || data is not PointerEventData pointer) return;
            InventoryStack stack = inventory.GetStackAt(slot);
            if (stack == null) return;

            CloseMenu(false);
            CancelMove();
            _moving = stack;
            _grabOffset = slot - stack.Slot;
            _dragging = true;
            int index = _viewStacks.IndexOf(stack);
            _dragView = index >= 0 ? (RectTransform)_itemViews[index].transform : null;
            if (_dragView == null) return;
            _dragView.SetAsLastSibling();
            if (_dragView.TryGetComponent(out Image background)) background.color = movingItemColor;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_itemLayer, pointer.position, pointer.pressEventCamera, out Vector2 local);
            _dragPointerOffset = local - _dragView.anchoredPosition;
        }

        void OnDrag(BaseEventData data)
        {
            if (!_dragging || _dragView == null || data is not PointerEventData pointer) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_itemLayer, pointer.position, pointer.pressEventCamera, out Vector2 local))
                _dragView.anchoredPosition = local - _dragPointerOffset;
        }

        void OnDrop(int slot)
        {
            if (_dragging) TryMoveTo(slot);
        }

        /// <summary>Lâché n'importe où : la grille est redessinée, l'objet revient à sa place s'il n'a pas bougé.</summary>
        void OnEndDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            _dragView = null;
            _moving = null;
            Refresh();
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
            _viewStacks.Clear();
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
            FitDetailsUnderGrid();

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

            // La pile choisie a pu disparaître (retrait) : le déplacement est alors abandonné.
            if (_moving != null && !ContainsStack(_moving))
            {
                _moving = null;
                _dragging = false;
                _dragView = null;
            }
            if (_menuStack != null && !ContainsStack(_menuStack)) CloseMenu(true);
            if (_examined != null && !ContainsStack(_examined)) _examined = null;

            foreach (var view in _itemViews) Destroy(view);
            _itemViews.Clear();
            _viewStacks.Clear();
            foreach (var stack in inventory.Stacks)
            {
                _itemViews.Add(CreateItemView(stack));
                _viewStacks.Add(stack);
            }
            _dragView = null;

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
            AddTrigger(trigger, EventTriggerType.PointerEnter, _ => { if (_menuStack == null) Select(go); });
            // Glisser-déposer à la souris ; les vues d'objets ne captent pas les rayons, les cases reçoivent tout.
            AddTrigger(trigger, EventTriggerType.BeginDrag, data => OnBeginDrag(slot, data));
            AddTrigger(trigger, EventTriggerType.Drag, OnDrag);
            AddTrigger(trigger, EventTriggerType.Drop, _ => OnDrop(slot));
            AddTrigger(trigger, EventTriggerType.EndDrag, _ => OnEndDrag());
            // Submit manette ou clic : menu de l'objet, ou destination d'un déplacement en cours.
            button.onClick.AddListener(() => OnCellClicked(slot));
            return button;
        }

        static void AddTrigger(EventTrigger trigger, EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> callback)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(callback);
            trigger.triggers.Add(entry);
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
            background.color = stack == _moving ? movingItemColor : itemBackgroundColor;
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

        /// <summary>
        /// Monte le haut du détail jusqu'à <see cref="detailsGap"/> sous la grille (le bas reste fixé au-dessus du rappel
        /// des touches) : toute la place libre de la fenêtre sert à la description et à la fiche.
        /// </summary>
        void FitDetailsUnderGrid()
        {
            if (detailsLabel == null || grid == null) return;
            var rect = detailsLabel.rectTransform;
            if (!(rect.parent is RectTransform parent) || rect.anchorMax.y > 0f) return; // détail ancré en bas seulement
            var corners = new Vector3[4];
            grid.GetWorldCorners(corners);
            float gridBottom = parent.InverseTransformPoint(corners[0]).y;
            float top = gridBottom - detailsGap - parent.rect.yMin; // depuis le bas du parent
            rect.offsetMax = new Vector2(rect.offsetMax.x, Mathf.Max(rect.offsetMin.y, top));
        }

        void ShowDetails(GameObject cell)
        {
            _lastSelected = cell;
            if (detailsLabel == null) return;
            int slot = cell != null ? _cells.FindIndex(c => c != null && c.gameObject == cell) : -1;
            InventoryStack stack = inventory != null ? inventory.GetStackAt(slot) : null;
            if (stack != _examined) _examined = null;
            string text = stack == null ? string.Empty
                : stack == _examined ? ExamineText(stack)
                : $"<b>{stack.Item.DisplayName}</b>  x{stack.Amount}  —  {stack.WeightKg:0.0} kg\n{stack.Item.Description}";
            ArtifactEquip equip = stack != null ? FindEquip() : null;
            if (equip != null && equip.IsWorn(stack.Item)) text = $"[{wornTag}] {text}";
            if (_moving != null && !_dragging)
                text = $"Déplacer <b>{_moving.Item.DisplayName}</b> : choisir une case libre (valider l'objet pour annuler)\n{text}";
            if (_refusal != null) text = $"<color=#{ColorUtility.ToHtmlStringRGB(overweightColor)}>{_refusal}</color>\n{text}";
            detailsLabel.text = text;
        }

        bool ContainsStack(InventoryStack stack)
        {
            foreach (var s in inventory.Stacks)
                if (s == stack) return true;
            return false;
        }

        bool IsCell(GameObject go) => go != null && _cells.Exists(c => c != null && c.gameObject == go);

        int PerRow => inventory != null ? Mathf.Clamp(inventory.Config.slotsPerRow, 1, inventory.SlotCount) : 1;
    }
}
