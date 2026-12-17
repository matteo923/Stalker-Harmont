using System;
using Harmont.Core;
using UnityEngine;

namespace Harmont.Player
{
    /// <summary>
    /// Cherche l'objet interactif visé : SphereCast (rayon 0,2 m, portée 2 m) depuis l'épaule selon le regard caméra.
    /// Seul le premier obstacle compte, donc jamais à travers un mur. Interact déclenche l'objet visé.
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
            Vector3 direction = viewReference.forward;

            if (Physics.SphereCast(start, radius, direction, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<IInteractable>() is Component candidate
                && IsUnobstructed(start, hit))
            {
                var target = (IInteractable)candidate;
                if (target.CanInteract(gameObject))
                {
                    found = candidate;
                    interactable = target;
                }
            }

            SetFocus(found, interactable);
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
            if (target != null && target.CanInteract(gameObject))
                target.Interact(gameObject);
        }
    }
}
