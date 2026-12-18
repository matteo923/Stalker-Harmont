using UnityEngine;

namespace Harmont.Places
{
    /// <summary>
    /// Nom d'un lieu affiché dans le monde (enseigne, panneau). Le texte se change dans l'asset :
    /// les enseignes qui le lisent (NeonSign) se reconstruisent, en Editor comme en jeu.
    /// </summary>
    [CreateAssetMenu(menuName = "Harmont/Places/Place Name", fileName = "PlaceName")]
    public sealed class PlaceNameData : ScriptableObject
    {
        [SerializeField, Tooltip("Texte affiché, par exemple sur l'enseigne néon.")]
        string displayName = "";

        public string DisplayName => displayName ?? string.Empty;

        /// <summary>Levé quand l'asset est modifié dans l'Editor (inspecteur, SerializedObject).</summary>
        public event System.Action Changed;

        void OnValidate() => Changed?.Invoke();
    }
}
