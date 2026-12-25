using System.Collections.Generic;
using System.Text;
using Harmont.Core;
using Harmont.Items;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    public enum ShopTab { Buy, Sell }

    /// <summary>
    /// Fenêtre de boutique d'un <see cref="ShopManager"/>, ouverte par <see cref="Open"/> ou
    /// <see cref="ShopRequested"/> (état Shop, jeu non figé).
    /// Onglet Acheter : articles, stock et prix ; onglet Vendre : artefacts du joueur que la boutique reprend.
    /// La fiche de droite montre la ligne courante, la quantité et le total. Un artefact, acheté ou vendu,
    /// demande une confirmation. Suit le stock, l'argent, l'inventaire et les boulons tant qu'elle est ouverte.
    /// Manette et clavier : haut et bas changent de ligne (l'onglet est au-dessus de la première), gauche et droite
    /// changent la quantité ou, sur un onglet, d'onglet ; Submit conclut ; Cancel annule la confirmation ou ferme.
    /// Souris : clic sur une ligne ou un onglet, boutons -, +, Acheter / Vendre et Fermer. Échap ferme (GameStateController).
    /// </summary>
    public sealed class ShopUI : MonoBehaviour
    {
        [SerializeField] GameObject content;
        [SerializeField] Button buyTab;
        [SerializeField] Button sellTab;
        [SerializeField] Text moneyLabel;
        [SerializeField] Text weightLabel;
        [Tooltip("Zone visible de la liste ; elle masque ce qui dépasse.")]
        [SerializeField] RectTransform listViewport;
        [Tooltip("Conteneur des lignes (VerticalLayoutGroup), créées à l'exécution.")]
        [SerializeField] RectTransform list;
        [SerializeField] Text detailsLabel;
        [SerializeField] Text quantityLabel;
        [SerializeField] Button lessButton;
        [SerializeField] Button moreButton;
        [Tooltip("Acheter ou Vendre, selon l'onglet.")]
        [SerializeField] Button tradeButton;
        [SerializeField] Button closeButton;
        [SerializeField] Text messageLabel;

        [Header("Confirmation")]
        [SerializeField] GameObject confirmPanel;
        [SerializeField] Text confirmLabel;
        [SerializeField] Button confirmYesButton;
        [SerializeField] Button confirmNoButton;

        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        [Header("Apparence")]
        [SerializeField, Min(1f)] float rowHeight = 44f;
        [SerializeField, Min(1)] int rowFontSize = 22;
        [SerializeField] Color rowColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        [SerializeField] Color highlightColor = new Color(0.35f, 0.35f, 0.3f, 1f);
        [SerializeField] Color selectedColor = new Color(0.55f, 0.5f, 0.3f, 1f);
        [Tooltip("Ligne courante ou onglet ouvert quand la sélection est ailleurs.")]
        [SerializeField] Color currentColor = new Color(0.38f, 0.35f, 0.22f, 1f);
        [SerializeField] Color dimTextColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        [SerializeField] Color refusalColor = new Color(0.9f, 0.3f, 0.25f, 1f);
        [Tooltip("Durée d'affichage d'un message (s, temps réel).")]
        [SerializeField, Min(0f)] float messageDuration = 2.5f;

        [Header("Textes")]
        [SerializeField] string moneyFormat = "Argent : {0}";
        [SerializeField] string weightFormat = "Poids : {0:0.0} / {1:0.0} kg";
        [SerializeField] string boltsName = "Boulons";
        [SerializeField] string boltsDescription = "Vont directement dans la sacoche.";
        [Tooltip("Colonne de droite d'une ligne ; {0} = stock ou quantité possédée, {1} = prix.")]
        [SerializeField] string rowValueFormat = "x{0}    {1}";
        [SerializeField] string unitPriceFormat = "Prix à l'unité : {0}";
        [SerializeField] string stockFormat = "En stock : {0}";
        [SerializeField] string ownedFormat = "Possédés : {0}";
        [SerializeField] string pouchFormat = "Sacoche : {0} / {1}";
        [SerializeField] string wornText = "Artefact porté";
        [SerializeField] string quantityFormat = "x{0}  —  total {1}";
        [SerializeField] string buyText = "Acheter";
        [SerializeField] string sellText = "Vendre";
        [SerializeField] string nothingForSaleText = "Rien à vendre ici.";
        [SerializeField] string nothingToSellText = "Aucun artefact à vendre.";
        [Tooltip("{0} = objet, {1} = quantité, {2} = total.")]
        [SerializeField] string confirmBuyFormat = "Acheter {0} x{1} pour {2} ?";
        [SerializeField] string confirmSellFormat = "Vendre {0} x{1} pour {2} ?";
        [SerializeField] string boughtFormat = "Acheté : {0} x{1}";
        [SerializeField] string soldFormat = "Vendu : {0} x{1}";

        [Header("Refus")]
        [SerializeField] string outOfStockText = "Stock insuffisant";
        [SerializeField] string notEnoughMoneyText = "Pas assez d'argent";
        [SerializeField] string notEnoughRoomText = "Pas assez de place";
        [SerializeField] string notOwnedText = "Quantité insuffisante";
        [SerializeField] string refusedText = "Échange impossible";

        /// <summary>Ligne affichée : article de la boutique (onglet Acheter) ou artefact du joueur (Vendre, offer = -1).</summary>
        struct Entry
        {
            public int offer;
            public ItemData item; // null pour des boulons
            public int price;
            public int available;

            public bool SameAs(Entry other) => offer == other.offer && item == other.item;
        }

        readonly List<Entry> _entries = new List<Entry>();
        readonly List<Selectable> _rows = new List<Selectable>();
        readonly StringBuilder _text = new StringBuilder();
        ShopManager _shop;
        GameObject _customer;
        PlayerWallet _wallet;
        InventoryManager _inventory;
        BoltPouch _pouch;
        ArtifactEquip _equip;
        int _index = -1;
        bool _dirty;
        float _messageUntil;
        Entry _pending;       // échange en attente de confirmation
        int _pendingQuantity;

        public bool IsOpen => content != null && content.activeSelf;
        public ShopManager Shop => _shop;
        public ShopTab CurrentTab { get; private set; }
        /// <summary>Lignes de l'onglet ouvert.</summary>
        public IReadOnlyList<Selectable> Rows => _rows;
        /// <summary>Ligne courante ; -1 si l'onglet est vide.</summary>
        public int SelectedIndex => _index;
        /// <summary>Quantité choisie pour la ligne courante.</summary>
        public int Quantity { get; private set; } = 1;
        /// <summary>Vrai tant que la vente ou l'achat d'un artefact attend une réponse.</summary>
        public bool IsConfirming => confirmPanel != null && confirmPanel.activeSelf;
        public string MoneyText => TextOf(moneyLabel);
        public string WeightText => TextOf(weightLabel);
        public string DetailsText => TextOf(detailsLabel);
        public string QuantityText => TextOf(quantityLabel);
        public string MessageText => TextOf(messageLabel);
        public string ConfirmText => TextOf(confirmLabel);

        static string TextOf(Text label) => label != null ? label.text : string.Empty;

        void Awake()
        {
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();

            buyTab.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = sellTab };
            sellTab.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = buyTab };
            AddTrigger(buyTab.gameObject, EventTriggerType.Cancel, _ => Close());
            AddTrigger(sellTab.gameObject, EventTriggerType.Cancel, _ => Close());

            // Boutons de la souris : hors navigation, la ligne courante garde la sélection de la manette.
            SetUpMouseButton(lessButton, () => ChangeQuantity(-1));
            SetUpMouseButton(moreButton, () => ChangeQuantity(1));
            SetUpMouseButton(tradeButton, Submit);
            SetUpMouseButton(closeButton, Close);

            confirmYesButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirmNoButton };
            confirmNoButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = confirmYesButton };
            confirmYesButton.onClick.AddListener(() => AnswerConfirmation(true));
            confirmNoButton.onClick.AddListener(() => AnswerConfirmation(false));
            foreach (Button button in new[] { confirmYesButton, confirmNoButton })
            {
                Paint(button, rowColor);
                AddTrigger(button.gameObject, EventTriggerType.Cancel, _ => AnswerConfirmation(false));
            }

            confirmPanel.SetActive(false);
            content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<ShopRequested>(OnShopRequested);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<ShopRequested>(OnShopRequested);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            Hide();
        }

        void OnShopRequested(ShopRequested evt) => Open(evt.shop, evt.customer);

        /// <summary>
        /// Ouvre la fenêtre sur l'onglet Acheter ; faux hors de l'état Playing, ou si le client n'a pas de
        /// <see cref="PlayerWallet"/> ou d'<see cref="InventoryManager"/>.
        /// </summary>
        public bool Open(ShopManager shop, GameObject customer)
        {
            if (shop == null || shop.Data == null || customer == null || IsOpen) return false;
            if (gameState != null && gameState.Current != GameState.Playing) return false;
            if (!customer.TryGetComponent(out PlayerWallet wallet) ||
                !customer.TryGetComponent(out InventoryManager inventory)) return false;

            _shop = shop;
            _customer = customer;
            _wallet = wallet;
            _inventory = inventory;
            _pouch = customer.GetComponent<BoltPouch>();
            _equip = customer.GetComponentInChildren<ArtifactEquip>();
            _shop.Changed += MarkDirty;
            _wallet.Changed += OnMoneyChanged;
            _inventory.OnChanged += MarkDirty;
            if (_pouch != null) _pouch.Changed += OnCountChanged;

            content.SetActive(true);
            if (gameState != null) gameState.SetState(GameState.Shop);
            ShowMessage(string.Empty);
            ShowTab(ShopTab.Buy);
            SelectCurrent();
            return true;
        }

        /// <summary>Referme la fenêtre (retour au jeu).</summary>
        public void Close()
        {
            if (gameState != null && gameState.Current == GameState.Shop) gameState.SetState(GameState.Playing);
            else Hide();
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (evt.current != GameState.Shop) Hide();
        }

        void Hide()
        {
            if (_shop != null) _shop.Changed -= MarkDirty;
            if (_wallet != null) _wallet.Changed -= OnMoneyChanged;
            if (_inventory != null) _inventory.OnChanged -= MarkDirty;
            if (_pouch != null) _pouch.Changed -= OnCountChanged;
            _shop = null;
            _customer = null;
            _wallet = null;
            _inventory = null;
            _pouch = null;
            _equip = null;
            _dirty = false;
            if (!IsOpen) return;

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.transform.IsChildOf(content.transform)) EventSystem.current.SetSelectedGameObject(null);
            confirmPanel.SetActive(false);
            content.SetActive(false);
        }

        void MarkDirty() => _dirty = true;
        void OnCountChanged(int _) => _dirty = true;

        // Le solde affiché n'attend pas le rafraîchissement de fin de frame.
        void OnMoneyChanged(int _)
        {
            ShowMoney();
            _dirty = true;
        }

        void ShowMoney() => moneyLabel.text = string.Format(moneyFormat, _wallet.Balance);

        void Update()
        {
            if (!IsOpen) return;
            // La boutique ou le client a disparu (détruit, déchargé).
            if (_shop == null || _customer == null)
            {
                Close();
                return;
            }
            if (_messageUntil > 0f && Time.unscaledTime >= _messageUntil) ShowMessage(string.Empty);
            if (EventSystem.current == null) return;

            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (IsConfirming)
            {
                // La sélection ne sort pas de la confirmation.
                if (selected != confirmYesButton.gameObject && selected != confirmNoButton.gameObject) Select(confirmNoButton);
                return;
            }
            ShopTab other = CurrentTab == ShopTab.Buy ? ShopTab.Sell : ShopTab.Buy;
            if (selected == TabButton(other).gameObject)
            {
                ShowTab(other);
                return;
            }
            if (selected == TabButton(CurrentTab).gameObject) return;
            int index = _rows.FindIndex(row => row.gameObject == selected);
            if (index < 0) SelectCurrent(); // un clic à côté ne doit pas perdre la manette
            else if (index != _index) SelectRow(index);
        }

        // Un échange lève plusieurs événements : un seul rafraîchissement, une fois tout à jour.
        void LateUpdate()
        {
            if (_dirty && IsOpen && _shop != null && _customer != null) Refresh();
        }

        Button TabButton(ShopTab tab) => tab == ShopTab.Buy ? buyTab : sellTab;

        /// <summary>Ouvre un onglet sur sa première ligne.</summary>
        public void ShowTab(ShopTab tab)
        {
            if (_shop == null || IsConfirming) return;
            CurrentTab = tab;
            _index = -1;
            Quantity = 1;
            Paint(buyTab, tab == ShopTab.Buy ? currentColor : rowColor);
            Paint(sellTab, tab == ShopTab.Sell ? currentColor : rowColor);
            tradeButton.GetComponentInChildren<Text>().text = tab == ShopTab.Buy ? buyText : sellText;
            Refresh();
        }

        /// <summary>Rend courante la ligne <paramref name="index"/>, quantité 1.</summary>
        public void SelectRow(int index)
        {
            if (index < 0 || index >= _entries.Count || IsConfirming) return;
            _index = index;
            Quantity = 1;
            ShowEntry();
            SelectCurrent();
        }

        /// <summary>Change la quantité d'une unité ; au-delà de ce qui est possible, la raison du refus est affichée.</summary>
        public void ChangeQuantity(int delta)
        {
            if (_index < 0 || IsConfirming) return;
            int wanted = Quantity + delta;
            if (wanted < 1) return;
            if (delta > 0)
            {
                ShopResult result = Check(_entries[_index], wanted);
                if (result != ShopResult.Success)
                {
                    ShowRefusal(result);
                    return;
                }
            }
            Quantity = wanted;
            ShowEntry();
        }

        /// <summary>Achète ou vend la quantité choisie ; un artefact demande d'abord une confirmation.</summary>
        public void Submit()
        {
            if (_index < 0 || _shop == null || IsConfirming) return;
            Entry entry = _entries[_index];
            ShopResult result = Check(entry, Quantity);
            if (result != ShopResult.Success)
            {
                ShowRefusal(result);
                return;
            }
            if (entry.item is not ArtifactData)
            {
                Trade(entry, Quantity);
                return;
            }

            _pending = entry;
            _pendingQuantity = Quantity;
            string question = string.Format(entry.offer >= 0 ? confirmBuyFormat : confirmSellFormat,
                NameOf(entry), Quantity, Total(entry, Quantity));
            if (entry.offer < 0 && IsWorn(entry)) question += "\n" + wornText;
            confirmLabel.text = question;
            confirmPanel.SetActive(true);
            Select(confirmNoButton); // un double appui ne vend rien
        }

        /// <summary>Répond à la confirmation : conclut l'échange en attente ou l'abandonne.</summary>
        public void AnswerConfirmation(bool accepted)
        {
            if (!IsConfirming) return;
            confirmPanel.SetActive(false);
            if (accepted) Trade(_pending, _pendingQuantity);
            SelectCurrent();
        }

        ShopResult Check(Entry entry, int quantity) => entry.offer >= 0
            ? _shop.CheckBuy(_customer, entry.offer, quantity)
            : _shop.CheckSell(_customer, entry.item, quantity);

        void Trade(Entry entry, int quantity)
        {
            bool buying = entry.offer >= 0;
            ShopResult result = buying
                ? _shop.Buy(_customer, entry.offer, quantity)
                : _shop.Sell(_customer, entry.item, quantity);
            if (result != ShopResult.Success)
            {
                ShowRefusal(result);
                return;
            }
            Quantity = 1;
            ShowMessage(string.Format(buying ? boughtFormat : soldFormat, NameOf(entry), quantity));
            Refresh();
        }

        /// <summary>Relit la boutique et le client ; garde la ligne courante, ou sa voisine si elle a disparu.</summary>
        void Refresh()
        {
            _dirty = false;
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            bool onTab = selected == buyTab.gameObject || selected == sellTab.gameObject;
            Entry previous = _index >= 0 ? _entries[_index] : default;

            _entries.Clear();
            if (CurrentTab == ShopTab.Buy) FillOffers();
            else FillArtifacts();

            int kept = _index >= 0 ? _entries.FindIndex(entry => entry.SameAs(previous)) : -1;
            if (kept < 0) Quantity = 1;
            _index = kept >= 0 ? kept : Mathf.Min(Mathf.Max(_index, 0), _entries.Count - 1);
            // La quantité choisie a pu devenir impossible (stock, argent, place).
            while (Quantity > 1 && Check(_entries[_index], Quantity) != ShopResult.Success) Quantity--;

            BuildRows();
            ShowMoney();
            weightLabel.text = string.Format(weightFormat, _inventory.TotalWeightKg, _inventory.MaxWeightKg);
            ShowEntry();
            if (!IsConfirming && !onTab) SelectCurrent();
        }

        void FillOffers()
        {
            IReadOnlyList<ShopOffer> offers = _shop.Data.Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                if (!offers[i].IsValid || !_shop.Data.TryGetPrice(i, out int price)) continue;
                _entries.Add(new Entry
                {
                    offer = i,
                    item = offers[i].kind == ShopOfferKind.Bolts ? null : offers[i].item,
                    price = price,
                    available = _shop.GetStock(i)
                });
            }
        }

        void FillArtifacts()
        {
            foreach (InventoryStack stack in _inventory.Stacks)
            {
                ItemData item = stack.Item;
                int price = _shop.Data.BuybackPrice(item);
                if (price <= 0 || _entries.Exists(entry => entry.item == item)) continue;
                _entries.Add(new Entry { offer = -1, item = item, price = price, available = _inventory.Count(item) });
            }
        }

        void BuildRows()
        {
            foreach (Selectable row in _rows)
            {
                row.gameObject.SetActive(false); // Destroy n'agit qu'en fin de frame
                Destroy(row.gameObject);
            }
            _rows.Clear();
            foreach (Entry entry in _entries) _rows.Add(CreateRow(entry));

            Button tab = TabButton(CurrentTab);
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? _rows[i - 1] : tab,
                    selectOnDown = i < _rows.Count - 1 ? _rows[i + 1] : null
                };
            }
            foreach (Button button in new[] { buyTab, sellTab })
            {
                Navigation navigation = button.navigation;
                navigation.selectOnDown = button == tab && _rows.Count > 0 ? _rows[0] : null;
                button.navigation = navigation;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
        }

        Selectable CreateRow(Entry entry)
        {
            string label = NameOf(entry);
            var go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(list, false);
            go.AddComponent<LayoutElement>().preferredHeight = rowHeight;
            var image = go.AddComponent<Image>();
            // Pas un Button : cliquer choisit la ligne, seul Submit (ou le bouton Acheter / Vendre) conclut.
            var row = go.AddComponent<Selectable>();
            row.targetGraphic = image;
            AddTrigger(go, EventTriggerType.Submit, _ => Submit());
            AddTrigger(go, EventTriggerType.Cancel, _ => Close());
            AddTrigger(go, EventTriggerType.Move, OnRowMove);

            Color color = entry.available > 0 ? Color.white : dimTextColor;
            CreateRowText("Name", go.transform, label, TextAnchor.MiddleLeft, 0f, 0.65f, color);
            CreateRowText("Value", go.transform, string.Format(rowValueFormat, entry.available, entry.price), TextAnchor.MiddleRight, 0.65f, 1f, color);
            return row;
        }

        void OnRowMove(BaseEventData data)
        {
            if (data is not AxisEventData move) return;
            if (move.moveDir == MoveDirection.Left) ChangeQuantity(-1);
            else if (move.moveDir == MoveDirection.Right) ChangeQuantity(1);
        }

        void CreateRowText(string textName, Transform parent, string value, TextAnchor alignment, float xMin, float xMax, Color color)
        {
            var go = new GameObject(textName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(xMin, 0f);
            rect.anchorMax = new Vector2(xMax, 1f);
            rect.offsetMin = new Vector2(12f, 0f);
            rect.offsetMax = new Vector2(-12f, 0f);
            var text = go.AddComponent<Text>();
            text.font = detailsLabel.font;
            text.fontSize = rowFontSize;
            // Un nom long rétrécit au lieu d'être coupé.
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = rowFontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.text = value;
        }

        /// <summary>Fiche, quantité et total de la ligne courante.</summary>
        void ShowEntry()
        {
            for (int i = 0; i < _rows.Count; i++) Paint(_rows[i], i == _index ? currentColor : rowColor);
            bool any = _index >= 0;
            lessButton.interactable = any && Quantity > 1;
            moreButton.interactable = tradeButton.interactable = any;
            if (!any)
            {
                detailsLabel.text = CurrentTab == ShopTab.Buy ? nothingForSaleText : nothingToSellText;
                quantityLabel.text = string.Empty;
                return;
            }

            Entry entry = _entries[_index];
            bool buying = entry.offer >= 0;
            _text.Clear();
            _text.Append("<b>").Append(NameOf(entry)).Append("</b>\n");
            _text.Append(entry.item != null ? entry.item.Description : boltsDescription).Append("\n\n");
            _text.AppendFormat(unitPriceFormat, entry.price).Append('\n');
            if (buying) _text.AppendFormat(stockFormat, entry.available).Append('\n');
            if (entry.item != null) _text.AppendFormat(ownedFormat, _inventory.Count(entry.item));
            else if (_pouch != null) _text.AppendFormat(pouchFormat, _pouch.Count, _pouch.Max);
            if (IsWorn(entry)) _text.Append('\n').Append(wornText);
            detailsLabel.text = _text.ToString();
            quantityLabel.text = string.Format(quantityFormat, Quantity, Total(entry, Quantity));
            ScrollToCurrent();
        }

        string NameOf(Entry entry) => entry.item != null ? entry.item.DisplayName : boltsName;
        static long Total(Entry entry, int quantity) => (long)entry.price * quantity;
        bool IsWorn(Entry entry) => _equip != null && _equip.IsWorn(entry.item);

        /// <summary>Montre la ligne courante et sa voisine : à la souris, cliquer la dernière visible fait défiler.</summary>
        void ScrollToCurrent()
        {
            float view = listViewport.rect.height;
            float top = TopOf(Mathf.Max(_index - 1, 0));
            float bottom = TopOf(Mathf.Min(_index + 1, _rows.Count - 1)) + rowHeight;
            float offset = list.anchoredPosition.y;
            if (bottom > offset + view) offset = bottom - view;
            if (top < offset) offset = top;
            offset = Mathf.Clamp(offset, 0f, Mathf.Max(0f, list.rect.height - view));
            list.anchoredPosition = new Vector2(list.anchoredPosition.x, offset);
        }

        float TopOf(int index)
        {
            var row = (RectTransform)_rows[index].transform;
            return -row.anchoredPosition.y - row.rect.height * (1f - row.pivot.y);
        }

        void ShowRefusal(ShopResult result)
        {
            string reason = result switch
            {
                ShopResult.OutOfStock => outOfStockText,
                ShopResult.NotEnoughMoney => notEnoughMoneyText,
                ShopResult.NotEnoughRoom => notEnoughRoomText,
                ShopResult.NotOwned => notOwnedText,
                _ => refusedText
            };
            ShowMessage($"<color=#{ColorUtility.ToHtmlStringRGB(refusalColor)}>{reason}</color>");
        }

        void ShowMessage(string message)
        {
            messageLabel.text = message;
            _messageUntil = message.Length > 0 ? Time.unscaledTime + messageDuration : 0f;
        }

        /// <summary>Donne la sélection à la ligne courante, ou à l'onglet ouvert si la liste est vide.</summary>
        void SelectCurrent()
        {
            if (!IsOpen) return;
            Select(_index >= 0 ? _rows[_index] : TabButton(CurrentTab));
        }

        static void Select(Selectable target)
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != target.gameObject)
                EventSystem.current.SetSelectedGameObject(target.gameObject);
        }

        void SetUpMouseButton(Button button, UnityEngine.Events.UnityAction onClick)
        {
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(onClick);
            Paint(button, rowColor);
        }

        void Paint(Selectable target, Color normal)
        {
            target.targetGraphic.color = Color.white;
            ColorBlock colors = target.colors;
            colors.normalColor = normal;
            colors.highlightedColor = highlightColor;
            colors.selectedColor = colors.pressedColor = selectedColor;
            colors.disabledColor = new Color(normal.r, normal.g, normal.b, normal.a * 0.4f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            target.colors = colors;
        }

        static void AddTrigger(GameObject target, EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> callback)
        {
            if (!target.TryGetComponent(out EventTrigger trigger)) trigger = target.AddComponent<EventTrigger>();
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(callback);
            trigger.triggers.Add(entry);
        }
    }
}
