using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace K8sAR.EditorTools
{
    /// <summary>Windows standalone build. Menu: K8s AR > Build Windows. CLI: -executeMethod K8sAR.EditorTools.BuildScript.BuildWindows</summary>
    public static class BuildScript
    {
        public const string OutputPath = "Builds/Windows/K8sARExplorer.exe";

        [MenuItem("K8s AR/Build Windows (x64)")]
        public static void BuildWindows()
        {
            ProjectSetup.ApplyPlayerSettings();
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = OutputPathFromArgs(),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[K8sAR] Build {s.result}: {s.outputPath} ({s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors)");
            if (Application.isBatchMode && s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        /// <summary>CLI override: -buildOutput path\to\App.exe (default <see cref="OutputPath"/>).</summary>
        static string OutputPathFromArgs()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-buildOutput") return args[i + 1];
            return OutputPath;
        }
    }
}
