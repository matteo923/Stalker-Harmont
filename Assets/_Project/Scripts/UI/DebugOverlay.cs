using Harmont.Core;
using Harmont.Items;
using Harmont.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Overlay de debug basculé par F1 : FPS, PV, vitesse, endurance, batterie de lampe, état du jeu.
    /// Actif seulement dans l'Editor et les builds de développement (détruit sinon).
    /// F1 est lu directement au clavier : les maps d'entrée sont coupées en pause et en lecture.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class DebugOverlay : MonoBehaviour
    {
        [Tooltip("Rafraîchissements du texte par seconde.")]
        [SerializeField, Min(1f)] float refreshRate = 4f;
        [Tooltip("Visible au démarrage.")]
        [SerializeField] bool startVisible;

        Text _text;
        PlayerMotor _motor;
        PlayerStamina _stamina;
        PlayerHealth _health;
        Flashlight _flashlight;
        GameStateController _gameState;
        float _refreshTimer, _fpsTime;
        int _fpsFrames;
        float _fps;

        void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                Destroy(gameObject);
                return;
            }

            _text = GetComponent<Text>();
            SetVisible(startVisible);
        }

        void Start()
        {
            _motor = FindAnyObjectByType<PlayerMotor>();
            _stamina = FindAnyObjectByType<PlayerStamina>();
            _health = FindAnyObjectByType<PlayerHealth>();
            _flashlight = FindAnyObjectByType<Flashlight>();
            _gameState = FindAnyObjectByType<GameStateController>();
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) SetVisible(!_text.enabled);
            if (!_text.enabled) return;

            // Temps non mis à l'échelle : l'overlay reste à jour en pause.
            float dt = Time.unscaledDeltaTime;
            _fpsFrames++;
            _fpsTime += dt;
            _refreshTimer -= dt;
            if (_refreshTimer > 0f) return;

            _refreshTimer = 1f / refreshRate;
            _fps = _fpsTime > 0f ? _fpsFrames / _fpsTime : 0f;
            _fpsFrames = 0;
            _fpsTime = 0f;
            Refresh();
        }

        void SetVisible(bool visible)
        {
            _text.enabled = visible;
            _refreshTimer = 0f;
            _fpsFrames = 0;
            _fpsTime = 0f;
        }

        void Refresh()
        {
            string speed = _motor != null
                ? $"{_motor.HorizontalSpeed:0.00} m/s{(_motor.IsRunning ? " (course)" : _motor.IsAiming ? " (visée)" : "")}"
                : "—";
            string stamina = _stamina != null
                ? $"{_stamina.Normalized * 100f:0} %{(_stamina.IsExhausted ? " (épuisé)" : "")}"
                : "—";
            string battery = _flashlight == null ? "—"
                : !_flashlight.HasBattery ? $"infinie ({OnOff(_flashlight.IsOn)})"
                : $"{_flashlight.Charge01 * 100f:0} % — {_flashlight.Charge:0} s ({OnOff(_flashlight.IsOn)})";
            string health = _health != null ? $"{_health.Current:0} / {_health.Max:0}" : "—";
            string state = _gameState != null ? _gameState.Current.ToString() : "—";

            _text.text = $"FPS {_fps:0}\nPV {health}\nVitesse {speed}\nEndurance {stamina}\nBatterie {battery}\nÉtat {state}";
        }

        static string OnOff(bool on) => on ? "allumée" : "éteinte";
    }
}
