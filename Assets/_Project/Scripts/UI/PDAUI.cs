using System;
using System.Collections.Generic;
using System.Text;
using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using Harmont.Quests;
using Harmont.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    public enum PDATab { Quests, Notes, Map, Recap }

    /// <summary>
    /// PDA usé du joueur : l'action Journal l'ouvre (état Journal, jeu non figé) et le referme, Échap aussi (GameStateController).
    /// Onglet Quêtes : quêtes en cours puis terminées (ou échouées), les plus récentes d'abord, et fiche de la quête
    /// survolée ou sélectionnée : résumé, étapes franchies, étape en cours.
    /// Onglet Notes : notes lues (<see cref="NoteArchive"/>), les plus récentes d'abord, et texte de la note sélectionnée.
    /// Valider ou cliquer une note à enregistrement (<see cref="AudioLog"/>) le lit ou l'arrête ; la lecture continue PDA fermé.
    /// Onglet Carte : cellules du monde déjà visitées, position du joueur et repères, dessinés par <see cref="PDAMapUI"/> ;
    /// valider ou cliquer une ligne affiche ou masque une couche, la dernière pose ou enlève le repère du joueur.
    /// Onglet Bilan : bilan des actes finis (<see cref="ActRecap"/>), découvertes et choix ; masqué tant qu'aucun acte n'est fini.
    /// Gauche et droite, ou un clic, changent d'onglet : sélectionner le bouton d'un onglet l'ouvre.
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
        [SerializeField] Button questTab;
        [SerializeField] Button noteTab;
        [SerializeField] Button mapTab;
        [SerializeField] Button recapTab;
        [SerializeField] PDAMapUI map;
        [Tooltip("Bilans d'acte, dans l'ordre des actes.")]
        [SerializeField] ActRecap[] recaps = Array.Empty<ActRecap>();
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
        [SerializeField] string notesHeader = "NOTES LUES ({0})";
        [SerializeField] string noNoteText = "Aucune note archivée.";
        [SerializeField] string visitedHeader = "ZONES VISITÉES ({0})";
        [SerializeField] string noPositionText = "Position inconnue";
        [SerializeField] string layersHeader = "COUCHES";
        [Tooltip("{0} = nom de la couche.")]
        [SerializeField] string shownLayerText = "[x] {0}";
        [SerializeField] string hiddenLayerText = "[  ] {0}";
        [SerializeField] string placeMarkerText = "Poser mon repère ici";
        [SerializeField] string removeMarkerText = "Enlever mon repère";
        [Tooltip("Sans position connue, seul un clic peut placer le repère.")]
        [SerializeField] string clickMarkerText = "Cliquer la carte : mon repère";
        [SerializeField] string recapsHeader = "ACTES TERMINÉS ({0})";
        [SerializeField] string noRecapText = "Aucun acte terminé.";
        [SerializeField] string discoveriesHeader = "DÉCOUVERTES";
        [SerializeField] string choicesHeader = "CHOIX";
        [Tooltip("Ligne d'une note à enregistrement ; {0} = titre.")]
        [SerializeField] string recordingRowText = "{0}  [audio]";
        [SerializeField] string playText = "Valider : écouter l'enregistrement";
        [SerializeField] string playingHeader = "LECTURE EN COURS";
        [SerializeField] string stopText = "Valider : arrêter";
        [Tooltip("Sous-titre ; {0} = nom, {1} = réplique.")]
        [SerializeField] string subtitleFormat = "{0} : {1}";

        [Header("Apparence")]
        [SerializeField, Min(1f)] float rowHeight = 44f;
        [SerializeField, Min(1)] int rowFontSize = 24;
        [SerializeField] Color textColor = new Color(0.62f, 0.85f, 0.5f, 1f);
        [SerializeField] Color dimColor = new Color(0.36f, 0.5f, 0.3f, 1f);
        [SerializeField] Color currentStepColor = new Color(0.95f, 0.75f, 0.3f, 1f);
        [SerializeField] Color failedColor = new Color(0.85f, 0.35f, 0.25f, 1f);
        [SerializeField] Color rowSelectedColor = new Color(0.2f, 0.32f, 0.16f, 1f);
        [SerializeField] Color tabOpenColor = new Color(0.2f, 0.32f, 0.16f, 1f);
        [SerializeField] Color tabClosedColor = new Color(0.08f, 0.14f, 0.07f, 1f);

        [Header("Usure")]
        [SerializeField] Color wearDarkColor = new Color(0f, 0f, 0f, 0.35f);
        [SerializeField] Color wearLightColor = new Color(0.8f, 0.8f, 0.7f, 0.22f);
        [SerializeField] Color scanlineColor = new Color(0f, 0f, 0f, 0.22f);
        [SerializeField] int wearSeed = 14;

        const int WearWidth = 320;
        const int WearHeight = 200;

        readonly List<QuestData> _started = new List<QuestData>();
        readonly List<QuestData> _quests = new List<QuestData>(); // une par ligne, dans l'ordre affiché
        readonly List<NoteData> _notes = new List<NoteData>(); // une par ligne, dans l'ordre affiché
        readonly List<ActRecap> _recaps = new List<ActRecap>(); // un par ligne, dans l'ordre affiché
        int _mapRow; // ligne sélectionnée de l'onglet Carte
        readonly List<Button> _rows = new List<Button>();
        readonly List<Texture2D> _textures = new List<Texture2D>();
        readonly StringBuilder _text = new StringBuilder();

        public bool IsOpen => content != null && content.activeSelf;
        public PDATab CurrentTab { get; private set; }
        /// <summary>Quêtes affichées, en cours puis terminées ; vide hors de l'onglet Quêtes.</summary>
        public IReadOnlyList<QuestData> DisplayedQuests => _quests;
        /// <summary>Notes affichées, la dernière lue d'abord ; vide hors de l'onglet Notes.</summary>
        public IReadOnlyList<NoteData> DisplayedNotes => _notes;
        /// <summary>Bilans affichés, le dernier acte d'abord ; vide hors de l'onglet Bilan.</summary>
        public IReadOnlyList<ActRecap> DisplayedRecaps => _recaps;
        /// <summary>Lignes de la liste, dans l'ordre des quêtes, des notes ou des bilans affichés.</summary>
        public IReadOnlyList<Button> Rows => _rows;
        /// <summary>Quête dont la fiche est affichée ; null s'il n'y en a aucune.</summary>
        public QuestData SelectedQuest { get; private set; }
        /// <summary>Note dont le texte est affiché ; null s'il n'y en a aucune.</summary>
        public NoteData SelectedNote { get; private set; }
        /// <summary>Bilan dont le texte est affiché ; null s'il n'y en a aucun.</summary>
        public ActRecap SelectedRecap { get; private set; }
        /// <summary>Lecteur des enregistrements joints aux notes.</summary>
        public AudioLogPlayer Recorder { get; private set; }
        public string DetailsText => detailsLabel != null ? detailsLabel.text : string.Empty;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            Recorder = gameObject.AddComponent<AudioLogPlayer>();
            Recorder.Changed += OnRecorderChanged;
            map.PlayerMarkerChanged += OnPlayerMarkerChanged;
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
            if (map != null) map.PlayerMarkerChanged -= OnPlayerMarkerChanged;
        }

        void OnJournalPressed()
        {
            if (gameState == null) return;
            if (gameState.Current == GameState.Playing) gameState.SetState(GameState.Journal);
            else if (gameState.Current == GameState.Journal) gameState.SetState(GameState.Playing);
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (evt.current == GameState.Dead) Recorder.Stop();
            if (content == null) return;
            bool open = evt.current == GameState.Journal;
            if (open == IsOpen) return;
            content.SetActive(open);
            if (!open) return;
            // L'ouverture montre la quête en cours la plus récente.
            SelectedQuest = null;
            SelectedNote = null;
            SelectedRecap = null;
            _mapRow = 0;
            ShowTab(PDATab.Quests);
        }

        void OnQuestStarted(QuestStarted _) => RefreshIfOpen();
        void OnQuestAdvanced(QuestAdvanced _) => RefreshIfOpen();
        void OnQuestCompleted(QuestCompleted _)
        {
            foreach (ActRecap recap in recaps)
                if (recap != null) recap.Freeze();
            RefreshIfOpen();
        }

        void OnQuestFailed(QuestFailed _) => RefreshIfOpen();

        void OnRecorderChanged()
        {
            if (IsOpen && CurrentTab == PDATab.Notes && SelectedNote != null) detailsLabel.text = Describe(SelectedNote);
        }

        void ToggleRecording(NoteData note)
        {
            if (note.Recording == null) return;
            if (Recorder.Current == note.Recording) Recorder.Stop();
            else Recorder.Play(note.Recording);
        }

        void RefreshIfOpen()
        {
            if (IsOpen) Refresh();
        }

        void Update()
        {
            if (!IsOpen || EventSystem.current == null) return;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            for (PDATab tab = PDATab.Quests; tab <= PDATab.Recap; tab++)
            {
                if (tab == CurrentTab || selected != TabButton(tab).gameObject) continue;
                ShowTab(tab);
                return;
            }
            int index = _rows.FindIndex(row => row.gameObject == selected);
            if (index < 0) SelectRow(SelectedIndex); // un clic dans le vide ne doit pas perdre la manette
            else if (index != SelectedIndex) Show(index);
        }

        int SelectedIndex => CurrentTab switch
        {
            PDATab.Quests => _quests.IndexOf(SelectedQuest),
            PDATab.Notes => _notes.IndexOf(SelectedNote),
            PDATab.Map => _mapRow,
            _ => _recaps.IndexOf(SelectedRecap),
        };

        Button TabButton(PDATab tab) => tab switch
        {
            PDATab.Quests => questTab,
            PDATab.Notes => noteTab,
            PDATab.Map => mapTab,
            _ => recapTab,
        };

        void ShowTab(PDATab tab)
        {
            CurrentTab = tab;
            PaintTab(questTab, tab == PDATab.Quests);
            PaintTab(noteTab, tab == PDATab.Notes);
            PaintTab(mapTab, tab == PDATab.Map);
            PaintTab(recapTab, tab == PDATab.Recap);
            Refresh();
        }

        void PaintTab(Button button, bool open)
        {
            button.image.color = open ? tabOpenColor : tabClosedColor;
            button.GetComponentInChildren<Text>().color = open ? textColor : dimColor;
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
            _notes.Clear();
            _recaps.Clear();
            recapTab.gameObject.SetActive(Array.Exists(recaps, IsAvailable));

            map.Show(CurrentTab == PDATab.Map);
            if (CurrentTab == PDATab.Quests) FillQuests();
            else if (CurrentTab == PDATab.Notes) FillNotes();
            else if (CurrentTab == PDATab.Map) FillMap();
            else FillRecaps();
            LinkRows();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);

            if (_rows.Count == 0)
            {
                SelectedQuest = null;
                SelectedNote = null;
                SelectedRecap = null;
                detailsLabel.text = CurrentTab switch
                {
                    PDATab.Quests => noQuestText,
                    PDATab.Notes => noNoteText,
                    _ => noRecapText,
                };
                SelectRow(-1);
                return;
            }
            int index = Mathf.Max(0, SelectedIndex);
            Show(index);
            SelectRow(index);
        }

        void FillQuests()
        {
            QuestManager.GetStartedQuests(_started);
            _started.RemoveAll(quest => quest == null);
            _started.Reverse();
            AddSection(activeHeader, _started.FindAll(quest => QuestManager.GetStatus(quest) == QuestStatus.Active));
            AddSection(finishedHeader, _started.FindAll(quest => QuestManager.GetStatus(quest) != QuestStatus.Active));
        }

        void FillNotes()
        {
            IReadOnlyList<NoteData> read = NoteArchive.Notes;
            for (int i = read.Count - 1; i >= 0; i--)
                if (read[i] != null) _notes.Add(read[i]);
            CreateHeader(notesHeader, _notes.Count);
            foreach (NoteData note in _notes)
            {
                string label = note.Recording != null ? string.Format(recordingRowText, note.Title) : note.Title;
                Button row = CreateRow(note.name, label, textColor);
                row.onClick.AddListener(() => ToggleRecording(note));
                _rows.Add(row);
            }
        }

        /// <summary>Une ligne par couche, puis celle du repère du joueur.</summary>
        void FillMap()
        {
            CreateHeader(visitedHeader, VisitedCells.Count);
            if (!map.HasPosition) CreateLabel(CreateLine("NoPosition"), noPositionText, dimColor, FontStyle.Italic);
            CreateLabel(CreateLine("Header"), layersHeader, dimColor, FontStyle.Bold);
            foreach (MapLayer layer in map.Layers)
            {
                Button row = CreateRow(layer.name, string.Empty, layer.Color);
                PaintLayer(row, layer);
                row.onClick.AddListener(() =>
                {
                    layer.IsShown = !layer.IsShown;
                    PaintLayer(row, layer);
                });
                _rows.Add(row);
            }
            Button markerRow = CreateRow("PlayerMarker", string.Empty, textColor);
            markerRow.onClick.AddListener(() => map.TogglePlayerMarker());
            _rows.Add(markerRow);
            PaintMarkerRow();
        }

        void PaintLayer(Button row, MapLayer layer)
        {
            var label = row.GetComponentInChildren<Text>();
            label.text = string.Format(layer.IsShown ? shownLayerText : hiddenLayerText, layer.Label);
            label.color = layer.IsShown ? layer.Color : dimColor;
        }

        void PaintMarkerRow() => _rows[^1].GetComponentInChildren<Text>().text =
            MapMarker.PlayerPosition.HasValue ? removeMarkerText : map.HasPosition ? placeMarkerText : clickMarkerText;

        void OnPlayerMarkerChanged()
        {
            if (IsOpen && CurrentTab == PDATab.Map) PaintMarkerRow();
        }

        void FillRecaps()
        {
            for (int i = recaps.Length - 1; i >= 0; i--)
                if (IsAvailable(recaps[i])) _recaps.Add(recaps[i]);
            CreateHeader(recapsHeader, _recaps.Count);
            foreach (ActRecap recap in _recaps) _rows.Add(CreateRow(recap.id, recap.title, textColor));
        }

        static bool IsAvailable(ActRecap recap) => recap != null && recap.IsAvailable;

        void AddSection(string header, List<QuestData> quests)
        {
            CreateHeader(header, quests.Count);
            foreach (QuestData quest in quests)
            {
                _quests.Add(quest);
                QuestStatus status = QuestManager.GetStatus(quest);
                Color color = status == QuestStatus.Active ? textColor : status == QuestStatus.Failed ? failedColor : dimColor;
                _rows.Add(CreateRow(quest.id, quest.title, color));
            }
        }

        void CreateHeader(string header, int count)
        {
            CreateLabel(CreateLine("Header"), string.Format(header, count), dimColor, FontStyle.Bold);
            if (count == 0) CreateLabel(CreateLine("None"), noneText, dimColor, FontStyle.Italic);
        }

        void Show(int index)
        {
            if (CurrentTab == PDATab.Quests)
            {
                SelectedQuest = _quests[index];
                detailsLabel.text = Describe(SelectedQuest);
            }
            else if (CurrentTab == PDATab.Notes)
            {
                SelectedNote = _notes[index];
                detailsLabel.text = Describe(SelectedNote);
            }
            else if (CurrentTab == PDATab.Map)
            {
                _mapRow = index;
                detailsLabel.text = string.Empty; // la carte prend la place de la fiche
            }
            else
            {
                SelectedRecap = _recaps[index];
                detailsLabel.text = Describe(SelectedRecap);
            }
            ScrollTo((RectTransform)_rows[index].transform);
        }

        /// <summary>Sélectionne la ligne, ou l'onglet ouvert si la liste est vide : la manette peut toujours changer d'onglet.</summary>
        void SelectRow(int index)
        {
            if (EventSystem.current == null) return;
            GameObject target = index >= 0 ? _rows[index].gameObject : TabButton(CurrentTab).gameObject;
            if (EventSystem.current.currentSelectedGameObject != target) EventSystem.current.SetSelectedGameObject(target);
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

        /// <summary>Note : titre, texte, puis commande de l'enregistrement joint ou sous-titre en cours.</summary>
        string Describe(NoteData note)
        {
            _text.Clear();
            _text.Append("<b>").Append(note.Title).Append("</b>\n\n").Append(note.Text);
            AudioLog log = note.Recording;
            if (log == null) return _text.ToString();

            _text.Append("\n\n");
            if (Recorder.Current != log) return _text.Append(Colored(playText, dimColor)).ToString();
            string line = Recorder.CurrentLine ?? "...";
            if (Recorder.CurrentLine != null && !string.IsNullOrEmpty(log.speakerName)) line = string.Format(subtitleFormat, log.speakerName, line);
            _text.Append(Colored("<b>" + playingHeader + "</b>\n> " + line, currentStepColor));
            return _text.Append("\n\n").Append(Colored(stopText, dimColor)).ToString();
        }

        /// <summary>Bilan : titre, découvertes puis choix, une partie vide n'étant pas annoncée.</summary>
        string Describe(ActRecap recap)
        {
            _text.Clear();
            _text.Append("<b>").Append(recap.title).Append("</b>\n");
            AppendPart(discoveriesHeader, recap.discoveries);
            AppendPart(choicesHeader, recap.choices);
            return _text.ToString().TrimEnd();

            void AppendPart(string header, ActRecapEntry[] entries)
            {
                int start = _text.Length;
                _text.Append('\n').Append(Colored("<b>" + header + "</b>", dimColor)).Append('\n');
                int empty = _text.Length;
                recap.AppendTo(_text, entries);
                if (_text.Length == empty) _text.Length = start;
            }
        }

        static string Colored(string value, Color color) => $"<color=#{ColorUtility.ToHtmlStringRGBA(color)}>{value}</color>";

        /// <summary>Haut et bas passent d'une ligne à l'autre, sans sortir de la liste ; gauche et droite vont à l'onglet voisin.</summary>
        void LinkRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? _rows[i - 1] : null,
                    selectOnDown = i < _rows.Count - 1 ? _rows[i + 1] : null,
                    selectOnLeft = CurrentTab > PDATab.Quests ? TabButton(CurrentTab - 1) : null,
                    selectOnRight = CurrentTab < PDATab.Recap ? TabButton(CurrentTab + 1) : null, // ignoré s'il est masqué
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

        Button CreateRow(string rowName, string label, Color color)
        {
            GameObject go = CreateLine(rowName);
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

            CreateLabel(go, label, color, FontStyle.Normal);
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
