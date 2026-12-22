using NUnit.Framework;
using UnityEngine.InputSystem;

namespace Harmont.Tests
{
    /// <summary>
    /// Rend les tests PlayMode indépendants du premier plan de la fenêtre Unity : par défaut, l'Input System
    /// ignore clavier et souris quand l'éditeur n'a pas le focus (tests lancés en ligne de commande).
    /// Les réglages sont modifiés en place pendant toute la suite puis rétablis ; l'Input System restaure
    /// de toute façon ses réglages à la sortie du Play mode.
    /// </summary>
    [SetUpFixture]
    public sealed class InputFocusSetUpFixture
    {
        InputSettings.BackgroundBehavior _background;
        InputSettings.EditorInputBehaviorInPlayMode _editorBehavior;
        bool _changed;

        [OneTimeSetUp]
        public void IgnoreWindowFocus()
        {
            InputSettings settings = InputSystem.settings;
            _background = settings.backgroundBehavior;
            _editorBehavior = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _changed = true;
        }

        [OneTimeTearDown]
        public void RestoreSettings()
        {
            if (!_changed) return;
            InputSettings settings = InputSystem.settings;
            if (settings != null)
            {
                settings.backgroundBehavior = _background;
                settings.editorInputBehaviorInPlayMode = _editorBehavior;
            }
            _changed = false;
        }
    }
}
