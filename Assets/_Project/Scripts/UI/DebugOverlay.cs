using Harmont.Core;
using Harmont.Diagnostics;
using Harmont.Items;
using Harmont.Morale;
using Harmont.Player;
using Harmont.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Overlay de debug basculé par F1 : FPS, PV, vitesse, endurance, batterie de lampe, état du jeu, morale,
    /// et mesures du monde ouvert (<see cref="WorldPerfProbe"/>) : FPS moyen et 1 % bas, mémoire, cellules chargées,
    /// durée du dernier chargement de cellule.
    /// Un curseur de morale (bornes de MoralConfig, 0 à 100), créé à l'exécution sous le texte, modifie le score
    /// via <see cref="MoralManager.ModifyMoral"/> (lève OnMoralChanged) ; utilisable quand la souris est libre (pause).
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
        [Tooltip("Taille du curseur de morale, en pixels.")]
        [SerializeField] Vector2 moralSliderSize = new(300f, 20f);
        [Tooltip("Écart vertical entre le bas du texte et le curseur de morale.")]
        [SerializeField, Min(0f)] float moralSliderGap = 16f;
        [Tooltip("Raison inscrite dans l'historique de morale quand le curseur est déplacé.")]
        [SerializeField] string moralSliderReason = "Debug : curseur";

        Text _text;
        PlayerMotor _motor;
        PlayerStamina _stamina;
        PlayerHealth _health;
        Flashlight _flashlight;
        GameStateController _gameState;
        MoralManager _moral;
        Slider _moralSlider;
        WorldPerfProbe _probe;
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
            _probe = gameObject.AddComponent<WorldPerfProbe>();
            _moralSlider = CreateMoralSlider();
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

        void OnDestroy()
        {
            if (_moral != null) _moral.OnMoralChanged -= HandleMoralChanged;
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) SetVisible(!_text.enabled);
            if (!_text.enabled) return;

            BindMoral();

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
            if (_moralSlider != null) _moralSlider.gameObject.SetActive(visible);
            if (visible) BindMoral();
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

            string moral = _moral != null
                ? $"{_moral.State} ({_moral.Score:0}){(_moral.IsUnstable ? " instable" : "")}"
                : "—";

            CellStreamer streamer = _probe.Streamer;
            string cells = streamer != null ? streamer.LoadedCount.ToString() : "—";
            string load = streamer != null && streamer.LastLoadSeconds > 0f ? $"{streamer.LastLoadSeconds * 1000f:0} ms" : "—";

            _text.text = $"FPS {_fps:0} (moyenne {_probe.AverageFps:0}, 1 % bas {_probe.OnePercentLowFps():0})\n"
                + $"Mémoire {_probe.MemoryMegabytes:0} Mo\nCellules {cells}\nDernier chargement {load}\n"
                + $"PV {health}\nVitesse {speed}\nEndurance {stamina}\nBatterie {battery}\nÉtat {state}\nMorale {moral}";
            // Le curseur de morale est accroché au bas du texte.
            _text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _text.preferredHeight);
        }

        /// <summary>Se branche sur le MoralManager actif (il peut apparaître ou changer après le démarrage).</summary>
        void BindMoral()
        {
            MoralManager current = MoralManager.Instance;
            if (current == _moral) return;
            if (_moral != null) _moral.OnMoralChanged -= HandleMoralChanged;
            _moral = current;
            if (_moral != null) _moral.OnMoralChanged += HandleMoralChanged;
            SyncMoralSlider();
        }

        void HandleMoralChanged(float score, MoralState state)
        {
            SyncMoralSlider();
            if (_text.enabled) Refresh();
        }

        /// <summary>Met le curseur au score actuel sans relancer son callback.</summary>
        void SyncMoralSlider()
        {
            if (_moralSlider == null) return;
            _moralSlider.interactable = _moral != null && _moral.Config != null;
            if (!_moralSlider.interactable) return;
            _moralSlider.minValue = _moral.Config.min;
            _moralSlider.maxValue = _moral.Config.max;
            _moralSlider.SetValueWithoutNotify(_moral.Score);
        }

        /// <summary>Curseur déplacé : applique l'écart au score (ModifyMoral lève OnMoralChanged).</summary>
        void OnMoralSliderChanged(float value)
        {
            if (_moral == null || _moral.Config == null) return;
            _moral.ModifyMoral(value - _moral.Score, moralSliderReason);
            _moralSlider.SetValueWithoutNotify(_moral.Score);
        }

        /// <summary>Curseur uGUI créé sous le texte (enfant de l'overlay, masqué avec lui).</summary>
        Slider CreateMoralSlider()
        {
            GameObject go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            go.name = "MoralSlider";
            go.transform.SetParent(transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -moralSliderGap);
            rect.sizeDelta = moralSliderSize;

            var slider = go.GetComponent<Slider>();
            Transform background = go.transform.Find("Background");
            if (background != null) background.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.25f);
            if (slider.fillRect != null) slider.fillRect.GetComponent<Image>().color = new Color(0.85f, 0.75f, 0.35f, 0.9f);
            if (slider.handleRect != null) slider.handleRect.GetComponent<Image>().color = Color.white;
            slider.minValue = 0f;
            slider.maxValue = 100f;
            slider.onValueChanged.AddListener(OnMoralSliderChanged);
            return slider;
        }

        static string OnOff(bool on) => on ? "allumée" : "éteinte";
    }
}
