using UnityEngine;

namespace Harmont.Core
{
    /// <summary>Réglages du vacillement d'une lumière (LightFlicker) : amplitude, rythme, détail du bruit.</summary>
    [CreateAssetMenu(fileName = "LightFlickerConfig", menuName = "Harmont/Core/Light Flicker Config")]
    public sealed class LightFlickerConfig : ScriptableObject
    {
        [Tooltip("Écart maximal d'intensité autour de la valeur de base, en fraction (0,06 = ±6 %).")]
        [Range(0f, 1f)] public float amplitude = 0.06f;
        [Tooltip("Rythme du bruit, en variations par seconde.")]
        [Min(0f)] public float speed = 1.2f;
        [Tooltip("Écart de rythme d'une lumière à l'autre, tiré de la graine (0,25 = ±25 %).")]
        [Range(0f, 0.9f)] public float speedJitter = 0.25f;
        [Tooltip("Couches de bruit superposées (1 = lisse, plus = grésillement fin).")]
        [Range(1, 4)] public int octaves = 2;
        [Tooltip("Poids de chaque couche par rapport à la précédente.")]
        [Range(0f, 1f)] public float persistence = 0.45f;
    }
}
