using UnityEngine;

namespace Harmont.AI
{
    /// <summary>Réglages de perception d'un type de PNJ (<see cref="NPCPerception"/>).</summary>
    [CreateAssetMenu(menuName = "Harmont/AI/NPC Perception Config", fileName = "NPCPerceptionConfig")]
    public sealed class NPCPerceptionConfig : ScriptableObject
    {
        [Header("Champ de vision")]
        [Tooltip("Ouverture totale du cône, en degrés.")]
        [Range(1f, 360f)] public float viewAngle = 160f;
        [Tooltip("Portée, en mètres.")]
        [Min(0.1f)] public float viewDistance = 40f;
        [Tooltip("En dessous de cette distance (m), il remarque le joueur même hors du cône, s'il n'est pas masqué ; 0 : jamais.")]
        [Min(0f)] public float closeDistance = 2.5f;
        [Tooltip("Layers qui cachent le joueur et font de l'ombre (exclure Player et NPC).")]
        public LayerMask occluders = 1;
        [Tooltip("Secondes entre deux contrôles de la vue.")]
        [Min(0.02f)] public float checkInterval = 0.1f;

        [Header("Durée de détection, joueur en vue (s)")]
        [Tooltip("Joueur en pleine lumière.")]
        [Min(0.01f)] public float litDetectionTime = 0.5f;
        [Tooltip("Joueur dans le noir.")]
        [Min(0.01f)] public float darkDetectionTime = 2f;
        [Tooltip("Lampe du joueur allumée, quel que soit l'éclairage.")]
        [Min(0.01f)] public float flashlightDetectionTime = 0.25f;
        [Tooltip("Durée de l'oubli complet, joueur hors de vue.")]
        [Min(0.01f)] public float forgetTime = 10f;

        [Header("Ouïe")]
        [Tooltip("Distance à laquelle un coup de feu est reconnu, en mètres (les autres bruits portent leur propre rayon).")]
        [Min(0f)] public float gunshotHearingDistance = 40f;
        [Tooltip("Secondes pendant lesquelles la position d'un bruit reste en mémoire.")]
        [Min(0.01f)] public float noiseMemory = 10f;

        [Header("Éclairage reçu (luminosité perçue, 0 à 1)")]
        [Tooltip("À ce niveau et en dessous, le joueur est dans le noir.")]
        [Range(0f, 1f)] public float darkLevel = 0.1f;
        [Tooltip("À ce niveau et au-dessus, le joueur est en pleine lumière.")]
        [Range(0f, 1f)] public float litLevel = 0.7f;
    }
}
