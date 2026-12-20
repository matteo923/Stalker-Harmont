using UnityEngine;

namespace Harmont.Visitors
{
    /// <summary>
    /// Réglages du comportement d'un Visiteur (<see cref="VisitorAI"/>). État passif : il traverse
    /// le champ de vision au loin, perpendiculairement au regard, sans jamais approcher, puis se dissipe.
    /// </summary>
    [CreateAssetMenu(fileName = "VisitorConfig", menuName = "Harmont/Visitors/Visitor Config")]
    public sealed class VisitorConfig : ScriptableObject
    {
        [Header("Passif : choix de la traversée")]
        [Tooltip("Distance minimale (m) entre l'observateur et le milieu de la traversée.")]
        [Min(1f)] public float passiveDistanceMin = 22f;
        [Tooltip("Distance maximale (m) entre l'observateur et le milieu de la traversée.")]
        [Min(1f)] public float passiveDistanceMax = 35f;
        [Tooltip("Écart angulaire maximal (°) du milieu de la traversée par rapport à l'axe du regard.")]
        [Range(0f, 60f)] public float passiveViewAngle = 20f;
        [Tooltip("Demi-longueur (m) de la traversée, de part et d'autre de son milieu.")]
        [Min(1f)] public float passiveHalfLength = 10f;
        [Tooltip("Le chemin entier doit rester au moins à cette distance (m, au sol) de l'observateur.")]
        [Min(0f)] public float passiveMinViewerDistance = 16f;
        [Tooltip("Rapport maximal longueur du chemin / ligne droite (évite les détours qui rapprocheraient).")]
        [Min(1f)] public float passiveMaxPathStretch = 1.4f;
        [Tooltip("Nombre de tirages pour trouver une traversée valide.")]
        [Min(1)] public int passivePlanAttempts = 32;

        [Header("Passif : marche")]
        [Tooltip("Vitesse de marche (m/s) : lente, presque une dérive.")]
        [Min(0.1f)] public float passiveSpeed = 1.1f;
        [Tooltip("Vitesse de rotation de l'agent (°/s).")]
        [Min(1f)] public float passiveAngularSpeed = 90f;
        [Tooltip("Accélération de l'agent (m/s²).")]
        [Min(0.1f)] public float passiveAcceleration = 1.5f;
        [Tooltip("Si l'observateur s'approche à moins de cette distance (m, au sol), le Visiteur se dissipe aussitôt.")]
        [Min(0f)] public float passiveRetreatDistance = 9f;

        [Header("Navigation")]
        [Tooltip("Rayon (m) de recherche du NavMesh autour d'un point voulu.")]
        [Min(0.1f)] public float navMeshSampleRadius = 3f;
        [Tooltip("Distance restante (m) à laquelle la destination est considérée atteinte.")]
        [Min(0.05f)] public float arrivalTolerance = 0.6f;

        [Header("Dissipation")]
        [Tooltip("Durée maximale (s) de la dissipation : l'émission s'arrête, les poussières s'éteignent, puis l'objet est détruit.")]
        [Min(0.1f)] public float dissipateTimeout = 6f;

        void OnValidate()
        {
            passiveDistanceMax = Mathf.Max(passiveDistanceMin, passiveDistanceMax);
            passiveMinViewerDistance = Mathf.Min(passiveMinViewerDistance, passiveDistanceMin);
            passiveRetreatDistance = Mathf.Min(passiveRetreatDistance, passiveMinViewerDistance);
        }
    }
}
