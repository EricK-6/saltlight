using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Saltlight.Editor
{
    /// <summary>One-step builds, from the menu or with -executeMethod Saltlight.Editor.Builder.Web / .Mac.</summary>
    public static class Builder
    {
        [MenuItem("Saltlight/Build for the web")]
        public static void Web() => Build(BuildTarget.WebGL, "Builds/Web");

        [MenuItem("Saltlight/Build for Mac")]
        public static void Mac() => Build(BuildTarget.StandaloneOSX, "Builds/Mac/Saltlight.app");

        static void Build(BuildTarget target, string path)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ProjectSetup.ScenePath }, locationPathName = path, target = target });
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException($"{target} build failed with {report.summary.totalErrors} errors");
            Debug.Log($"Built {path}: {report.summary.totalSize / 1048576f:0.0} MB in {report.summary.totalTime.TotalSeconds:0} s");
        }
    }
}
