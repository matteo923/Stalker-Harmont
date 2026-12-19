using System;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Build local pour l'OS courant dans Builds/Harmont_&lt;sprint&gt;/ (build de développement :
    /// Builds/Harmont_&lt;sprint&gt;_Dev/). Menus Tools/Harmont/Build Local et Build Local (Dev), ou en ligne de commande :
    /// <c>Unity -batchmode -quit -projectPath . -executeMethod Harmont.Editor.BuildScript.BuildFromCommandLine [-sprint S02] [-development]</c>
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BuildScript
    {
        const string MenuPath = "Tools/Harmont/Build Local";
        const string DevMenuPath = "Tools/Harmont/Build Local (Dev)";
        const string BuildsFolder = "Builds";
        const string BuildPrefix = "Harmont";
        const string DevSuffix = "_Dev";
        const string DefaultSprint = "S08";
        const string SprintArgument = "-sprint";
        const string DevelopmentArgument = "-development";

        /// <summary>Scènes du build, la première est chargée au démarrage.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> SceneList => Scenes;

        static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/Harmont_Street.unity",
            "Assets/_Project/Scenes/AnomalyField.unity",
            "Assets/_Project/Scenes/TestRoom.unity",
            "Assets/_Project/Scenes/Dev_Look.unity",
        };

        [MenuItem(MenuPath)]
        static void BuildFromMenu() => BuildAndReveal(false);

        [MenuItem(DevMenuPath)]
        static void BuildDevFromMenu() => BuildAndReveal(true);

        static void BuildAndReveal(bool development)
        {
            BuildReport report = Build(DefaultSprint, development);
            if (report.summary.result == BuildResult.Succeeded)
                EditorUtility.RevealInFinder(report.summary.outputPath);
        }

        /// <summary>Point d'entrée -executeMethod ; code de sortie 0 si le build réussit, 1 sinon.</summary>
        public static void BuildFromCommandLine()
        {
            BuildReport report = Build(ReadSprintArgument() ?? DefaultSprint, HasArgument(DevelopmentArgument));
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Construit le joueur normal pour l'OS de l'éditeur et renvoie le rapport.</summary>
        public static BuildReport Build(string sprint) => Build(sprint, false);

        /// <summary>
        /// Construit le joueur pour l'OS de l'éditeur et renvoie le rapport. En développement
        /// (BuildOptions.Development, Debug.isDebugBuild vrai), écrit dans un dossier _Dev séparé.
        /// </summary>
        public static BuildReport Build(string sprint, bool development)
        {
            foreach (string scene in Scenes)
            {
                if (!File.Exists(scene))
                    throw new FileNotFoundException($"[BuildScript] Scène introuvable : {scene}", scene);
            }

            BuildTarget target = CurrentStandaloneTarget();
            string folder = Path.Combine(BuildsFolder, $"{BuildPrefix}_{sprint}{(development ? DevSuffix : "")}");
            string output = Path.Combine(folder, BuildPrefix + ExecutableExtension(target));

            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = output,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log($"[BuildScript] Build {target}{(development ? " (Dev)" : "")} réussi : {summary.outputPath} " +
                          $"({summary.totalSize / (1024 * 1024)} Mo, {summary.totalTime.TotalSeconds:0} s)");
            else
                Debug.LogError($"[BuildScript] Build {target} échoué : {summary.result}, {summary.totalErrors} erreur(s)");
            return report;
        }

        static BuildTarget CurrentStandaloneTarget()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor: return BuildTarget.StandaloneWindows64;
                case RuntimePlatform.OSXEditor: return BuildTarget.StandaloneOSX;
                case RuntimePlatform.LinuxEditor: return BuildTarget.StandaloneLinux64;
                default: throw new PlatformNotSupportedException($"[BuildScript] OS non géré : {Application.platform}");
            }
        }

        static string ExecutableExtension(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows64: return ".exe";
                case BuildTarget.StandaloneOSX: return ".app";
                default: return ".x86_64";
            }
        }

        static string ReadSprintArgument()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], SprintArgument, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        static bool HasArgument(string name)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
