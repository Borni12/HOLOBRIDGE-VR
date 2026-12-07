using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HoloBridge.EditorTools
{
    /// <summary>
    /// UnityStatusExporter - Exports a remote diagnostic report (UNITY_STATUS.md)
    /// for Mac/GitHub inspection: active scene hierarchy, missing script checks,
    /// C# script inventory, OpenXR/Build Target settings, and compile status.
    /// </summary>
    public static class UnityStatusExporter
    {
        [MenuItem("HoloBridge/Export Unity Status Report")]
        public static void ExportStatus()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outPath = Path.Combine(projectRoot, "UNITY_STATUS.md");

            var sb = new StringBuilder();
            sb.AppendLine("# Unity Diagnostic Status Report (`UNITY_STATUS.md`)");
            sb.AppendLine();
            sb.AppendLine($"- **Generated (UTC):** `{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC`");
            sb.AppendLine($"- **Unity Version:** `{Application.unityVersion}`");
            sb.AppendLine($"- **Active Build Target:** `{EditorUserBuildSettings.activeBuildTarget}` (`{EditorUserBuildSettings.selectedBuildTargetGroup}`)");
            sb.AppendLine($"- **Script Compilation Failed:** `{(EditorUtility.scriptCompilationFailed ? "YES (ERRORS PRESENT)" : "NO (0 Compile Errors)")}`");

            // Check OpenXR package presence
            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            bool hasOpenXR = File.Exists(manifestPath) && File.ReadAllText(manifestPath).Contains("com.unity.xr.openxr");
            sb.AppendLine($"- **OpenXR Package (`com.unity.xr.openxr`):** `{(hasOpenXR ? "Installed" : "Not Found")}`");
            sb.AppendLine();

            // Active Scene & Hierarchy
            Scene activeScene = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(activeScene.path))
            {
                string samplePath = "Assets/Scenes/SampleScene.unity";
                if (File.Exists(Path.Combine(projectRoot, samplePath)))
                {
                    activeScene = EditorSceneManager.OpenScene(samplePath, OpenSceneMode.Single);
                }
            }

            sb.AppendLine($"## Active Scene: `{activeScene.path}`");
            sb.AppendLine();

            int missingScriptTotal = 0;
            sb.AppendLine("### Scene GameObject Hierarchy");
            sb.AppendLine("```text");
            if (activeScene.IsValid())
            {
                foreach (var root in activeScene.GetRootGameObjects())
                {
                    AppendHierarchy(root.transform, 0, sb, ref missingScriptTotal);
                }
            }
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine($"- **Missing Script References in Scene:** `{missingScriptTotal}`");
            sb.AppendLine();

            // C# Scripts Inventory in Assets/Scripts
            sb.AppendLine("## C# Scripts in `Assets/Scripts/`");
            sb.AppendLine();
            string scriptsDir = Path.Combine(Application.dataPath, "Scripts");
            if (Directory.Exists(scriptsDir))
            {
                string[] csFiles = Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories);
                Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);
                sb.AppendLine($"Total custom scripts: **{csFiles.Length}**");
                sb.AppendLine();
                foreach (var f in csFiles)
                {
                    string rel = "Assets" + f.Substring(Application.dataPath.Length).Replace('\\', '/');
                    sb.AppendLine($"- `{rel}`");
                }
            }

            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[UnityStatusExporter] Exported UNITY_STATUS.md to {outPath}");
        }

        private static void AppendHierarchy(Transform t, int depth, StringBuilder sb, ref int missingCount)
        {
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            missingCount += missing;
            string indent = new string(' ', depth * 2);
            string missingTag = missing > 0 ? $" [MISSING SCRIPTS: {missing}]" : "";
            string activeTag = t.gameObject.activeSelf ? "" : " (inactive)";
            sb.AppendLine($"{indent}- {t.name}{activeTag}{missingTag}");

            for (int i = 0; i < t.childCount; i++)
            {
                AppendHierarchy(t.GetChild(i), depth + 1, sb, ref missingCount);
            }
        }
    }
}
