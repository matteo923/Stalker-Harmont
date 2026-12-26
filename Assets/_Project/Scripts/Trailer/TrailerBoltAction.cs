using Harmont.Items;
using UnityEngine;

namespace Harmont.Trailer
{
    /// <summary>
    /// Lance un vrai boulon du BoltPool du décor, à position et vitesse fixes (monde) ; le repère de suivi (caméra,
    /// lumières) l'accompagne ensuite. Le visuel du pool peut être remplacé par un modèle à l'échelle réelle.
    /// Dès le lancer, le pas physique est fixe, même au début et à la fin d'un SlowMo (TrailerEventReceiver le change
    /// alors, à une image près) : la trajectoire est la même à chaque lecture, quel que soit le découpage en images.
    /// Le tintement de ses chocs (BoltImpact) est coupé : au ralenti, il sonnait faux.
    /// </summary>
    [DefaultExecutionOrder(100)] // LateUpdate après celui de TrailerEventReceiver
    public sealed class TrailerBoltAction : MonoBehaviour, ITrailerAction
    {
        [SerializeField] Vector3 launchPosition;
        [SerializeField] Vector3 launchVelocity;
        [SerializeField] Vector3 launchRotation;
        [Tooltip("Rotation propre du boulon, en rad/s.")]
        [SerializeField] Vector3 angularVelocity;
        [Tooltip("Pas physique à partir du lancer, en s de jeu. Avec un SlowMo : pas du projet × timeScale du ralenti.")]
        [SerializeField, Min(0.001f)] float physicsStep = 0.02f;
        [Tooltip("Repère qui suit le boulon à partir du lancer (facultatif).")]
        [SerializeField] Transform tracker;
        [Tooltip("Modèle qui remplace le cylindre du pool (facultatif) ; axe +Y, origine sous le boulon.")]
        [SerializeField] GameObject visualPrefab;
        [SerializeField] Material visualMaterial;

        GameObject _visual;
        Renderer _hidden;
        AudioSource _muted;
        float _projectStep;

        /// <summary>Boulon en vol ; null avant le lancer.</summary>
        public BoltProjectile Bolt { get; private set; }

        public void Trigger(string argument)
        {
            var pool = FindAnyObjectByType<BoltPool>();
            if (pool == null)
            {
                Debug.LogError("[TrailerBoltAction] Aucun BoltPool dans le décor.", this);
                return;
            }

            Bolt = pool.Launch(launchPosition, Quaternion.Euler(launchRotation), launchVelocity, angularVelocity);
            if (Bolt == null) return;
            Time.fixedDeltaTime = physicsStep;
            if (Bolt.TryGetComponent(out _muted)) _muted.mute = true;
            if (visualPrefab != null) ReplaceVisual();
            Track();
        }

        /// <summary>Avant le Director et Cinemachine : la caméra suit la position interpolée de l'image en cours.</summary>
        void Update() => Track();

        void LateUpdate()
        {
            if (Bolt != null) Time.fixedDeltaTime = physicsStep;
        }

        void Awake() => _projectStep = Time.fixedDeltaTime;

        void OnDestroy()
        {
            Time.fixedDeltaTime = _projectStep;
            if (_muted != null) _muted.mute = false;
            RestoreVisual();
        }

        void Track()
        {
            if (Bolt != null && tracker != null) tracker.position = Bolt.transform.position;
        }

        void ReplaceVisual()
        {
            RestoreVisual();
            _hidden = Bolt.GetComponent<Renderer>();
            _hidden.enabled = false;

            // Le cylindre primitif (2 unités de haut) est mis à l'échelle par le pool : échelle annulée, base à y = -1.
            _visual = new GameObject("Trailer Visual");
            Vector3 scale = Bolt.transform.localScale;
            _visual.transform.SetParent(Bolt.transform, false);
            _visual.transform.localPosition = Vector3.down;
            _visual.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            GameObject model = Instantiate(visualPrefab, _visual.transform);
            if (visualMaterial == null) return;
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>()) part.sharedMaterial = visualMaterial;
        }

        void RestoreVisual()
        {
            if (_visual != null) Destroy(_visual);
            if (_hidden != null) _hidden.enabled = true;
            _visual = null;
            _hidden = null;
        }
    }
}
