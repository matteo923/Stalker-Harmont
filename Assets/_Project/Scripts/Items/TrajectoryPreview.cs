using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Aperçu du lancer chargé : pendant la charge de <see cref="BoltThrower"/>, simule la trajectoire du boulon
    /// pas à pas (Time.fixedDeltaTime, gravité puis amortissement comme PhysX), teste chaque segment par SphereCast
    /// (rayon du boulon, 2 s au plus) et la trace avec un LineRenderer. Les anomalies sont volontairement ignorées.
    /// Désactivé par <see cref="BoltConfig.showPreview"/>.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public sealed class TrajectoryPreview : MonoBehaviour
    {
        [SerializeField] BoltThrower thrower;
        [Tooltip("Layers touchés par la simulation (le layer des boulons est toujours exclu).")]
        [SerializeField] LayerMask mask = ~0;

        LineRenderer line;
        Material lineMaterial;
        Vector3[] points = new Vector3[64];

        /// <summary>Vrai si la dernière simulation a rencontré un obstacle.</summary>
        public bool HasImpact { get; private set; }
        /// <summary>Point de contact prévu de la dernière simulation.</summary>
        public Vector3 ImpactPoint { get; private set; }
        /// <summary>Vrai si l'aperçu est tracé cette frame.</summary>
        public bool IsVisible => line != null && line.enabled;

        void Awake()
        {
            line = GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            line.enabled = false;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                lineMaterial = new Material(shader);
                line.sharedMaterial = lineMaterial;
            }
            if (thrower == null) thrower = GetComponentInParent<BoltThrower>();
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (lineMaterial != null) Destroy(lineMaterial);
        }

        // Après BoltThrower.Update : même charge que celle utilisée par un relâchement à la frame suivante.
        void LateUpdate()
        {
            BoltConfig config = thrower != null ? thrower.Config : null;
            if (config == null || !config.showPreview || !thrower.IsCharging
                || !thrower.TryGetLaunch(thrower.CurrentSpeed, out Vector3 start, out Vector3 velocity))
            {
                Hide();
                return;
            }

            int count = Simulate(config, start, velocity);
            line.startWidth = line.endWidth = config.previewWidth;
            line.startColor = config.previewColor;
            line.endColor = new Color(config.previewColor.r, config.previewColor.g, config.previewColor.b, 0f);
            line.positionCount = count;
            line.SetPositions(points);
            line.enabled = true;
        }

        /// <summary>Remplit <see cref="points"/> et l'impact ; renvoie le nombre de points.</summary>
        int Simulate(BoltConfig config, Vector3 position, Vector3 velocity)
        {
            float dt = Time.fixedDeltaTime;
            int steps = Mathf.CeilToInt(config.previewMaxTime / dt);
            if (points.Length < steps + 1) points = new Vector3[steps + 1];

            int layerMask = mask;
            int boltLayer = LayerMask.NameToLayer(config.layerName);
            if (boltLayer >= 0) layerMask &= ~(1 << boltLayer);

            Vector3 gravity = Physics.gravity;
            float damping = 1f - Mathf.Min(1f, config.linearDamping * dt);
            HasImpact = false;
            points[0] = position;
            int count = 1;

            for (int i = 0; i < steps; i++)
            {
                velocity = (velocity + gravity * dt) * damping;
                Vector3 step = velocity * dt;
                float length = step.magnitude;
                if (length > 1e-6f && Physics.SphereCast(position, config.radius, step / length, out RaycastHit hit,
                        length, layerMask, QueryTriggerInteraction.Ignore))
                {
                    HasImpact = true;
                    ImpactPoint = hit.point;
                    points[count++] = position + step / length * hit.distance;
                    break;
                }
                position += step;
                points[count++] = position;
            }
            return count;
        }

        void Hide()
        {
            if (line == null || !line.enabled) return;
            line.enabled = false;
            line.positionCount = 0;
        }
    }
}
