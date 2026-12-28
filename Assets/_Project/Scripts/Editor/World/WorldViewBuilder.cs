using Harmont.World;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Crée dans ScriptableObjects/Rendering WorldViewConfig.asset (portée de la vue et brouillard du monde ouvert) et
    /// WorldClockConfig.asset (journée et couleurs du ciel) aux valeurs par défaut des classes. Réexécutable : un asset
    /// existant garde ses réglages.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class WorldViewBuilder
    {
        const string MenuPath = "Tools/Harmont/Build World View";
        const string Folder = "Assets/_Project/ScriptableObjects/Rendering";
        public const string ConfigPath = Folder + "/WorldViewConfig.asset";
        public const string ClockConfigPath = Folder + "/WorldClockConfig.asset";

        [MenuItem(MenuPath)]
        public static void Run()
        {
            TestRoomBuilder.EnsureFolder(Folder);
            CreateIfMissing<WorldViewConfig>(ConfigPath);
            CreateIfMissing<WorldClockConfig>(ClockConfigPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build World View : {ConfigPath}, {ClockConfigPath}.");
        }

        static void CreateIfMissing<T>(string path) where T : ScriptableObject
        {
            if (AssetDatabase.LoadAssetAtPath<T>(path) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
        }
    }
}
