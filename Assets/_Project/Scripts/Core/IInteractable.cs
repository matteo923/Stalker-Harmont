using UnityEngine;

namespace Harmont.Core
{
    /// <summary>Publié après chaque interaction du joueur, même restée sans effet (porte verrouillée, inventaire plein).</summary>
    public readonly struct ObjectInteracted
    {
        /// <summary>Composant <see cref="IInteractable"/> actionné.</summary>
        public readonly Component target;

        public ObjectInteracted(Component target) => this.target = target;
    }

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
