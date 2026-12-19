using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Jauge d'endurance (0..1) consommée par la course, rechargée sinon.
    /// Une fois vide, la course reste bloquée jusqu'au seuil de récupération.
    /// <see cref="RechargeMultiplier"/> accélère ou ralentit la recharge (artefact porté).
    /// Pilotée par PlayerMotor via <see cref="Tick"/> ; affiche une petite barre quand la jauge n'est pas pleine.
    /// </summary>
    public sealed class PlayerStamina : MonoBehaviour
    {
        [SerializeField] PlayerMotorConfig config;
        [Tooltip("Racine de la barre, masquée quand la jauge est pleine.")]
        [SerializeField] GameObject barRoot;
        [Tooltip("Remplissage : son ancre max X suit la jauge.")]
        [SerializeField] RectTransform barFill;

        public float Normalized { get; private set; } = 1f;
        public bool IsExhausted { get; private set; }
        public bool CanRun => !IsExhausted && Normalized > 0f;

        /// <summary>Multiplicateur de la vitesse de recharge (1 = neutre, borné à 0 minimum).</summary>
        public float RechargeMultiplier
        {
            get => rechargeMultiplier;
            set => rechargeMultiplier = Mathf.Max(0f, value);
        }

        float rechargeMultiplier = 1f;

        void Awake()
        {
            if (config == null)
            {
                Debug.LogError("[PlayerStamina] Config manquante.", this);
                enabled = false;
                return;
            }
            RefreshBar();
        }

        /// <summary>Consomme (course) ou recharge la jauge pour <paramref name="dt"/> secondes.</summary>
        public void Tick(bool running, float dt)
        {
            if (!enabled || dt <= 0f) return;

            if (running)
            {
                Normalized = Mathf.Max(0f, Normalized - dt / config.staminaRunDuration);
                if (Normalized <= 0f) IsExhausted = true;
            }
            else
            {
                Normalized = Mathf.Min(1f, Normalized + dt * rechargeMultiplier / config.staminaRechargeDuration);
                if (IsExhausted && Normalized >= config.staminaExhaustedThreshold) IsExhausted = false;
            }

            RefreshBar();
        }

        void RefreshBar()
        {
            bool visible = Normalized < 1f;
            if (barRoot != null && barRoot.activeSelf != visible) barRoot.SetActive(visible);
            if (barFill != null)
                barFill.anchorMax = new Vector2(Normalized, barFill.anchorMax.y);
        }
    }
}
