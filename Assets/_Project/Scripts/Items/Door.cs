using Harmont.Core;
using Harmont.Quests;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>État d'une porte, gardé d'une visite à l'autre de sa scène.</summary>
    public readonly struct DoorState
    {
        public readonly bool open, locked;
        /// <summary>Angle visé par le battant (degrés) : son signe donne le côté.</summary>
        public readonly float angle;

        public DoorState(bool open, bool locked, float angle)
        {
            this.open = open;
            this.locked = locked;
            this.angle = angle;
        }
    }

    /// <summary>
    /// Porte battante qui pivote sur le côté (charnière). S'ouvre à l'opposé de celui qui interagit,
    /// se ferme, peut être verrouillée, par <see cref="Lock"/> ou tant que <see cref="requiredQuest"/> n'a pas commencé. Le battant n'avance jamais dans un CharacterController :
    /// s'il le toucherait au pas suivant, il attend sur place (le joueur ne peut pas être coincé).
    /// </summary>
    public sealed class Door : MonoBehaviour, IInteractable
    {
        [Tooltip("Transform qui tourne autour de son axe Y local (placé sur la charnière). Porte un Rigidbody cinématique.")]
        [SerializeField] Transform hinge;
        [Tooltip("Collider du battant, enfant de la charnière (sans rotation locale).")]
        [SerializeField] BoxCollider leaf;

        [SerializeField, Range(10f, 170f)] float openAngle = 95f;
        [Tooltip("Vitesse de rotation, en degrés par seconde.")]
        [SerializeField, Min(1f)] float speed = 140f;
        [Tooltip("Marge autour du battant pour le test de blocage (m).")]
        [SerializeField, Min(0f)] float clearance = 0.03f;
        [SerializeField] bool locked;
        [Tooltip("Quête à avoir commencée pour ouvrir (même finie) ; vide : aucune.")]
        [SerializeField] QuestData requiredQuest;

        [SerializeField] string openPrompt = "Ouvrir";
        [SerializeField] string closePrompt = "Fermer";
        [SerializeField] string lockedPrompt = "Verrouillée";

        readonly Collider[] _overlap = new Collider[16];

        Rigidbody _body;
        Quaternion _closedLocal;
        float _angle;
        float _target;
        bool _open;

        public bool IsOpen => _open;
        /// <summary>Verrouillée, ou quête exigée pas encore commencée.</summary>
        public bool IsLocked => locked || requiredQuest != null && QuestManager.GetStatus(requiredQuest) == QuestStatus.NotStarted;

        public string Prompt => IsLocked ? lockedPrompt : (_open ? closePrompt : openPrompt);

        void Awake()
        {
            if (hinge == null) hinge = transform;
            _closedLocal = hinge.localRotation;
            _body = hinge.GetComponent<Rigidbody>();
            if (_body != null)
            {
                _body.isKinematic = true;
                _body.interpolation = RigidbodyInterpolation.Interpolate;
            }
        }

        public bool CanInteract(GameObject interactor) => isActiveAndEnabled;

        public void Interact(GameObject interactor)
        {
            if (IsLocked) return;
            if (_open) Close();
            else Open(interactor != null ? interactor.transform.position : (Vector3?)null);
        }

        /// <summary>Ouvre la porte du côté par défaut (sens positif). Sans effet si verrouillée.</summary>
        public void Open() => Open(null);

        /// <summary>Ferme la porte. Le battant patiente si quelqu'un est sur sa trajectoire.</summary>
        public void Close()
        {
            _open = false;
            _target = 0f;
        }

        /// <summary>Verrouille la porte (seulement si elle est fermée ; renvoie vrai si verrouillée).</summary>
        public bool Lock()
        {
            if (_open || !Mathf.Approximately(_angle, 0f)) return false;
            locked = true;
            return true;
        }

        public void Unlock() => locked = false;

        public DoorState CaptureState() => new(_open, locked, _target);

        /// <summary>Remet la porte dans cet état, d'un coup : un mouvement en cours est terminé.</summary>
        public void RestoreState(in DoorState state)
        {
            _open = state.open;
            locked = state.locked;
            _angle = _target = state.angle;
            hinge.localRotation = _closedLocal * Quaternion.Euler(0f, _angle, 0f);
            if (_body != null) _body.rotation = hinge.rotation;
        }

        void Open(Vector3? awayFrom)
        {
            if (IsLocked) return;
            float sign = 1f;
            if (awayFrom.HasValue)
            {
                // Le battant s'étend selon +X de la charnière : une rotation positive l'envoie vers -Z.
                Vector3 local = Quaternion.Inverse(HingeParentRotation * _closedLocal) * (awayFrom.Value - hinge.position);
                sign = local.z >= 0f ? 1f : -1f;
            }
            _open = true;
            _target = sign * openAngle;
        }

        void FixedUpdate()
        {
            if (Mathf.Approximately(_angle, _target)) return;

            float next = Mathf.MoveTowards(_angle, _target, speed * Time.fixedDeltaTime);
            Quaternion rotation = HingeParentRotation * _closedLocal * Quaternion.Euler(0f, next, 0f);
            if (WouldHitCharacter(rotation)) return;

            _angle = next;
            if (_body != null) _body.MoveRotation(rotation);
            else hinge.rotation = rotation;
        }

        Quaternion HingeParentRotation => hinge.parent != null ? hinge.parent.rotation : Quaternion.identity;

        /// <summary>Vrai si le battant, à cette rotation de charnière, chevaucherait un personnage.</summary>
        bool WouldHitCharacter(Quaternion hingeRotation)
        {
            if (leaf == null) return false;

            Transform t = leaf.transform;
            Vector3 scale = t.lossyScale;
            Vector3 localCenter = t.localPosition + Vector3.Scale(leaf.center, t.localScale);
            Vector3 center = hinge.position + hingeRotation * localCenter;
            Vector3 half = Vector3.Scale(leaf.size, scale) * 0.5f + Vector3.one * clearance;

            int count = Physics.OverlapBoxNonAlloc(center, half, _overlap, hingeRotation * t.localRotation,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider other = _overlap[i];
                if (other == leaf) continue;
                if (other is CharacterController) return true;
                Rigidbody rb = other.attachedRigidbody;
                if (rb != null && !rb.isKinematic && rb != _body) return true;
            }
            return false;
        }
    }
}
