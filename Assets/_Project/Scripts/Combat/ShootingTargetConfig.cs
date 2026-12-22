using UnityEngine;

namespace Harmont.Combat
{
    /// <summary>Réglages des cibles du stand de tir (<see cref="ShootingTarget"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/Combat/Shooting Target Config", fileName = "ShootingTargetConfig")]
    public sealed class ShootingTargetConfig : ScriptableObject
    {
        [Min(1f), Tooltip("Dégâts encaissés avant de tomber.")]
        public float health = 75f;
        [Range(0f, 90f), Tooltip("Inclinaison de la cible tombée, en degrés (vers l'arrière).")]
        public float fallAngle = 85f;
        [Min(0.01f), Tooltip("Durée de la chute, et du relèvement, en secondes.")]
        public float fallDuration = 0.25f;
        [Min(0f), Tooltip("Temps passé au sol avant de se relever, en secondes.")]
        public float resetDelay = 3f;
    }
}
