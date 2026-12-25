using UnityEngine;
using UnityEngine.Playables;

namespace Harmont.Trailer
{
    /// <summary>Action d'essai : écrit dans la Console le texte reçu et l'instant du plan.</summary>
    public sealed class TrailerLogAction : MonoBehaviour, ITrailerAction
    {
        [SerializeField] PlayableDirector director;

        public void Trigger(string argument) =>
            Debug.Log($"[Harmont] Trailer : action « {argument} » à {(director != null ? director.time : 0d):F2} s.", this);
    }
}
