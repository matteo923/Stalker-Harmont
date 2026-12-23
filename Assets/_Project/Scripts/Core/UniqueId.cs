using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Identifiant stable d'un objet posé dans une scène, unique dans celle-ci : <see cref="WorldState"/> retrouve
    /// l'objet par lui au retour du joueur. Écrit par les scripts de construction (TestRoomBuilder.AssignUniqueIds) ;
    /// ajouté à la main, le composant tire un identifiant au hasard. Un objet créé en jeu n'en a pas.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UniqueId : MonoBehaviour
    {
        [Tooltip("Unique dans la scène ; à changer sur une copie.")]
        [SerializeField] string id;

        public string Id => id;

        void Awake() => WorldState.Register(this);

        void Reset() => id = System.Guid.NewGuid().ToString("N");
    }
}
