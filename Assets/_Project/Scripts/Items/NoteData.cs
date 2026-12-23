using UnityEngine;

namespace Harmont.Items
{
    /// <summary>Contenu d'une note lisible : titre, texte et, au besoin, enregistrement audio à écouter depuis le PDA.</summary>
    [CreateAssetMenu(menuName = "Harmont/Items/Note", fileName = "Note")]
    public sealed class NoteData : ScriptableObject
    {
        [SerializeField] string title;
        [SerializeField, TextArea(6, 20)] string text;
        [Tooltip("Enregistrement joint, lu depuis l'onglet Notes du PDA ; facultatif.")]
        [SerializeField] AudioLog recording;

        public string Title => title;
        public string Text => text;
        public AudioLog Recording => recording;
    }
}
