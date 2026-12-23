using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Panneau de lecture : affiche la note demandée et passe le jeu en état Reading (figé).
    /// Toute note affichée est archivée (<see cref="NoteArchive"/>) pour être relue dans le PDA.
    /// E le referme ; Échap aussi (GameStateController). Masqué dès que l'état quitte Reading.
    /// </summary>
    public sealed class NotePanel : MonoBehaviour
    {
        [SerializeField] GameObject content;
        [SerializeField] Text title;
        [SerializeField] Text body;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerInputReader input;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        int _openedFrame = -1;

        bool IsOpen => content != null && content.activeSelf;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            if (content != null) content.SetActive(false);
        }

        void OnEnable()
        {
            EventBus.Subscribe<NoteReadRequested>(OnNoteRequested);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            if (input != null) input.InteractPressed += OnInteractPressed;
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<NoteReadRequested>(OnNoteRequested);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            if (input != null) input.InteractPressed -= OnInteractPressed;
        }

        void OnNoteRequested(NoteReadRequested evt)
        {
            if (gameState == null || gameState.Current != GameState.Playing) return;

            NoteArchive.Add(evt.note);
            title.text = evt.note.Title;
            body.text = evt.note.Text;
            content.SetActive(true);
            _openedFrame = Time.frameCount;
            gameState.SetState(GameState.Reading);
        }

        void OnGameStateChanged(GameStateChanged evt)
        {
            if (evt.current != GameState.Reading && IsOpen) content.SetActive(false);
        }

        void OnInteractPressed()
        {
            // L'appui qui a ouvert la note ne doit pas la refermer.
            if (!IsOpen || Time.frameCount == _openedFrame) return;
            if (gameState != null && gameState.Current == GameState.Reading) gameState.SetState(GameState.Playing);
        }
    }
}
