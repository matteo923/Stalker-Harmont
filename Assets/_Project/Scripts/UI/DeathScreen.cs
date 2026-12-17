using Harmont.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Écran de mort : sur PlayerDied, force l'état Dead (jeu figé, commandes Player coupées),
    /// fond au noir en temps réel puis affiche le bouton « Reprendre », qui publie RetryRequested.
    /// </summary>
    public sealed class DeathScreen : MonoBehaviour
    {
        [Tooltip("CanvasGroup plein écran (voile noir + bouton), masqué hors mort.")]
        [SerializeField] CanvasGroup group;
        [SerializeField] Button retryButton;
        [Tooltip("Durée du fondu au noir, en secondes réelles (le jeu est figé).")]
        [Min(0f)] [SerializeField] float fadeDuration = 1.5f;
        [Tooltip("Cherché dans la scène s'il est vide.")]
        [SerializeField] GameStateController gameState;

        float _fade = -1f;

        public bool IsShown => _fade >= 0f;
        public bool IsRetryAvailable => retryButton != null && retryButton.gameObject.activeSelf;

        void Awake()
        {
            if (gameState == null) gameState = FindAnyObjectByType<GameStateController>();
            if (retryButton != null) retryButton.onClick.AddListener(OnRetryClicked);
            Hide();
        }

        void OnDestroy()
        {
            if (retryButton != null) retryButton.onClick.RemoveListener(OnRetryClicked);
        }

        void OnEnable()
        {
            EventBus.Subscribe<PlayerDied>(OnPlayerDied);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<PlayerDied>(OnPlayerDied);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
        }

        // Reprise (point de contrôle) : l'écran disparaît dès qu'on quitte l'état Dead.
        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.previous == GameState.Dead && IsShown) Hide();
        }

        void OnPlayerDied(PlayerDied _)
        {
            if (gameState != null) gameState.SetState(GameState.Dead);
            if (IsShown) return;

            _fade = 0f;
            group.gameObject.SetActive(true);
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = true;
            retryButton.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!IsShown || IsRetryAvailable) return;

            _fade += Time.unscaledDeltaTime;
            group.alpha = fadeDuration > 0f ? Mathf.Clamp01(_fade / fadeDuration) : 1f;
            if (group.alpha < 1f) return;

            retryButton.gameObject.SetActive(true);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(retryButton.gameObject);
        }

        void OnRetryClicked() => EventBus.Publish(new RetryRequested());

        void Hide()
        {
            _fade = -1f;
            if (group == null) return;
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;
            group.gameObject.SetActive(false);
        }
    }
}
