using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Harmont.Editor
{
    /// <summary>
    /// Déclare HarmontControls comme actions project-wide de l'Input System. Réexécutable.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class InputSetupBuilder
    {
        const string MenuPath = "Tools/Harmont/Setup Input";
        const string ActionsPath = "Assets/_Project/Settings/HarmontControls.inputactions";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            if (actions == null)
            {
                Debug.LogError($"[Harmont] Setup Input : {ActionsPath} introuvable.");
                return;
            }

            InputSystem.actions = actions;
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Setup Input : {ActionsPath} déclaré comme actions project-wide.");
        }
    }
}
