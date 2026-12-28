using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// À poser sur tout objet d'une cellule dont l'état doit survivre à son déchargement. Il apporte le
    /// <see cref="UniqueId"/> qui enregistre l'objet dans le <see cref="WorldState"/> de sa cellule : ramassage, contenu,
    /// porte et mort sont alors retenus sans autre réglage.
    /// Pour ce que l'objet ne montre pas de lui-même (rencontre jouée, anomalie déjouée), appeler <see cref="Resolve"/>.
    /// L'objet reste en place : à son script de lire <see cref="IsResolved"/> dans Start, l'état étant rendu avant.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UniqueId))]
    public sealed class CellStateTag : MonoBehaviour
    {
        /// <summary>Rencontre jouée ou anomalie déjouée, maintenant ou lors d'une visite précédente.</summary>
        public bool IsResolved { get; private set; }

        /// <summary>Marque la rencontre comme jouée ou l'anomalie comme déjouée, pour le reste de la partie.</summary>
        public void Resolve() => IsResolved = true;
    }
}
