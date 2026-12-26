using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Trailer.Editor
{
    /// <summary>
    /// Menus du trailer. Build All : crée TrailerSettings s'il manque, reconstruit TrailerStalker.prefab, puis tous les plans (classes dérivées de
    /// <see cref="TrailerShotBuilder"/>, par ShotId). Play Shot : lance en Play le plan ouvert, sinon celui sélectionné
    /// dans le Project, sinon le premier.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class TrailerBuilder
    {
        const string BuildMenuPath = "Tools/Harmont/Trailer/Build All";
        const string PlayMenuPath = "Tools/Harmont/Trailer/Play Shot";
        const string SettingsParent = "Assets/_Project/ScriptableObjects";
        const string SettingsFolder = SettingsParent + "/Trailer";
        const string SettingsPath = SettingsFolder + "/TrailerSettings.asset";

        [MenuItem(BuildMenuPath)]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            CheckTypeNames(LoadOrCreateSettings());

            if (!TrailerStalkerBuilder.Build()) return;
            TrailerAudioBuilder.CreateMissingSounds();

            int built = 0;
            List<TrailerShotBuilder> shots = FindShots();
            foreach (TrailerShotBuilder shot in shots)
                if (shot.Build(SettingsPath)) built++;
            Debug.Log($"[Harmont] Trailer Build All : {built}/{shots.Count} plan(s) généré(s) dans {TrailerShotBuilder.SceneFolder}.");
        }

        [MenuItem(PlayMenuPath)]
        public static void PlayShot()
        {
            string path = FindShotToPlay();
            if (path == null)
            {
                Debug.LogError("[Harmont] Trailer Play Shot : aucun plan (Tools/Harmont/Trailer/Build All).");
                return;
            }

            if (SceneManager.sceneCount != 1 || SceneManager.GetActiveScene().path != path)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            }
            EditorApplication.EnterPlaymode();
        }

        [MenuItem(BuildMenuPath, true)]
        [MenuItem(PlayMenuPath, true)]
        static bool NotPlaying() => !EditorApplication.isPlayingOrWillChangePlaymode;

        static List<TrailerShotBuilder> FindShots() => TypeCache.GetTypesDerivedFrom<TrailerShotBuilder>()
            .Where(type => !type.IsAbstract)
            .Select(type => (TrailerShotBuilder)Activator.CreateInstance(type))
            .OrderBy(shot => shot.ShotId, StringComparer.Ordinal)
            .ToList();

        static string FindShotToPlay()
        {
            List<string> paths = FindShots().Select(shot => shot.ScenePath)
                .Where(path => AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null).ToList();
            string open = SceneManager.GetActiveScene().path;
            if (paths.Contains(open)) return open;
            string selected = AssetDatabase.GetAssetPath(Selection.activeObject);
            return paths.Contains(selected) ? selected : paths.FirstOrDefault();
        }

        static TrailerSettings LoadOrCreateSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<TrailerSettings>(SettingsPath);
            if (settings != null) return settings;

            if (!AssetDatabase.IsValidFolder(SettingsFolder))
                AssetDatabase.CreateFolder(SettingsParent, "Trailer");
            settings = ScriptableObject.CreateInstance<TrailerSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            return settings;
        }

        /// <summary>Un type renommé dans le jeu ne serait plus désactivé, sans autre signe : le signaler ici.</summary>
        static void CheckTypeNames(TrailerSettings settings)
        {
            var known = new HashSet<string>(TypeCache.GetTypesDerivedFrom<MonoBehaviour>().Select(type => type.Name));
            foreach (string name in settings.DisabledTypes)
                if (!known.Contains(name))
                    Debug.LogError($"[Harmont] Trailer : type « {name} » de {SettingsPath} inconnu.", settings);
        }
    }
}
