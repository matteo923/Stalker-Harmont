using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Sur le joueur : tout objet qui contient des notes (<see cref="ItemData.Notes"/>) les verse dans le
    /// <see cref="NoteArchive"/> dès qu'il entre dans l'inventaire ; elles se lisent et s'écoutent dans le PDA,
    /// même une fois l'objet remis à quelqu'un.
    /// </summary>
    public sealed class ItemNoteArchiver : MonoBehaviour
    {
        InventoryManager _inventory;

        // En Start : l'inventaire est ajouté au joueur par la scène.
        void Start()
        {
            _inventory = GetComponent<InventoryManager>();
            if (_inventory == null) return;
            _inventory.OnChanged += Archive;
            Archive();
        }

        void OnDestroy()
        {
            if (_inventory != null) _inventory.OnChanged -= Archive;
        }

        void Archive()
        {
            foreach (InventoryStack stack in _inventory.Stacks)
                foreach (NoteData note in stack.Item.Notes) NoteArchive.Add(note);
        }
    }
}
