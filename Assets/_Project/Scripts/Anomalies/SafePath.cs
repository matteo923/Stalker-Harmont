using UnityEngine;

namespace Harmont.Anomalies
{
    /// <summary>
    /// Chemin sûr (ligne brisée au sol, largeur fixe) : au Start, vérifie avec <see cref="AnomalyRegistry.IsDangerous"/>
    /// qu'aucun volume d'anomalie ne touche la bande, échantillonnée tous les <see cref="sampleStep"/> m.
    /// Invisible en jeu ; tracé en gizmo dans l'éditeur.
    /// </summary>
    public sealed class SafePath : MonoBehaviour
    {
        [Tooltip("Points du chemin, en monde, au sol.")]
        [SerializeField] Vector3[] points = System.Array.Empty<Vector3>();
        [Tooltip("Largeur de la bande sûre, en m.")]
        [SerializeField, Min(0.1f)] float width = 1.5f;
        [Tooltip("Hauteur des points sondés (centre du corps), en m.")]
        [SerializeField, Min(0f)] float sampleHeight = 0.9f;
        [Tooltip("Pas d'échantillonnage le long du chemin, en m.")]
        [SerializeField, Min(0.05f)] float sampleStep = 0.25f;

        public float Width => width;
        public int PointCount => points.Length;
        public Vector3 Point(int i) => points[i];

        /// <summary>Vrai si le chemin est sûr après le dernier <see cref="Verify"/>.</summary>
        public bool IsVerified { get; private set; }

        void Start()
        {
            AnomalyBase blocker = Verify(out Vector3 at);
            if (blocker == null)
                Debug.Log($"[Harmont] {name} : chemin sûr vérifié ({points.Length} points, {width:0.##} m, {AnomalyRegistry.All.Count} anomalies).", this);
            else
                Debug.LogError($"[Harmont] {name} : {blocker.name} touche le chemin en {at}.", this);
        }

        /// <summary>Première anomalie active qui touche la bande (null = chemin sûr) et le point sondé fautif.</summary>
        public AnomalyBase Verify(out Vector3 at)
        {
            float radius = width * 0.5f;
            at = Vector3.zero;
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Vector3 a = points[i], b = points[i + 1];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / sampleStep));
                for (int s = 0; s <= steps; s++)
                {
                    at = Vector3.Lerp(a, b, s / (float)steps) + Vector3.up * sampleHeight;
                    AnomalyBase hit = AnomalyRegistry.FindDangerous(at, radius);
                    if (hit != null)
                    {
                        IsVerified = false;
                        return hit;
                    }
                }
            }
            IsVerified = true;
            return null;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f);
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Gizmos.DrawLine(points[i], points[i + 1]);
                Gizmos.DrawWireSphere(points[i], width * 0.5f);
            }
            if (points.Length > 0) Gizmos.DrawWireSphere(points[^1], width * 0.5f);
        }
    }
}
