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
    /// <c>Unity -batchmode -quit -projectPath . -executeMethod Harmont.Editor.BuildScript.BuildFromCommandLine [-sprint S02] [-development] [-startScene Test_Visitor]</c>
    /// <c>-startScene</c> (ou les menus Build Visitor Test (Dev), Build Stalker Test (Dev), Build Combat Test (Dev) et Build World Test Player (Dev)) place une scène de la liste en tête, le temps de ce build
    /// seulement, dans Builds/Harmont_&lt;sprint&gt;[_Dev]_&lt;scène&gt;/.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BuildScript
    {
        const string MenuPath = "Tools/Harmont/Build Local";
        const string DevMenuPath = "Tools/Harmont/Build Local (Dev)";
        const string BuildsFolder = "Builds";
        const string BuildPrefix = "Harmont";
        const string DevSuffix = "_Dev";
        const string DefaultSprint = "S18";
        const string SprintArgument = "-sprint";
        const string DevelopmentArgument = "-development";
        const string StartSceneArgument = "-startScene";
        const string VisitorTestMenuPath = "Tools/Harmont/Build Visitor Test (Dev)";
        const string VisitorTestScene = "Test_Visitor";
        const string StalkerTestMenuPath = "Tools/Harmont/Build Stalker Test (Dev)";
        const string StalkerTestScene = "Test_Stalkers";
        const string CombatTestMenuPath = "Tools/Harmont/Build Combat Test (Dev)";
        const string CombatTestScene = "Test_Combat";
        const string WorldTestMenuPath = "Tools/Harmont/Build World Test Player (Dev)";

        /// <summary>Scènes du build, la première est chargée au démarrage.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> SceneList => Scenes;

        /// <summary>Les scènes du jeu et de test, puis les cellules du monde, chargées par le CellStreamer.</summary>
        static readonly string[] Scenes = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Concat(new[]
        {
            "Assets/_Project/Scenes/Harmont_Street.unity",
            "Assets/_Project/Scenes/Hub_BarBorscht.unity",
            "Assets/_Project/Scenes/S1_IndustrialDump.unity",
            "Assets/_Project/Scenes/TestRoom.unity",
            "Assets/_Project/Scenes/Dev_Look.unity",
            "Assets/_Project/Scenes/Dev_TextureLab.unity",
            "Assets/_Project/Scenes/Test_Visitor.unity",
            "Assets/_Project/Scenes/Test_Stalkers.unity",
            "Assets/_Project/Scenes/Test_Combat.unity",
            WorldTestBuilder.ScenePath,
        }, WorldTerrainBuilder.CellScenePaths()));

        [MenuItem(MenuPath)]
        static void BuildFromMenu() => BuildAndReveal(false);

        [MenuItem(DevMenuPath)]
        static void BuildDevFromMenu() => BuildAndReveal(true);

        [MenuItem(VisitorTestMenuPath)]
        static void BuildVisitorTestFromMenu() => BuildAndReveal(true, VisitorTestScene);

        [MenuItem(StalkerTestMenuPath)]
        static void BuildStalkerTestFromMenu() => BuildAndReveal(true, StalkerTestScene);

        [MenuItem(CombatTestMenuPath)]
        static void BuildCombatTestFromMenu() => BuildAndReveal(true, CombatTestScene);

        [MenuItem(WorldTestMenuPath)]
        static void BuildWorldTestFromMenu() => BuildAndReveal(true, WorldTestBuilder.SceneName);

        static void BuildAndReveal(bool development, string startScene = null)
        {
            BuildReport report = Build(DefaultSprint, development, startScene);
            if (report.summary.result == BuildResult.Succeeded)
                EditorUtility.RevealInFinder(report.summary.outputPath);
        }

        /// <summary>Point d'entrée -executeMethod ; code de sortie 0 si le build réussit, 1 sinon.</summary>
        public static void BuildFromCommandLine()
        {
            BuildReport report = Build(ReadArgument(SprintArgument) ?? DefaultSprint, HasArgument(DevelopmentArgument),
                ReadArgument(StartSceneArgument));
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Construit le joueur normal pour l'OS de l'éditeur et renvoie le rapport.</summary>
        public static BuildReport Build(string sprint) => Build(sprint, false);

        /// <summary>
        /// Construit le joueur pour l'OS de l'éditeur et renvoie le rapport. En développement
        /// (BuildOptions.Development, Debug.isDebugBuild vrai), écrit dans un dossier _Dev séparé.
        /// </summary>
        public static BuildReport Build(string sprint, bool development) => Build(sprint, development, null);

        /// <summary>
        /// Comme <see cref="Build(string, bool)"/>, avec <paramref name="startScene"/> (nom d'une scène de la liste)
        /// chargée au démarrage pour ce build seulement ; dossier de sortie suffixé du nom de la scène.
        /// </summary>
        public static BuildReport Build(string sprint, bool development, string startScene)
        {
            foreach (string scene in Scenes)
            {
                if (!File.Exists(scene))
                    throw new FileNotFoundException($"[BuildScript] Scène introuvable : {scene}", scene);
            }

            string[] scenes = OrderScenes(startScene);
            BuildTarget target = CurrentStandaloneTarget();
            string suffix = (development ? DevSuffix : "") + (string.IsNullOrEmpty(startScene) ? "" : "_" + startScene);
            string folder = Path.Combine(BuildsFolder, $"{BuildPrefix}_{sprint}{suffix}");
            string output = Path.Combine(folder, BuildPrefix + ExecutableExtension(target));

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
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

        /// <summary>Liste des scènes, <paramref name="startScene"/> (nom sans extension) déplacée en tête.</summary>
        static string[] OrderScenes(string startScene)
        {
            var scenes = new System.Collections.Generic.List<string>(Scenes);
            if (string.IsNullOrEmpty(startScene)) return scenes.ToArray();
            int index = scenes.FindIndex(s => string.Equals(Path.GetFileNameWithoutExtension(s), startScene,
                StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                throw new ArgumentException($"[BuildScript] Scène de départ absente de la liste : {startScene}", nameof(startScene));
            string first = scenes[index];
            scenes.RemoveAt(index);
            scenes.Insert(0, first);
            return scenes.ToArray();
        }

        static string ReadArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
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
