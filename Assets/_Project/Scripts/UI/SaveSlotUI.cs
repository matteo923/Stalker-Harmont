using System;
using System.Globalization;
using Harmont.Core;
using Harmont.Places;
using Harmont.Save;
using Harmont.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Choix de l'emplacement de sauvegarde, ouvert par <see cref="SaveSlotsRequested"/> (état Saving, jeu figé).
    /// Une ligne par emplacement du <see cref="SaveManager"/> : date, lieu et durée de jeu, boutons Sauvegarder et Charger.
    /// Écraser une sauvegarde, même illisible, et charger (la partie en cours est perdue) demandent une confirmation,
    /// « Annuler » choisi d'office. Charger remplace la scène et cette fenêtre avec elle.
    /// Manette et clavier : la croix passe d'un bouton à l'autre, Submit valide, Cancel annule la confirmation ou ferme.
    /// Échap ferme (GameStateController).
    /// </summary>
    public sealed class SaveSlotUI : MonoBehaviour
    {
        [Serializable]
        struct SlotRow
        {
            public Text label;
            public Button saveButton;
            public Button loadButton;
        }

        /// <summary>Nom affiché pour une scène ; à défaut, le nom de son fichier.</summary>
        [Serializable]
        struct ScenePlace
        {
            public string scene;
            public PlaceNameData place;
        }

        [SerializeField] GameObject content;
        [Tooltip("Une ligne par emplacement, dans l'ordre.")]
        [SerializeField] SlotRow[] rows = Array.Empty<SlotRow>();
        [SerializeField] ScenePlace[] places = Array.Empty<ScenePlace>();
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
        [SerializeField] Color buttonColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        [SerializeField] Color highlightColor = new Color(0.35f, 0.35f, 0.3f, 1f);
        [SerializeField] Color selectedColor = new Color(0.55f, 0.5f, 0.3f, 1f);
        [Tooltip("Texte d'un Charger indisponible.")]
        [SerializeField] Color dimTextColor = new Color(0.4f, 0.4f, 0.4f, 1f);
        [SerializeField] Color refusalColor = new Color(0.9f, 0.3f, 0.25f, 1f);
        [Tooltip("Durée d'affichage d'un message (s, temps réel).")]
        [SerializeField, Min(0f)] float messageDuration = 2.5f;

        [Header("Textes")]
        [Tooltip("{0} = numéro, {1} = détail.")]
        [SerializeField] string slotFormat = "<b>Emplacement {0}</b>\n{1}";
        [Tooltip("{0} = date, {1} = lieu, {2} = durée.")]
        [SerializeField] string detailsFormat = "{0}  —  {1}  —  {2}";
        [SerializeField] string dateFormat = "dd/MM/yyyy HH:mm";
        [Tooltip("{0} = heures, {1} = minutes.")]
        [SerializeField] string durationFormat = "{0} h {1:00} min";
        [SerializeField] string unknownDateText = "Date inconnue";
        [SerializeField] string emptyText = "Vide";
        [SerializeField] string unreadableText = "Sauvegarde illisible";
        [SerializeField] string incompleteText = "Sauvegarde incomplète";
        [SerializeField] string tooOldText = "Sauvegarde d'une version trop ancienne";
        [SerializeField] string tooRecentText = "Sauvegarde d'une version plus récente";
        [SerializeField] string inaccessibleText = "Fichier inaccessible";
        [SerializeField] string confirmOverwriteFormat = "Écraser la sauvegarde de l'emplacement {0} ?";
        [SerializeField] string confirmLoadFormat = "Charger l'emplacement {0} ?\nLa partie en cours sera perdue.";
        [SerializeField] string savedFormat = "Partie sauvegardée (emplacement {0})";
        [SerializeField] string saveFailedText = "Sauvegarde impossible";
        [SerializeField] string loadFailedText = "Chargement impossible";

        SaveManager _manager;
        SaveTerminalInteractable _terminal;
        int _pendingSlot;
        bool _pendingLoad;
        float _messageUntil;
        int _openedFrame = -1;

        public bool IsOpen => content != null && content.activeSelf;
        /// <summary>Vrai tant qu'un écrasement ou un chargement attend une réponse.</summary>
        public bool IsConfirming => confirmPanel != null && confirmPanel.activeSelf;
        public string MessageText => messageLabel.text;
        public string SlotText(int slot) => rows[slot].label.text;
        public Button SaveButton(int slot) => rows[slot].saveButton;
        public Button LoadButton(int slot) => rows[slot].loadButton;

        void Awake()
        {
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();

            for (int i = 0; i < rows.Length; i++)
            {
                int slot = i;
                SetUpButton(rows[i].saveButton, () => RequestSave(slot), Close);
                SetUpButton(rows[i].loadButton, () => RequestLoad(slot), Close);
            }
            SetUpButton(closeButton, Close, Close);
            SetUpButton(confirmYesButton, () => AnswerConfirmation(true), () => AnswerConfirmation(false));
            SetUpButton(confirmNoButton, () => AnswerConfirmation(false), () => AnswerConfirmation(false));
            confirmYesButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirmNoButton };
            confirmNoButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = confirmYesButton };

            confirmPanel.SetActive(false);
            content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<SaveSlotsRequested>(OnRequested);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<SaveSlotsRequested>(OnRequested);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            Hide();
        }

        void OnRequested(SaveSlotsRequested evt)
        {
            if (evt.manager == null || IsOpen) return;
            if (gameState != null && gameState.Current != GameState.Playing) return;

            _manager = evt.manager;
            _terminal = evt.terminal;
            _openedFrame = Time.frameCount;
            content.SetActive(true);
            if (gameState != null) gameState.SetState(GameState.Saving);
            ShowMessage(string.Empty);
            for (int slot = 0; slot < rows.Length; slot++) ShowSlot(slot);
            LinkButtons();
            Select(rows[0].saveButton);
        }

        /// <summary>Referme la fenêtre (retour au jeu).</summary>
        public void Close()
        {
            if (SceneTransitionManager.IsTransitioning) return; // chargement lancé : le jeu reste figé jusqu'au bout
            if (gameState != null && gameState.Current == GameState.Saving) gameState.SetState(GameState.Playing);
            else Hide();
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (evt.current != GameState.Saving) Hide();
        }

        void Hide()
        {
            _manager = null;
            _terminal = null;
            if (!IsOpen) return;

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.transform.IsChildOf(content.transform)) EventSystem.current.SetSelectedGameObject(null);
            confirmPanel.SetActive(false);
            content.SetActive(false);
        }

        void Update()
        {
            if (!IsOpen) return;
            if (_manager == null)
            {
                Close();
                return;
            }
            if (_messageUntil > 0f && Time.unscaledTime >= _messageUntil) ShowMessage(string.Empty);
            if (EventSystem.current == null) return;

            // Un clic à côté ne doit pas perdre la manette, et la sélection ne sort pas de la confirmation.
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (IsConfirming)
            {
                if (selected != confirmYesButton.gameObject && selected != confirmNoButton.gameObject) Select(confirmNoButton);
            }
            else if (selected == null || !selected.transform.IsChildOf(content.transform)) Select(rows[0].saveButton);
        }

        void RequestSave(int slot)
        {
            if (!CanChoose) return;
            if (_manager.HasSave(slot)) Ask(slot, false, confirmOverwriteFormat);
            else Save(slot);
        }

        void RequestLoad(int slot)
        {
            if (CanChoose && _manager.HasSave(slot)) Ask(slot, true, confirmLoadFormat);
        }

        // L'appui qui a ouvert la fenêtre ne doit rien valider.
        bool CanChoose => _manager != null && !IsConfirming && Time.frameCount != _openedFrame && !SceneTransitionManager.IsTransitioning;

        void Ask(int slot, bool load, string format)
        {
            _pendingSlot = slot;
            _pendingLoad = load;
            confirmLabel.text = string.Format(format, slot + 1);
            confirmPanel.SetActive(true);
            Select(confirmNoButton); // un double appui n'écrase rien
        }

        /// <summary>Répond à la confirmation : écrase ou charge l'emplacement en attente, ou abandonne.</summary>
        public void AnswerConfirmation(bool accepted)
        {
            if (!IsConfirming) return;
            confirmPanel.SetActive(false);
            Select(_pendingLoad ? rows[_pendingSlot].loadButton : rows[_pendingSlot].saveButton);
            if (!accepted || _manager == null) return;
            if (!_pendingLoad) Save(_pendingSlot);
            else if (!_manager.Load(_pendingSlot)) ShowRefusal(loadFailedText);
        }

        void Save(int slot)
        {
            bool saved = _manager.Save(slot);
            if (_terminal != null) _terminal.PlayResult(saved);
            if (!saved)
            {
                ShowRefusal(saveFailedText);
                return;
            }
            ShowMessage(string.Format(savedFormat, slot + 1));
            ShowSlot(slot);
            LinkButtons();
        }

        void ShowSlot(int slot)
        {
            bool readable = _manager.TryRead(slot, out SaveData data, out SaveProblem problem);
            string details = readable ? Describe(data) : Describe(problem);
            rows[slot].label.text = string.Format(slotFormat, slot + 1, details);
            rows[slot].loadButton.interactable = readable;
            rows[slot].loadButton.GetComponentInChildren<Text>().color = readable ? Color.white : dimTextColor;
        }

        string Describe(SaveData data)
        {
            string date = DateTime.TryParse(data.savedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime savedAt)
                ? savedAt.ToLocalTime().ToString(dateFormat, CultureInfo.InvariantCulture)
                : unknownDateText; // sauvegarde antérieure à ce champ
            TimeSpan played = TimeSpan.FromSeconds(data.playTime);
            return string.Format(detailsFormat, date, PlaceOfSave(data),
                string.Format(durationFormat, (int)played.TotalHours, played.Minutes));
        }

        string Describe(SaveProblem problem) => problem switch
        {
            SaveProblem.Missing => emptyText,
            SaveProblem.Incomplete => incompleteText,
            SaveProblem.TooOld => tooOldText,
            SaveProblem.TooRecent => tooRecentText,
            SaveProblem.Inaccessible => inaccessibleText,
            _ => unreadableText,
        };

        /// <summary>Dans le monde ouvert, le lieu de la cellule s'il a un nom ; sinon celui de la scène de base.</summary>
        string PlaceOfSave(SaveData data)
        {
            if (data.openWorld && WorldGrid.Contains(data.cell))
            {
                string file = $"/{WorldGrid.SceneNameOf(data.cell)}.unity";
                foreach (ScenePlace entry in places)
                    if (entry.place != null && entry.scene.EndsWith(file, StringComparison.Ordinal)) return entry.place.DisplayName;
            }
            return PlaceOf(data.scene);
        }

        string PlaceOf(string scene)
        {
            foreach (ScenePlace entry in places)
                if (entry.scene == scene && entry.place != null) return entry.place.DisplayName;
            // Sans System.IO.Path, qui refuse certains caractères : un fichier abîmé peut contenir n'importe quoi.
            string file = scene.Substring(scene.LastIndexOf('/') + 1);
            return file.EndsWith(".unity", StringComparison.Ordinal) ? file.Substring(0, file.Length - ".unity".Length) : file;
        }

        /// <summary>Navigation en grille ; un Charger indisponible est sauté au profit du Sauvegarder de sa ligne.</summary>
        void LinkButtons()
        {
            Button Target(int slot, bool load) => slot < 0 ? null
                : slot >= rows.Length ? closeButton
                : load && rows[slot].loadButton.interactable ? rows[slot].loadButton : rows[slot].saveButton;

            for (int i = 0; i < rows.Length; i++)
            {
                Button load = rows[i].loadButton;
                rows[i].saveButton.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit, selectOnUp = Target(i - 1, false), selectOnDown = Target(i + 1, false),
                    selectOnRight = load.interactable ? load : null
                };
                load.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit, selectOnUp = Target(i - 1, true), selectOnDown = Target(i + 1, true),
                    selectOnLeft = rows[i].saveButton
                };
            }
            closeButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = Target(rows.Length - 1, true) };
        }

        void ShowRefusal(string reason) =>
            ShowMessage($"<color=#{ColorUtility.ToHtmlStringRGB(refusalColor)}>{reason}</color>");

        void ShowMessage(string message)
        {
            messageLabel.text = message;
            _messageUntil = message.Length > 0 ? Time.unscaledTime + messageDuration : 0f;
        }

        static void Select(Selectable target)
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != target.gameObject)
                EventSystem.current.SetSelectedGameObject(target.gameObject);
        }

        void SetUpButton(Button button, Action onClick, Action onCancel)
        {
            button.onClick.AddListener(() => onClick());
            if (!button.TryGetComponent(out EventTrigger trigger)) trigger = button.gameObject.AddComponent<EventTrigger>();
            var cancel = new EventTrigger.Entry { eventID = EventTriggerType.Cancel };
            cancel.callback.AddListener(_ => onCancel());
            trigger.triggers.Add(cancel);

            button.targetGraphic.color = Color.white;
            ColorBlock colors = button.colors;
            colors.normalColor = buttonColor;
            colors.highlightedColor = highlightColor;
            colors.selectedColor = colors.pressedColor = selectedColor;
            colors.disabledColor = new Color(buttonColor.r, buttonColor.g, buttonColor.b, buttonColor.a * 0.4f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            button.colors = colors;
        }
    }
}
