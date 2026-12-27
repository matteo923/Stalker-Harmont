using UnityEngine;

namespace Harmont.Dialogue
{
    /// <summary>
    /// PNJ coincé que l'on tire d'affaire : quand <see cref="rescueFlag"/> est posé (<see cref="DialogueFlags"/>), il glisse
    /// jusqu'à <see cref="safePoint"/> ; retiré par un retour au point de contrôle, il reprend sa place. Le drapeau est relu à
    /// chaque image : une partie chargée le rend après le réveil de la scène. Son collider s'efface pendant le trajet, et tant
    /// que le joueur occupe l'arrivée : il ne doit pousser personne dans l'anomalie.
    /// </summary>
    [RequireComponent(typeof(DialogueNPC), typeof(CapsuleCollider))]
    public sealed class RescuedNPC : MonoBehaviour
    {
        [Tooltip("Drapeau qui le libère.")]
        [SerializeField] string rescueFlag;
        [Tooltip("Où il arrive, au sol.")]
        [SerializeField] Transform safePoint;
        [Min(0.1f), Tooltip("Vitesse à laquelle il est tiré, en m/s.")]
        [SerializeField] float pullSpeed = 0.8f;
        [Tooltip("Layer du joueur, à qui il laisse la place.")]
        [SerializeField] LayerMask playerMask;

        CapsuleCollider _body;
        Vector3 _stuckAt;

        /// <summary>Vrai une fois arrivé au sec.</summary>
        public bool IsSafe { get; private set; }

        /// <summary>Configure le sauvetage (scripts de construction, tests).</summary>
        public void Setup(string flag, Transform point, LayerMask player)
        {
            rescueFlag = flag;
            safePoint = point;
            playerMask = player;
        }

        void Awake()
        {
            _body = GetComponent<CapsuleCollider>();
            _stuckAt = transform.position;
        }

        void Update()
        {
            if (safePoint == null) return;
            if (!DialogueFlags.IsSet(rescueFlag))
            {
                if (transform.position != _stuckAt) transform.position = _stuckAt;
                IsSafe = false;
                _body.enabled = true;
                return;
            }
            if (IsSafe && _body.enabled) return;

            transform.position = Vector3.MoveTowards(transform.position, safePoint.position, pullSpeed * Time.deltaTime);
            IsSafe = transform.position == safePoint.position;
            _body.enabled = IsSafe && !IsPlayerInTheWay();
        }

        bool IsPlayerInTheWay()
        {
            Vector3 center = transform.TransformPoint(_body.center);
            Vector3 half = Vector3.up * Mathf.Max(0f, _body.height * 0.5f - _body.radius);
            return Physics.CheckCapsule(center - half, center + half, _body.radius, playerMask, QueryTriggerInteraction.Ignore);
        }
    }
}
