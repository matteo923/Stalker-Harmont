using System;
using System.Collections.Generic;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Cherche l'objet interactif visé : SphereCast (rayon 0,2 m, portée 2 m) depuis l'épaule vers le point sous le
    /// réticule (rayon de la caméra, décalée sur l'épaule, compté à partir de la hauteur du joueur), pour que les petits
    /// objets visés au réticule soient trouvés. Seul le premier obstacle compte, donc jamais à travers un mur.
    /// S'il porte plusieurs interactions, la première utilisable compte. Interact déclenche l'objet visé,
    /// puis publie <see cref="ObjectInteracted"/>.
    /// </summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;
        [Tooltip("Origine du lancer (hauteur d'épaule).")]
        [SerializeField] Transform origin;
        [Tooltip("Donne la direction du regard (caméra).")]
        [SerializeField] Transform viewReference;
        [SerializeField, Min(0.01f)] float radius = 0.2f;
        [SerializeField, Min(0.1f)] float range = 2f;
        [Tooltip("Layers testés (obstacles compris), sans celle du joueur.")]
        [SerializeField] LayerMask mask = ~0;

        readonly List<IInteractable> _candidates = new();
        Component _current;
        IInteractable _currentInteractable;

        /// <summary>Objet visé et utilisable maintenant, ou null.</summary>
        public IInteractable Current => _current != null ? _currentInteractable : null;

        /// <summary>Levé quand l'objet visé change (null = plus rien).</summary>
        public event Action<IInteractable> FocusChanged;

        void Awake()
        {
            if (origin == null) origin = transform;
        }

        void OnEnable()
        {
            if (input != null) input.InteractPressed += OnInteract;
        }

        void OnDisable()
        {
            if (input != null) input.InteractPressed -= OnInteract;
            SetFocus(null, null);
        }

        void Update()
        {
            // En pause (timeScale 0), rien n'est visé.
            if (Time.timeScale <= 0f || viewReference == null)
            {
                SetFocus(null, null);
                return;
            }

            Component found = null;
            IInteractable interactable = null;
            Vector3 start = origin.position;
            Vector3 direction = AimDirection(start);

            if (Physics.SphereCast(start, radius, direction, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore)
                && IsUnobstructed(start, hit))
            {
                hit.collider.GetComponentsInParent(false, _candidates);
                foreach (IInteractable target in _candidates)
                {
                    if (target is not Component candidate || !target.CanInteract(gameObject)) continue;
                    found = candidate;
                    interactable = target;
                    break;
                }
            }

            SetFocus(found, interactable);
        }

        /// <summary>
        /// Direction de l'épaule vers le point sous le réticule : rayon de la caméra repris au niveau de l'épaule
        /// (rien derrière le joueur ne compte) et prolongé de la portée ; à défaut, le regard caméra.
        /// </summary>
        Vector3 AimDirection(Vector3 start)
        {
            Vector3 forward = viewReference.forward;
            Vector3 rayStart = viewReference.position + forward * Vector3.Dot(start - viewReference.position, forward);
            float length = Vector3.Distance(rayStart, start) + range;
            Vector3 aimPoint = Physics.Raycast(rayStart, forward, out RaycastHit hit, length, mask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : rayStart + forward * length;
            Vector3 toAim = aimPoint - start;
            return toAim.sqrMagnitude > 1e-4f && Vector3.Dot(toAim, forward) > 0f ? toAim.normalized : forward;
        }

        /// <summary>Le centre du lancer voit le point touché sans autre collider entre les deux.</summary>
        bool IsUnobstructed(Vector3 start, RaycastHit hit)
        {
            if (!Physics.Linecast(start, hit.point, out RaycastHit block, mask, QueryTriggerInteraction.Ignore))
                return true;
            return block.collider == hit.collider;
        }

        void SetFocus(Component component, IInteractable interactable)
        {
            if (component == _current) return;
            _current = component;
            _currentInteractable = interactable;
            FocusChanged?.Invoke(Current);
        }

        void OnInteract()
        {
            IInteractable target = Current;
            if (target == null || !target.CanInteract(gameObject)) return;
            Component component = _current; // l'interaction peut changer la cible visée
            target.Interact(gameObject);
            EventBus.Publish(new ObjectInteracted(component));
        }
    }
}
