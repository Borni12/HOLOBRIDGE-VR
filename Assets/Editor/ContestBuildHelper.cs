using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HoloBridge.EditorTools
{
    /// <summary>
    /// ContestBuildHelper - 1-click Standalone Windows (.exe) exporter for IEEE VR 2027 3DUI Contest.
    /// </summary>
    public static class ContestBuildHelper
    {
        [MenuItem("HoloBridge/Build Windows Standalone (.exe) for Contest")]
        public static void BuildWindowsStandalone()
        {
            string buildDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "HoloBridge_Win64"));
            Directory.CreateDirectory(buildDir);
            string exePath = Path.Combine(buildDir, "HoloBridge_SpacePeel.exe");

            string[] scenes = { "Assets/Scenes/SampleScene.unity" };
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[ContestBuildHelper] Succeeded! Output: {exePath} ({report.summary.totalSize / (1024 * 1024)} MB)");
                EditorUtility.RevealInFinder(exePath);
            }
            else
            {
                Debug.LogError($"[ContestBuildHelper] Build failed: {report.summary.result}");
            }
        }
    }
}
