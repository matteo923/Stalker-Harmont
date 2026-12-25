using Harmont.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Harmont.Core
{
    public enum GameState
    {
        Playing,
        Paused,
        Inventory,
        Reading,
        Dead,
        Looting,
        Dialogue,
        Journal,
        Shop,
        Saving
    }

    /// <summary>Publié sur l'EventBus à chaque changement d'état de jeu.</summary>
    public readonly struct GameStateChanged
    {
        public readonly GameState previous;
        public readonly GameState current;

        public GameStateChanged(GameState previous, GameState current)
        {
            this.previous = previous;
            this.current = current;
        }
    }

    /// <summary>
    /// État global du jeu : timeScale, curseur et map d'entrée (Player ou UI) selon l'état.
    /// Échap (action Pause) bascule la pause, ou referme Inventaire/Lecture/Fouille/Dialogue/PDA/Boutique/Sauvegarde (Shop : jeu non figé, Interact coupé car il partage le bouton Submit de la manette ; Looting : jeu non figé, E le referme aussi ; Dialogue : joueur figé, monde actif) ; l'action Inventory reste active dans l'inventaire, l'action Journal dans le PDA (jeu non figé). Pause, Lecture, Sauvegarde et mort figent le jeu.
    /// Pendant une transition de scène (<see cref="SceneTransitionManager"/>), aucune map n'est active.
    /// </summary>
    public sealed class GameStateController : MonoBehaviour
    {
        const string PlayerMapName = "Player";
        const string UIMapName = "UI";
        const string PauseActionName = "Pause";
        const string InteractActionName = "Interact";
        const string InventoryActionName = "Inventory";
        const string JournalActionName = "Journal";

        [SerializeField] PlayerInputReader input;
        [Tooltip("Objet affiché uniquement en pause (texte « Pause »).")]
        [SerializeField] GameObject pauseLabel;

        InputActionMap _playerMap, _uiMap;
        InputAction _pauseAction, _interactAction, _inventoryAction, _journalAction;

        public GameState Current { get; private set; } = GameState.Playing;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();

            InputActionAsset asset = InputSystem.actions;
            if (asset != null)
            {
                _playerMap = asset.FindActionMap(PlayerMapName, true);
                _uiMap = asset.FindActionMap(UIMapName, true);
                _pauseAction = _playerMap.FindAction(PauseActionName, true);
                _interactAction = _playerMap.FindAction(InteractActionName, true);
                _inventoryAction = _playerMap.FindAction(InventoryActionName, true);
                _journalAction = _playerMap.FindAction(JournalActionName, true);
            }
            else
            {
                Debug.LogError("[GameStateController] Aucune action project-wide (Tools/Harmont/Setup Input).", this);
            }
        }

        void OnEnable()
        {
            if (input != null) input.PausePressed += OnPausePressed;
            EventBus.Subscribe<PlayerDied>(OnPlayerDied);
        }

        void OnDisable()
        {
            if (input != null) input.PausePressed -= OnPausePressed;
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
        }

        void Start() => Apply(Current);

        void OnDestroy()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>Change d'état ; sans effet si identique ou si le joueur est mort.</summary>
        public void SetState(GameState next)
        {
            if (next == Current || Current == GameState.Dead) return;
            ChangeState(next);
        }

        /// <summary>Quitte l'état Dead pour Playing (reprise à un point de contrôle) ; sans effet hors mort.</summary>
        public void Revive()
        {
            if (Current == GameState.Dead) ChangeState(GameState.Playing);
        }

        /// <summary>Réapplique l'état courant : rend les contrôles à la fin d'une transition de scène.</summary>
        internal void RefreshControls() => Apply(Current);

        void ChangeState(GameState next)
        {
            GameState previous = Current;
            Current = next;
            Apply(next);
            EventBus.Publish(new GameStateChanged(previous, next));
        }

        public void TogglePause()
        {
            switch (Current)
            {
                case GameState.Playing: SetState(GameState.Paused); break;
                case GameState.Paused:
                case GameState.Inventory:
                case GameState.Reading:
                case GameState.Looting:
                case GameState.Dialogue:
                case GameState.Journal:
                case GameState.Shop:
                case GameState.Saving: SetState(GameState.Playing); break;
            }
        }

        void OnPausePressed() => TogglePause();
        void OnPlayerDied(PlayerDied _) => SetState(GameState.Dead);

        void Apply(GameState state)
        {
            bool playing = state == GameState.Playing;

            Time.timeScale = state is GameState.Paused or GameState.Reading or GameState.Saving or GameState.Dead ? 0f : 1f;
            Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;

            if (SceneTransitionManager.IsTransitioning)
            {
                SceneTransitionManager.DisableControls(); // rendus par RefreshControls à la fin du fondu
            }
            else if (_playerMap != null)
            {
                if (playing)
                {
                    _uiMap.Disable();
                    _playerMap.Enable();
                }
                else
                {
                    _playerMap.Disable();
                    _uiMap.Enable();
                    // Échap doit rester actif pour sortir de la pause / des menus.
                    if (state != GameState.Dead) _pauseAction.Enable();
                    // En lecture et en fouille, E (Interact) referme le panneau.
                    if (state == GameState.Reading || state == GameState.Looting) _interactAction.Enable();
                    // Dans l'inventaire, l'action Inventory le referme.
                    if (state == GameState.Inventory) _inventoryAction.Enable();
                    // Même chose pour le PDA.
                    if (state == GameState.Journal) _journalAction.Enable();
                }
            }

            if (pauseLabel != null) pauseLabel.SetActive(state == GameState.Paused);
        }
    }
}
