using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Contenu d'une note lisible : titre et texte.</summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Note", fileName = "Note")]
    public sealed class NoteData : ScriptableObject
    {
        [SerializeField] string title;
        [SerializeField, TextArea(6, 20)] string text;

        public string Title => title;
        public string Text => text;
    }
}
