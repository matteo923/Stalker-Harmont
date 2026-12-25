using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Harmont.Trailer
{
    public enum TrailerEventType { SlowMo, Fade, Shake, Lights, Action }

    /// <summary>
    /// Événement d'un plan, posé sur la piste de marqueurs de la Timeline et exécuté par <see cref="TrailerEventReceiver"/>.
    /// Les durées sont en secondes du plan, jamais ralenties.
    /// </summary>
    public sealed class TrailerEventMarker : Marker, INotification, INotificationOptionProvider
    {
        [SerializeField] TrailerEventType type;
        [Tooltip("SlowMo : timeScale (0,01 au moins). Fade : opacité finale du voile noir (0 à 1). Shake : force. Lights, Action : sans effet.")]
        [SerializeField, Min(0f)] float value = 1f;
        [Tooltip("SlowMo, Lights : temps avant le retour à la normale (0 = fin du plan). Fade : durée du fondu. "
            + "Shake : durée de la secousse (0 = celle de la source). Action : sans effet.")]
        [SerializeField, Min(0f)] float duration;
        [Tooltip("Lights : objet parent des lumières. Action : objet portant un ITrailerAction. Nom ou chemin d'un objet actif.")]
        [SerializeField] string target;
        [Tooltip("Action : texte passé à ITrailerAction.Trigger.")]
        [SerializeField] string argument;

        public TrailerEventType Type => type;
        public float Value => value;
        public float Duration => duration;
        public string Target => target;
        public string Argument => argument ?? string.Empty;

        public PropertyName id => new PropertyName(nameof(TrailerEventMarker));

        /// <summary>Ni rétroactif (une lecture partie après le marqueur l'ignore), ni déclenché hors Play.</summary>
        public NotificationFlags flags => default;

        public void Configure(TrailerEventType eventType, float eventValue, float eventDuration, string eventTarget, string eventArgument)
        {
            type = eventType;
            value = eventValue;
            duration = eventDuration;
            target = eventTarget;
            argument = eventArgument;
        }
    }
}
