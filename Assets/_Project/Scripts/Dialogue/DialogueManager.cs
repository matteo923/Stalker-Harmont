using System.Collections.Generic;
using Harmont.Core;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.Dialogue
{
    /// <summary>Demande d'ouverture d'un dialogue ; ignorée hors de l'état Playing.</summary>
    public readonly struct DialogueRequested
    {
        public readonly DialogueData dialogue;
        /// <summary>PNJ à qui le joueur parle ; null hors d'un <see cref="DialogueNPC"/>.</summary>
        public readonly DialogueNPC npc;

        public DialogueRequested(DialogueData dialogue, DialogueNPC npc = null)
        {
            this.dialogue = dialogue;
            this.npc = npc;
        }
    }

    /// <summary>Publié quand la fenêtre est refermée et le joueur libéré (sauf mort).</summary>
    public readonly struct DialogueEnded
    {
        public readonly DialogueData dialogue;
        /// <summary>Vrai si le dialogue est allé à son terme, faux s'il a été interrompu (Échap, mort).</summary>
        public readonly bool completed;
        /// <summary>PNJ à qui le joueur parlait ; null hors d'un <see cref="DialogueNPC"/>.</summary>
        public readonly DialogueNPC npc;

        public DialogueEnded(DialogueData dialogue, bool completed, DialogueNPC npc = null)
        {
            this.dialogue = dialogue;
            this.completed = completed;
            this.npc = npc;
        }
    }

    /// <summary>
    /// Fenêtre de dialogue en bas d'écran : réplique tapée lettre à lettre, puis choix du joueur.
    /// S'ouvre par <see cref="Open"/> ou <see cref="DialogueRequested"/> ; état Dialogue tout du long (joueur figé, monde actif).
    /// Valider (Entrée, bouton sud) ou cliquer complète le texte, prend le choix sélectionné ou termine ; Échap interrompt.
    /// Un choix dont une condition n'est pas remplie est masqué ; ses effets s'appliquent quand il est pris.
    /// L'effet OpenShop referme le dialogue puis publie <see cref="ShopRequested"/> pour la boutique du PNJ.
    /// </summary>
    public sealed class DialogueManager : MonoBehaviour
    {
        // Le reste de la réplique est déjà posé, transparent : les mots ne sautent pas de ligne en cours de frappe.
        const string HiddenTextOpen = "<color=#00000000>";
        const string HiddenTextClose = "</color>";

        [SerializeField] GameObject content;
        [SerializeField] Text speakerLabel;
        [Tooltip("Texte enrichi actif (partie non tapée transparente) : pas de balises dans les répliques.")]
        [SerializeField] Text lineLabel;
        [Tooltip("Un bouton par choix y est créé à l'exécution.")]
        [SerializeField] RectTransform choiceList;
        [Tooltip("Bouton plein écran invisible : complète le texte ou termine.")]
        [SerializeField] Button continueButton;
        [Tooltip("Rappel des touches, affiché une fois la réplique tapée.")]
        [SerializeField] Text hintLabel;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        [Header("Réglages")]
        [Min(1f), Tooltip("Vitesse de frappe (caractères par seconde).")]
        [SerializeField] float charactersPerSecond = 40f;

        [Header("Apparence des choix")]
        [SerializeField] float choiceHeight = 44f;
        [SerializeField] int choiceFontSize = 28;
        [SerializeField] Color choiceColor = new Color(0f, 0f, 0f, 0f);
        [SerializeField] Color choiceSelectedColor = new Color(0.55f, 0.5f, 0.3f, 1f);

        [Header("Textes")]
        [SerializeField] string continueHint = "Entrée / A — Terminer";
        [SerializeField] string chooseHint = "Haut / Bas — Choisir  ·  Entrée / A — Valider";
        [Tooltip("Affiché à la place du rappel quand un objet donné ne tient pas : le choix reste à prendre.")]
        [SerializeField] string inventoryFullHint = "Inventaire plein ou trop lourd";

        readonly List<Button> _choices = new List<Button>();
        readonly List<DialogueChoice> _offered = new List<DialogueChoice>(); // même ordre que _choices
        InventoryManager _inventory;
        DialogueData _dialogue;
        DialogueNPC _npc;
        DialogueLine _line;
        string _lineText = string.Empty;
        float _typed;
        int _shown;
        int _openedFrame = -1;

        public bool IsOpen => _dialogue != null;
        public DialogueLine CurrentLine => _line;
        /// <summary>Vrai tant que la réplique n'est pas entièrement affichée.</summary>
        public bool IsTyping => IsOpen && _shown < _lineText.Length;
        /// <summary>Nombre de caractères visibles de la réplique.</summary>
        public int VisibleCharacters => _shown;
        /// <summary>Boutons de choix affichés ; vide pendant la frappe.</summary>
        public IReadOnlyList<Button> Choices => _choices;

        void Awake()
        {
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            continueButton.onClick.AddListener(Advance);
            content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<DialogueRequested>(OnDialogueRequested);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<DialogueRequested>(OnDialogueRequested);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            Hide();
        }

        void OnDialogueRequested(DialogueRequested evt) => Open(evt.dialogue, evt.npc);

        /// <summary>Ouvre la fenêtre sur la première réplique ; faux si refusé (dialogue vide, ou jeu hors de l'état Playing).</summary>
        public bool Open(DialogueData dialogue, DialogueNPC npc = null)
        {
            if (dialogue == null || gameState == null || gameState.Current != GameState.Playing) return false;
            if (dialogue.FirstLine == null)
            {
                Debug.LogWarning($"[DialogueManager] {dialogue.name} : aucune réplique.", dialogue);
                return false;
            }

            _dialogue = dialogue;
            _npc = npc;
            _openedFrame = Time.frameCount;
            speakerLabel.text = dialogue.speakerName;
            content.SetActive(true);
            gameState.SetState(GameState.Dialogue);
            ShowLine(dialogue.FirstLine);
            return true;
        }

        /// <summary>Complète la réplique en cours de frappe ; sinon termine le dialogue si elle n'offre aucun choix.</summary>
        public void Advance()
        {
            // L'appui qui a ouvert le dialogue ne doit pas compléter la réplique.
            if (!IsOpen || Time.frameCount == _openedFrame) return;
            if (IsTyping) CompleteLine();
            else if (_choices.Count == 0) Close(true);
        }

        /// <summary>
        /// Prend le choix affiché <paramref name="index"/> et applique ses effets ; sans effet pendant la frappe,
        /// et refusé si un objet donné ne tient pas dans l'inventaire.
        /// </summary>
        public void Choose(int index)
        {
            if (!IsOpen || IsTyping || index < 0 || index >= _choices.Count) return;
            DialogueChoice choice = _offered[index];
            if (!TryApplyEffects(choice))
            {
                hintLabel.text = inventoryFullHint;
                return;
            }
            if (DialogueEffect.OpensShop(choice.effects))
            {
                ShopManager shop = Shop; // le PNJ est oublié à la fermeture
                Close(true);
                EventBus.Publish(new ShopRequested(shop, PlayerInventory.gameObject));
                return;
            }
            if (choice.EndsDialogue)
            {
                Close(true);
                return;
            }

            DialogueLine next = _dialogue.GetLine(choice.nextLineId);
            if (next == null)
            {
                // Lien cassé : rendre la main au joueur plutôt que de le bloquer.
                Debug.LogError($"[DialogueManager] {_dialogue.name} : réplique '{choice.nextLineId}' introuvable.", _dialogue);
                Close(false);
                return;
            }
            ShowLine(next);
        }

        // Sur le joueur, pas le premier venu : les conteneurs ont aussi un InventoryManager.
        InventoryManager PlayerInventory
        {
            get
            {
                if (_inventory != null) return _inventory;
                var player = FindAnyObjectByType<PlayerHealth>();
                return _inventory = player != null ? player.GetComponent<InventoryManager>() : null;
            }
        }

        /// <summary>Boutique portée par le PNJ à qui le joueur parle, ou null.</summary>
        ShopManager Shop => _npc != null ? _npc.GetComponent<ShopManager>() : null;

        bool IsAvailable(DialogueChoice choice)
        {
            // Sans boutique à ouvrir, le choix ne mènerait à rien.
            if (DialogueEffect.OpensShop(choice.effects) && (Shop == null || PlayerInventory == null)) return false;
            foreach (DialogueCondition condition in choice.conditions)
                if (!condition.IsMet(MoralManager.Instance, PlayerInventory)) return false;
            return !HasPendingEffects(choice) || DialogueEffect.CanApply(choice.effects, PlayerInventory);
        }

        bool HasPendingEffects(DialogueChoice choice) =>
            choice.effects.Length > 0 && (choice.repeatEffects || !DialogueFlags.IsSet(AppliedFlag(choice)));

        bool TryApplyEffects(DialogueChoice choice)
        {
            if (!HasPendingEffects(choice)) return true;
            if (!DialogueEffect.TryApplyAll(choice.effects, MoralManager.Instance, PlayerInventory)) return false;
            if (!choice.repeatEffects) DialogueFlags.Set(AppliedFlag(choice));
            return true;
        }

        /// <summary>Drapeau interne « effets déjà appliqués » du choix, enregistré avec les autres au point de contrôle.</summary>
        string AppliedFlag(DialogueChoice choice) =>
            $"@{_dialogue.name}/{_line.id}/{System.Array.IndexOf(_line.choices, choice)}";

        void Update()
        {
            if (!IsOpen) return;
            if (IsTyping)
            {
                _typed += charactersPerSecond * Time.unscaledDeltaTime;
                if (_typed >= _lineText.Length) CompleteLine();
                else if ((int)_typed != _shown) SetShown((int)_typed);
            }
            // La souris peut désélectionner en cliquant à côté : clavier et manette doivent retrouver un bouton.
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null) SelectDefault();
        }

        void ShowLine(DialogueLine line)
        {
            _line = line;
            _lineText = line.text ?? string.Empty;
            _typed = 0f;
            ClearChoices();
            hintLabel.text = string.Empty;
            continueButton.interactable = true;
            SelectDefault();
            SetShown(0);
            if (_lineText.Length == 0) CompleteLine();
        }

        void CompleteLine()
        {
            SetShown(_lineText.Length);
            foreach (DialogueChoice choice in _line.choices)
            {
                if (!IsAvailable(choice)) continue;
                _offered.Add(choice);
                _choices.Add(CreateChoice(_choices.Count, choice.text));
            }
            continueButton.interactable = _choices.Count == 0;
            hintLabel.text = _choices.Count > 0 ? chooseHint : continueHint;
            SelectDefault();
        }

        void SetShown(int count)
        {
            _shown = count;
            lineLabel.text = count >= _lineText.Length
                ? _lineText
                : _lineText.Substring(0, count) + HiddenTextOpen + _lineText.Substring(count) + HiddenTextClose;
        }

        /// <summary>Referme la fenêtre, libère le joueur, puis annonce la fin.</summary>
        void Close(bool completed)
        {
            DialogueData ended = _dialogue;
            DialogueNPC npc = _npc;
            Hide();
            if (gameState != null && gameState.Current == GameState.Dialogue) gameState.SetState(GameState.Playing);
            EventBus.Publish(new DialogueEnded(ended, completed, npc));
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            // Échap ou mort du joueur : l'état a déjà changé.
            if (IsOpen && evt.current != GameState.Dialogue) Close(false);
        }

        void Hide()
        {
            if (!IsOpen) return;
            _dialogue = null;
            _npc = null;
            _line = null;
            _lineText = string.Empty;
            _shown = 0;
            ClearChoices();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (content != null) content.SetActive(false);
        }

        void ClearChoices()
        {
            foreach (Button choice in _choices)
            {
                if (choice == null) continue;
                // Destroy n'agit qu'en fin de frame : le masquer le retire aussitôt de la mise en page.
                choice.gameObject.SetActive(false);
                Destroy(choice.gameObject);
            }
            _choices.Clear();
            _offered.Clear();
        }

        void SelectDefault()
        {
            if (EventSystem.current == null) return;
            Button target = _choices.Count > 0 ? _choices[0] : continueButton;
            EventSystem.current.SetSelectedGameObject(target.gameObject);
        }

        Button CreateChoice(int index, string label)
        {
            var go = new GameObject($"Choice_{index}", typeof(RectTransform));
            go.transform.SetParent(choiceList, false);
            go.AddComponent<LayoutElement>().minHeight = choiceHeight;
            // La ligne grandit avec un choix trop long pour tenir en largeur.
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 4, 4);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var image = go.AddComponent<Image>();
            image.color = Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = colors.highlightedColor = choiceColor;
            colors.selectedColor = colors.pressedColor = choiceSelectedColor;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            button.colors = colors;
            button.onClick.AddListener(() => Choose(index));

            // Survol à la souris = sélection, comme au clavier et à la manette.
            var trigger = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            UnityAction<BaseEventData> select = _ =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
            };
            enter.callback.AddListener(select);
            trigger.triggers.Add(enter);

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<Text>();
            text.font = lineLabel.font;
            text.fontSize = choiceFontSize;
            text.color = lineLabel.color;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.text = label;
            return button;
        }
    }
}
