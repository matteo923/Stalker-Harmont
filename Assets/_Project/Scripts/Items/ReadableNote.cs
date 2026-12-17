using Harmont.Core;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Publié quand le joueur demande à lire une note ; le panneau de lecture l'affiche.</summary>
    public readonly struct NoteReadRequested
    {
        public readonly NoteData note;

        public NoteReadRequested(NoteData note) => this.note = note;
    }

    /// <summary>Note posée dans le monde : Interact publie NoteReadRequested avec son NoteData.</summary>
    public sealed class ReadableNote : MonoBehaviour, IInteractable
    {
        [SerializeField] NoteData note;
        [SerializeField] string prompt = "Lire";

        public string Prompt => prompt;

        public bool CanInteract(GameObject interactor) => note != null;

        public void Interact(GameObject interactor)
        {
            if (note != null) EventBus.Publish(new NoteReadRequested(note));
        }
    }
}
