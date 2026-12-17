using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Objet avec lequel le joueur peut interagir (touche Interact).
    /// Implémenté par un composant ; trouvé via le collider visé (ou un parent).
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Texte de l'action affiché à l'écran (ex. « Ouvrir »).</summary>
        string Prompt { get; }

        /// <summary>Vrai si l'interaction est possible maintenant pour cet acteur.</summary>
        bool CanInteract(GameObject interactor);

        /// <summary>Exécute l'interaction.</summary>
        void Interact(GameObject interactor);
    }
}
