using System;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Build local pour l'OS courant dans Builds/Harmont_&lt;sprint&gt;/.
    /// Menu Tools/Harmont/Build Local, ou en ligne de commande :
    /// <c>Unity -batchmode -quit -projectPath . -executeMethod Harmont.Editor.BuildScript.BuildFromCommandLine [-sprint S02]</c>
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BuildScript
    {
        const string MenuPath = "Tools/Harmont/Build Local";
        const string BuildsFolder = "Builds";
        const string BuildPrefix = "Harmont";
        const string DefaultSprint = "S04";
        const string SprintArgument = "-sprint";

        /// <summary>Scènes du build, la première est chargée au démarrage.</summary>
        static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/AnomalyField.unity",
            "Assets/_Project/Scenes/TestRoom.unity",
        };

        [MenuItem(MenuPath)]
        static void BuildFromMenu()
        {
            BuildReport report = Build(DefaultSprint);
            if (report.summary.result == BuildResult.Succeeded)
                EditorUtility.RevealInFinder(report.summary.outputPath);
        }

        /// <summary>Point d'entrée -executeMethod ; code de sortie 0 si le build réussit, 1 sinon.</summary>
        public static void BuildFromCommandLine()
        {
            BuildReport report = Build(ReadSprintArgument() ?? DefaultSprint);
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Construit le joueur pour l'OS de l'éditeur et renvoie le rapport.</summary>
        public static BuildReport Build(string sprint)
        {
            foreach (string scene in Scenes)
            {
                if (!File.Exists(scene))
                    throw new FileNotFoundException($"[BuildScript] Scène introuvable : {scene}", scene);
            }

            BuildTarget target = CurrentStandaloneTarget();
            string folder = Path.Combine(BuildsFolder, $"{BuildPrefix}_{sprint}");
            string output = Path.Combine(folder, BuildPrefix + ExecutableExtension(target));

            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = output,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log($"[BuildScript] Build {target} réussi : {summary.outputPath} " +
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
    }
}
