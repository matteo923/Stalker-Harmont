using Harmont.Visitors;
using UnityEngine;

namespace Harmont.Trailer
{
    /// <summary>
    /// Fait paraître un Visiteur à un point fixe (monde), sans son IA ni ce qui en dépend : il ne bouge pas, ne touche ni
    /// aux lampadaires ni au son. <see cref="CloudArgument"/> le crée en nuage diffus qui se forme peu à peu ;
    /// <see cref="SilhouetteArgument"/> le resserre en silhouette nette, par l'API publique de
    /// <see cref="VisitorVisualController"/> (la morale ne le pilote plus).
    /// </summary>
    public sealed class TrailerVisitorAction : MonoBehaviour, ITrailerAction
    {
        public const string CloudArgument = "Cloud";
        public const string SilhouetteArgument = "Silhouette";

        [SerializeField] GameObject visitorPrefab;
        [Tooltip("Point d'apparition, au sol (monde).")]
        [SerializeField] Vector3 position;
        [Tooltip("Cap de la silhouette, en degrés.")]
        [SerializeField] float yaw;
        [Tooltip("Multiplicateur du nombre de poussières.")]
        [SerializeField, Range(0f, 3f)] float density = 3f;
        [SerializeField] Color color = new Color(0.72f, 0.74f, 0.76f, 0.85f);
        [Tooltip("Durée du resserrement en silhouette (s).")]
        [SerializeField, Min(0.01f)] float condenseDuration = 1f;

        float _condenseTime = -1f; // < 0 : encore en nuage

        /// <summary>Aspect du Visiteur en scène ; null avant son apparition.</summary>
        public VisitorVisualController Visual { get; private set; }

        public void Trigger(string argument)
        {
            if (argument != CloudArgument && argument != SilhouetteArgument)
            {
                Debug.LogError($"[TrailerVisitorAction] Action « {argument} » inconnue.", this);
                return;
            }
            if (Visual == null) Spawn();
            if (Visual != null && argument == SilhouetteArgument && _condenseTime < 0f) _condenseTime = 0f;
        }

        void Update()
        {
            if (Visual == null || _condenseTime < 0f || _condenseTime >= condenseDuration) return;
            _condenseTime += Time.deltaTime;
            float t = Mathf.Clamp01(_condenseTime / condenseDuration);
            Visual.Condensation = Mathf.SmoothStep(0f, 1f, t);
            Visual.Turbulence = 1f - t; // sans bruit, la silhouette ne tremble plus
        }

        /// <summary>Créé sous un parent inactif : l'IA est retirée avant tout Awake.</summary>
        void Spawn()
        {
            if (visitorPrefab == null)
            {
                Debug.LogError("[TrailerVisitorAction] Prefab du Visiteur manquant.", this);
                return;
            }

            var holder = new GameObject("Trailer Visitor");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            holder.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            GameObject visitor = Instantiate(visitorPrefab, holder.transform);
            visitor.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            // Les deux premiers exigent VisitorAI (RequireComponent) : ils partent avant lui.
            Remove<VisitorWorldTrigger>(visitor);
            Remove<VisitorAudioPresence>(visitor);
            Remove<VisitorAI>(visitor);

            ParticleSystem.MainModule main = visitor.GetComponent<ParticleSystem>().main;
            main.prewarm = false; // le nuage se forme au lieu de surgir

            Visual = visitor.GetComponent<VisitorVisualController>();
            Visual.FollowMorale = false;
            Visual.Condensation = 0f;
            Visual.Density = density;
            Visual.Color = color;
            Visual.Turbulence = 1f;
            holder.SetActive(true);
        }

        static void Remove<T>(GameObject visitor) where T : Component
        {
            if (visitor.TryGetComponent(out T component)) DestroyImmediate(component);
        }
    }
}
