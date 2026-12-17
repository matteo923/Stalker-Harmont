using Harmont.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Harmont.UI
{
    /// <summary>
    /// Affiche « E — &lt;Prompt&gt; » tant que le joueur vise un objet interactif utilisable.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class InteractionPrompt : MonoBehaviour
    {
        [Tooltip("Interacteur du joueur ; cherché dans la scène s'il est vide.")]
        [SerializeField] PlayerInteractor interactor;
        [Tooltip("Format du texte ; {0} = prompt de l'objet.")]
        [SerializeField] string format = "E — {0}";

        Text _text;
        string _shownPrompt;

        void Awake()
        {
            _text = GetComponent<Text>();
            _text.enabled = false;
        }

        void Start()
        {
            if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractor>();
        }

        void LateUpdate()
        {
            // Lu à chaque frame : le prompt d'un objet peut changer (ex. Ouvrir / Fermer).
            string prompt = interactor != null && interactor.isActiveAndEnabled ? interactor.Current?.Prompt : null;
            bool visible = !string.IsNullOrEmpty(prompt);

            if (visible && prompt != _shownPrompt)
            {
                _shownPrompt = prompt;
                _text.text = string.Format(format, prompt);
            }
            if (_text.enabled != visible) _text.enabled = visible;
        }
    }
}
