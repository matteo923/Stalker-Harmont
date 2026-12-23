using System;
using System.Collections.Generic;
using System.Text;
using Harmont.Core;
using Harmont.Player;
using Harmont.Quests;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// PDA usé du joueur : l'action Journal l'ouvre (état Journal, jeu non figé) et le referme, Échap aussi (GameStateController).
    /// Onglet Quêtes : quêtes en cours puis terminées (ou échouées), les plus récentes d'abord, et fiche de la quête
    /// survolée ou sélectionnée : résumé, étapes franchies, étape en cours.
    /// Relit <see cref="QuestManager"/> à l'ouverture et à chaque changement de quête tant qu'il est ouvert.
    /// </summary>
    public sealed class PDAUI : MonoBehaviour
    {
        [SerializeField] GameObject content;
        [Tooltip("Zone visible de la liste ; elle masque ce qui dépasse.")]
        [SerializeField] RectTransform listViewport;
        [Tooltip("Conteneur des lignes (VerticalLayoutGroup), créées à l'exécution.")]
        [SerializeField] RectTransform list;
        [SerializeField] Text detailsLabel;
        [Tooltip("Rayures et saletés de la coque, dessinées à l'exécution.")]
        [SerializeField] RawImage casingWear;
        [Tooltip("Lignes de balayage et rayures de l'écran, dessinées à l'exécution.")]
        [SerializeField] RawImage screenWear;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerInputReader input;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        [Header("Textes")]
        [SerializeField] string activeHeader = "EN COURS ({0})";
        [SerializeField] string finishedHeader = "TERMINÉES ({0})";
        [SerializeField] string noneText = "Aucune";
        [SerializeField] string noQuestText = "Aucune quête enregistrée.";
        [SerializeField] string actText = "Acte {0}";
        [SerializeField] string activeText = "En cours";
        [SerializeField] string completedText = "Terminée";
        [SerializeField] string failedText = "Échouée";
        [SerializeField] string currentStepHeader = "ÉTAPE EN COURS";
        [SerializeField] string awaitingEndingText = "Prendre une décision.";

        [Header("Apparence")]
        [SerializeField, Min(1f)] float rowHeight = 44f;
        [SerializeField, Min(1)] int rowFontSize = 24;
        [SerializeField] Color textColor = new Color(0.62f, 0.85f, 0.5f, 1f);
        [SerializeField] Color dimColor = new Color(0.36f, 0.5f, 0.3f, 1f);
        [SerializeField] Color currentStepColor = new Color(0.95f, 0.75f, 0.3f, 1f);
        [SerializeField] Color failedColor = new Color(0.85f, 0.35f, 0.25f, 1f);
        [SerializeField] Color rowSelectedColor = new Color(0.2f, 0.32f, 0.16f, 1f);

        [Header("Usure")]
        [SerializeField] Color wearDarkColor = new Color(0f, 0f, 0f, 0.35f);
        [SerializeField] Color wearLightColor = new Color(0.8f, 0.8f, 0.7f, 0.22f);
        [SerializeField] Color scanlineColor = new Color(0f, 0f, 0f, 0.22f);
        [SerializeField] int wearSeed = 14;

        const int WearWidth = 320;
        const int WearHeight = 200;

        readonly List<QuestData> _started = new List<QuestData>();
        readonly List<QuestData> _quests = new List<QuestData>(); // une par ligne, dans l'ordre affiché
        readonly List<Button> _rows = new List<Button>();
        readonly List<Texture2D> _textures = new List<Texture2D>();
        readonly StringBuilder _text = new StringBuilder();

        public bool IsOpen => content != null && content.activeSelf;
        /// <summary>Quêtes affichées, en cours puis terminées.</summary>
        public IReadOnlyList<QuestData> DisplayedQuests => _quests;
        /// <summary>Lignes de la liste, dans l'ordre de <see cref="DisplayedQuests"/>.</summary>
        public IReadOnlyList<Button> Rows => _rows;
        /// <summary>Quête dont la fiche est affichée ; null s'il n'y en a aucune.</summary>
        public QuestData SelectedQuest { get; private set; }
        public string DetailsText => detailsLabel != null ? detailsLabel.text : string.Empty;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            Wear(casingWear, 60, 900, false);
            Wear(screenWear, 14, 120, true);
            if (content != null) content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<QuestStarted>(OnQuestStarted);
            EventBus.Subscribe<QuestAdvanced>(OnQuestAdvanced);
            EventBus.Subscribe<QuestCompleted>(OnQuestCompleted);
            EventBus.Subscribe<QuestFailed>(OnQuestFailed);
            if (input != null) input.JournalPressed += OnJournalPressed;
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<QuestStarted>(OnQuestStarted);
            EventBus.Unsubscribe<QuestAdvanced>(OnQuestAdvanced);
            EventBus.Unsubscribe<QuestCompleted>(OnQuestCompleted);
            EventBus.Unsubscribe<QuestFailed>(OnQuestFailed);
            if (input != null) input.JournalPressed -= OnJournalPressed;
        }

        void OnDestroy()
        {
            foreach (Texture2D texture in _textures) Destroy(texture);
        }

        void OnJournalPressed()
        {
            if (gameState == null) return;
            if (gameState.Current == GameState.Playing) gameState.SetState(GameState.Journal);
            else if (gameState.Current == GameState.Journal) gameState.SetState(GameState.Playing);
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (content == null) return;
            bool open = evt.current == GameState.Journal;
            if (open == IsOpen) return;
            content.SetActive(open);
            if (!open) return;
            SelectedQuest = null; // l'ouverture montre la quête en cours la plus récente
            Refresh();
        }

        void OnQuestStarted(QuestStarted _) => RefreshIfOpen();
        void OnQuestAdvanced(QuestAdvanced _) => RefreshIfOpen();
        void OnQuestCompleted(QuestCompleted _) => RefreshIfOpen();
        void OnQuestFailed(QuestFailed _) => RefreshIfOpen();

        void RefreshIfOpen()
        {
            if (IsOpen) Refresh();
        }

        void Update()
        {
            if (!IsOpen || _rows.Count == 0 || EventSystem.current == null) return;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            int index = _rows.FindIndex(row => row.gameObject == selected);
            if (index < 0) SelectRow(_quests.IndexOf(SelectedQuest)); // un clic dans le vide ne doit pas perdre la manette
            else if (_quests[index] != SelectedQuest) Show(index);
        }

        void Refresh()
        {
            foreach (Transform child in list)
            {
                child.gameObject.SetActive(false); // Destroy n'agit qu'en fin de frame
                Destroy(child.gameObject);
            }
            _rows.Clear();
            _quests.Clear();

            QuestManager.GetStartedQuests(_started);
            _started.RemoveAll(quest => quest == null);
            _started.Reverse();
            AddSection(activeHeader, _started.FindAll(quest => QuestManager.GetStatus(quest) == QuestStatus.Active));
            AddSection(finishedHeader, _started.FindAll(quest => QuestManager.GetStatus(quest) != QuestStatus.Active));
            LinkRows();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);

            if (_quests.Count == 0)
            {
                SelectedQuest = null;
                detailsLabel.text = noQuestText;
                return;
            }
            int index = Mathf.Max(0, _quests.IndexOf(SelectedQuest));
            Show(index);
            SelectRow(index);
        }

        void AddSection(string header, List<QuestData> quests)
        {
            CreateLabel(CreateLine("Header"), string.Format(header, quests.Count), dimColor, FontStyle.Bold);
            if (quests.Count == 0) CreateLabel(CreateLine("None"), noneText, dimColor, FontStyle.Italic);
            foreach (QuestData quest in quests)
            {
                _quests.Add(quest);
                _rows.Add(CreateRow(quest));
            }
        }

        void Show(int index)
        {
            SelectedQuest = _quests[index];
            detailsLabel.text = Describe(SelectedQuest);
            ScrollTo((RectTransform)_rows[index].transform);
        }

        void SelectRow(int index)
        {
            if (index >= 0 && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_rows[index].gameObject);
        }

        /// <summary>Fiche : titre, acte et état, résumé, étapes franchies puis étape en cours.</summary>
        string Describe(QuestData quest)
        {
            QuestStatus status = QuestManager.GetStatus(quest);
            string statusText = status switch
            {
                QuestStatus.Completed => completedText,
                QuestStatus.Failed => Colored(failedText, failedColor),
                _ => activeText,
            };
            _text.Clear();
            _text.Append("<b>").Append(quest.title).Append("</b>\n");
            _text.Append(Colored(string.Format(actText, quest.act) + "  ·  ", dimColor)).Append(statusText).Append("\n\n");
            if (!string.IsNullOrWhiteSpace(quest.summary)) _text.Append(quest.summary).Append("\n\n");

            QuestStep current = QuestManager.GetCurrentStep(quest);
            // Une quête échouée ne dit plus où elle s'est arrêtée : ses étapes ne sont pas listées.
            int done = status == QuestStatus.Failed ? 0 : current != null ? Array.IndexOf(quest.steps, current) : quest.steps.Length;
            for (int i = 0; i < done; i++)
                _text.Append(Colored("[x] " + quest.steps[i].objective, dimColor)).Append('\n');

            string objective = current != null ? current.objective : QuestManager.IsAwaitingEnding(quest) ? awaitingEndingText : null;
            if (objective != null)
            {
                if (done > 0) _text.Append('\n');
                _text.Append(Colored("<b>" + currentStepHeader + "</b>\n> " + objective, currentStepColor));
            }
            return _text.ToString().TrimEnd();
        }

        static string Colored(string value, Color color) => $"<color=#{ColorUtility.ToHtmlStringRGBA(color)}>{value}</color>";

        /// <summary>Haut et bas passent d'une ligne à l'autre, sans sortir de la liste.</summary>
        void LinkRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? _rows[i - 1] : null,
                    selectOnDown = i < _rows.Count - 1 ? _rows[i + 1] : null,
                };
            }
        }

        /// <summary>Fait défiler la liste juste assez pour montrer la ligne ; la première ramène tout en haut.</summary>
        void ScrollTo(RectTransform row)
        {
            float view = listViewport.rect.height;
            float bottom = -row.anchoredPosition.y + row.rect.height * row.pivot.y;
            float top = bottom - row.rect.height;
            float offset = list.anchoredPosition.y;
            if (_rows[0].transform == row) offset = 0f;
            else if (top < offset) offset = top;
            else if (bottom > offset + view) offset = bottom - view;
            offset = Mathf.Clamp(offset, 0f, Mathf.Max(0f, list.rect.height - view));
            list.anchoredPosition = new Vector2(list.anchoredPosition.x, offset);
        }

        Button CreateRow(QuestData quest)
        {
            GameObject go = CreateLine(quest.id);
            var image = go.AddComponent<Image>();
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.clear;
            colors.highlightedColor = colors.selectedColor = colors.pressedColor = rowSelectedColor;
            colors.fadeDuration = 0f;
            button.colors = colors;
            // Survol à la souris = sélection, comme la manette.
            var trigger = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go); });
            trigger.triggers.Add(enter);

            QuestStatus status = QuestManager.GetStatus(quest);
            Color color = status == QuestStatus.Active ? textColor : status == QuestStatus.Failed ? failedColor : dimColor;
            CreateLabel(go, quest.title, color, FontStyle.Normal);
            return button;
        }

        GameObject CreateLine(string lineName)
        {
            var go = new GameObject(lineName, typeof(RectTransform));
            go.transform.SetParent(list, false);
            go.AddComponent<LayoutElement>().preferredHeight = rowHeight;
            return go;
        }

        void CreateLabel(GameObject line, string value, Color color, FontStyle style)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(line.transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(10f, 0f);
            rect.offsetMax = new Vector2(-10f, 0f);
            var text = go.AddComponent<Text>();
            text.font = detailsLabel.font;
            text.fontSize = rowFontSize;
            // Un titre long rétrécit au lieu d'être coupé.
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = rowFontSize;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = color;
            text.raycastTarget = false;
            text.text = value;
        }

        /// <summary>Dessine l'usure en gros pixels : taches, rayures et, sur l'écran, lignes de balayage. Toujours la même.</summary>
        void Wear(RawImage target, int scratches, int specks, bool scanlines)
        {
            if (target == null) return;
            var random = new System.Random(wearSeed);
            var pixels = new Color[WearWidth * WearHeight];
            if (scanlines)
                for (int i = 0; i < pixels.Length; i++)
                    if (i / WearWidth % 2 == 0) pixels[i] = scanlineColor;

            for (int i = 0; i < specks; i++)
                pixels[random.Next(pixels.Length)] = random.Next(3) == 0 ? wearLightColor : wearDarkColor;

            for (int i = 0; i < scratches; i++)
            {
                float x = random.Next(WearWidth), y = random.Next(WearHeight);
                double angle = random.NextDouble() * Math.PI;
                float dx = (float)Math.Cos(angle), dy = (float)Math.Sin(angle);
                Color color = random.Next(2) == 0 ? wearLightColor : wearDarkColor;
                for (int length = random.Next(4, 28); length > 0; length--, x += dx, y += dy)
                    if (x >= 0f && x < WearWidth && y >= 0f && y < WearHeight) pixels[(int)y * WearWidth + (int)x] = color;
            }

            var texture = new Texture2D(WearWidth, WearHeight, TextureFormat.RGBA32, false)
            {
                name = "PDAWear",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _textures.Add(texture);
            target.texture = texture;
            target.color = Color.white;
        }
    }
}
