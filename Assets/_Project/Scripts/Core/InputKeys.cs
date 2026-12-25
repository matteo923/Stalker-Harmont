using UnityEngine.InputSystem;

namespace Harmont.Core
{
    /// <summary>Nom des touches à afficher, lu dans les actions project-wide : il suit les réaffectations.</summary>
    public static class InputKeys
    {
        public const string Interact = "Player/Interact";

        const string KeyboardGroup = "Keyboard&Mouse";

        /// <summary>Touche clavier de l'action, selon la disposition (ex. « F ») ; vide si l'action manque.</summary>
        public static string Keyboard(string actionPath)
        {
            InputAction action = InputSystem.actions != null ? InputSystem.actions.FindAction(actionPath) : null;
            return action != null ? action.GetBindingDisplayString(group: KeyboardGroup) : string.Empty;
        }
    }
}
