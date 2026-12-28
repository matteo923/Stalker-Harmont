using Harmont.World;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Crée ScriptableObjects/Rendering/WorldViewConfig.asset (portée de la vue et brouillard du monde ouvert) aux
    /// valeurs par défaut de la classe. Réexécutable : un asset existant garde ses réglages.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class WorldViewBuilder
    {
        const string MenuPath = "Tools/Harmont/Build World View";
        const string Folder = "Assets/_Project/ScriptableObjects/Rendering";
        public const string ConfigPath = Folder + "/WorldViewConfig.asset";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            TestRoomBuilder.EnsureFolder(Folder);
            if (AssetDatabase.LoadAssetAtPath<WorldViewConfig>(ConfigPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<WorldViewConfig>(), ConfigPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build World View : {ConfigPath}.");
        }
    }
}
