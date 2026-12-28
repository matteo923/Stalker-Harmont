using System;
using UnityEngine;

namespace Harmont.World
{
    /// <summary>Moment de la journée, dans l'ordre où ils se suivent.</summary>
    public enum DayPhase
    {
        Dawn,
        Day,
        Dusk,
        Night,
    }

    /// <summary>
    /// Réglages de <see cref="WorldClock"/> : durée de la journée, heures des phases et aspect du ciel. Les heures se
    /// suivent dans l'ordre aube, jour, crépuscule, nuit. Le soleil se lève au milieu de l'aube et se couche au milieu
    /// du crépuscule.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/World/World Clock Config", fileName = "WorldClockConfig")]
    public sealed class WorldClockConfig : ScriptableObject
    {
        public const float HoursPerDay = 24f;

        /// <summary>Aspect du monde à un moment donné ; fondu d'un moment à l'autre.</summary>
        [Serializable]
        public struct Look
        {
            public Color sky;
            [Tooltip("Couleur propre du brouillard, sans la lumière principale.")]
            public Color fog;
            public Color ambient;
            public Color light;
            [Min(0f)] public float lightIntensity;

            internal static Look Lerp(in Look a, in Look b, float t) => new()
            {
                sky = Color.Lerp(a.sky, b.sky, t),
                fog = Color.Lerp(a.fog, b.fog, t),
                ambient = Color.Lerp(a.ambient, b.ambient, t),
                light = Color.Lerp(a.light, b.light, t),
                lightIntensity = Mathf.Lerp(a.lightIntensity, b.lightIntensity, t),
            };
        }

        [Header("Temps")]
        [Tooltip("Heure du monde au début d'une partie.")]
        [Range(0f, 23.99f)] public float startHour = 15f;
        [Tooltip("Durée réelle d'une journée de 24 h, en minutes.")]
        [Min(0.1f)] public float dayMinutes = 40f;

        [Header("Phases (heure de début)")]
        [Range(0f, 23.99f)] public float dawnHour = 5.5f;
        [Range(0f, 23.99f)] public float dayHour = 7.5f;
        [Range(0f, 23.99f)] public float duskHour = 18f;
        [Range(0f, 23.99f)] public float nightHour = 20.5f;

        [Header("Lumière principale")]
        [Tooltip("Hauteur du soleil à midi et de la lune au milieu de la nuit, en degrés.")]
        [Range(5f, 90f)] public float maxElevation = 45f;
        [Tooltip("Hauteur sous laquelle la lumière s'éteint peu à peu, en degrés : le soleil y laisse la place à la lune.")]
        [Range(0.1f, 20f)] public float horizonFade = 6f;
        [Tooltip("Part de la lumière principale diffusée par le brouillard.")]
        [Min(0f)] public float fogLightScattering = 0.15f;

        [Header("Aspect")]
        public Look day = new()
        {
            sky = new Color(0.72f, 0.74f, 0.75f), fog = new Color(0.74f, 0.76f, 0.76f), ambient = new Color(0.4f, 0.42f, 0.43f),
            light = new Color(0.95f, 0.95f, 0.92f), lightIntensity = 0.8f,
        };
        [Tooltip("Au lever et au coucher du soleil.")]
        public Look twilight = new()
        {
            sky = new Color(0.45f, 0.41f, 0.42f), fog = new Color(0.55f, 0.52f, 0.52f), ambient = new Color(0.2f, 0.19f, 0.2f),
            light = new Color(0.95f, 0.66f, 0.45f), lightIntensity = 0.5f,
        };
        public Look night = new()
        {
            sky = new Color(0.05f, 0.058f, 0.08f), fog = new Color(0.075f, 0.085f, 0.11f), ambient = new Color(0.05f, 0.058f, 0.075f),
            light = new Color(0.55f, 0.65f, 0.85f), lightIntensity = 0.08f,
        };

        public DayPhase PhaseAt(double hour)
        {
            if (IsWithin(hour, dawnHour, dayHour)) return DayPhase.Dawn;
            if (IsWithin(hour, dayHour, duskHour)) return DayPhase.Day;
            return IsWithin(hour, duskHour, nightHour) ? DayPhase.Dusk : DayPhase.Night;
        }

        public float StartOf(DayPhase phase) => phase switch
        {
            DayPhase.Dawn => dawnHour,
            DayPhase.Day => dayHour,
            DayPhase.Dusk => duskHour,
            _ => nightHour,
        };

        public Look LookAt(double hour) => PhaseAt(hour) switch
        {
            DayPhase.Dawn => Blend(night, day, Progress(hour, dawnHour, dayHour)),
            DayPhase.Day => day,
            DayPhase.Dusk => Blend(day, night, Progress(hour, duskHour, nightHour)),
            _ => night,
        };

        /// <summary>
        /// Orientation de la lumière principale : d'est en ouest par le sud, le soleil le jour puis la lune la nuit, toujours
        /// au-dessus de l'horizon. <paramref name="fade"/> : part de son intensité, nulle quand l'un remplace l'autre.
        /// </summary>
        public Quaternion LightRotationAt(double hour, out float fade)
        {
            double sunrise = Middle(dawnHour, dayHour), sunset = Middle(duskHour, nightHour);
            float course = IsWithin(hour, sunrise, sunset) ? Progress(hour, sunrise, sunset) : Progress(hour, sunset, sunrise);
            float elevation = maxElevation * Mathf.Sin(course * Mathf.PI);
            fade = Mathf.Clamp01(elevation / horizonFade);
            return Quaternion.Euler(elevation, 270f + 180f * course, 0f);
        }

        /// <summary>Heures à attendre de <paramref name="from"/> à <paramref name="to"/>, minuit compris (0 à 24 exclu).</summary>
        internal static double HoursBetween(double from, double to) => Wrap(to - from);

        internal static double Wrap(double hour)
        {
            hour %= HoursPerDay;
            if (hour < 0d) hour += HoursPerDay;
            return hour < HoursPerDay ? hour : 0d; // un négatif infime s'arrondit à 24
        }

        Look Blend(in Look from, in Look to, float t) => t < 0.5f
            ? Look.Lerp(from, twilight, Mathf.SmoothStep(0f, 1f, t * 2f))
            : Look.Lerp(twilight, to, Mathf.SmoothStep(0f, 1f, t * 2f - 1f));

        static bool IsWithin(double hour, double from, double to) => HoursBetween(from, hour) < HoursBetween(from, to);

        static float Progress(double hour, double from, double to)
        {
            double length = HoursBetween(from, to);
            return length > 0d ? (float)(HoursBetween(from, hour) / length) : 0f;
        }

        static double Middle(double from, double to) => Wrap(from + HoursBetween(from, to) * 0.5d);
    }
}
