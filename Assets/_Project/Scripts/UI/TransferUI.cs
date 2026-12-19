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
    /// Écran de transfert d'un conteneur : s'ouvre sur <see cref="LootContainerOpened"/> (état Looting, jeu non figé),
    /// se referme par Échap, E ou le bouton Fermer. Deux colonnes construites à l'exécution : contenu du conteneur
    /// et inventaire du joueur, une ligne par pile ; valider une ligne fait passer la pile de l'autre côté
    /// (autant d'unités qu'il en tient). « Tout prendre » vide le conteneur dans l'inventaire, dans la limite
    /// de la place et du poids. Rafraîchi à chaque <see cref="InventoryManager.OnChanged"/> des deux côtés.
    /// </summary>
    public sealed class TransferUI : MonoBehaviour
    {
        [SerializeField] GameObject content;
        [Tooltip("Colonne du conteneur : une ligne par pile y est créée à l'exécution.")]
        [SerializeField] RectTransform containerList;
        [Tooltip("Colonne de l'inventaire du joueur.")]
        [SerializeField] RectTransform inventoryList;
        [SerializeField] Text containerTitle;
        [SerializeField] Text weightLabel;
        [SerializeField] Text messageLabel;
        [SerializeField] Button takeAllButton;
        [SerializeField] Button closeButton;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerInputReader input;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        [Header("Apparence")]
        [SerializeField] float rowHeight = 44f;
        [SerializeField] float rowSpacing = 4f;
        [SerializeField] int rowFontSize = 22;
        [SerializeField] Color rowColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        [SerializeField] Color rowHighlightColor = new Color(0.35f, 0.35f, 0.3f, 1f);
        [SerializeField] Color rowSelectedColor = new Color(0.55f, 0.5f, 0.3f, 1f);
        [SerializeField] Color overweightColor = new Color(0.9f, 0.3f, 0.25f, 1f);
        [SerializeField] Color refusalColor = new Color(0.9f, 0.3f, 0.25f, 1f);
        [Tooltip("Durée d'affichage d'un refus (s, temps réel).")]
        [SerializeField] float refusalDuration = 2f;

        [Header("Textes")]
        [SerializeField] string weightFormat = "Poids : {0:0.0} / {1:0.0} kg";
        [SerializeField] string rowFormat = "{0}  x{1}  —  {2:0.0} kg";
        [SerializeField] string emptyText = "(vide)";
        [SerializeField] string inventoryFullText = "Pas assez de place";
        [SerializeField] string tooHeavyText = "Trop lourd";

        readonly List<Button> _containerRows = new List<Button>();
        readonly List<Button> _inventoryRows = new List<Button>();
        readonly List<GameObject> _placeholders = new List<GameObject>();
        LootContainer _container;
        InventoryManager _containerInventory;
        InventoryManager _inventory;
        Color _weightColor;
        int _openedFrame = -1;
        int _closedFrame = -1;
        float _refusalUntil;

        public bool IsOpen => content != null && content.activeSelf;
        public LootContainer Container => _container;
        public int ContainerRowCount => _containerRows.Count;
        public int InventoryRowCount => _inventoryRows.Count;
        public string MessageText => messageLabel != null ? messageLabel.text : string.Empty;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            if (weightLabel != null) _weightColor = weightLabel.color;
            EnsureLayout(containerList);
            EnsureLayout(inventoryList);
            if (takeAllButton != null) takeAllButton.onClick.AddListener(() => TakeAll());
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (content != null) content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<LootContainerOpened>(OnContainerOpened);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            if (input != null) input.InteractPressed += OnInteractPressed;
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<LootContainerOpened>(OnContainerOpened);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            if (input != null) input.InteractPressed -= OnInteractPressed;
            Hide();
        }

        void OnContainerOpened(LootContainerOpened evt) => Open(evt.container, evt.inventory);

        /// <summary>Ouvre l'écran pour <paramref name="container"/> et l'inventaire <paramref name="inventory"/> ; faux si refusé.</summary>
        public bool Open(LootContainer container, InventoryManager inventory)
        {
            if (container == null || inventory == null || content == null) return false;
            if (gameState != null && gameState.Current != GameState.Playing) return false;
            // E referme l'écran : le même appui ne doit pas rouvrir le conteneur toujours visé.
            if (Time.frameCount == _closedFrame) return false;

            Unbind();
            _container = container;
            _containerInventory = container.Inventory;
            _inventory = inventory;
            _containerInventory.OnChanged += Refresh;
            _inventory.OnChanged += Refresh;
            _refusalUntil = 0f;
            if (containerTitle != null) containerTitle.text = container.DisplayName;

            content.SetActive(true);
            _openedFrame = Time.frameCount;
            if (gameState != null) gameState.SetState(GameState.Looting);
            Refresh();
            SelectDefault();
            return true;
        }

        /// <summary>Referme l'écran (retour au jeu).</summary>
        public void Close()
        {
            if (gameState != null && gameState.Current == GameState.Looting) gameState.SetState(GameState.Playing);
            else Hide();
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (evt.current != GameState.Looting && IsOpen) Hide();
        }

        void OnInteractPressed()
        {
            // L'appui qui a ouvert l'écran ne doit pas le refermer.
            if (!IsOpen || Time.frameCount == _openedFrame) return;
            Close();
        }

        void Hide()
        {
            Unbind();
            _container = null;
            _containerInventory = null;
            _inventory = null;
            if (content != null && content.activeSelf)
            {
                content.SetActive(false);
                _closedFrame = Time.frameCount;
                if (EventSystem.current != null && IsOwnedSelection(EventSystem.current.currentSelectedGameObject))
                    EventSystem.current.SetSelectedGameObject(null);
            }
        }

        void Unbind()
        {
            if (_containerInventory != null) _containerInventory.OnChanged -= Refresh;
            if (_inventory != null) _inventory.OnChanged -= Refresh;
        }

        void Update()
        {
            if (!IsOpen) return;
            // Le conteneur a disparu (détruit, déchargé) : l'écran se referme.
            if (_container == null)
            {
                Close();
                return;
            }
            // La souris peut désélectionner en cliquant à côté : la manette doit retrouver un bouton.
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null) SelectDefault();
            if (_refusalUntil > 0f && Time.unscaledTime >= _refusalUntil)
            {
                _refusalUntil = 0f;
                if (messageLabel != null) messageLabel.text = string.Empty;
            }
        }

        /// <summary>Prend tout le contenu du conteneur, objet par objet, dans la limite de la place et du poids ; vrai s'il est vide.</summary>
        public bool TakeAll()
        {
            if (_containerInventory == null || _inventory == null) return false;
            bool refusedForWeight = false, refused = false;
            // Par objet distinct (toutes ses piles) : Remove vide d'abord la pile la plus récente.
            var items = new List<ItemData>();
            foreach (InventoryStack stack in _containerInventory.Stacks)
                if (!items.Contains(stack.Item)) items.Add(stack.Item);
            foreach (ItemData item in items)
            {
                int amount = _containerInventory.Count(item);
                if (Move(item, amount, _containerInventory, _inventory, out bool tooHeavy) < amount)
                {
                    refused = true;
                    refusedForWeight |= tooHeavy;
                }
            }
            if (refused) ShowRefusal(refusedForWeight ? tooHeavyText : inventoryFullText);
            return _containerInventory.Stacks.Count == 0;
        }

        /// <summary>Prend la pile <paramref name="index"/> du conteneur ; renvoie le nombre d'unités passées.</summary>
        public int TakeStack(int index) => Transfer(_containerInventory, _inventory, index);

        /// <summary>Range la pile <paramref name="index"/> de l'inventaire dans le conteneur ; renvoie le nombre d'unités passées.</summary>
        public int StoreStack(int index) => Transfer(_inventory, _containerInventory, index);

        int Transfer(InventoryManager from, InventoryManager to, int index)
        {
            if (from == null || to == null || index < 0 || index >= from.Stacks.Count) return 0;
            InventoryStack stack = from.Stacks[index];
            int amount = stack.Amount; // Remove réduit la pile : lire la quantité avant
            int moved = Move(stack.Item, amount, from, to, out bool tooHeavy);
            if (moved < amount) ShowRefusal(tooHeavy ? tooHeavyText : inventoryFullText);
            return moved;
        }

        /// <summary>Passe le plus d'unités possible (au plus <paramref name="amount"/>) de <paramref name="from"/> à <paramref name="to"/>.</summary>
        static int Move(ItemData item, int amount, InventoryManager from, InventoryManager to, out bool tooHeavy)
        {
            tooHeavy = false;
            int fits = amount;
            while (fits > 0 && !to.CanFit(item, fits)) fits--;
            if (fits < amount)
                tooHeavy = to.TotalWeightKg + item.WeightKg * (fits + 1) > to.MaxWeightKg + 1e-4f;
            if (fits == 0 || !from.Remove(item, fits)) return 0;
            if (!to.TryAdd(item, fits))
            {
                from.TryAdd(item, fits); // ne peut pas arriver (CanFit vérifié) : on rend l'objet plutôt que de le perdre
                return 0;
            }
            return fits;
        }

        void ShowRefusal(string message)
        {
            if (messageLabel == null) return;
            messageLabel.text = $"<color=#{ColorUtility.ToHtmlStringRGB(refusalColor)}>{message}</color>";
            _refusalUntil = Time.unscaledTime + refusalDuration;
        }

        /// <summary>Recrée les lignes des deux colonnes, le poids, et garde la sélection à la même place.</summary>
        void Refresh()
        {
            if (!IsOpen || _containerInventory == null || _inventory == null) return;

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            int containerIndex = _containerRows.FindIndex(b => b != null && b.gameObject == selected);
            int inventoryIndex = _inventoryRows.FindIndex(b => b != null && b.gameObject == selected);

            foreach (var row in _containerRows) if (row != null) Destroy(row.gameObject);
            foreach (var row in _inventoryRows) if (row != null) Destroy(row.gameObject);
            foreach (var placeholder in _placeholders) if (placeholder != null) Destroy(placeholder);
            _containerRows.Clear();
            _inventoryRows.Clear();
            _placeholders.Clear();

            BuildRows(_containerInventory, containerList, _containerRows, TakeStack);
            BuildRows(_inventory, inventoryList, _inventoryRows, StoreStack);

            if (weightLabel != null)
            {
                float total = _inventory.TotalWeightKg, max = _inventory.MaxWeightKg;
                weightLabel.text = string.Format(weightFormat, total, max);
                weightLabel.color = total > max ? overweightColor : _weightColor;
            }
            if (takeAllButton != null) takeAllButton.interactable = _containerInventory.Stacks.Count > 0;

            if (containerIndex >= 0) SelectRow(_containerRows, containerIndex, _inventoryRows);
            else if (inventoryIndex >= 0) SelectRow(_inventoryRows, inventoryIndex, _containerRows);
        }

        void BuildRows(InventoryManager source, RectTransform list, List<Button> rows, System.Func<int, int> onSubmit)
        {
            if (list == null) return;
            IReadOnlyList<InventoryStack> stacks = source.Stacks;
            if (stacks.Count == 0)
            {
                Text placeholder = CreateText("Empty", list, emptyText, TextAnchor.MiddleCenter);
                placeholder.gameObject.AddComponent<LayoutElement>().preferredHeight = rowHeight;
                _placeholders.Add(placeholder.gameObject);
                return;
            }
            for (int i = 0; i < stacks.Count; i++)
            {
                InventoryStack stack = stacks[i];
                int index = i;
                rows.Add(CreateRow(list, string.Format(rowFormat, stack.Item.DisplayName, stack.Amount, stack.WeightKg), () => onSubmit(index)));
            }
        }

        Button CreateRow(RectTransform list, string label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(list, false);
            go.AddComponent<LayoutElement>().preferredHeight = rowHeight;
            var image = go.AddComponent<Image>();
            image.color = Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = rowColor;
            colors.highlightedColor = rowHighlightColor;
            colors.selectedColor = rowSelectedColor;
            colors.pressedColor = rowSelectedColor;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            button.onClick.AddListener(onClick);
            // Survol à la souris = sélection, comme la manette.
            var trigger = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go); });
            trigger.triggers.Add(enter);
            CreateText("Label", go.transform, label, TextAnchor.MiddleLeft);
            return button;
        }

        Text CreateText(string name, Transform parent, string value, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12f, 0f);
            rect.offsetMax = new Vector2(-12f, 0f);
            var text = go.AddComponent<Text>();
            text.font = weightLabel != null ? weightLabel.font : null;
            text.fontSize = rowFontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        void EnsureLayout(RectTransform list)
        {
            if (list == null || list.GetComponent<VerticalLayoutGroup>() != null) return;
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = rowSpacing;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        /// <summary>Sélectionne la ligne <paramref name="index"/> (ou la dernière), sinon l'autre colonne, sinon les boutons.</summary>
        void SelectRow(List<Button> rows, int index, List<Button> fallback)
        {
            if (rows.Count > 0) Select(rows[Mathf.Min(index, rows.Count - 1)].gameObject);
            else if (fallback.Count > 0) Select(fallback[0].gameObject);
            else SelectDefault();
        }

        void SelectDefault()
        {
            if (_containerRows.Count > 0) Select(_containerRows[0].gameObject);
            else if (takeAllButton != null && takeAllButton.interactable) Select(takeAllButton.gameObject);
            else if (_inventoryRows.Count > 0) Select(_inventoryRows[0].gameObject);
            else if (closeButton != null) Select(closeButton.gameObject);
        }

        static void Select(GameObject go)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
        }

        bool IsOwnedSelection(GameObject go) => go != null && content != null && go.transform.IsChildOf(content.transform);
    }
}
