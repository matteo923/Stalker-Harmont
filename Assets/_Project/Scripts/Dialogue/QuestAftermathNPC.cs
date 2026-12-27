using Harmont.AI;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Dialogue
{
    /// <summary>
    /// Suites d'une quête pour un habitué, lues dans les <see cref="DialogueFlags"/> :
    /// <list type="bullet">
    /// <item><see cref="leaveFlag"/> : il part. Posé pendant une conversation avec lui, il marche jusqu'à <see cref="exit"/>
    /// puis disparaît ; déjà posé à l'arrivée du joueur, il n'est plus là.</item>
    /// <item><see cref="waitFlag"/> : du temps doit passer. À la visite suivante, <see cref="laterFlag"/> est posé.</item>
    /// </list>
    /// Les drapeaux sont relus à chaque image : une partie chargée les rend après le réveil de la scène.
    /// </summary>
    [RequireComponent(typeof(DialogueNPC))]
    public sealed class QuestAftermathNPC : MonoBehaviour
    {
        [Tooltip("Drapeau qui le fait partir pour de bon.")]
        [SerializeField] string leaveFlag;
        [Tooltip("Drapeau dont la suite attend la prochaine visite.")]
        [SerializeField] string waitFlag;
        [Tooltip("Drapeau posé à la visite qui suit waitFlag.")]
        [SerializeField] string laterFlag;
        [Tooltip("Sortie, au sol. Vide : il disparaît sur place.")]
        [SerializeField] Transform exit;
        [Tooltip("Marche vers la sortie ; désactivée, comme son NavMeshAgent, jusqu'au départ.")]
        [SerializeField] NPCLocomotion locomotion;
        [Min(1f), Tooltip("Durée maximale de la marche, en secondes : au-delà, il disparaît où il est.")]
        [SerializeField] float leaveTimeout = 15f;

        DialogueNPC _npc;
        bool _talking, _settledThisVisit;
        float _leaveUntil;

        /// <summary>Vrai pendant sa marche vers la sortie.</summary>
        public bool IsLeaving { get; private set; }

        void Awake() => _npc = GetComponent<DialogueNPC>();

        void OnEnable()
        {
            EventBus.Subscribe<DialogueRequested>(OnDialogueRequested);
            EventBus.Subscribe<DialogueEnded>(OnDialogueEnded);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<DialogueRequested>(OnDialogueRequested);
            EventBus.Unsubscribe<DialogueEnded>(OnDialogueEnded);
        }

        void OnDialogueRequested(DialogueRequested evt)
        {
            if (evt.npc == _npc) _talking = true;
        }

        // Même interrompu : le choix qui a posé le drapeau est fait.
        void OnDialogueEnded(DialogueEnded evt)
        {
            if (!_talking) return;
            _talking = false;
            if (evt.npc != _npc) return;
            if (DialogueFlags.IsSet(leaveFlag)) Leave();
            else if (DialogueFlags.IsSet(waitFlag) && !DialogueFlags.IsSet(laterFlag)) _settledThisVisit = true;
        }

        void Update()
        {
            if (IsLeaving)
            {
                if (!locomotion.IsMoving || Time.time >= _leaveUntil) gameObject.SetActive(false);
                return;
            }
            if (_talking) return;
            if (DialogueFlags.IsSet(leaveFlag)) gameObject.SetActive(false);
            else if (!_settledThisVisit && DialogueFlags.IsSet(waitFlag)) DialogueFlags.Set(laterFlag);
        }

        void Leave()
        {
            _npc.enabled = false; // plus rien à lui dire, et il ne se tourne plus vers le joueur
            if (TryGetComponent(out Collider body)) body.enabled = false; // ne bouscule ni ne bloque personne
            if (locomotion != null && exit != null)
            {
                locomotion.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = true;
                locomotion.enabled = true;
                IsLeaving = locomotion.MoveTo(exit.position);
                _leaveUntil = Time.time + leaveTimeout;
            }
            if (!IsLeaving) gameObject.SetActive(false);
        }
    }
}
